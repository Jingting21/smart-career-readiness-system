using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SmartCareer.Web.Controllers;
using SmartCareer.Web.Data;
using SmartCareer.Web.Models;
using SmartCareer.Web.Security;
using SmartCareer.Web.Services;
using SmartCareer.Web.Services.CareerCatalog;
using SmartCareer.Web.Services.CareerCatalogImport;
using SmartCareer.Web.Services.CareerMatching;

namespace SmartCareer.Web.Tests;

public sealed class InterestPilotTests
{
    private static string Root => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../.."));
    private static string WebRoot => Path.Combine(Root, "SmartCareer.Web");
    private static readonly string[] Ids = ["1.B.1.a", "1.B.1.b", "1.B.1.c", "1.B.1.d", "1.B.1.e", "1.B.1.f"];
    private static AssessmentItem[] Items => MiniIpPilot.Read(new AssessmentInstrument
    {
        Version = MiniIpPilot.Version, Definition = MiniIpPilot.Definition
    });

    private static ApplicationDbContext Database() => new(
        new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private sealed class SnapshotSqlFactAttribute : FactAttribute
    {
        public SnapshotSqlFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SMARTCAREER_RIASEC_SQL_CONNECTION")))
                Skip = "Set SMARTCAREER_RIASEC_SQL_CONNECTION for read-only snapshot verification.";
        }
    }

    [SnapshotSqlFact]
    public async Task StoredV2MatchesAllApprovedAnchorsAndOptionsWithoutWrites()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(Environment.GetEnvironmentVariable("SMARTCAREER_RIASEC_SQL_CONNECTION")).Options;
        await using var db = new ApplicationDbContext(options);
        var instrument = await db.AssessmentInstruments.AsNoTracking().SingleAsync(i => i.Version == AssessmentService.Version);
        var page = new AssessmentPage(new AssessmentAttempt { Instrument = instrument });
        Assert.Equal(18, page.StyleCount);
        Assert.Equal(15, page.SkillCount);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(GeneralSkillsPilot.CreateItems()),
            System.Text.Json.JsonSerializer.Serialize(page.Items.Skip(18)));
        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Fact]
    public async Task CurrentJourneyCannotReuseOrCombineIndependentSections()
    {
        await using var db = Database();
        var service = new AssessmentService(db, TimeProvider.System);
        var first = await service.StartJourneyAsync("first");
        var second = await service.StartJourneyAsync("second");
        var one = await service.JourneyAsync("first");
        var two = await service.JourneyAsync("second");
        Assert.NotEqual(first, second);
        Assert.Null((await service.JourneyAsync("first", second)).Id);
        Assert.Throws<InvalidDataException>(() => new AssessmentJourney(one.Interest, two.Interest));
        Assert.False(await service.MoveAsync("first", second, 0, "next", "3", interest: true, unified: true));
        Assert.Null(await service.DiscardJourneyAsync("first", second, 0, true));
        Assert.True(await service.MoveAsync("first", first, 0, "next", "3", interest: true, unified: true));
        Assert.Null(await service.DiscardJourneyAsync("first", first, 0, true));
        db.ChangeTracker.Clear();
        Assert.Equal(2, (await service.JourneyAsync("first")).Current!.Position);
        Assert.Equal(first, await service.StartJourneyAsync("first"));
        Assert.Equal(2, await db.AssessmentAttempts.CountAsync());
    }

    private static AssessmentAnswer[] Choices(string value) =>
        Items.Select(item => new AssessmentAnswer { ItemKey = item.Key, Response = value }).ToArray();

    [Fact]
    public void OriginalAppendixAContentOrderAndMappingsArePinned()
    {
        var items = Items;
        Assert.Equal(30, items.Length);
        // SHA-256 of the 30 verbatim Appendix A activities in suggested order, joined by LF.
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", items.Select(item => item.Prompt))));
        Assert.Equal("85D8100EA95ACB2C5D484552C93D6E6F7D1ED3D7C9A573D4DB401870406FC006", Convert.ToHexString(digest));
        Assert.Equal(Enumerable.Range(1, 30).Select(n => $"mini-ip:{n:D2}"), items.Select(item => item.Key));
        Assert.Equal(Enumerable.Range(0, 30).Select(n => Ids[n % 6]), items.Select(item => item.Dimension));
        Assert.All(Ids, id => Assert.Equal(5, items.Count(item => item.Dimension == id)));
        foreach (var item in items)
        {
            Assert.Equal(new[] { "0", "1", "2", "3", "4" }, AssessmentPage.Options(item));
            Assert.Equal(new[] { "Strongly Dislike", "Dislike", "Unsure", "Like", "Strongly Like" },
                AssessmentPage.Options(item).Select(choice => AssessmentPage.Label(item, choice)));
            Assert.Null(item.Example);
        }
        Assert.Contains("2016", MiniIpPilot.Definition);
        Assert.Contains("Appendix A", MiniIpPilot.Definition);
        Assert.Contains("p. 13", MiniIpPilot.Definition);
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("1", 5)]
    [InlineData("2", 10)]
    [InlineData("3", 15)]
    [InlineData("4", 20)]
    public void UniformResponseFixtures(string choice, int expected)
    {
        var scores = MiniIpPilot.Score(Items, Choices(choice));
        Assert.Equal(6, scores.Count);
        Assert.All(scores, score => Assert.Equal(expected, score.Value));
    }

    [Fact]
    public void MixedAndShuffledResponsesChangeOnlyTheirMappedArea()
    {
        var answers = Choices("2");
        var items = Items;
        for (var i = 0; i < 30; i++)
        {
            answers[i].Response = "4";
            var totals = MiniIpPilot.Score(items, answers.Reverse());
            Assert.All(Ids, id => Assert.Equal(id == Ids[i % 6] ? 12 : 10, totals[id]));
            answers[i].Response = "2";
        }
        for (var i = 0; i < 30; i++) answers[i].Response = (i % 6 % 5).ToString();
        Assert.Equal(new[] { 0, 5, 10, 15, 20, 0 }, MiniIpPilot.Score(items, answers.Reverse()).Values);
    }

    [Fact]
    public void InvalidAndIncompleteInputCannotProduceScores()
    {
        var answers = Choices("3");
        var items = Items;
        Assert.Throws<InvalidDataException>(() => MiniIpPilot.Score(items, answers.Skip(1)));
        Assert.Throws<InvalidDataException>(() => MiniIpPilot.Score(items, answers.Skip(1).Append(answers[1])));
        Assert.Throws<InvalidDataException>(() => MiniIpPilot.Score(items, answers.Append(answers[0])));
        answers[0].ItemKey = "unknown";
        Assert.Throws<InvalidDataException>(() => MiniIpPilot.Score(items, answers));
        answers[0].ItemKey = items[0].Key;
        foreach (var invalid in new[] { "5", "-1", "2.5", "Unsure", "01", "" })
        {
            answers[0].Response = invalid;
            Assert.Throws<InvalidDataException>(() => MiniIpPilot.Score(items, answers));
        }
        items[0] = items[0] with { Dimension = Ids[1] };
        Assert.Throws<InvalidDataException>(() => MiniIpPilot.Score(items, Choices("2")));
        Assert.Throws<InvalidDataException>(() => MiniIpPilot.Read(new AssessmentInstrument
        {
            Version = MiniIpPilot.Version, Definition = MiniIpPilot.Definition.Replace("2016", "2025")
        }));
    }

    private static async Task<Guid> Submit(AssessmentService service, string owner, Func<int, string> response)
    {
        var page = await service.StartAsync(owner, interest: true);
        var id = page.Attempt.Id;
        for (var i = 0; i < 30; i++)
            Assert.True(await service.MoveAsync(owner, id, i, "next", response(i), interest: true));
        Assert.True(await service.MoveAsync(owner, id, 30, "submit", null, interest: true));
        return id;
    }

    private static InterestResults Results(AssessmentService service, ApplicationDbContext db, WorkStyleCatalog styles) =>
        new(service, new RiasecMatchingService(db), db, styles, new CareerEvidenceCatalog(Builder().Environment),
            NullLogger<InterestResults>.Instance);

    private static WebApplicationBuilder Builder(string environment = "Development") =>
        WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(InterestsController).Assembly.GetName().Name,
            ContentRootPath = WebRoot, EnvironmentName = environment
        });

    [Fact]
    public async Task IndependentDraftsResumeEditSubmitAndRetakeWithoutChangingHistory()
    {
        await using var db = Database();
        var service = new AssessmentService(db, TimeProvider.System);
        var existing = await service.StartAsync("owner");
        var original = existing.Attempt.Instrument.Definition;
        var page = await service.StartAsync("owner", interest: true);
        var id = page.Attempt.Id;
        Assert.Equal(1, page.Position);
        Assert.False(await service.MoveAsync("other", id, 0, "next", "4", interest: true));
        Assert.False(await service.MoveAsync("owner", id, 0, "next", "4"));
        Assert.False(await service.MoveAsync("owner", id, 0, "previous", null, interest: true));
        Assert.False(await service.MoveAsync("owner", id, 0, "next", "5", interest: true));
        Assert.True(await service.MoveAsync("owner", id, 0, "save", "2", interest: true));
        db.ChangeTracker.Clear();
        var resume = await service.StartAsync("owner", interest: true);
        Assert.Equal(id, resume.Attempt.Id);
        Assert.Equal("2", resume.Response(resume.Current!));
        Assert.True(await service.MoveAsync("owner", id, 1, "next", "2", interest: true));
        Assert.True(await service.MoveAsync("owner", id, 2, "previous", null, interest: true));
        Assert.False(await service.MoveAsync("owner", id, 3, "review", "3", interest: true));
        Assert.True(await service.MoveAsync("owner", id, 3, "save", "3", interest: true));
        Assert.False(await service.MoveAsync("owner", id, 4, "submit", null, interest: true));
        Assert.Empty(resume.Attempt.Scores);
        Assert.False(await service.MoveAsync("owner", id, 4, "edit", null, 1, interest: true));
        Assert.True(await service.MoveAsync("owner", id, 4, "save", "3", interest: true));
        for (var i = 0; i < 30; i++)
            Assert.True(await service.MoveAsync("owner", id, i + 5, "next", i % 6 < 2 ? "4" : "1", interest: true));
        Assert.True(await service.MoveAsync("owner", id, 35, "submit", null, interest: true));
        Assert.False(await service.MoveAsync("owner", id, 36, "submit", null, interest: true));
        var results = Results(service, db, new WorkStyleCatalog(Builder().Environment));
        Assert.Null(await results.ResultsAsync("other", id, default));
        var result = await results.ResultsAsync("owner", id, default);
        Assert.Equal(new[] { "Realistic", "Investigative" }, result!.Highest);
        Assert.Equal(new[] { 20, 20, 5, 5, 5, 5 }, result.Totals.Values);
        Assert.Empty(result.Careers);
        Assert.NotNull(result.Message);
        var again = await service.ReplaceAsync("owner", id, 36, true, interest: true);
        Assert.NotNull(again);
        Assert.Empty(again.Attempt.Answers);
        Assert.Null(await service.ReplaceAsync("owner", id, 36, true, interest: true));
        Assert.Equal(2, (await service.HistoryAsync("owner", interest: true)).Count);
        Assert.Single(await service.HistoryAsync("owner"));
        Assert.Empty(await service.HistoryAsync("other", interest: true));
        Assert.Equal(original, (await service.LoadAsync("owner"))!.Attempt.Instrument.Definition);
        Assert.Equal(30, (await service.LoadAsync("owner", id, interest: true))!.Attempt.Answers.Count);
        Assert.Equal(result.Totals, (await results.ResultsAsync("owner", id, default))!.Totals);
        var score = await db.Set<AssessmentScore>().FirstAsync(s => s.AttemptId == id);
        score.Value = 0;
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<InvalidDataException>(() => results.ResultsAsync("owner", id, default));
    }

    [Fact]
    public async Task FlatScoresStayVisibleWithoutPearsonRanking()
    {
        await using var db = Database();
        var service = new AssessmentService(db, TimeProvider.System);
        var id = await Submit(service, "owner", _ => "2");
        var result = await Results(service, db, new WorkStyleCatalog(Builder().Environment)).ResultsAsync("owner", id, default);
        Assert.Equal(6, result!.Highest.Length);
        Assert.All(result.Totals, pair => Assert.Equal(10, pair.Value));
        Assert.Empty(result.Careers);
        Assert.Contains("same score", result.Message);
    }

    [Theory]
    [InlineData(0.426, InterestBand.BelowThreshold, InterestBand.Okay)]
    [InlineData(0.608, InterestBand.Okay, InterestBand.Good)]
    [InlineData(0.729, InterestBand.Good, InterestBand.Best)]
    public void BandsUseInclusiveUnroundedBoundaries(double boundary, InterestBand below, InterestBand at)
    {
        Assert.Equal(below, InterestResults.Classify(Math.BitDecrement(boundary)));
        Assert.Equal(at, InterestResults.Classify(boundary));
        Assert.Equal(at, InterestResults.Classify(Math.BitIncrement(boundary)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(13)]
    public async Task CandidateCountPreservesAllTiesAndFullBaseline(int count)
    {
        await using var db = Database();
        var service = new AssessmentService(db, TimeProvider.System);
        var id = await Submit(service, "owner", _ => "2");
        var page = await service.LoadAsync("owner", id, interest: true);
        var rows = Enumerable.Repeat(0.426, count).Concat([0d, -1d])
            .Select((r, i) => new InterestSuggestion(i.ToString(), "Test", InterestResults.Classify(r), [], [], r))
            .ToArray();
        var result = new InterestResult(page!, new Dictionary<string, int>(), [], rows, null);
        Assert.Equal(rows, result.Baseline);
        Assert.Equal(rows.Take(count), result.Careers);
        Assert.All(rows.Skip(count), row => Assert.Equal(InterestBand.BelowThreshold, row.Band));
    }

    [Fact]
    public async Task FullCatalogueRanksOnlyInterestsAndShowsIndependentSupplementaryData()
    {
        await using var db = Database();
        var paths = new CareerCatalogDatasetPaths(Path.Combine(Root, "data", "onet-31.0"));
        var plan = new OnetCareerCatalogImporter().BuildPlan(paths);
        await new CareerCatalogDatabaseImporter(db).ApplyAsync(plan);
        var service = new AssessmentService(db, TimeProvider.System);
        var styles = new WorkStyleCatalog(Builder().Environment);
        var results = Results(service, db, styles);
        var id = await service.StartJourneyAsync("owner");
        for (var i = 0; i < 30; i++)
            Assert.True(await service.MoveAsync("owner", id, i, "next", (i % 6 % 5).ToString(), interest: true, unified: true));
        Assert.True(await service.MoveAsync("owner", id, 30, "submit", null, interest: true, unified: true));
        var ranked = (await results.ResultsAsync("owner", id, default))!;
        var input = RiasecProfile.FromScores(Ids.Select((key, i) => (key, (double)(i % 5 * 5))));
        var full = await new RiasecMatchingService(db).MatchAsync(input);
        Assert.Equal(175, full.Count);
        Assert.Equal(full.Select(m => m.OccupationCode), ranked.Baseline.Select(m => m.Code));
        Assert.True(ranked.Careers.Count > 10);
        Assert.Equal(full.Where(m => m.Correlation >= 0.426).Select(m => m.OccupationCode),
            ranked.Careers.Select(m => m.Code));
        Assert.Empty((await results.InsightsAsync("owner", "15-1252.00", default, id)).Skills);
        var supplement = (await service.JourneyAsync("owner", id)).Supplement!;
        var otherId = supplement.Attempt.Id;
        Assert.True(await service.MoveAsync("owner", otherId, 0, "next", null, unified: true));
        for (var i = 1; i <= 18; i++)
            Assert.True(await service.MoveAsync("owner", otherId, i, "next", "3", unified: true));
        Assert.True(await service.MoveAsync("owner", otherId, 19, "confirm-styles", null, unified: true));
        Assert.True(await service.MoveAsync("owner", otherId, 20, "next", null, unified: true));
        for (var i = 21; i <= 35; i++)
            Assert.True(await service.MoveAsync("owner", otherId, i, "next", i == 21 ? "No Opportunity" : "3", unified: true));
        Assert.True(await service.MoveAsync("owner", otherId, 36, "submit", null, unified: true));
        var insights = await results.InsightsAsync("owner", "15-1252.00", default, id);
        Assert.Equal(15, insights.Skills.Count);
        Assert.Equal("No Opportunity", insights.Skills[0].Student);
        Assert.Equal(plan.CareerSkills.Single(s => s.OccupationCode == "15-1252.00" &&
            s.ExternalSkillCode == "2.A.1.a").Importance, insights.Skills[0].Occupation);
        Assert.Equal(6, insights.Styles.Count);
        Assert.Equal("Sometimes · Sometimes · Sometimes", insights.Styles[0].Student);
        Assert.Equal(2.41m, insights.Styles[0].Occupation);
        Assert.All((await results.InsightsAsync("owner", "17-2199.10", default, id)).Styles, item => Assert.Null(item.Occupation));
        Assert.Empty((await results.InsightsAsync("other", "15-1252.00", default)).Styles);
        Assert.Equal(ranked.Careers.Select(c => c.Code),
            (await results.ResultsAsync("owner", id, default))!.Careers.Select(c => c.Code));
        var profile = await db.CareerInterests.FirstAsync();
        profile.Value = 0;
        await db.SaveChangesAsync();
        var invalid = await results.ResultsAsync("owner", id, default);
        Assert.Empty(invalid!.Careers);
        Assert.NotNull(invalid.Message);
    }

    [Theory]
    [InlineData("Production", true, "127.0.0.1", "localhost", false)]
    [InlineData("Development", false, "127.0.0.1", "localhost", false)]
    [InlineData("Development", true, "192.168.1.2", "localhost", false)]
    [InlineData("Development", true, "127.0.0.1", "public.example", false)]
    [InlineData("Development", true, "::1", "localhost", true)]
    public void PilotRequiresExplicitLocalDevelopment(string environment, bool enabled, string ip, string host, bool expected)
    {
        var builder = Builder(environment);
        builder.Configuration["SmartCareer:InterestPilot"] = enabled.ToString();
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        context.Request.Host = new HostString(host);
        Assert.Equal(expected, new InterestPilotGate(builder.Environment, builder.Configuration).Enabled(context));
    }

    private sealed class FailNextSave : SaveChangesInterceptor
    {
        public bool Fail { get; set; }
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Fail)
            {
                Fail = false;
                throw new DbUpdateException("Simulated persistence failure.");
            }
            return ValueTask.FromResult(result);
        }
    }

    [Fact]
    public async Task MvcFormsRequireAntiforgeryAndRejectCrossStudentAccess()
    {
        var builder = Builder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration["SmartCareer:InterestPilot"] = "true";
        var database = Guid.NewGuid().ToString();
        var failure = new FailNextSave();
        builder.Services.AddDbContext<ApplicationDbContext>(o => o.UseInMemoryDatabase(database).AddInterceptors(failure));
        builder.Services.AddIdentity<ApplicationUser, IdentityRole>().AddEntityFrameworkStores<ApplicationDbContext>();
        builder.Services.AddControllersWithViews();
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddScoped<AssessmentService>();
        builder.Services.AddScoped<InterestPilotGate>();
        builder.Services.AddScoped<IInterestResults, InterestResults>();
        builder.Services.AddScoped<RiasecMatchingService>();
        builder.Services.AddScoped<ICareerCatalogQueryService, CareerCatalogQueryService>();
        builder.Services.AddSingleton<WorkStyleCatalog>();
        builder.Services.AddSingleton<CareerEvidenceCatalog>();
        await using var app = builder.Build();
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        foreach (var user in new[] { "owner", "other", "pending" })
            db.Users.Add(new ApplicationUser { Id = user, UserName = user, EmailConfirmed = user != "pending" });
        await db.SaveChangesAsync();
        var paths = new CareerCatalogDatasetPaths(Path.Combine(Root, "data", "onet-31.0"));
        await new CareerCatalogDatabaseImporter(db).ApplyAsync(new OnetCareerCatalogImporter().BuildPlan(paths));
        app.UseDeveloperExceptionPage();
        app.UseAuthentication();
        // Test-only identity in an isolated, ephemeral loopback server.
        app.Use(async (ctx, next) =>
        {
            var owner = ctx.Request.Headers["Test-Owner"].ToString();
            if (owner.Length == 0)
            {
                await next();
                return;
            }
            ctx.User = new ClaimsPrincipal(new ClaimsIdentity([
                new Claim(ClaimTypes.NameIdentifier, owner), new Claim(ClaimTypes.Name, owner),
                new Claim(ClaimTypes.Role, AppRoles.Student)
            ], IdentityConstants.ApplicationScheme));
            await next();
        });
        app.UseAuthorization();
        app.MapDefaultControllerRoute();
        await app.StartAsync();
        try
        {
            using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
                { BaseAddress = new Uri(app.Urls.Single()) };
            client.DefaultRequestHeaders.Add("Test-Owner", "owner");
            var html = await client.GetStringAsync("/Assessments");
            Assert.Contains("0 of 63 answered", html);
            Assert.Contains("Section 1 of 3", html);
            Assert.Contains("Assessments/Start", html);
            var token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
            Assert.NotEmpty(token);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/Assessments/Start", null)).StatusCode);
            var start = await client.PostAsync("/Assessments/Start", new FormUrlEncodedContent(
                new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));
            Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
            var address = start.Headers.Location!;
            Assert.Contains(Items[0].Prompt, await client.GetStringAsync(address));
            var id = (await db.AssessmentAttempts.AsNoTracking().SingleAsync()).Id;
            var attemptId = id;
            async Task<HttpResponseMessage> Move(string command, int revision, string? response = null,
                bool auto = false, int target = 0, string controller = "Interests")
            {
                var values = new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token, ["id"] = id.ToString(),
                    ["revision"] = revision.ToString(), ["command"] = command, ["attemptId"] = attemptId.ToString()
                };
                if (response != null) values["response"] = response;
                if (target != 0) values["target"] = target.ToString();
                using var request = new HttpRequestMessage(HttpMethod.Post, "/Assessments/Move")
                    { Content = new FormUrlEncodedContent(values) };
                if (auto) request.Headers.Add("X-Assessment-Save", "1");
                return await client.SendAsync(request);
            }
            await Move("next", 0, "9");
            Assert.Contains("Check your answer", await client.GetStringAsync(address));
            Assert.Equal(HttpStatusCode.BadRequest, (await Move("review", 0, "2", auto: true)).StatusCode);
            failure.Fail = true;
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await Move("next", 0, "0", auto: true)).StatusCode);
            Assert.Contains("Question 1 of 30", await client.GetStringAsync(address));
            Assert.Empty(await db.Set<AssessmentAnswer>().AsNoTracking().ToListAsync());
            var receipt = await Move("next", 0, "0", auto: true);
            Assert.Equal(HttpStatusCode.OK, receipt.StatusCode);
            Assert.Contains("\"saved\":true", await receipt.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.Conflict, (await Move("next", 0, "4", auto: true)).StatusCode);
            client.DefaultRequestHeaders.Remove("Test-Owner");
            Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/Assessments")).StatusCode);
            client.DefaultRequestHeaders.Add("Test-Owner", "owner");
            Assert.Contains("Resume Assessment", await client.GetStringAsync("/Assessments"));
            var resumed = await client.GetStringAsync(address);
            Assert.Contains("Question 2 of 30", resumed);
            Assert.Contains("1 of 63 answered", resumed);
            Assert.DoesNotContain("Save progress", resumed);
            Assert.DoesNotContain("value=\"review\"", resumed);
            for (var n = 1; n < 30; n++)
                Assert.Equal(HttpStatusCode.Redirect, (await Move("next", n, (n % 6 % 5).ToString())).StatusCode);
            Assert.Contains("Submit Career Interests", await client.GetStringAsync(address));
            var submit = await Move("submit", 30);
            Assert.Equal(HttpStatusCode.Redirect, submit.StatusCode);
            var stylesIntro = await client.GetStringAsync(submit.Headers.Location!);
            Assert.Contains("Section 2 of 3", stylesIntro);
            Assert.Contains("30 of 63 answered", stylesIntro);
            var resultsAddress = new Uri($"/Interests/Results/{id}", UriKind.Relative);
            var recommendations = $"/Interests/Recommendations/{id}";
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(recommendations)).StatusCode);
            var resultHtml = await client.GetStringAsync(resultsAddress);
            Assert.Contains("20 / 20", resultHtml);
            Assert.Contains("Careers to explore", resultHtml);
            Assert.Contains("of 175 careers qualify", resultHtml);
            Assert.Contains("Page 1 of", resultHtml);
            var baselineHtml = await client.GetStringAsync($"{resultsAddress}?baseline=true&pageNumber=15");
            Assert.Contains("Page 15 of 15", baselineHtml);
            Assert.Contains("Below Candidate Threshold", baselineHtml);
            var baselineDetail = WebUtility.HtmlDecode(Regex.Match(baselineHtml, "href=\"([^\"]*Interests/Career/[^\"]+)\"").Groups[1].Value);
            Assert.Contains("Career Overview", await client.GetStringAsync(baselineDetail));
            Assert.Contains("baseline=true", baselineDetail, StringComparison.OrdinalIgnoreCase);
            var candidateDetail = baselineDetail.Replace("baseline=true", "baseline=false", StringComparison.OrdinalIgnoreCase);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(candidateDetail)).StatusCode);
            var careerAddress = WebUtility.HtmlDecode(Regex.Match(resultHtml, "href=\"([^\"]*Interests/Career/[^\"]+)\"").Groups[1].Value);
            Assert.NotEmpty(careerAddress);
            var detailResponse = await client.GetAsync(careerAddress);
            var detail = await detailResponse.Content.ReadAsStringAsync();
            Assert.True(detailResponse.IsSuccessStatusCode, detail.Split('\n')[0]);
            Assert.Contains("Supplementary insights", detail);
            Assert.Contains("Career Overview", detail);
            Assert.Contains("General Skills insights are unavailable", detail);
            Assert.Contains("Work Styles insights are unavailable", detail);
            Assert.Contains("Scores and interest-only baseline", await client.GetStringAsync("/Interests/History"));
            var supplementAddress = address;
            Assert.Equal(HttpStatusCode.Conflict, (await Move("next", 0, "1", true)).StatusCode);
            attemptId = (await db.AssessmentAttempts.AsNoTracking().SingleAsync(a => !a.IsInterest)).Id;
            Assert.Equal(HttpStatusCode.Redirect, (await Move("next", 0, controller: "Assessments")).StatusCode);
            var firstStyle = await client.GetStringAsync(supplementAddress);
            Assert.Contains("Question 1 of 18", firstStyle);
            Assert.Contains("30 of 63 answered", firstStyle);
            Assert.DoesNotContain("value=\"review\"", firstStyle);
            Assert.Equal(HttpStatusCode.BadRequest, (await Move("next", 1, "0", true, controller: "Assessments")).StatusCode);
            for (var n = 0; n < 18; n++)
                Assert.Equal(HttpStatusCode.OK, (await Move("next", n + 1, "3", true, controller: "Assessments")).StatusCode);
            var styleReview = await client.GetStringAsync(address);
            Assert.Contains("Confirm Work Styles", styleReview);
            Assert.Contains("48 of 63 answered", styleReview);
            Assert.DoesNotContain("Submit General Skills", styleReview);
            Assert.Equal(HttpStatusCode.Redirect, (await Move("edit", 19, target: 1, controller: "Assessments")).StatusCode);
            Assert.Contains("checked", await client.GetStringAsync(address));
            Assert.Equal(HttpStatusCode.Redirect, (await Move("review", 20, "4", controller: "Assessments")).StatusCode);
            Assert.Contains("Often", await client.GetStringAsync(supplementAddress));
            Assert.Equal(HttpStatusCode.Redirect, (await Move("confirm-styles", 21, controller: "Assessments")).StatusCode);
            var skillsIntro = await client.GetStringAsync(address);
            Assert.Contains("Section 3 of 3", skillsIntro);
            Assert.Contains("Work Styles confirmed", skillsIntro);
            Assert.Equal(3.333m, await db.Set<AssessmentScore>().AsNoTracking()
                .Where(s => s.AttemptId == attemptId && s.Dimension == "Dependability").Select(s => s.Value).SingleAsync());
            Assert.Contains("best one-time performance", skillsIntro);
            var assessments = scope.ServiceProvider.GetRequiredService<AssessmentService>();
            Assert.Null(await assessments.LatestSubmissionAsync("owner"));
            Assert.Equal(HttpStatusCode.Redirect, (await Move("next", 22, controller: "Assessments")).StatusCode);
            for (var n = 0; n < 15; n++)
            {
                var skill = await client.GetStringAsync(address);
                Assert.Contains($"Question {n + 1} of 15", skill);
                Assert.Equal(7, Regex.Matches(skill, "name=\"response\"").Count);
                Assert.Contains("No Opportunity", skill);
                Assert.Contains("Not Sure", skill);
                Assert.DoesNotContain("Level 0", skill);
                Assert.DoesNotContain("Level 7", skill);
                Assert.Equal(HttpStatusCode.OK, (await Move("next", n + 23,
                    n == 0 ? "No Opportunity" : n == 1 ? "Not Sure" : (n % 5 + 1).ToString(), true, controller: "Assessments")).StatusCode);
            }
            var finalReview = await client.GetStringAsync(address);
            Assert.Contains("63 of 63 answered", finalReview);
            Assert.Contains("Submit General Skills", finalReview);
            Assert.DoesNotContain("Assessment Complete", finalReview);
            Assert.Null(await assessments.LatestSubmissionAsync("owner"));
            Assert.Equal(HttpStatusCode.Redirect, (await Move("submit", 38, controller: "Assessments")).StatusCode);
            var completed = await client.GetStringAsync(address);
            Assert.Contains("Assessment Complete", completed);
            Assert.Contains("Final Career Recommendation", completed);
            Assert.Contains(recommendations, completed);
            var integrated = await client.GetStringAsync(recommendations);
            Assert.Contains("Final rank 1", integrated);
            Assert.Contains("How this recommendation was calculated", integrated);
            Assert.Contains("Skills in practice", integrated);
            Assert.Contains("Work habits to explore", integrated);
            Assert.Contains("Core task", integrated);
            Assert.True(integrated.IndexOf("How this recommendation was calculated", StringComparison.Ordinal) <
                integrated.IndexOf("Pearson", StringComparison.Ordinal));
            Assert.Contains("Interest rank", integrated);
            Assert.Contains("General Skills alignment", integrated);
            Assert.Contains("Work Styles alignment", integrated);
            Assert.Contains("13 of 15 numeric skill ratings", integrated);
            Assert.Contains("Final rank 13", await client.GetStringAsync(recommendations + "?pageNumber=2"));
            var integratedDetail = WebUtility.HtmlDecode(Regex.Match(integrated, "href=\"([^\"]*Interests/Career/[^\"]+)\"").Groups[1].Value);
            Assert.Contains("Back to recommendations", await client.GetStringAsync(integratedDetail));
            Assert.Contains("interest-only baseline", completed);
            Assert.Contains("20 / 20", completed);
            var handoff = await assessments.LatestSubmissionAsync("owner");
            Assert.Equal(18, handoff!.WorkStyles.Count);
            Assert.Equal(15, handoff.GeneralSkills.Count);
            Assert.Equal("No Opportunity", handoff.GeneralSkills["general:2.A.1.a"]);
            Assert.Equal("Not Sure", handoff.GeneralSkills["general:2.A.1.b"]);
            Assert.Equal(2, await db.Set<AssessmentScore>().CountAsync(s => s.AttemptId == attemptId && s.Value == null));
            Assert.Equal("3.1B-GS-v2", handoff.SupplementVersion);
            Assert.Equal(id, (await db.AssessmentAttempts.AsNoTracking().SingleAsync(a => a.Id == attemptId)).JourneyId);
            Assert.Equal("4", handoff.WorkStyles["Dependability:0"]);
            Assert.Null(await assessments.LatestSubmissionAsync("other"));
            Assert.Equal(2, await db.AssessmentAttempts.CountAsync());
            Assert.Equal(handoff.InterestId, id);
            var historic = await client.GetStringAsync($"/Interests/Index/{id}");
            Assert.Contains("Saved answers", historic);
            Assert.Contains("Strongly Dislike", historic);
            Assert.Contains("Interest-only baseline", resultHtml);
            var retake = await client.PostAsync("/Interests/Retake", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token, ["id"] = handoff.InterestId.ToString(), ["revision"] = "32"
                }));
            Assert.Equal(HttpStatusCode.Redirect, retake.StatusCode);
            Assert.Contains("Question 1 of 30", await client.GetStringAsync(retake.Headers.Location!));
            Assert.DoesNotContain("Assessment Complete", await client.GetStringAsync(retake.Headers.Location!));
            Assert.Contains("20 / 20", await client.GetStringAsync(resultsAddress));
            Assert.Equal(handoff.InterestId, (await assessments.LatestSubmissionAsync("owner"))!.InterestId);
            client.DefaultRequestHeaders.Remove("Test-Owner");
            client.DefaultRequestHeaders.Add("Test-Owner", "other");
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(address)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(resultsAddress)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(careerAddress)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(recommendations)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(integratedDetail)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(baselineDetail)).StatusCode);
            var corrupt = await db.Set<AssessmentScore>().FirstAsync(s => s.AttemptId == id);
            corrupt.Value = 99;
            await db.SaveChangesAsync();
            client.DefaultRequestHeaders.Remove("Test-Owner");
            client.DefaultRequestHeaders.Add("Test-Owner", "owner");
            Assert.Contains("could not verify", await client.GetStringAsync(resultsAddress));
            Assert.Contains("could not verify", await client.GetStringAsync(careerAddress));
            Assert.Contains("could not verify", await client.GetStringAsync(recommendations));
            corrupt.Value = handoff.InterestTotals[corrupt.Dimension];
            await db.SaveChangesAsync();
            client.DefaultRequestHeaders.Remove("Test-Owner");
            client.DefaultRequestHeaders.Add("Test-Owner", "other");
            var otherInterest = await Submit(assessments, "other", _ => "2");
            var current = (await assessments.LoadAsync("owner", handoff.SupplementId))!;
            var oldItems = AssessmentTests.HistoricalItems(current);
            var oldDraft = new AssessmentAttempt
            {
                UserId = "other", Position = 20,
                Instrument = new AssessmentInstrument
                {
                    Version = "3.1A-2", Definition = System.Text.Json.JsonSerializer.Serialize(oldItems)
                },
                Answers = oldItems.Take(19).Select(item => new AssessmentAnswer
                    { ItemKey = item.Key, Response = item.Skill ? "7" : "3" }).ToList()
            };
            db.AssessmentAttempts.Add(oldDraft);
            await db.SaveChangesAsync();
            var decision = await client.GetStringAsync("/Assessments");
            Assert.Contains("Start Assessment", decision);
            Assert.DoesNotContain("3.1A-2", decision);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/Assessments/Index/{oldDraft.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/Assessments/Saved/{oldDraft.Id}")).StatusCode);
            Assert.DoesNotContain("3.1A-2", await client.GetStringAsync("/Assessments/History"));
            var otherToken = Regex.Match(decision, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
            var replacement = await client.PostAsync("/Assessments/Start", new FormUrlEncodedContent(
                new Dictionary<string, string> { ["__RequestVerificationToken"] = otherToken }));
            var switched = await assessments.JourneyAsync("other");
            Assert.NotEqual(otherInterest, switched.Interest!.Attempt.Id);
            Assert.Null(switched.Supplement);
            Assert.Empty(switched.Interest.Attempt.Answers);
            Assert.Contains("Question 1 of 30", await client.GetStringAsync(replacement.Headers.Location!));
            Assert.Equal("7", (await db.Set<AssessmentAnswer>().AsNoTracking()
                .SingleAsync(a => a.AttemptId == oldDraft.Id && a.ItemKey == oldItems[18].Key)).Response);
            var journeyId = switched.Id!.Value;
            Assert.Equal(journeyId, await assessments.StartJourneyAsync("other"));
            Assert.Null(await assessments.DiscardJourneyAsync("owner", journeyId, 0, false));
            Assert.Null(await assessments.DiscardJourneyAsync("other", journeyId, 1, false));
            for (var i = 0; i < 30; i++)
                Assert.True(await assessments.MoveAsync("other", journeyId, i, "next", "2", interest: true, unified: true));
            Assert.True(await assessments.MoveAsync("other", journeyId, 30, "submit", null, interest: true, unified: true));
            var section = (await assessments.JourneyAsync("other")).Current!.Attempt;
            Assert.True(await assessments.MoveAsync("other", section.Id, 0, "next", null, unified: true));
            for (var i = 1; i <= 18; i++)
                Assert.True(await assessments.MoveAsync("other", section.Id, i, "next", "3", unified: true));
            Assert.True(await assessments.MoveAsync("other", section.Id, 19, "confirm-styles", null, unified: true));
            var entry = await client.GetStringAsync("/Assessments");
            Assert.Contains("Start New Assessment", entry);
            Assert.Contains("48 of 63", entry);
            var restart = await client.GetStringAsync($"/Assessments/Exit/{journeyId}?mode=restart");
            Assert.Contains("Discard and Start New Assessment", restart);
            Assert.Contains("Cancel", restart);
            Assert.Contains("Section 3 of 3", await client.GetStringAsync(replacement.Headers.Location!));
            async Task<HttpResponseMessage> Leave(string mode, string choice, Guid journey, Guid attempt, int revision)
            {
                return await client.PostAsync("/Assessments/Leave", new FormUrlEncodedContent(
                    new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = otherToken, ["id"] = journey.ToString(),
                        ["attemptId"] = attempt.ToString(), ["revision"] = revision.ToString(),
                        ["mode"] = mode, ["choice"] = choice
                    }));
            }
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/Assessments/Leave", null)).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await Leave("restart", "discard", journeyId, section.Id, 19)).StatusCode);
            var fresh = await Leave("restart", "discard", journeyId, section.Id, 20);
            Assert.Equal(HttpStatusCode.Redirect, fresh.StatusCode);
            Assert.Contains("Question 1 of 30", await client.GetStringAsync(fresh.Headers.Location!));
            Assert.False(await db.AssessmentAttempts.AnyAsync(a => a.JourneyId == journeyId));
            Assert.False(await db.Set<AssessmentAnswer>().AnyAsync(a => a.AttemptId == journeyId || a.AttemptId == section.Id));
            Assert.False(await db.Set<AssessmentScore>().AnyAsync(a => a.AttemptId == journeyId || a.AttemptId == section.Id));
            Assert.True(await db.AssessmentAttempts.AnyAsync(a => a.Id == oldDraft.Id));
            Assert.True(await db.AssessmentAttempts.AnyAsync(a => a.Id == otherInterest));
            Assert.Equal(id, (await assessments.LatestSubmissionAsync("owner"))!.InterestId);
            var newId = (await assessments.JourneyAsync("other")).Id!.Value;
            Assert.NotEqual(journeyId, newId);
            Assert.Contains("Keep Progress", await client.GetStringAsync($"/Assessments/Exit/{newId}?mode=exit"));
            Assert.Contains("Logout", await client.GetStringAsync($"/Assessments/Exit/{newId}?mode=logout"));
            Assert.Equal(HttpStatusCode.Redirect, (await Leave("exit", "keep", newId, newId, 0)).StatusCode);
            Assert.Equal(newId, (await assessments.JourneyAsync("other")).Id);
            Assert.Equal(HttpStatusCode.Redirect, (await Leave("logout", "keep", newId, newId, 0)).StatusCode);
            Assert.Equal(newId, (await assessments.JourneyAsync("other")).Id);
            Assert.Equal(HttpStatusCode.Redirect, (await Leave("logout", "discard", newId, newId, 0)).StatusCode);
            Assert.Null((await assessments.JourneyAsync("other")).Id);
            var exitDraft = await assessments.StartJourneyAsync("other");
            Assert.Equal(HttpStatusCode.Redirect, (await Leave("exit", "discard", exitDraft, exitDraft, 0)).StatusCode);
            Assert.Null((await assessments.JourneyAsync("other")).Id);
            client.DefaultRequestHeaders.Remove("Test-Owner");
            client.DefaultRequestHeaders.Add("Test-Owner", "pending");
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(address)).StatusCode);
            app.Configuration["SmartCareer:InterestPilot"] = "false";
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(address)).StatusCode);
            client.DefaultRequestHeaders.Remove("Test-Owner");
            client.DefaultRequestHeaders.Add("Test-Owner", "owner");
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(resultsAddress)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/Assessments")).StatusCode);
        }
        finally { await app.StopAsync(); }
    }
}
