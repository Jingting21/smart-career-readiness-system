namespace SmartCareer.Web.Services;

// Phase 2E can consume this only after all three sections pass server-side validation.
public sealed record SubmittedAssessment(Guid InterestId, string InterestVersion,
    IReadOnlyDictionary<string, int> InterestTotals, Guid SupplementId, string SupplementVersion,
    IReadOnlyDictionary<string, string> WorkStyles, IReadOnlyDictionary<string, string> GeneralSkills);

public sealed class AssessmentJourney
{
    public AssessmentPage? Interest { get; }
    public AssessmentPage? Supplement { get; }
    public AssessmentPage? Current { get; }
    public Guid? Id => Interest?.Attempt.JourneyId;
    public bool Active => Interest?.Attempt.IsJourneyActive == true;
    public IReadOnlyDictionary<string, int>? Totals { get; }
    public SubmittedAssessment? Submission { get; }
    public bool Complete => Submission != null;
    public bool StylesComplete { get; }
    public bool SkillsComplete { get; }

    public AssessmentJourney(AssessmentPage? interest, AssessmentPage? supplement)
    {
        if (supplement != null && (interest?.Attempt.JourneyId == null ||
            interest.Attempt.JourneyId != supplement.Attempt.JourneyId ||
            interest.Attempt.UserId != supplement.Attempt.UserId))
            throw new InvalidDataException("Assessment sections belong to different journeys.");
        Interest = interest;
        Supplement = supplement;
        if (interest?.Attempt.SubmittedAt != null) Totals = MiniIpPilot.VerifiedTotals(interest);
        if (supplement?.Attempt.InstrumentVersion == AssessmentService.Version)
        {
            StylesComplete = ValidStyles(supplement);
            SkillsComplete = StylesComplete && ValidSkills(supplement);
        }
        if (Totals != null && SkillsComplete)
        {
            var page = supplement!;
            Submission = new(interest!.Attempt.Id, interest.Attempt.InstrumentVersion, Totals,
                page.Attempt.Id, page.Attempt.InstrumentVersion,
                page.Items.Where(item => !item.Skill).ToDictionary(item => item.Key, item => page.Response(item)!),
                page.Items.Where(item => item.Skill).ToDictionary(item => item.Key, item => page.Response(item)!));
        }
        Current = Totals == null ? interest : supplement;
    }

    public int Section
    {
        get
        {
            if (Current == null) return Totals == null ? 1 : 2;
            if (Current.Attempt.IsInterest) return 1;
            return Current.Position == Current.SkillsIntro || Current.Position == Current.Review ||
                Current.Current?.Skill == true ? 3 : 2;
        }
    }
    public int InterestCount => Count(Interest, false);
    public int StylesCount => Supplement?.Attempt.InstrumentVersion == AssessmentService.Version ? Count(Supplement, false) : 0;
    public int SkillsCount => Supplement?.Attempt.InstrumentVersion == AssessmentService.Version ? Count(Supplement, true) : 0;
    public int Answered => InterestCount + StylesCount + SkillsCount;
    private static int Count(AssessmentPage? page, bool skill) => page?.Items.Count(item =>
        item.Skill == skill && AssessmentPage.Options(item).Contains(page.Response(item))) ?? 0;

    // AssessmentScore.Value is decimal(6,3). Compare the persisted precision after a fresh SQL read.
    internal static decimal StyleAverage(AssessmentPage page, IEnumerable<AssessmentItem> items) =>
        decimal.Round(items.Average(item => decimal.Parse(page.Response(item)!)), 3);

    internal static bool ValidStyles(AssessmentPage page)
    {
        var styles = page.Items.Where(item => !item.Skill).ToArray();
        if (styles.Length != 18 || !page.CompleteAnswers(styles) ||
            (page.Attempt.SubmittedAt == null && page.Attempt.Scores.Count != 6)) return false;
        var groups = styles.GroupBy(item => item.Dimension).ToArray();
        return groups.Length == 6 && groups.All(group => group.Count() == 3 &&
            page.Attempt.Scores.Any(score => score.Dimension == group.Key &&
                score.Value == StyleAverage(page, group)));
    }

    private static bool ValidSkills(AssessmentPage page)
    {
        var skills = page.Items.Where(item => item.Skill).ToArray();
        return page.Attempt.SubmittedAt != null && page.Position == page.Review &&
            page.Attempt.Answers.Count == 33 && page.Attempt.Scores.Count == 21 &&
            skills.Length == 15 && page.CompleteAnswers(skills) && skills.All(item =>
                page.Attempt.Scores.Any(score => score.Dimension == item.Key &&
                    score.Value == (int.TryParse(page.Response(item), out var value) ? value : null)));
    }
}
