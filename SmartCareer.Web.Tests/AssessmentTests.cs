using Microsoft.EntityFrameworkCore;
using SmartCareer.Web.Data;
using SmartCareer.Web.Models;
using SmartCareer.Web.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SmartCareer.Web.Controllers;
using System.Security.Claims;

namespace SmartCareer.Web.Tests;

public class AssessmentTests
{
    private readonly string databaseName = Guid.NewGuid().ToString();
    private DbContextOptions<ApplicationDbContext> options =>
        new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(databaseName).Options;

    private async Task<AssessmentPage> Start()
    {
        await using var db = new ApplicationDbContext(options);
        db.Skills.AddRange(Enumerable.Range(1, 35).Select(i => new Skill
        {
            SkillCategory = i <= 10 ? "Essential" : "Transferable",
            SkillName = $"Skill {i}", ExternalSkillCode = SkillLevels.ByCode.Keys.ElementAt(i - 1)
        }));
        await db.SaveChangesAsync();
        return await new AssessmentService(db, TimeProvider.System).StartAsync("student");
    }

    [Fact]
    public async Task TwoStudentsCanSaveSameQuestionAndResumeIndependently()
    {
        var first = await Start();
        await using var db = new ApplicationDbContext(options);
        var service = new AssessmentService(db, TimeProvider.System);
        var second = await service.StartAsync("other");
        foreach (var page in new[] { first, second })
        {
            var user = page.Attempt.UserId;
            var id = page.Attempt.Id;
            Assert.True(await service.MoveAsync(user, id, 0, "next", null));
            Assert.True(await service.MoveAsync(user, id, 1, "next", user == "student" ? "4" : "2"));
            Assert.True(await service.MoveAsync(user, id, 2, "next", "3"));
        }
        db.ChangeTracker.Clear();
        var resumed = await service.StartAsync("other");
        Assert.Equal(3, resumed.Position);
        Assert.Equal("2", resumed.Response(resumed.Items[0]));
        Assert.All(resumed.Attempt.Answers, a => Assert.Equal(second.Attempt.Id, a.AttemptId));
        Assert.Equal(4, await db.Set<AssessmentAnswer>().CountAsync());
    }

    [Fact]
    public async Task RestartPreservesLegacyDraftAndRejectsStaleAndForeignRequests()
    {
        var current = await Start();
        await using var db = new ApplicationDbContext(options);
        var service = new AssessmentService(db, TimeProvider.System);
        var legacy = new AssessmentAttempt
        {
            UserId = "legacy", Position = 19,
            Instrument = new AssessmentInstrument
            {
                Version = "3.1A-1",
                Definition = System.Text.Json.JsonSerializer.Serialize(current.Items.Select(i =>
                    new { i.Key, i.Dimension, i.Prompt, i.Description, i.Skill }))
            },
            Answers = [new AssessmentAnswer { ItemKey = current.Items[18].Key, Response = "Not Learned Yet" }]
        };
        db.Add(legacy);
        await db.SaveChangesAsync();
        Assert.Null(await service.ReplaceAsync("other", legacy.Id, 0, false));
        Assert.Null(await service.ReplaceAsync("legacy", legacy.Id, 0, true));
        var replacement = await service.ReplaceAsync("legacy", legacy.Id, 0, false);
        Assert.NotNull(replacement);
        Assert.Equal(0, replacement.Position);
        Assert.Empty(replacement.Attempt.Answers);
        Assert.Equal("3.1A-3", replacement.Attempt.InstrumentVersion);
        Assert.Contains("7", AssessmentPage.Options(replacement.Items[18]));
        Assert.Null(await service.ReplaceAsync("legacy", legacy.Id, 0, false));
        Assert.False(await service.MoveAsync("legacy", legacy.Id, 1, "save", "2"));
        db.ChangeTracker.Clear();
        var old = await service.LoadAsync("legacy", legacy.Id);
        Assert.NotNull(old!.Attempt.SupersededAt);
        Assert.Equal("3.1A-1", old.Attempt.InstrumentVersion);
        Assert.Equal("Not Learned Yet", old.Response(old.Current!));
        Assert.Equal(replacement.Attempt.Id, (await service.LoadAsync("legacy"))!.Attempt.Id);
    }

    [Fact]
    public async Task FailedSaveRetainsSelectionAndAllowsRetry()
    {
        var page = await Start();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(o => o.UseInMemoryDatabase(databaseName));
        services.AddIdentityCore<ApplicationUser>().AddEntityFrameworkStores<ApplicationDbContext>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var service = new AssessmentService(db, TimeProvider.System);
        var user = new ApplicationUser { Id = "student", UserName = "student", EmailConfirmed = true };
        Assert.True((await users.CreateAsync(user)).Succeeded);
        var controller = new AssessmentsController(service, users, NullLogger<AssessmentsController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.Id)], "Test"))
                }
            }
        };
        var id = page.Attempt.Id;
        Assert.IsType<RedirectToActionResult>(await controller.Move(id, 0, "next", null, 0));
        Assert.IsType<BadRequestResult>(await controller.Replace(id, 1, "restart", false));
        db.SavingChanges += Fail;
        var view = Assert.IsType<ViewResult>(await controller.Move(id, 1, "next", "4", 0));
        var retry = Assert.IsType<AssessmentPage>(view.Model);
        Assert.Equal("4", retry.PendingResponse);
        Assert.Equal(1, retry.Position);
        Assert.Empty(retry.Attempt.Answers);
        db.SavingChanges -= Fail;
        db.ChangeTracker.Clear();
        Assert.IsType<RedirectToActionResult>(await controller.Move(id, 1, "next", "4", 0));
        Assert.Equal(2, (await service.LoadAsync(user.Id))!.Position);
        Assert.Single(await db.Set<AssessmentAnswer>().ToListAsync());
        controller.Request.Headers["X-Assessment-Save"] = "1";
        db.SavingChanges += Fail;
        var failure = Assert.IsType<StatusCodeResult>(await controller.Move(id, 2, "next", "2", 0));
        Assert.Equal(503, failure.StatusCode);
        db.SavingChanges -= Fail;
        db.ChangeTracker.Clear();
        Assert.Equal(2, (await service.LoadAsync(user.Id))!.Position);
        Assert.IsType<JsonResult>(await controller.Move(id, 2, "next", "2", 0));
        Assert.IsType<ConflictResult>(await controller.Move(id, 2, "next", "2", 0));
        db.ChangeTracker.Clear();
        Assert.Equal(3, (await service.LoadAsync(user.Id))!.Position);
        Assert.Equal(2, await db.Set<AssessmentAnswer>().CountAsync());
        static void Fail(object? sender, SavingChangesEventArgs args) => throw new DbUpdateException("Simulated write failure");
    }

    [Fact]
    public async Task NavigationValidationAndResume()
    {
        var start = await Start();
        await using var db = new ApplicationDbContext(options);
        var service = new AssessmentService(db, TimeProvider.System);
        var id = start.Attempt.Id;
        Assert.True(await service.MoveAsync("student", id, 0, "next", null));
        Assert.False(await service.MoveAsync("student", id, 1, "next", "6"));
        Assert.False(await service.MoveAsync("student", id, 1, "next", "Not Sure"));
        Assert.False(await service.MoveAsync("student", id, 1, "next", null));
        Assert.True(await service.MoveAsync("student", id, 1, "save", "4"));
        Assert.False(await service.MoveAsync("student", id, 1, "next", "3"));
        Assert.True(await service.MoveAsync("student", id, 2, "next", "4"));
        Assert.True(await service.MoveAsync("student", id, 3, "previous", "1"));
        db.ChangeTracker.Clear();
        var resumed = await service.StartAsync("student");
        Assert.Equal(id, resumed.Attempt.Id);
        Assert.Equal(1, resumed.Position);
        Assert.Equal("4", resumed.Response(resumed.Current!));
        Assert.True(await service.MoveAsync("student", id, 4, "review", "2"));
        Assert.Equal("2", resumed.Response(resumed.Items[0]));
        Assert.Single(resumed.Attempt.Answers);
        Assert.False(await service.MoveAsync("student", id, 5, "submit", null));
        Assert.True(await service.MoveAsync("student", id, 5, "edit", null, 2));
    }

    [Fact]
    public async Task StudentCannotAccessOrChangeAnotherStudentsDraft()
    {
        var page = await Start();
        await using var db = new ApplicationDbContext(options);
        var service = new AssessmentService(db, TimeProvider.System);
        Assert.Null(await service.LoadAsync("other", page.Attempt.Id));
        Assert.False(await service.MoveAsync("other", page.Attempt.Id, 0, "next", null));
        Assert.Equal(0, (await service.LoadAsync("student"))!.Position);
    }

    [Fact]
    public async Task SubmissionPreservesNonNumericAnswersAndFreezesProfile()
    {
        var page = await Start();
        await using var db = new ApplicationDbContext(options);
        var service = new AssessmentService(db, TimeProvider.System);
        var id = page.Attempt.Id;
        Assert.Equal(53, page.Items.Length);
        Assert.All(page.Items.Take(18).GroupBy(i => i.Dimension), group => Assert.Equal(3, group.Count()));
        Assert.True(await service.MoveAsync("student", id, 0, "next", null));
        for (int i = 1; i <= 53; i++)
        {
            var value = i switch { 19 => "0", 20 => "Not Sure", 21 => "7", _ => "3" };
            Assert.True(await service.MoveAsync("student", id, i, "next", value));
            if (i == 18) Assert.True((await service.LoadAsync("student"))!.Current!.Skill);
        }
        var review = await service.LoadAsync("student");
        Assert.Equal(review!.Review, review.Position);
        Assert.Null(review.Current);
        Assert.True(await service.MoveAsync("student", id, 54, "submit", null));
        db.ChangeTracker.Clear();
        var saved = await db.AssessmentAttempts.Include(a => a.Scores).Include(a => a.Answers).SingleAsync();
        Assert.NotNull(saved.SubmittedAt);
        Assert.Equal(AssessmentService.Version, saved.InstrumentVersion);
        Assert.Equal(41, saved.Scores.Count);
        Assert.Single(saved.Scores, s => s.Value == null);
        Assert.Single(saved.Scores, s => s.Value == 0);
        Assert.Single(saved.Scores, s => s.Value == 7);
        Assert.Contains(saved.Answers, a => a.Response == "Not Sure");
        Assert.Contains(saved.Answers, a => a.Response == "0");
        Assert.False(await service.MoveAsync("student", id, 55, "previous", null));
        var retake = await service.ReplaceAsync("student", id, 55, true);
        Assert.NotNull(retake);
        Assert.Empty(retake.Attempt.Answers);
        Assert.Null(await service.ReplaceAsync("student", id, 55, true));
        Assert.Equal(41, await db.Set<AssessmentScore>().CountAsync());
        Assert.Equal(53, await db.Set<AssessmentAnswer>().CountAsync());
    }

    [Fact]
    public async Task SkillBoundariesAndResumeUseTheSavedDescriptions()
    {
        var page = await Start();
        await using var db = new ApplicationDbContext(options);
        var service = new AssessmentService(db, TimeProvider.System);
        var id = page.Attempt.Id;
        var draft = await db.AssessmentAttempts.SingleAsync();
        draft.Position = 19;
        await db.SaveChangesAsync();
        foreach (var invalid in new[] { "-1", "8", "01", "Not Learned Yet", "1.5" })
            Assert.False(await service.MoveAsync("student", id, 0, "save", invalid));
        Assert.True(await service.MoveAsync("student", id, 0, "save", "0"));
        db.ChangeTracker.Clear();
        var resumed = await service.StartAsync("student");
        Assert.Equal("0", resumed.Response(resumed.Current!));
        foreach (var item in resumed.Items.Where(i => i.Skill))
        {
            Assert.Equal(9, AssessmentPage.Options(item).Length);
            for (int level = 0; level <= 7; level++)
                Assert.Equal($"Level {level} — {item.SkillDescriptions![level]}", AssessmentPage.Label(item, level.ToString()));
        }
    }

    [Fact]
    public async Task PreviousInstrumentKeepsOriginalWordingAndResponsesAcrossRetake()
    {
        var current = await Start();
        await using var db = new ApplicationDbContext(options);
        var service = new AssessmentService(db, TimeProvider.System);
        var items = current.Items.ToArray();
        var index = Array.FindIndex(items, i => i.Key == "skill:2.B.3.e");
        var original = items[index].SkillDescriptions!.ToArray();
        original[6] = "I can write software to detect patterns in geological measurements.";
        items[index] = items[index] with { SkillDescriptions = original };
        var definition = System.Text.Json.JsonSerializer.Serialize(items);
        var previous = new AssessmentAttempt
        {
            UserId = "previous", Position = index + 1,
            Instrument = new AssessmentInstrument { Version = "3.1A-2", Definition = definition },
            Answers = items.Select(i => new AssessmentAnswer { ItemKey = i.Key, Response = "3" }).ToList()
        };
        db.Add(previous);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var draft = await service.StartAsync("previous");
        Assert.Equal("3.1A-2", draft.Attempt.InstrumentVersion);
        Assert.Equal("Level 6 — " + original[6], AssessmentPage.Label(draft.Current!, "6"));
        Assert.True(await service.MoveAsync("previous", previous.Id, 0, "review", "6"));
        Assert.True(await service.MoveAsync("previous", previous.Id, 1, "submit", null));
        var retake = await service.ReplaceAsync("previous", previous.Id, 2, true);
        Assert.Equal("3.1A-3", retake!.Attempt.InstrumentVersion);
        Assert.NotEqual(original[6], retake.Items[index].SkillDescriptions![6]);
        db.ChangeTracker.Clear();
        var saved = await service.LoadAsync("previous", previous.Id);
        Assert.Equal(definition, saved!.Attempt.Instrument.Definition);
        Assert.Equal("6", saved.Response(saved.Items[index]));
        Assert.Equal("Level 6 — " + original[6], AssessmentPage.Label(saved.Items[index], "6"));
        Assert.Equal(6m, (await db.Set<AssessmentScore>().SingleAsync(s =>
            s.AttemptId == previous.Id && s.Dimension == items[index].Key)).Value);
    }

    [Fact]
    public async Task LegacyDraftRetainsItsAnswersAndScaleAfterNewAttemptStarts()
    {
        var current = await Start();
        await using var db = new ApplicationDbContext(options);
        var legacy = new AssessmentAttempt
        {
            UserId = "legacy", Position = 19,
            Instrument = new AssessmentInstrument
            {
                Version = "3.1A-1",
                Definition = System.Text.Json.JsonSerializer.Serialize(current.Items.Select(i =>
                    new { i.Key, i.Dimension, i.Prompt, i.Description, i.Skill }))
            },
            Answers = current.Items.Select((item, index) => new AssessmentAnswer
            {
                ItemKey = item.Key, Response = index == 18 ? "Not Learned Yet" : "5"
            }).ToList()
        };
        db.Add(legacy);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = new AssessmentService(db, TimeProvider.System);
        var resumed = await service.StartAsync("legacy");
        Assert.Equal(legacy.Id, resumed.Attempt.Id);
        Assert.Equal("Level 5 — I can guide others through difficult tasks", AssessmentPage.Label(resumed.Current!, "5"));
        Assert.False(await service.MoveAsync("legacy", legacy.Id, 0, "save", "0"));
        Assert.True(await service.MoveAsync("legacy", legacy.Id, 0, "review", "Not Learned Yet"));
        Assert.True(await service.MoveAsync("legacy", legacy.Id, 1, "submit", null));
        Assert.Equal("3.1A-3", (await service.StartAsync("legacy")).Attempt.InstrumentVersion);
        db.ChangeTracker.Clear();
        var saved = await db.AssessmentAttempts.Include(a => a.Scores).Include(a => a.Answers)
            .SingleAsync(a => a.Id == legacy.Id);
        Assert.Equal("3.1A-1", saved.InstrumentVersion);
        Assert.Contains(saved.Answers, a => a.Response == "Not Learned Yet");
        Assert.Single(saved.Scores, s => s.Value == null);
        Assert.DoesNotContain(saved.Scores, s => s.Value == 0);
    }
}
