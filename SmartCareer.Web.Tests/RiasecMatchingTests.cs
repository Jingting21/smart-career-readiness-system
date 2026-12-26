using Microsoft.EntityFrameworkCore;
using SmartCareer.Web.Data;
using SmartCareer.Web.Models;
using SmartCareer.Web.Services.CareerMatching;

namespace SmartCareer.Web.Tests;

public sealed class RiasecMatchingTests
{
    // Deterministic mathematical fixtures only. These are not assessment responses.
    private static readonly string[] Ids =
        ["1.B.1.a", "1.B.1.b", "1.B.1.c", "1.B.1.d", "1.B.1.e", "1.B.1.f"];
    private static readonly double[] Ramp = [1, 2, 3, 4, 5, 6];

    private static (string ElementId, double Value)[] Vector(params double[] values) =>
        Ids.Zip(values).ToArray();

    [Theory]
    [InlineData(1, 2, 3, 4, 5, 6, 1)]
    [InlineData(2, 4, 6, 8, 10, 12, 1)]
    [InlineData(6, 5, 4, 3, 2, 1, -1)]
    [InlineData(1, 2, 3, 3, 2, 1, 0)]
    [InlineData(1, 3, 2, 3, 1, 1, -0.27183014110978115)]
    [InlineData(1, 2, 6, 5, 4, 3, 0.42857142857142855)]
    public void PearsonMatchesIndependentFixtures(double r, double i, double a, double s, double e, double c, double expected)
    {
        var left = RiasecProfile.FromScores(Vector(Ramp));
        var right = RiasecProfile.FromScores(Vector(r, i, a, s, e, c).Reverse());
        Assert.Equal(expected, left.Correlate(right), 14);
        Assert.Equal(left.Correlate(right), right.Correlate(left));
    }

    [Fact]
    public void IdsAreAlignedIndependentlyOfOrderAndCatalogueMapping()
    {
        var profile = RiasecProfile.FromScores(Vector(Ramp).Reverse());
        foreach (var area in Enum.GetValues<RiasecArea>())
        {
            Assert.Equal(area.ToString(), CareerInterest.Areas[Ids[(int)area]]);
            Assert.Equal(Ramp[(int)area], profile[area]);
        }
        var scaled = RiasecProfile.FromScores(Vector(Ramp.Select(x => x * 1e300).ToArray()));
        Assert.Equal(1, profile.Correlate(scaled), 14);
        var tiny = RiasecProfile.FromScores(Vector(Ramp.Select(x => x * 1e-300).ToArray()));
        Assert.Equal(1, profile.Correlate(tiny), 14);
    }

    [Fact]
    public void InvalidInputsAndFlatProfilesAreRejected()
    {
        var valid = Vector(Ramp);
        Assert.Throws<ArgumentNullException>(() => RiasecProfile.FromScores(null!));
        Assert.Throws<ArgumentException>(() => RiasecProfile.FromScores(valid.Skip(1)));
        Assert.Throws<ArgumentException>(() => RiasecProfile.FromScores(valid.Append(valid[0])));
        Assert.Throws<ArgumentException>(() => RiasecProfile.FromScores(valid.Skip(1).Append(valid[1])));
        foreach (var id in new[] { "1.B.1.g", "1.B.1.A", "", null })
            Assert.Throws<ArgumentException>(() => RiasecProfile.FromScores(valid.Skip(1).Append((id!, 1d))));
        foreach (var value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1d })
            Assert.Throws<ArgumentException>(() => RiasecProfile.FromScores(valid.Skip(1).Append((Ids[0], value))));
        Assert.Throws<ArgumentException>(() => RiasecProfile.FromScores(Vector(0, 0, 0, 0, 0, 0)));
        Assert.Throws<ArgumentException>(() => RiasecProfile.FromScores(Vector(5, 5, 5, 5, 5, 5)));
    }

    [Fact]
    public void ExplanationsPreserveSharedPeaksAndShowRelativeDifferences()
    {
        var profile = RiasecProfile.FromScores(Vector(6, 6, 1, 1, 1, 1));
        var sameShape = RiasecProfile.FromScores(Vector(3, 3, 1, 1, 1, 1));
        var shared = profile.CompareWith(sameShape);
        Assert.Equal(new[] { RiasecArea.Realistic, RiasecArea.Investigative }, shared.SharedHighestAreas);
        Assert.Empty(shared.LargestDifferences);
        var opposite = RiasecProfile.FromScores(Vector(1, 1, 6, 6, 6, 6));
        var comparison = profile.CompareWith(opposite);
        Assert.Empty(comparison.SharedHighestAreas);
        Assert.Equal(2, comparison.LargestDifferences.Count);
        Assert.All(comparison.LargestDifferences, item => Assert.Contains("input profile", item.Description));
        Assert.All(opposite.CompareWith(profile).LargestDifferences,
            item => Assert.Contains("occupation's interest profile", item.Description));
    }

    [Fact]
    public async Task ActiveScopeRetainsTiesAndNegativeResultsWithoutTracking()
    {
        await using var db = CreateContext();
        var active = Category("Active", true);
        var inactive = Category("Hidden", false);
        db.Careers.AddRange(
            Career(active, "11-0003.00", "Beta", Ramp),
            Career(active, "11-0002.00", "Alpha", Ramp),
            Career(active, "11-0001.00", "Alpha", Ramp),
            Career(active, "11-0004.00", "Zero", [1, 2, 3, 3, 2, 1]),
            Career(active, "11-0005.00", "Inverse", Ramp.Reverse().ToArray()),
            Career(inactive, "11-0006.00", "Inactive category", []),
            Career(active, "11-0007.00", "Inactive career", [], false));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = new RiasecMatchingService(db);
        var input = RiasecProfile.FromScores(Vector(Ramp));
        var matches = await service.MatchAsync(input);
        Assert.Equal(new[] { "11-0001.00", "11-0002.00", "11-0003.00", "11-0004.00", "11-0005.00" },
            matches.Select(match => match.OccupationCode));
        Assert.Equal(matches[0].Correlation, matches[2].Correlation);
        Assert.Equal(0, matches[3].Correlation, 14);
        Assert.Equal(-1, matches[4].Correlation, 14);
        Assert.Empty(db.ChangeTracker.Entries());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.MatchAsync(input, new CancellationToken(true)));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("flat")]
    [InlineData("below")]
    [InlineData("above")]
    [InlineData("version")]
    [InlineData("unknown")]
    [InlineData("code")]
    [InlineData("career-version")]
    [InlineData("title")]
    public async Task InvalidActiveOccupationFailsEntireComparison(string problem)
    {
        await using var db = CreateContext();
        var category = Category("Active", true);
        var bad = Career(category, "11-0002.00", "Invalid", Ramp);
        var first = bad.Interests.First();
        switch (problem)
        {
            case "missing": bad.Interests.Remove(first); break;
            case "flat": foreach (var item in bad.Interests) item.Value = 3; break;
            case "below": first.Value = 0.99m; break;
            case "above": first.Value = 7.01m; break;
            case "version": first.SourceVersion = "30.0"; break;
            case "unknown": first.ElementId = "1.B.1.g"; break;
            case "code": bad.OccupationCode = "malformed"; break;
            case "career-version": bad.SourceVersion = "30.0"; break;
            case "title": bad.Title = " "; break;
        }
        db.Careers.AddRange(Career(category, "11-0001.00", "Valid", Ramp), bad);
        await db.SaveChangesAsync();
        var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            new RiasecMatchingService(db).MatchAsync(RiasecProfile.FromScores(Vector(Ramp))));
        Assert.Contains(bad.OccupationCode, error.Message);
    }

    private static ApplicationDbContext CreateContext() => new(
        new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static CareerCategory Category(string name, bool active) =>
        new() { CategoryName = name, Slug = name, IsActive = active };

    private static Career Career(CareerCategory category, string code, string title, double[] values, bool active = true) =>
        new()
        {
            Category = category, OccupationCode = code, Title = title, IsActive = active, SourceVersion = "31.0",
            Interests = Vector(values).Reverse().Select(item => new CareerInterest
            {
                ElementId = item.ElementId, Value = (decimal)item.Value, SourceVersion = "31.0"
            }).ToList()
        };

    private sealed class CatalogueSqlFactAttribute : FactAttribute
    {
        public CatalogueSqlFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SMARTCAREER_RIASEC_SQL_CONNECTION")))
                Skip = "Set SMARTCAREER_RIASEC_SQL_CONNECTION to run the read-only catalogue integration test.";
        }
    }

    [CatalogueSqlFact]
    public async Task SqlServerReadsCompleteActiveCatalogueWithoutWrites()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(Environment.GetEnvironmentVariable("SMARTCAREER_RIASEC_SQL_CONNECTION")).Options;
        await using var db = new ApplicationDbContext(options);
        var matches = await new RiasecMatchingService(db).MatchAsync(RiasecProfile.FromScores(Vector(Ramp)));
        Assert.Equal(175, matches.Count);
        Assert.Equal(175, matches.Select(item => item.OccupationCode).Distinct().Count());
        // Independent Pearson reference for the ramp and the pinned Software Developers OI profile.
        var software = Assert.Single(matches, item => item.OccupationCode == "15-1252.00");
        Assert.Equal(-0.08645214664376204, software.Correlation, 14);
        Assert.All(matches, item => Assert.InRange(item.Correlation, -1, 1));
        Assert.Equal(matches.Select(item => item.Correlation).OrderDescending(), matches.Select(item => item.Correlation));
        Assert.Empty(db.ChangeTracker.Entries());
    }
}
