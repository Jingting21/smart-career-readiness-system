using Microsoft.EntityFrameworkCore;
using SmartCareer.Web.Data;
using SmartCareer.Web.Models;

namespace SmartCareer.Web.Services.CareerMatching;

public enum InterestBand { BelowThreshold, Okay, Good, Best }

public sealed record InterestSuggestion(string Code, string Title, InterestBand Band, string[] Shared, string[] Differences,
    double Correlation);
public sealed record InterestResult(AssessmentPage Page, IReadOnlyDictionary<string, int> Totals,
    string[] Highest, IReadOnlyList<InterestSuggestion> Baseline, string? Message)
{
    public IReadOnlyList<InterestSuggestion> Careers { get; } =
        Baseline.Where(c => c.Band != InterestBand.BelowThreshold).ToArray();
}
public sealed record SupplementaryRow(string Name, string Student, decimal? Occupation);
public sealed record CareerInsights(string? Version, DateTimeOffset? Submitted,
    IReadOnlyList<SupplementaryRow> Skills, IReadOnlyList<SupplementaryRow> Styles);

public interface IInterestResults
{
    Task<InterestResult?> ResultsAsync(string owner, Guid id, CancellationToken cancellationToken);
    Task<IntegratedResult?> RecommendationsAsync(string owner, Guid id, CancellationToken cancellationToken);
    Task<CareerInsights> InsightsAsync(string owner, string code, CancellationToken cancellationToken, Guid? journeyId = null);
}

internal sealed class InterestResults(AssessmentService assessments, RiasecMatchingService matcher,
    ApplicationDbContext db, WorkStyleCatalog styles, CareerEvidenceCatalog evidence, ILogger<InterestResults> logger) : IInterestResults
{
    public async Task<InterestResult?> ResultsAsync(string owner, Guid id, CancellationToken cancellationToken)
    {
        var page = await assessments.LoadAsync(owner, id, readOnly: true, interest: true);
        if (page?.Attempt.SubmittedAt == null || page.Attempt.SupersededAt != null) return null;
        var totals = MiniIpPilot.VerifiedTotals(page);

        var peak = totals.Values.Max();
        var highest = totals.Where(pair => pair.Value == peak)
            .Select(pair => CareerInterest.Areas[pair.Key]).ToArray();
        if (highest.Length == 6)
            return new(page, totals, highest, [], "All six areas have the same score. A ranking needs differences between areas. You can retake the assessment or browse careers.");

        var profile = RiasecProfile.FromScores(totals.Select(pair => (pair.Key, (double)pair.Value)));
        try
        {
            var matches = await matcher.MatchAsync(profile, cancellationToken);
            var suggestions = matches.Select(match => new InterestSuggestion(
                match.OccupationCode, match.Title, Classify(match.Correlation),
                match.Explanation.SharedHighestAreas.Select(area => area.ToString()).ToArray(),
                match.Explanation.LargestDifferences.Select(item => item.RelativeDifference > 0
                    ? $"{item.Area} stands out more in your interests."
                    : $"{item.Area} stands out more in this occupation.").ToArray(), match.Correlation)).ToArray();
            return new(page, totals, highest, suggestions, suggestions.Length == 0 ? "No active careers are available." : null);
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Data.Common.DbException or InvalidOperationException)
        {
            logger.LogWarning("Interest comparison unavailable. Error type: {Type}", ex.GetType().Name);
            return new(page, totals, highest, [], "Career recommendations are unavailable right now. Your interest scores are saved.");
        }
    }

    // O*NET Career Returns (October 2025), Table 2. Compare unrounded Pearson values.
    internal static InterestBand Classify(double correlation) => correlation switch
    {
        >= 0.729 => InterestBand.Best,
        >= 0.608 => InterestBand.Good,
        >= PilotPolicy.InterestThreshold => InterestBand.Okay,
        _ => InterestBand.BelowThreshold
    };

    public async Task<IntegratedResult?> RecommendationsAsync(string owner, Guid id, CancellationToken cancellationToken)
    {
        var submission = await assessments.LatestSubmissionAsync(owner);
        if (submission == null || submission.InterestId != id) return null;
        var interest = await ResultsAsync(owner, id, cancellationToken);
        if (interest == null) return null;
        var student = new SupplementaryProfiles(submission);
        if (interest.Careers.Count == 0) return new(interest, student.NumericSkills, [], null);

        var codes = interest.Careers.Select(c => c.Code).ToArray();
        var rows = await db.CareerSkills.AsNoTracking()
            .Where(link => codes.Contains(link.Career.OccupationCode) && link.Career.IsActive &&
                link.Career.Category.IsActive && link.Skill.IsActive)
            .Select(link => new OccupationalImportance(link.Career.OccupationCode, link.Skill.ExternalSkillCode,
                link.Importance, link.SourceVersion)).ToListAsync(cancellationToken);
        var byCareer = rows.ToLookup(row => row.Code);
        var candidates = interest.Careers.Select(c => student.Compare(c, byCareer[c.Code], styles)).ToArray();
        var ranked = IntegratedRanking.Insert(candidates);
        var explanations = await new RecommendationExplanations(db, evidence, styles)
            .BuildAsync(interest, submission, byCareer, cancellationToken);
        return new(interest, student.NumericSkills, ranked, student.Fallback) { Explanations = explanations };
    }

    public async Task<CareerInsights> InsightsAsync(string owner, string code, CancellationToken cancellationToken, Guid? journeyId = null)
    {
        var page = journeyId.HasValue ? await assessments.LatestSupplementAsync(owner, journeyId) : null;
        var skills = new List<SupplementaryRow>();
        var workStyles = new List<SupplementaryRow>();
        if (page == null) return new(null, null, skills, workStyles);

        if (page.Attempt.InstrumentVersion is "3.1B-GS-v1" or "3.1B-GS-v2")
        {
            var importance = await db.CareerSkills.AsNoTracking()
                .Where(link => link.Career.OccupationCode == code && link.Career.IsActive &&
                    link.Career.Category.IsActive && link.Skill.IsActive && link.SourceVersion == "31.0")
                .Select(link => new { link.Skill.ExternalSkillCode, link.Importance })
                .ToDictionaryAsync(link => link.ExternalSkillCode, link => link.Importance, cancellationToken);
            foreach (var item in page.Items.Where(item => item.Skill && item.Key.StartsWith("general:", StringComparison.Ordinal)))
            {
                var response = page.Response(item);
                if (response == null || !AssessmentPage.Options(item).Contains(response)) continue;
                var id = item.Key["general:".Length..];
                skills.Add(new(item.Dimension, AssessmentPage.Label(item, response),
                    importance.TryGetValue(id, out var value) ? value : null));
            }
        }
        foreach (var (id, name) in WorkStyleCatalog.Dimensions)
        {
            var items = page.Items.Where(item => !item.Skill && item.Dimension == name).ToArray();
            if (items.Length != 3 || items.Any(item => !AssessmentPage.Options(item).Contains(page.Response(item)))) continue;
            var answers = items.Select(item => AssessmentPage.Label(item, page.Response(item)!));
            workStyles.Add(new(name, string.Join(" · ", answers), styles.Impact(code, id)));
        }
        return new(page.Attempt.InstrumentVersion, page.Attempt.SubmittedAt, skills, workStyles);
    }
}
