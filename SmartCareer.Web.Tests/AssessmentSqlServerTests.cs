using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Identity;
using SmartCareer.Web.Data;
using SmartCareer.Web.Models;
using SmartCareer.Web.Services;

namespace SmartCareer.Web.Tests;

public sealed class AssessmentSqlServerTests
{
    private sealed class SqlServerFactAttribute : FactAttribute
    {
        public SqlServerFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("SMARTCAREER_ASSESSMENT_SQL_TEST") != "1")
                Skip = "Set SMARTCAREER_ASSESSMENT_SQL_TEST=1 to use the dedicated SQL Server test database.";
        }
    }

    [SqlServerFact]
    public async Task MigrationRepairsLegacyKeysAndEnforcesIndependentStudentDrafts()
    {
        // Explicit opt-in. This fixture only targets the dedicated local integration database.
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(o => o.UseSqlServer(
            "Server=localhost;Database=SmartCareerAssessmentTests;Trusted_Connection=True;TrustServerCertificate=True;"));
        services.AddDefaultIdentity<ApplicationUser>().AddRoles<IdentityRole>().AddEntityFrameworkStores<ApplicationDbContext>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var first = new ApplicationUser { Id = Guid.NewGuid().ToString(), EmailConfirmed = true };
        var second = new ApplicationUser { Id = Guid.NewGuid().ToString(), EmailConfirmed = true };
        var now = DateTimeOffset.UtcNow;
        var legacyId = Guid.NewGuid();
        var pending = await db.Database.GetPendingMigrationsAsync();
        if (pending.Any(m => m.EndsWith("_FixAssessmentAttemptKeysAndHistory", StringComparison.Ordinal)))
        {
            await db.Database.MigrateAsync("20261224185142_AddAssessmentFoundation");
            if (!await db.AssessmentInstruments.AnyAsync(i => i.Version == "3.1A-1"))
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO AspNetUsers (Id, CreatedAt, EmailConfirmed, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled, AccessFailedCount)
                VALUES ({first.Id}, {now}, 1, 0, 0, 0, 0);
                INSERT INTO AssessmentInstruments (Version, Definition, CreatedAt) VALUES ('3.1A-1', '[]', {now});
                INSERT INTO AssessmentAttempts (Id, UserId, InstrumentVersion, Position, Revision, CreatedAt, UpdatedAt)
                VALUES ({legacyId}, {first.Id}, '3.1A-1', 1, 1, {now}, {now});
                INSERT INTO AssessmentAnswer (AttemptId, AssessmentAttemptId, ItemKey, Response)
                VALUES ({Guid.Empty}, {legacyId}, 'Dependability:0', '4');
                INSERT INTO AssessmentScore (AttemptId, AssessmentAttemptId, Dimension, Value)
                VALUES ({Guid.Empty}, {legacyId}, 'skill:2.A.1.b', NULL);
                """);
            }
            else
            {
                legacyId = await db.AssessmentInstruments.Where(i => i.Version == "3.1A-1")
                    .SelectMany(i => db.AssessmentAttempts.Where(a => a.InstrumentVersion == i.Version).Select(a => a.Id))
                    .SingleAsync();
                first.Id = await db.AssessmentAttempts.Where(a => a.Id == legacyId).Select(a => a.UserId).SingleAsync();
            }
            await db.Database.MigrateAsync();
            Assert.Equal("4", (await db.Set<AssessmentAnswer>().SingleAsync(a => a.AttemptId == legacyId)).Response);
            Assert.Null((await db.Set<AssessmentScore>().SingleAsync(a => a.AttemptId == legacyId)).Value);
        }
        else
        {
            db.Users.Add(first);
        }
        db.Users.Add(second);
        if (!await db.Skills.AnyAsync())
            db.Skills.AddRange(SkillLevels.ByCode.Keys.Select((code, index) => new Skill
            {
                ExternalSkillCode = code, SkillName = code, SkillCategory = index < 10 ? "Essential" : "Transferable"
            }));
        await db.SaveChangesAsync();
        var service = new AssessmentService(db, TimeProvider.System);
        var existing = await service.LoadAsync(first.Id);
        var a = existing == null ? await service.StartAsync(first.Id)
            : (await service.ReplaceAsync(first.Id, existing.Attempt.Id, existing.Attempt.Revision, false))!;
        var b = await service.StartAsync(second.Id);
        Assert.Equal("3.1B-GS-v2", b.Attempt.InstrumentVersion);
        Assert.All(b.Items.Where(i => i.Skill), item =>
            Assert.All(item.Scale!.Options, choice => Assert.False(choice.Guidance.TrimEnd().EndsWith('|'))));
        foreach (var page in new[] { a, b })
        {
            var owner = page.Attempt.UserId;
            var id = page.Attempt.Id;
            Assert.True(await service.MoveAsync(owner, id, 0, "next", null));
            Assert.True(await service.MoveAsync(owner, id, 1, "next", "3"));
            Assert.Equal(2, page.Position);
        }
        db.ChangeTracker.Clear();
        Assert.Null(await service.LoadAsync(first.Id, b.Attempt.Id));
        Assert.Equal(2, await db.Set<AssessmentAnswer>().CountAsync(x =>
            (x.AttemptId == a.Attempt.Id || x.AttemptId == b.Attempt.Id) && x.ItemKey == "Dependability:0"));

        async Task<bool> Restart()
        {
            await using var requestScope = provider.CreateAsyncScope();
            var request = requestScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            try
            {
                return await new AssessmentService(request, TimeProvider.System)
                    .ReplaceAsync(first.Id, a.Attempt.Id, 2, false) != null;
            }
            catch (DbUpdateConcurrencyException) { return false; }
        }
        Assert.Single(await Task.WhenAll(Restart(), Restart()), success => success);
        Assert.Equal(1, await db.AssessmentAttempts.CountAsync(x =>
            x.UserId == first.Id && x.SubmittedAt == null && x.SupersededAt == null));
        Assert.Equal(1, await db.Set<AssessmentAnswer>().CountAsync(x => x.AttemptId == a.Attempt.Id));

        // A failed replacement must roll back the supersession as well as the attempted insert.
        await using (var failedScope = provider.CreateAsyncScope())
        {
            var failed = failedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            failed.SavingChanges += (_, _) =>
            {
                if (failed.ChangeTracker.Entries<AssessmentAttempt>().Any(e => e.State == EntityState.Added))
                    throw new DbUpdateException("Simulated insert failure");
            };
            await Assert.ThrowsAsync<DbUpdateException>(() =>
                new AssessmentService(failed, TimeProvider.System).ReplaceAsync(second.Id, b.Attempt.Id, 2, false));
        }
        db.ChangeTracker.Clear();
        Assert.Equal(b.Attempt.Id, (await service.LoadAsync(second.Id))!.Attempt.Id);
        for (var position = 2; position <= 33; position++)
        {
            var response = position switch { 19 => "No Opportunity", 20 => "Not Sure", _ => "4" };
            Assert.True(await service.MoveAsync(second.Id, b.Attempt.Id, position, "next", response));
        }
        Assert.True(await service.MoveAsync(second.Id, b.Attempt.Id, 34, "submit", null));
        Assert.False(await service.MoveAsync(second.Id, b.Attempt.Id, 34, "submit", null));
        Assert.NotNull(await service.ReplaceAsync(second.Id, b.Attempt.Id, 35, true));
        Assert.Null(await service.ReplaceAsync(second.Id, b.Attempt.Id, 35, true));
        db.ChangeTracker.Clear();
        var submitted = await db.AssessmentAttempts.Include(x => x.Scores).Include(x => x.Answers)
            .SingleAsync(x => x.Id == b.Attempt.Id);
        Assert.NotNull(submitted.SubmittedAt);
        Assert.Equal(33, submitted.Answers.Count);
        Assert.Equal(21, submitted.Scores.Count);
        Assert.Contains(submitted.Answers, a => a.Response == "Not Sure");
        Assert.Contains(submitted.Answers, a => a.Response == "No Opportunity");
        Assert.Equal(2, submitted.Scores.Count(s => s.Value == null));
        Assert.All(submitted.Scores, s => Assert.Equal(b.Attempt.Id, s.AttemptId));
    }
}
