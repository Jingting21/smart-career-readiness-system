using Microsoft.EntityFrameworkCore;
using SmartCareer.Web.Data;
using SmartCareer.Web.Models;

namespace SmartCareer.Web.Services.CareerMatching;

public sealed record InterestSuggestion(string Code, string Title, string[] Shared, string[] Differences);
public sealed record InterestResult(AssessmentPage Page, IReadOnlyDictionary<string, int> Totals,
    string[] Highest, IReadOnlyList<InterestSuggestion> Careers, string? Message);
public sealed record SupplementaryRow(string Name, string Student, decimal? Occupation);
public sealed record CareerInsights(string? Version, DateTimeOffset? Submitted,
    IReadOnlyList<SupplementaryRow> Skills, IReadOnlyList<SupplementaryRow> Styles);

public interface IInterestResults
{
    Task<InterestResult?> ResultsAsync(string owner, Guid id, CancellationToken cancellationToken);
    Task<CareerInsights> InsightsAsync(string owner, string code, CancellationToken cancellationToken, Guid? journeyId = null);
}

internal sealed class InterestResults(AssessmentService assessments, RiasecMatchingService matcher,
    ApplicationDbContext db, WorkStyleCatalog styles, ILogger<InterestResults> logger) : IInterestResults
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
            var suggestions = Shortlist(matches).Select(match => new InterestSuggestion(
                match.OccupationCode, match.Title, match.Explanation.SharedHighestAreas.Select(area => area.ToString()).ToArray(),
                match.Explanation.LargestDifferences.Select(item => item.RelativeDifference > 0
                    ? $"{item.Area} stands out more in your interests."
                    : $"{item.Area} stands out more in this occupation.").ToArray())).ToArray();
            return new(page, totals, highest, suggestions, suggestions.Length == 0 ? "No active careers are available." : null);
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Data.Common.DbException or InvalidOperationException)
        {
            logger.LogWarning("Interest comparison unavailable. Error type: {Type}", ex.GetType().Name);
            return new(page, totals, highest, [], "Career recommendations are unavailable right now. Your interest scores are saved.");
        }
    }

    internal static IEnumerable<RiasecMatch> Shortlist(IReadOnlyList<RiasecMatch> matches) =>
        matches.Count <= 10 ? matches : matches.TakeWhile(match => match.Correlation >= matches[9].Correlation);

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
