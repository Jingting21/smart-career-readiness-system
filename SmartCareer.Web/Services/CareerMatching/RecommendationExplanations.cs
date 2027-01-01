using Microsoft.EntityFrameworkCore;
using SmartCareer.Web.Data;
using SmartCareer.Web.Models;

namespace SmartCareer.Web.Services.CareerMatching;

public sealed record ActivityExplanation(string Relation, string Preference, string Activity, string Work,
    int TaskId, bool UsesDescription);
public sealed record HabitExplanation(string Name, string Frequency, string Statement, decimal Impact);
public sealed record CareerExplanation(string Interest, string? Work, string? Skill, string? SkillAnswer,
    decimal? Importance, IReadOnlyList<ActivityExplanation> Activities, IReadOnlyList<HabitExplanation> Habits,
    string? EvidenceNotice, string? Description, IReadOnlyDictionary<int, string> Tasks);

internal sealed class RecommendationExplanations(ApplicationDbContext db, CareerEvidenceCatalog catalog,
    WorkStyleCatalog styles)
{
    internal async Task<IReadOnlyDictionary<string, CareerExplanation>> BuildAsync(InterestResult interest,
        SubmittedAssessment submission, ILookup<string, OccupationalImportance> importance, CancellationToken token)
    {
        var codes = interest.Careers.Select(c => c.Code).ToArray();
        var mappings = codes.Select(catalog.Find).OfType<CareerEvidence>().ToArray();
        var taskIds = mappings.SelectMany(m => m.Activities.Select(a => a.Task).Append(m.Task)).Distinct().ToArray();
        var tasks = await db.CareerTasks.AsNoTracking()
            .Where(t => codes.Contains(t.Career.OccupationCode) && taskIds.Contains(t.OnetTaskId) &&
                t.SourceVersion == "31.0" && t.TaskType == "Core" && t.Career.IsActive && t.Career.Category.IsActive)
            .Select(t => new { t.Career.OccupationCode, t.OnetTaskId, t.Statement }).ToListAsync(token);
        var descriptions = await db.Careers.AsNoTracking()
            .Where(c => codes.Contains(c.OccupationCode) && c.SourceVersion == "31.0" && c.IsActive && c.Category.IsActive)
            .ToDictionaryAsync(c => c.OccupationCode, c => c.Description, token);

        var supplement = await db.AssessmentAttempts.AsNoTracking()
            .Where(a => a.Id == submission.SupplementId && a.UserId == interest.Page.Attempt.UserId &&
                a.JourneyId == interest.Page.Attempt.JourneyId && a.InstrumentVersion == submission.SupplementVersion)
            .Select(a => a.Instrument).SingleOrDefaultAsync(token);
        if (supplement == null) throw new InvalidDataException("Missing linked assessment definition.");
        var items = new AssessmentPage(new AssessmentAttempt { Instrument = supplement }).Items;
        var byCareer = tasks.ToLookup(t => t.OccupationCode);
        return interest.Careers.ToDictionary(c => c.Code, c => Explain(c, interest.Page, submission, items,
            catalog.Find(c.Code), descriptions.GetValueOrDefault(c.Code),
            byCareer[c.Code].Where(t => !string.IsNullOrWhiteSpace(t.Statement))
                .ToDictionary(t => t.OnetTaskId, t => t.Statement), importance[c.Code], styles));
    }

    internal static CareerExplanation Explain(InterestSuggestion career, AssessmentPage interests,
        SubmittedAssessment submission, AssessmentItem[] items, CareerEvidence? mapping, string? description,
        IReadOnlyDictionary<int, string> tasks, IEnumerable<OccupationalImportance> importance, WorkStyleCatalog styles)
    {
        var highest = submission.InterestTotals.Values.Max();
        var areas = submission.InterestTotals.Where(s => s.Value == highest).Select(s => CareerInterest.Areas[s.Key]);
        var why = career.Shared.Length > 0
            ? $"Your strongest interests overlap with this career’s emphasis on {string.Join(" and ", career.Shared)} activities."
            : $"Your overall interest pattern resembles this career’s. Your leading areas are {string.Join(" and ", areas)}.";
        var links = new List<ActivityExplanation>();
        string? work = null, skill = null, skillAnswer = null;
        decimal? value = null;
        string? notice = null;
        if (mapping == null || mapping.Code != career.Code)
            notice = "Reviewed activity and task evidence is unavailable for this career.";
        else
        {
            if (tasks.ContainsKey(mapping.Task))
            {
                work = mapping.Work;
                var item = items.SingleOrDefault(i => i.Key == "general:" + mapping.Skill);
                var rows = importance.Where(s => s.Code == career.Code && s.SkillId == mapping.Skill).ToArray();
                if (item != null && rows.Length == 1 && rows[0].Version == "31.0" && rows[0].Value is >= 1 and <= 5 &&
                    submission.GeneralSkills.TryGetValue(item.Key, out var response) && AssessmentPage.Options(item).Contains(response))
                {
                    skill = item.Dimension;
                    skillAnswer = AssessmentPage.Label(item, response);
                    value = rows[0].Value;
                }
            }
            foreach (var link in mapping.Activities)
            {
                if (!tasks.ContainsKey(link.Task) || link.Description && string.IsNullOrWhiteSpace(description)) continue;
                var item = interests.Items.SingleOrDefault(i => i.Key == $"mini-ip:{link.Item:D2}");
                if (item == null || interests.Response(item) is not { } answer || !AssessmentPage.Options(item).Contains(answer))
                    continue;
                links.Add(new(link.Relation, AssessmentPage.Label(item, answer), item.Prompt, link.Work,
                    link.Task, link.Description));
            }
            if (links.Count != mapping.Activities.Length || work == null)
                notice = "Some task or activity evidence is unavailable.";
            else if (links.Count == 0)
                notice = "No specific Mini-IP activity has an established link to this career in our review.";
        }

        var habits = new List<HabitExplanation>();
        foreach (var dimension in WorkStyleCatalog.Dimensions.Select(d => (d.Name, Impact: styles.Impact(career.Code, d.Id)))
                     .Where(d => d.Impact.HasValue).OrderByDescending(d => d.Impact).Take(2))
        {
            var prompts = items.Where(i => !i.Skill && i.Dimension == dimension.Name).ToArray();
            if (prompts.Length != 3 || prompts.Any(i => !submission.WorkStyles.TryGetValue(i.Key, out var answer)
                || !AssessmentPage.Options(i).Contains(answer))) continue;
            // Show the range of reported habits, without averaging away a less frequent behaviour.
            var ordered = prompts.OrderBy(i => submission.WorkStyles[i.Key]).ThenBy(i => i.Key).ToArray();
            var extremes = submission.WorkStyles[ordered[0].Key] == submission.WorkStyles[ordered[^1].Key]
                ? new[] { ordered[0] } : new[] { ordered[0], ordered[^1] };
            foreach (var item in extremes)
            {
                habits.Add(new(dimension.Name, AssessmentPage.Label(item, submission.WorkStyles[item.Key]),
                    item.Prompt, dimension.Impact!.Value));
            }
        }
        return new(why, work, skill, skillAnswer, value, links, habits, notice, description, tasks);
    }
}
