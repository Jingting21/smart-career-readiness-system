namespace SmartCareer.Web.Services.CareerMatching;

internal sealed record OccupationalImportance(string Code, string SkillId, decimal Value, string Version);

internal sealed class SupplementaryProfiles
{
    private readonly List<string> skillIds = [];
    private readonly List<decimal> skills = [];
    private readonly decimal[] styles;
    internal int NumericSkills => skills.Count;
    internal string? Fallback { get; }

    internal SupplementaryProfiles(SubmittedAssessment submission, int minimumSkills = PilotPolicy.MinimumSkills)
    {
        var items = GeneralSkillsPilot.CreateItems();
        if (submission.GeneralSkills.Count != items.Length || submission.WorkStyles.Count != 18)
            throw new InvalidDataException("Unexpected assessment dimensions.");

        foreach (var item in items)
        {
            if (!submission.GeneralSkills.TryGetValue(item.Key, out var answer) ||
                !AssessmentPage.Options(item).Contains(answer))
                throw new InvalidDataException("Invalid General Skills response.");
            if (answer is "Not Sure" or "No Opportunity") continue;
            skillIds.Add(item.Key["general:".Length..]);
            skills.Add(int.Parse(answer));
        }

        styles = WorkStyleCatalog.Dimensions.Select(dimension =>
        {
            var sum = 0;
            for (var i = 0; i < 3; i++)
            {
                if (!submission.WorkStyles.TryGetValue($"{dimension.Name}:{i}", out var response) ||
                    response is not ("1" or "2" or "3" or "4" or "5"))
                    throw new InvalidDataException("Invalid Work Styles response.");
                sum += int.Parse(response);
            }
            return (decimal)sum;
        }).ToArray();

        if (NumericSkills < minimumSkills)
            Fallback = $"At least {minimumSkills} numeric skill ratings are needed. The interest order is shown.";
        else if (skills.Distinct().Count() == 1 || styles.Distinct().Count() == 1)
            Fallback = "Your skills or work styles have equal ratings across all measured areas. The interest order is shown.";
    }

    internal Candidate Compare(InterestSuggestion career, IEnumerable<OccupationalImportance> rows, WorkStyleCatalog catalog)
    {
        if (Fallback != null) return new(career, null, null, Fallback);

        var byId = rows.ToLookup(row => row.SkillId);
        var importance = new decimal[skillIds.Count];
        var valid = true;
        for (var i = 0; i < skillIds.Count; i++)
        {
            var matches = byId[skillIds[i]].ToArray();
            if (matches.Length != 1 || matches[0].Version != "31.0" || matches[0].Value is < 1 or > 5)
            {
                valid = false;
                break;
            }
            importance[i] = matches[0].Value;
        }
        var impacts = WorkStyleCatalog.Dimensions.Select(d => catalog.Impact(career.Code, d.Id)).ToArray();
        var skillMatch = valid ? RankCorrelation.Spearman(skills.ToArray(), importance) : null;
        var styleMatch = impacts.All(v => v.HasValue)
            ? RankCorrelation.Spearman(styles, impacts.Select(v => v!.Value).ToArray()) : null;
        var reason = (skillMatch, styleMatch) switch
        {
            (null, null) => "Neither occupational profile has enough usable variation.",
            (null, _) => "Occupational skill importance is missing, invalid or constant.",
            (_, null) => "Occupational Work Styles impact is missing, invalid or constant.",
            _ => null
        };
        return new(career, skillMatch, styleMatch, reason);
    }
}
