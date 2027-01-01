namespace SmartCareer.Web.Services.CareerMatching;

// Phase 2E.4 experimental defaults. Only offline tests vary the margin and coverage.
internal static class PilotPolicy
{
    internal const double InterestThreshold = 0.426;
    internal const double InterestMargin = 0.050;
    internal const int MinimumSkills = 12;
}

public sealed record Promotion(string Title, double InterestDifference);
public sealed record RankedCareer(InterestSuggestion Career, int InterestRank, double? Skills, double? Styles,
    string? Unavailable, IReadOnlyList<Promotion> Promotions, string? StopReason);
public sealed record IntegratedResult(InterestResult Interest, int NumericSkills, IReadOnlyList<RankedCareer> Careers,
    string? Fallback)
{
    public IReadOnlyDictionary<string, CareerExplanation> Explanations { get; init; } =
        new Dictionary<string, CareerExplanation>();
}

// Exact comparisons for profiles of at most 15 dimensions. Doubled centered ranks
// have squared norm <= 1120, so even the squared cross-products fit in Int64.
internal readonly record struct RankCorrelation(long Dot, long NormProduct) : IComparable<RankCorrelation>
{
    internal double Value => Dot / Math.Sqrt(NormProduct);

    internal static int[] CenteredRanks(decimal[] values)
    {
        var ranks = new int[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            var lower = values.Count(v => v < values[i]);
            var equal = values.Count(v => v == values[i]);
            ranks[i] = 2 * lower + equal - values.Length;
        }
        return ranks;
    }

    internal static RankCorrelation? Spearman(decimal[] student, decimal[] occupation)
    {
        if (student.Length != occupation.Length || student.Length is < 2 or > 15)
            throw new ArgumentException("Expected equal profiles of 2–15 dimensions.");
        var a = CenteredRanks(student);
        var b = CenteredRanks(occupation);
        long dot = 0, aa = 0, bb = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            aa += a[i] * a[i];
            bb += b[i] * b[i];
        }
        return aa == 0 || bb == 0 ? null : new(dot, aa * bb);
    }

    public int CompareTo(RankCorrelation other)
    {
        var sign = Math.Sign(Dot);
        if (sign != Math.Sign(other.Dot)) return sign.CompareTo(Math.Sign(other.Dot));
        return sign * (Dot * Dot * other.NormProduct).CompareTo(other.Dot * other.Dot * NormProduct);
    }
}

internal sealed record Candidate(InterestSuggestion Career, RankCorrelation? Skills, RankCorrelation? Styles,
    string? Unavailable = null);

internal static class IntegratedRanking
{
    internal static string? StopReason(Candidate u, Candidate v, double margin)
    {
        if (u.Unavailable != null || v.Unavailable != null ||
            u.Skills is not { } us || u.Styles is not { } uw || v.Skills is not { } vs || v.Styles is not { } vw)
            return "A career with incomplete evidence keeps its interest position.";
        // Compare against the inclusive upper endpoint to avoid subtraction error at e.g. .80 − .75.
        if (u.Career.Correlation > v.Career.Correlation + margin)
            return $"The interest difference from {u.Career.Title} exceeds the pilot margin.";
        if (vs.Dot < 0 || vw.Dot < 0)
            return "A negative supplementary correlation prevents promotion.";
        if (vs.CompareTo(us) <= 0 || vw.CompareTo(uw) <= 0)
            return $"Skills and Work Styles are not both stronger than for {u.Career.Title}.";
        return null;
    }

    internal static IReadOnlyList<RankedCareer> Insert(IReadOnlyList<Candidate> baseline,
        double margin = PilotPolicy.InterestMargin)
    {
        var order = new List<Candidate>(baseline.Count);
        var results = new List<RankedCareer>(baseline.Count);
        for (var i = 0; i < baseline.Count; i++)
        {
            var v = baseline[i];
            var promotions = new List<Promotion>();
            var position = order.Count;
            string? reason = null;
            while (position > 0)
            {
                var u = order[position - 1];
                reason = StopReason(u, v, margin);
                if (reason != null) break;
                promotions.Add(new(u.Career.Title, u.Career.Correlation - v.Career.Correlation));
                position--;
            }
            order.Insert(position, v);
            results.Insert(position, new(v.Career, i + 1, v.Skills?.Value, v.Styles?.Value,
                v.Unavailable, promotions, reason));
        }
        return results;
    }
}
