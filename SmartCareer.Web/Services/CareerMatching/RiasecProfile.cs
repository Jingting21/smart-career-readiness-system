using SmartCareer.Web.Models;

namespace SmartCareer.Web.Services.CareerMatching;

internal enum RiasecArea { Realistic, Investigative, Artistic, Social, Enterprising, Conventional }

/// <summary>Six already-scored interests, aligned by O*NET element ID.</summary>
internal sealed class RiasecProfile
{
    private static readonly RiasecArea[] Areas = Enum.GetValues<RiasecArea>();
    private static readonly Dictionary<string, RiasecArea> ByElementId = new(StringComparer.Ordinal)
    {
        ["1.B.1.a"] = RiasecArea.Realistic,
        ["1.B.1.b"] = RiasecArea.Investigative,
        ["1.B.1.c"] = RiasecArea.Artistic,
        ["1.B.1.d"] = RiasecArea.Social,
        ["1.B.1.e"] = RiasecArea.Enterprising,
        ["1.B.1.f"] = RiasecArea.Conventional
    };

    private readonly double[] values;
    private readonly double[] centered;
    private readonly double sumOfSquares;

    private RiasecProfile(double[] values)
    {
        this.values = values;
        var min = values.Min();
        var range = values.Max() - min;
        if (range == 0)
            throw new ArgumentException("A flat RIASEC profile has no defined Pearson correlation.");

        // A positive affine transform preserves Pearson r and avoids overflow/underflow
        // when centering or squaring unusually large or small input values.
        centered = values.Select(value => (value - min) / range).ToArray();
        var mean = centered.Average();
        for (var i = 0; i < centered.Length; i++) centered[i] -= mean;
        sumOfSquares = centered.Sum(value => value * value);
    }

    public double this[RiasecArea area] => values[(int)area];

    public static RiasecProfile FromScores(IEnumerable<(string ElementId, double Value)> scores)
    {
        ArgumentNullException.ThrowIfNull(scores);
        var values = new double[Areas.Length];
        var seen = new HashSet<RiasecArea>();
        foreach (var (id, value) in scores)
        {
            if (id is null || !ByElementId.TryGetValue(id, out var area) || !seen.Add(area))
                throw new ArgumentException("Unknown or duplicate RIASEC element.", nameof(scores));
            if (!double.IsFinite(value) || value < 0)
                throw new ArgumentException("Interest scores must be finite and non-negative.", nameof(scores));
            values[(int)area] = value;
        }
        if (seen.Count != Areas.Length)
            throw new ArgumentException("All six RIASEC elements are required.", nameof(scores));
        return new RiasecProfile(values);
    }

    public static RiasecProfile FromOccupation(IEnumerable<CareerInterest> ratings)
    {
        ArgumentNullException.ThrowIfNull(ratings);
        return FromScores(ratings.Select(rating =>
        {
            if (rating is null || rating.SourceVersion != "31.0" || rating.Value is < 1 or > 7)
                throw new ArgumentException("Expected O*NET 31.0 occupational interest values from 1 to 7.", nameof(ratings));
            return (rating.ElementId, (double)rating.Value);
        }));
    }

    // O*NET Interest Profiler Short Form and Mini-IP Linkage Paper, October 2025, p. 5.
    // https://www.onetcenter.org/dl_files/IP_Career_Returns.pdf
    // N cancels when substituting the two population standard deviations.
    public double Correlate(RiasecProfile other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var numerator = 0d;
        for (var i = 0; i < centered.Length; i++) numerator += centered[i] * other.centered[i];
        return Math.Clamp(numerator / Math.Sqrt(sumOfSquares * other.sumOfSquares), -1d, 1d);
    }

    public InterestComparison CompareWith(RiasecProfile occupation)
    {
        ArgumentNullException.ThrowIfNull(occupation);
        var high = values.Max();
        var occupationHigh = occupation.values.Max();
        var shared = Areas.Where(area => this[area] == high && occupation[area] == occupationHigh).ToArray();

        // Local explanation policy: compare relative prominence on a common profile scale.
        // A positive difference means the area stands out more in the input profile.
        var differences = Areas.Select(area => new InterestDifference(area,
            Standardized(area) - occupation.Standardized(area))).ToArray();
        var largest = differences.Max(item => Math.Abs(item.RelativeDifference));
        var notable = differences.Where(item => largest > 0 && Math.Abs(item.RelativeDifference) == largest).ToArray();
        return new InterestComparison(shared, notable);
    }

    private double Standardized(RiasecArea area) =>
        centered[(int)area] / Math.Sqrt(sumOfSquares / centered.Length);
}

internal sealed record InterestDifference(RiasecArea Area, double RelativeDifference)
{
    public string Description => RelativeDifference > 0
        ? $"{Area} stands out more in the input profile."
        : $"{Area} stands out more in the occupation's interest profile.";
}
internal sealed record InterestComparison(
    IReadOnlyList<RiasecArea> SharedHighestAreas,
    IReadOnlyList<InterestDifference> LargestDifferences);
