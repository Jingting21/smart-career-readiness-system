using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SmartCareer.Web.Data;
using SmartCareer.Web.Services;
using SmartCareer.Web.Services.CareerCatalogImport;
using SmartCareer.Web.Services.CareerMatching;

namespace SmartCareer.Web.Tests;

public sealed class IntegratedRankingTests
{
    private static readonly int[] Interests = [7, 20, 3, 4, 6, 15];
    private static readonly int[] Skills = [4, 3, 4, 3, 5, 5, 5, 3, 2, 2, 1, 1, 5, 4, 4];
    private static readonly int[] Styles = [4, 5, 3, 2, 4, 5];

    [Fact]
    public void SpearmanUsesMidranksAndPreservesExactTies()
    {
        Assert.Equal(new[] { -2, -2, 1, 3 }, RankCorrelation.CenteredRanks([1, 1, 3, 4]));
        Assert.Equal(1, RankCorrelation.Spearman([1, 1, 3, 4], [2, 2, 4, 5])!.Value.Value);
        Assert.Equal(-1, RankCorrelation.Spearman([1, 1, 3, 4], [5, 5, 3, 1])!.Value.Value);
        Assert.Equal(0, RankCorrelation.Spearman([1, 2, 3], [1, 3, 1])!.Value.Value);
        Assert.Null(RankCorrelation.Spearman([1, 1, 1], [1, 2, 3]));
        Assert.Null(RankCorrelation.Spearman([1, 2, 3], [1, 1, 1]));
        var a = RankCorrelation.Spearman([1, 1, 3, 4], [1, 2, 3, 4])!.Value;
        Assert.Equal(9 / Math.Sqrt(90), a.Value, 12);
        Assert.Equal(0, a.CompareTo(new(a.Dot * 2, a.NormProduct * 4)));
        Assert.True(new RankCorrelation(-1, 4).CompareTo(new(-1, 1)) > 0);
    }

    private static Candidate Row(string code, double r, int skills, int styles) =>
        new(new(code, code, InterestResults.Classify(r), [], [], r), new RankCorrelation(skills, 100),
            new RankCorrelation(styles, 100));

    [Fact]
    public void StrictInsertionRequiresBothImprovementsAndRespectsBarriers()
    {
        var u = Row("u", .80, 1, 1);
        var v = Row("v", .75, 2, 2);
        Assert.Null(IntegratedRanking.StopReason(u, v, PilotPolicy.InterestMargin));
        Assert.NotNull(IntegratedRanking.StopReason(u with { Career = u.Career with { Correlation = Math.BitIncrement(.80) } },
            v, PilotPolicy.InterestMargin));
        Assert.Null(IntegratedRanking.StopReason(u, v with { Career = v.Career with { Correlation = .80 } }, .05));
        Assert.NotNull(IntegratedRanking.StopReason(u, Row("v", .75, 1, 2), .05));
        Assert.NotNull(IntegratedRanking.StopReason(u, Row("v", .75, 2, 1), .05));
        Assert.NotNull(IntegratedRanking.StopReason(Row("u", .80, -3, -3), Row("v", .75, -1, 2), .05));
        Assert.NotNull(IntegratedRanking.StopReason(Row("u", .80, -3, -3), Row("v", .75, 2, -1), .05));
        Assert.Null(IntegratedRanking.StopReason(Row("u", .80, -3, -3), Row("v", .75, 0, 0), .05));
        var missing = Row("missing", .79, 0, 0) with { Styles = null };
        var ranked = IntegratedRanking.Insert([u, missing, v]);
        Assert.Equal(new[] { "u", "missing", "v" }, ranked.Select(c => c.Career.Code));
        Assert.All(ranked, c => Assert.Empty(c.Promotions));
        Assert.Equal(new[] { "v", "u" }, IntegratedRanking.Insert([u, v]).Select(c => c.Career.Code));
    }

    private static SubmittedAssessment Responses(int[] skills, int[] styles, int omissions = 0)
    {
        var values = GeneralSkillsPilot.CreateItems().Select((item, i) =>
            (item.Key, Answer: i < omissions ? (i % 2 == 0 ? "Not Sure" : "No Opportunity") : skills[i].ToString()));
        var frequencies = WorkStyleCatalog.Dimensions.SelectMany((d, i) =>
            Enumerable.Range(0, 3).Select(j => (Key: $"{d.Name}:{j}", Answer: styles[i].ToString())));
        return new(Guid.Empty, MiniIpPilot.Version, new Dictionary<string, int>(), Guid.Empty, AssessmentService.Version,
            frequencies.ToDictionary(x => x.Key, x => x.Answer), values.ToDictionary(x => x.Key, x => x.Answer));
    }

    [Fact]
    public void NonnumericResponsesUseOneMaskAndConstantProfilesFallBack()
    {
        var submission = Responses(Skills, Styles, 3);
        Assert.Equal("Not Sure", submission.GeneralSkills["general:2.A.1.a"]);
        Assert.Equal("No Opportunity", submission.GeneralSkills["general:2.A.1.b"]);
        Assert.Equal(12, new SupplementaryProfiles(submission).NumericSkills);
        Assert.Null(new SupplementaryProfiles(submission).Fallback);
        Assert.NotNull(new SupplementaryProfiles(Responses(Skills, Styles, 4)).Fallback);
        Assert.NotNull(new SupplementaryProfiles(Responses(Enumerable.Repeat(1, 15).ToArray(), Styles)).Fallback);
        Assert.NotNull(new SupplementaryProfiles(Responses(Skills, [3, 3, 3, 3, 3, 3])).Fallback);
    }

    [Fact]
    public async Task Phase2E3ExampleAndSensitivityMatchOfflineResults()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../.."));
        var paths = new CareerCatalogDatasetPaths(Path.Combine(root, "data", "onet-31.0"));
        var plan = new OnetCareerCatalogImporter().BuildPlan(paths);
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await new CareerCatalogDatabaseImporter(db).ApplyAsync(plan);
        var environment = Microsoft.AspNetCore.Builder.WebApplication.CreateBuilder(
            new Microsoft.AspNetCore.Builder.WebApplicationOptions { ContentRootPath = Path.Combine(root, "SmartCareer.Web") }).Environment;
        var catalog = new WorkStyleCatalog(environment);
        var service = new AssessmentService(db, TimeProvider.System);
        var matcher = new RiasecMatchingService(db);
        var evidence = new CareerEvidenceCatalog(environment);
        var coreTasks = plan.CareerTasks.Where(t => t.TaskType == "Core")
            .Select(t => (t.OccupationCode, t.OnetTaskId)).ToHashSet();
        foreach (var career in plan.Careers)
        {
            var mapping = Assert.IsType<CareerEvidence>(evidence.Find(career.OccupationCode));
            Assert.Contains((career.OccupationCode, mapping.Task), coreTasks);
            Assert.Contains(plan.CareerSkills, s => s.OccupationCode == career.OccupationCode &&
                s.ExternalSkillCode == mapping.Skill);
            Assert.All(mapping.Activities, a => Assert.Contains((career.OccupationCode, a.Task), coreTasks));
        }
        var results = new InterestResults(service, matcher, db, catalog, evidence,
            NullLogger<InterestResults>.Instance);
        var id = await service.StartJourneyAsync("owner");
        for (var i = 0; i < 30; i++)
        {
            var choice = Math.Clamp(Interests[i % 6] - 4 * (i / 6), 0, 4);
            Assert.True(await service.MoveAsync("owner", id, i, "next", choice.ToString(), interest: true, unified: true));
        }
        Assert.True(await service.MoveAsync("owner", id, 30, "submit", null, interest: true, unified: true));
        Assert.Null(await results.RecommendationsAsync("owner", id, default));
        var supplement = (await service.JourneyAsync("owner", id)).Supplement!.Attempt.Id;
        Assert.True(await service.MoveAsync("owner", supplement, 0, "next", null, unified: true));
        for (var i = 0; i < 18; i++)
            Assert.True(await service.MoveAsync("owner", supplement, i + 1, "next", Styles[i / 3].ToString(), unified: true));
        Assert.True(await service.MoveAsync("owner", supplement, 19, "confirm-styles", null, unified: true));
        Assert.True(await service.MoveAsync("owner", supplement, 20, "next", null, unified: true));
        for (var i = 0; i < 15; i++)
            Assert.True(await service.MoveAsync("owner", supplement, i + 21, "next", Skills[i].ToString(), unified: true));
        Assert.True(await service.MoveAsync("owner", supplement, 36, "submit", null, unified: true));
        Assert.Null(await results.RecommendationsAsync("other", id, default));
        var report = (await results.RecommendationsAsync("owner", id, default))!;
        Assert.Equal(175, report.Interest.Baseline.Count);
        Assert.Equal(107, report.Careers.Count);
        Assert.Equal(107, report.Explanations.Count);
        Assert.All(report.Careers, row => Assert.NotNull(report.Explanations[row.Career.Code].Work));
        Assert.Equal(103, report.Careers.Count(c => c.Unavailable == null));
        Assert.Equal(new[] { 1, 3, 4, 5, 6, 2, 7, 8, 9, 10 }, report.Careers.Take(10).Select(c => c.InterestRank));
        Assert.Equal(new[] { 34, 52, 84, 94 }, report.Careers.Where(c => c.Styles == null).Select(c => c.InterestRank));
        Assert.Equal(report.Interest.Careers.Select(c => c.Code), report.Careers.OrderBy(c => c.InterestRank).Select(c => c.Career.Code));
        var scientist = report.Careers[1];
        Assert.Equal("15-2051.00", scientist.Career.Code);
        Assert.Equal(.95528, scientist.Career.Correlation, 5);
        Assert.Equal(.85338, scientist.Skills!.Value, 5);
        Assert.Equal(.55907, scientist.Styles!.Value, 5);
        Assert.Equal("Transportation Planners", Assert.Single(scientist.Promotions).Title);
        Assert.Contains("Computer Systems Analysts", scientist.StopReason);
        Assert.All(report.Careers.Where(c => c.Styles == null), c =>
            Assert.Equal(c.InterestRank, report.Careers.ToList().IndexOf(c) + 1));
        Assert.Equal(report.Careers.Select(c => c.Career.Code),
            (await results.RecommendationsAsync("owner", id, default))!.Careers.Select(c => c.Career.Code));

        var rows = plan.CareerSkills.ToLookup(s => s.OccupationCode,
            s => new OccupationalImportance(s.OccupationCode, s.ExternalSkillCode, s.Importance, "31.0"));
        Candidate[] Compare(SubmittedAssessment input, int minimum = 12)
        {
            var student = new SupplementaryProfiles(input, minimum);
            return report.Interest.Careers.Select(c => student.Compare(c, rows[c.Code].Reverse(), catalog)).ToArray();
        }
        var baseline = Compare(Responses(Skills, Styles));
        var student = new SupplementaryProfiles(Responses(Skills, Styles));
        var data = rows[scientist.Career.Code].ToArray();
        var first = data.Single(x => x.SkillId == "2.A.1.a");
        Assert.Null(student.Compare(scientist.Career, data.Append(first), catalog).Skills);
        Assert.Null(student.Compare(scientist.Career, data.Except([first]), catalog).Skills);
        Assert.Null(student.Compare(scientist.Career, data.Select(x => x with { Value = 3 }), catalog).Skills);
        Assert.Null(student.Compare(scientist.Career, data.Select(x => x with { Version = "30.0" }), catalog).Skills);
        Assert.Null(student.Compare(scientist.Career, data.Select(x => x with { Value = 6 }), catalog).Skills);
        var masked = new SupplementaryProfiles(Responses(Skills, Styles, 3));
        Assert.Equal(masked.Compare(scientist.Career, data, catalog).Skills,
            masked.Compare(scientist.Career, data.Except([first]), catalog).Skills);
        foreach (var (margin, moved, rise) in new[] { (.025, 75, 5), (.050, 80, 8), (.100, 81, 8) })
        {
            var ranking = IntegratedRanking.Insert(baseline, margin);
            Assert.Equal(moved, ranking.Where((c, i) => c.InterestRank != i + 1).Count());
            Assert.Equal(rise, ranking.Select((c, i) => c.InterestRank - i - 1).Max());
        }
        foreach (var (minimum, moved) in new[] { (10, 75), (12, 75), (15, 0) })
        {
            var ranking = IntegratedRanking.Insert(Compare(Responses(Skills, Styles, 3), minimum));
            Assert.Equal(moved, ranking.Where((c, i) => c.InterestRank != i + 1).Count());
        }
        foreach (var (input, expected) in new[]
        {
            (Responses(Skills.Select(s => 6 - s).ToArray(), Styles), 3),
            (Responses(Skills, Styles.Select(w => 6 - w).ToArray()), 3),
            (Responses(Skills.Select(s => s > 3 ? 2 : 1).ToArray(), Styles), 2)
        })
        {
            var ranking = IntegratedRanking.Insert(Compare(input));
            Assert.Equal(107, ranking.Count);
            Assert.Equal(scientist.Career.Code, ranking[expected - 1].Career.Code);
        }
        var revised = Interests.ToArray();
        revised[0]++;
        var profile = RiasecProfile.FromScores((await service.LatestSubmissionAsync("owner"))!.InterestTotals
            .Select((pair, i) => (pair.Key, (double)revised[i])));
        var interestOnly = await matcher.MatchAsync(profile, default);
        var byCode = baseline.ToDictionary(c => c.Career.Code);
        var changed = interestOnly.Where(m => m.Correlation >= PilotPolicy.InterestThreshold).Select(m =>
        {
            var candidate = byCode[m.OccupationCode];
            return candidate with { Career = candidate.Career with { Correlation = m.Correlation } };
        }).ToArray();
        Assert.Equal(107, changed.Length);
        Assert.Equal(scientist.Career.Code, IntegratedRanking.Insert(changed)[3].Career.Code);

        var animation = evidence.Find("27-1014.00")!;
        var interest = report.Interest.Page;
        var submission = (await service.LatestSubmissionAsync("owner"))!;
        var items = (await service.JourneyAsync("owner", id)).Supplement!.Items;
        var careerWithEffects = new InterestSuggestion(animation.Code, "Animation", InterestBand.Good, [], [], .62);
        var task = plan.CareerTasks.Single(t => t.OccupationCode == animation.Code && t.OnetTaskId == animation.Task);
        var tasks = new Dictionary<int, string> { [task.OnetTaskId] = task.Statement };
        var answer = interest.Attempt.Answers.Single(a => a.ItemKey == "mini-ip:15");
        CareerExplanation Explain(CareerEvidence? mapping, IReadOnlyDictionary<int, string> evidenceTasks) =>
            RecommendationExplanations.Explain(careerWithEffects, interest, submission, items, mapping,
                "Create special effects or animations using film and other media.", evidenceTasks,
                rows[animation.Code], catalog);
        answer.Response = "1";
        var conflict = Assert.Single(Explain(animation, tasks).Activities);
        Assert.Equal("Direct", conflict.Relation);
        Assert.Equal("Dislike", conflict.Preference);
        Assert.Equal("Create special effects for movies", conflict.Activity);
        answer.Response = "4";
        Assert.Equal("Strongly Like", Assert.Single(Explain(animation, tasks).Activities).Preference);
        answer.Response = "invalid";
        Assert.Empty(Explain(animation, tasks).Activities);
        Assert.Empty(Explain(animation, new Dictionary<int, string>()).Activities);
        Assert.Null(Explain(null, tasks).Skill);
        Assert.Contains("No specific", Explain(animation with { Activities = [] }, tasks).EvidenceNotice);
        Assert.Empty(Explain(evidence.Find("27-3042.00"), tasks).Activities);

        var score = await db.Set<SmartCareer.Web.Models.AssessmentScore>().FirstAsync(s => s.AttemptId == supplement);
        score.Value = 99;
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<InvalidDataException>(() => results.RecommendationsAsync("owner", id, default));
    }
}
