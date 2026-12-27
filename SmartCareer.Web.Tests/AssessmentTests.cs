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

    internal static AssessmentItem[] HistoricalItems(AssessmentPage pilot, bool legacyScale = false) =>
        pilot.Items.Where(i => !i.Skill).Concat(SkillLevels.ByCode.Select(pair =>
            new AssessmentItem("skill:" + pair.Key, "Skills", pair.Key, null, true,
                legacyScale ? null : pair.Value))).ToArray();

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
        var items = HistoricalItems(current, legacyScale: true);
        await using var db = new ApplicationDbContext(options);
        var service = new AssessmentService(db, TimeProvider.System);
        var legacy = new AssessmentAttempt
        {
            UserId = "legacy", Position = 19,
            Instrument = new AssessmentInstrument
            {
                Version = "3.1A-1",
                Definition = System.Text.Json.JsonSerializer.Serialize(items.Select(i =>
                    new { i.Key, i.Dimension, i.Prompt, i.Description, i.Skill }))
            },
            Answers = [new AssessmentAnswer { ItemKey = items[18].Key, Response = "Not Learned Yet" }]
        };
        db.Add(legacy);
        await db.SaveChangesAsync();
        Assert.Null(await service.ReplaceAsync("other", legacy.Id, 0, false));
        Assert.Null(await service.ReplaceAsync("legacy", legacy.Id, 0, true));
        var replacement = await service.ReplaceAsync("legacy", legacy.Id, 0, false);
        Assert.NotNull(replacement);
        Assert.Equal(0, replacement.Position);
        Assert.Empty(replacement.Attempt.Answers);
        Assert.Equal("3.1B-GS-v2", replacement.Attempt.InstrumentVersion);
        Assert.Contains("No Opportunity", AssessmentPage.Options(replacement.Items[18]));
        Assert.Null(await service.ReplaceAsync("legacy", legacy.Id, 0, false));
        Assert.False(await service.MoveAsync("legacy", legacy.Id, 1, "save", "2"));
        db.ChangeTracker.Clear();
        var old = await service.LoadAsync("legacy", legacy.Id);
        Assert.NotNull(old!.Attempt.SupersededAt);
        Assert.Equal("3.1A-1", old.Attempt.InstrumentVersion);
        Assert.True(old.ReadOnly);
        Assert.Equal("Not Learned Yet", old.Response(old.Items[18]));
        Assert.Equal(replacement.Attempt.Id, (await service.LoadAsync("legacy"))!.Attempt.Id);
    }

    [Fact]
    public async Task FailedSaveRetainsSelectionAndAllowsRetry()
    {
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
        var id = await service.StartJourneyAsync(user.Id);
        var other = new ApplicationUser { Id = "other", UserName = "other", EmailConfirmed = true };
        Assert.True((await users.CreateAsync(other)).Succeeded);
        var originalPrincipal = controller.User;
        controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, other.Id)], "Test"));
        Assert.IsType<NotFoundResult>(await controller.Index(id));
        Assert.IsType<NotFoundResult>(await controller.Move(id, 0, "next", "2", 0, id));
        Assert.IsType<NotFoundResult>(await controller.Leave(id, id, 0, "restart", "discard"));
        var history = Assert.IsType<ViewResult>(await controller.History());
        Assert.Empty(Assert.IsType<List<AssessmentHistoryEntry>>(history.Model));
        controller.HttpContext.User = originalPrincipal;
        Assert.IsType<RedirectToActionResult>(await controller.Move(id, 0, "next", "2", 0, id));
        Assert.IsType<BadRequestResult>(await controller.Leave(id, id, 1, "restart", "keep"));
        db.SavingChanges += Fail;
        var view = Assert.IsType<ViewResult>(await controller.Move(id, 1, "next", "4", 0, id));
        var retry = Assert.IsType<AssessmentJourney>(view.Model).Current!;
        Assert.Equal("4", retry.PendingResponse);
        Assert.Equal(2, retry.Position);
        Assert.Single(retry.Attempt.Answers);
        db.SavingChanges -= Fail;
        db.ChangeTracker.Clear();
        Assert.IsType<RedirectToActionResult>(await controller.Move(id, 1, "next", "4", 0, id));
        Assert.Equal(3, (await service.LoadAsync(user.Id, interest: true))!.Position);
        Assert.Equal(2, await db.Set<AssessmentAnswer>().CountAsync());
        controller.Request.Headers["X-Assessment-Save"] = "1";
        db.SavingChanges += Fail;
        var failure = Assert.IsType<StatusCodeResult>(await controller.Move(id, 2, "next", "2", 0, id));
        Assert.Equal(503, failure.StatusCode);
        db.SavingChanges -= Fail;
        db.ChangeTracker.Clear();
        Assert.Equal(3, (await service.LoadAsync(user.Id, interest: true))!.Position);
        Assert.IsType<JsonResult>(await controller.Move(id, 2, "next", "2", 0, id));
        Assert.IsType<ConflictResult>(await controller.Move(id, 2, "next", "2", 0, id));
        db.ChangeTracker.Clear();
        Assert.Equal(4, (await service.LoadAsync(user.Id, interest: true))!.Position);
        Assert.Equal(3, await db.Set<AssessmentAnswer>().CountAsync());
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
        Assert.False(await service.MoveAsync("student", id, 4, "review", "2"));
        Assert.True(await service.MoveAsync("student", id, 4, "save", "2"));
        Assert.Equal("2", resumed.Response(resumed.Items[0]));
        Assert.Single(resumed.Attempt.Answers);
        Assert.False(await service.MoveAsync("student", id, 5, "submit", null));
        Assert.False(await service.MoveAsync("student", id, 5, "edit", null, 2));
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
        Assert.Equal(33, page.Items.Length);
        Assert.All(page.Items.Take(18).GroupBy(i => i.Dimension), group => Assert.Equal(3, group.Count()));
        Assert.True(await service.MoveAsync("student", id, 0, "next", null));
        for (int i = 1; i <= 33; i++)
        {
            var value = i switch { 19 => "No Opportunity", 20 => "Not Sure", 21 => "5", _ => "3" };
            Assert.True(await service.MoveAsync("student", id, i, "next", value));
            if (i == 18) Assert.True((await service.LoadAsync("student"))!.Current!.Skill);
        }
        var review = await service.LoadAsync("student");
        Assert.Equal(review!.Review, review.Position);
        Assert.Null(review.Current);
        Assert.True(await service.MoveAsync("student", id, 34, "edit", null, 21));
        Assert.True(await service.MoveAsync("student", id, 35, "review", "1"));
        Assert.True(await service.MoveAsync("student", id, 36, "submit", null));
        db.ChangeTracker.Clear();
        var saved = await db.AssessmentAttempts.Include(a => a.Scores).Include(a => a.Answers).SingleAsync();
        Assert.NotNull(saved.SubmittedAt);
        Assert.Equal(AssessmentService.Version, saved.InstrumentVersion);
        Assert.Equal(21, saved.Scores.Count);
        Assert.Equal(2, saved.Scores.Count(s => s.Value == null));
        Assert.Single(saved.Scores, s => s.Value == 1);
        Assert.Contains(saved.Answers, a => a.Response == "Not Sure");
        Assert.Contains(saved.Answers, a => a.Response == "No Opportunity");
        Assert.False(await service.MoveAsync("student", id, 37, "previous", null));
        var retake = await service.ReplaceAsync("student", id, 37, true);
        Assert.NotNull(retake);
        Assert.Equal("3.1B-GS-v2", retake.Attempt.InstrumentVersion);
        Assert.Empty(retake.Attempt.Answers);
        Assert.Null(await service.ReplaceAsync("student", id, 37, true));
        Assert.Equal(21, await db.Set<AssessmentScore>().CountAsync());
        Assert.Equal(33, await db.Set<AssessmentAnswer>().CountAsync());
        Assert.Equal(2, (await service.HistoryAsync("student")).Count);
        Assert.Empty(await service.HistoryAsync("other"));
        Assert.Equal("No Opportunity", (await service.LoadAsync("student", id))!.Response(page.Items[18]));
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
        foreach (var invalid in new[] { "-1", "0", "6", "7", "8", "01", "Not Learned Yet", "1.5" })
            Assert.False(await service.MoveAsync("student", id, 0, "save", invalid));
        Assert.True(await service.MoveAsync("student", id, 0, "save", "No Opportunity"));
        db.ChangeTracker.Clear();
        var resumed = await service.StartAsync("student");
        Assert.Equal("No Opportunity", resumed.Response(resumed.Current!));
        Assert.Equal(15, resumed.SkillCount);
        Assert.Equal(18, resumed.StyleCount);
        Assert.Equal("3.1B-GS-v2", resumed.Attempt.InstrumentVersion);
        Assert.Equal(new[] { "2.A.1.a", "2.A.1.b", "2.A.1.c", "2.A.1.d", "2.A.1.e", "2.A.2.a",
            "2.A.2.b", "2.A.2.d", "2.B.1.a", "2.B.1.b", "2.B.1.c", "2.B.1.e", "2.B.2.i", "2.B.4.e", "2.B.5.a" },
            resumed.Items.Where(i => i.Skill).Select(i => i.Key["general:".Length..]));
        foreach (var item in resumed.Items.Where(i => i.Skill))
        {
            Assert.Equal(new[] { "1", "2", "3", "4", "5", "Not Sure", "No Opportunity" }, AssessmentPage.Options(item));
            Assert.False(string.IsNullOrWhiteSpace(item.Example));
            Assert.Contains("12 months", item.Scale!.Instructions);
            Assert.Contains("usually do, not your best one-time performance", item.Scale.Instructions);
            Assert.Contains("do not indicate a particular level", item.Scale.Instructions);
            Assert.All(item.Scale.Options, option => Assert.False(string.IsNullOrWhiteSpace(option.Guidance)));
            Assert.All(item.Scale.Options, option => Assert.False(option.Guidance.TrimEnd().EndsWith('|')));
            foreach (var choice in item.Scale.Options.Take(5))
                Assert.Equal($"Level {choice.Value} — {choice.Guidance}", AssessmentPage.Label(item, choice.Value));
        }
        Assert.Equal(75, resumed.Items.Where(i => i.Skill)
            .SelectMany(i => i.Scale!.Options.Take(5)).Select(o => o.Guidance).Distinct().Count());
        Assert.Equal(page.Attempt.Instrument.Definition, resumed.Attempt.Instrument.Definition);
        Assert.Equal("Not Sure", AssessmentPage.Label(resumed.Current!, "Not Sure"));
        Assert.Equal("No Opportunity", AssessmentPage.Label(resumed.Current!, "No Opportunity"));
    }

    [Fact]
    public async Task EarlyV2SnapshotDisplaysCleanLabelsWithoutRewritingSavedContent()
    {
        var pilot = await Start();
        var item = pilot.Items[18];
        var option = item.Scale!.Options[1];
        item.Scale.Options[1] = option with { Guidance = option.Guidance + " |" };
        var snapshot = System.Text.Json.JsonSerializer.Serialize(pilot.Items);
        var attempt = new AssessmentAttempt
        {
            Instrument = new AssessmentInstrument { Version = "3.1B-GS-v2", Definition = snapshot },
            Position = 19
        };
        var page = new AssessmentPage(attempt);
        Assert.Equal(option.Guidance, page.Current!.Scale!.Options[1].Guidance);
        Assert.Equal($"Level 2 — {option.Guidance}", AssessmentPage.Label(page.Current, "2"));
        Assert.Equal(snapshot, attempt.Instrument.Definition);
        attempt.Instrument.Version = "3.1B-GS-v1";
        Assert.Equal(option.Guidance + " |", new AssessmentPage(attempt).Current!.Scale!.Options[1].Guidance);
    }

    [Fact]
    public async Task V1DraftAndSubmittedReviewKeepSnapshotWhenRetakingV2()
    {
        var pilot = await Start();
        await using var db = new ApplicationDbContext(options);
        var service = new AssessmentService(db, TimeProvider.System);
        var scale = new AssessmentScale("General Skills", "The example is an illustration. Similar experiences count.",
        [
            new("1", "I have tried this and can do only small parts, even with help."),
            new("2", "I can do a familiar task with step-by-step guidance."),
            new("3", "I can do a familiar task on my own."),
            new("4", "I can do a less familiar task on my own by adapting what I know."),
            new("5", "I can handle a difficult, unfamiliar task on my own and adjust when something goes wrong."),
            new("Not Sure", "I have had a chance to try this, but I cannot judge how well I can do it."),
            new("No Opportunity", "I have not had a chance to try this or a similar task in the past 12 months.")
        ]);
        var items = pilot.Items.Select(i => i.Skill ? i with { Scale = scale } : i).ToArray();
        items[18] = items[18] with
        {
            Prompt = "How well can you work out what a written instruction requires when it includes an exception?"
        };
        var definition = System.Text.Json.JsonSerializer.Serialize(items);
        var draft = new AssessmentAttempt
        {
            UserId = "v1", Position = 19,
            Instrument = new AssessmentInstrument { Version = "3.1B-GS-v1", Definition = definition },
            Answers = items.Select(i => new AssessmentAnswer { ItemKey = i.Key, Response = "3" }).ToList()
        };
        db.Add(draft);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var resumed = await service.StartAsync("v1");
        Assert.Equal(draft.Id, resumed.Attempt.Id);
        Assert.Equal(items[18].Prompt, resumed.Current!.Prompt);
        Assert.Equal("Level 3 — I can do a familiar task on my own.", AssessmentPage.Label(resumed.Current, "3"));
        Assert.True(await service.MoveAsync("v1", draft.Id, 0, "review", "3"));
        Assert.True(await service.MoveAsync("v1", draft.Id, 1, "submit", null));
        var retake = await service.ReplaceAsync("v1", draft.Id, 2, true);
        Assert.Equal("3.1B-GS-v2", retake!.Attempt.InstrumentVersion);
        Assert.NotEqual(items[18].Prompt, retake.Items[18].Prompt);
        Assert.NotEqual(AssessmentPage.Label(items[18], "3"), AssessmentPage.Label(retake.Items[18], "3"));
        db.ChangeTracker.Clear();
        var prior = await service.LoadAsync("v1", draft.Id);
        Assert.Equal(definition, prior!.Attempt.Instrument.Definition);
        Assert.Equal("3", prior.Response(prior.Items[18]));
        Assert.Equal("Level 3 — I can do a familiar task on my own.", AssessmentPage.Label(prior.Items[18], "3"));
        Assert.Null(await service.LoadAsync("student", draft.Id));
    }

    [Fact]
    public async Task PreviousInstrumentKeepsOriginalWordingAndResponsesAcrossRetake()
    {
        var current = await Start();
        await using var db = new ApplicationDbContext(options);
        var service = new AssessmentService(db, TimeProvider.System);
        var items = HistoricalItems(current);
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
        Assert.Equal("3.1B-GS-v2", retake!.Attempt.InstrumentVersion);
        Assert.Equal(33, retake.Items.Length);
        Assert.DoesNotContain(retake.Items, i => i.Key == items[index].Key);
        db.ChangeTracker.Clear();
        var saved = await service.LoadAsync("previous", previous.Id);
        Assert.Equal(definition, saved!.Attempt.Instrument.Definition);
        Assert.Equal("6", saved.Response(saved.Items[index]));
        Assert.Equal("Level 6 — " + original[6], AssessmentPage.Label(saved.Items[index], "6"));
        Assert.Equal(6m, (await db.Set<AssessmentScore>().SingleAsync(s =>
            s.AttemptId == previous.Id && s.Dimension == items[index].Key)).Value);
    }

    [Fact]
    public async Task Previous35SkillDraftKeepsItsScaleAndAnswersAfterRestart()
    {
        var pilot = await Start();
        await using var db = new ApplicationDbContext(options);
        var service = new AssessmentService(db, TimeProvider.System);
        var items = HistoricalItems(pilot);
        var draft = new AssessmentAttempt
        {
            UserId = "older", Position = 19,
            Instrument = new AssessmentInstrument
            {
                Version = "3.1A-3", Definition = System.Text.Json.JsonSerializer.Serialize(items)
            }
        };
        db.Add(draft);
        await db.SaveChangesAsync();
        Assert.True(await service.MoveAsync("older", draft.Id, 0, "next", "0"));
        Assert.True(await service.MoveAsync("older", draft.Id, 1, "next", "7"));
        db.ChangeTracker.Clear();
        var resumed = await service.StartAsync("older");
        Assert.Equal(53, resumed.Items.Length);
        Assert.Equal(35, resumed.SkillCount);
        Assert.False(resumed.IsPilot);
        Assert.Equal("0", resumed.Response(resumed.Items[18]));
        Assert.Equal("7", resumed.Response(resumed.Items[19]));
        Assert.Equal(9, AssessmentPage.Options(resumed.Current!).Length);
        Assert.False(await service.MoveAsync("older", draft.Id, 2, "next", "No Opportunity"));
        var replacement = await service.ReplaceAsync("older", draft.Id, 2, false);
        Assert.True(replacement!.IsPilot);
        Assert.Equal("3.1B-GS-v2", replacement.Attempt.InstrumentVersion);
        Assert.Equal(18, replacement.StyleCount);
        Assert.Equal(15, replacement.SkillCount);
        Assert.Empty(replacement.Attempt.Answers);
        Assert.All(replacement.Items.Skip(18), skill =>
        {
            Assert.Equal(new[] { "1", "2", "3", "4", "5", "Not Sure", "No Opportunity" }, AssessmentPage.Options(skill));
            Assert.All(skill.Scale!.Options.Take(5), option => Assert.NotEmpty(option.Guidance));
        });
        db.ChangeTracker.Clear();
        var historical = await service.LoadAsync("older", draft.Id);
        Assert.True(historical!.ReadOnly);
        Assert.Null(historical.Current);
        Assert.Equal("7", historical.Response(historical.Items[19]));
        Assert.Equal(draft.Instrument.Definition, historical.Attempt.Instrument.Definition);
        Assert.Equal(9, AssessmentPage.Options(historical.Items[19]).Length);
        Assert.Equal(2, (await service.HistoryAsync("older")).Count);
        Assert.Null(await service.LoadAsync("student", draft.Id));
    }

    [Fact]
    public async Task LegacyDraftRetainsItsAnswersAndScaleAfterNewAttemptStarts()
    {
        var current = await Start();
        var items = HistoricalItems(current, legacyScale: true);
        await using var db = new ApplicationDbContext(options);
        var legacy = new AssessmentAttempt
        {
            UserId = "legacy", Position = 19,
            Instrument = new AssessmentInstrument
            {
                Version = "3.1A-1",
                Definition = System.Text.Json.JsonSerializer.Serialize(items.Select(i =>
                    new { i.Key, i.Dimension, i.Prompt, i.Description, i.Skill }))
            },
            Answers = items.Select((item, index) => new AssessmentAnswer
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
        Assert.Equal("3.1B-GS-v2", (await service.StartAsync("legacy")).Attempt.InstrumentVersion);
        db.ChangeTracker.Clear();
        var saved = await db.AssessmentAttempts.Include(a => a.Scores).Include(a => a.Answers)
            .SingleAsync(a => a.Id == legacy.Id);
        Assert.Equal("3.1A-1", saved.InstrumentVersion);
        Assert.Contains(saved.Answers, a => a.Response == "Not Learned Yet");
        Assert.Single(saved.Scores, s => s.Value == null);
        Assert.DoesNotContain(saved.Scores, s => s.Value == 0);
    }
}
