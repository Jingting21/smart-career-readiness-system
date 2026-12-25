using Microsoft.EntityFrameworkCore;
using SmartCareer.Web.Data;
using SmartCareer.Web.Models;
using System.Text.Json;

namespace SmartCareer.Web.Services;

public interface IMiniIpClient
{
    Task<IReadOnlyList<MiniIpItem>> GetQuestionsAsync(CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<string, int>> ScoreAsync(string orderedAnswers, CancellationToken cancellationToken);
}

public record MiniIpItem(int Index, string Text, string Area, IReadOnlyList<string> Options);
public record AssessmentItem(string Key, string Dimension, string Prompt, string? Description, bool Skill,
    string[]? SkillDescriptions = null, AssessmentScale? Scale = null, string? Example = null);

public record AssessmentHistoryEntry(Guid Id, string Version, DateTimeOffset UpdatedAt, bool Submitted, bool Superseded);

public sealed class AssessmentPage(AssessmentAttempt attempt)
{
    public AssessmentAttempt Attempt { get; } = attempt;
    public string? PendingResponse { get; set; }
    public AssessmentItem[] Items { get; } = ReadItems(attempt.Instrument);

    private static AssessmentItem[] ReadItems(AssessmentInstrument instrument)
    {
        var items = JsonSerializer.Deserialize<AssessmentItem[]>(instrument.Definition)!;
        if (instrument.Version != "3.1B-GS-v2") return items;

        // Early v2 snapshots included Markdown table delimiters. Correct only the
        // presentation copy, leaving the stored definition and responses intact.
        foreach (var item in items)
        {
            if (item.Scale is not { } scale) continue;
            for (var i = 0; i < scale.Options.Length; i++)
            {
                var option = scale.Options[i];
                var text = option.Guidance.TrimEnd();
                if (text.EndsWith('|'))
                    scale.Options[i] = option with { Guidance = text[..^1].TrimEnd() };
            }
        }
        return items;
    }
    public int Position => Attempt.Position;
    public int StyleCount => Items.Count(i => !i.Skill);
    public int SkillCount => Items.Length - StyleCount;
    public bool IsPilot => Items.Any(i => i.Scale != null);
    public string SkillStage => IsPilot ? "General Skills" : "Skills";
    public bool ReadOnly => Attempt.SubmittedAt.HasValue || Attempt.SupersededAt.HasValue;
    public int Review => Items.Length + 1;
    public AssessmentItem? Current => !ReadOnly && Position > 0 && Position < Review ? Items[Position - 1] : null;
    public string? Response(AssessmentItem item) =>
        Attempt.Answers.FirstOrDefault(a => a.ItemKey == item.Key)?.Response;

    public static readonly string[] Frequency = ["Never", "Rarely", "Sometimes", "Often", "Almost always"];
    public static readonly string[] Levels =
    [
        "With step-by-step help", "With occasional guidance", "Independently on familiar tasks",
        "Independently on complex tasks", "I can guide others through difficult tasks"
    ];

    public static string[] Options(AssessmentItem item) => item switch
    {
        { Skill: false } => ["1", "2", "3", "4", "5"],
        { Scale: not null } => item.Scale.Options.Select(o => o.Value).ToArray(),
        { SkillDescriptions: null } => ["1", "2", "3", "4", "5", "Not Learned Yet", "Not Sure"],
        _ => ["0", "1", "2", "3", "4", "5", "6", "7", "Not Sure"]
    };

    public static string Label(AssessmentItem item, string value)
    {
        if (item.Scale != null)
        {
            var choice = item.Scale.Options.Single(o => o.Value == value);
            return int.TryParse(value, out _) ? $"Level {value} — {choice.Guidance}" : value;
        }
        if (!int.TryParse(value, out var level)) return value;
        if (!item.Skill) return Frequency[level - 1];
        var description = item.SkillDescriptions == null ? Levels[level - 1] : item.SkillDescriptions[level];
        return $"Level {level} — {description}";
    }
}

public sealed class AssessmentService(ApplicationDbContext db, TimeProvider clock)
{
    public const string Version = "3.1B-GS-v2";
    private static readonly (string Dimension, string[] Prompts)[] Styles =
    [
        ("Dependability", [
            "I finish my share of a project by the agreed deadline.",
            "I follow through on commitments even when nobody reminds me.",
            "I tell others early if I might miss a deadline."]),
        ("Attention to Detail", [
            "I check my work against the instructions before handing it in.",
            "I verify figures or names against the original source.",
            "I look for small inconsistencies when reviewing a document."]),
        ("Adaptability", [
            "I adjust my plan when a project requirement changes.",
            "I try a different method when a familiar tool is unavailable.",
            "I reorganise my tasks when priorities shift."]),
        ("Cooperation", [
            "I ask teammates for their views before making a shared decision.",
            "I coordinate my work with people who depend on it.",
            "I help teammates resolve disagreements about how to proceed."]),
        ("Initiative", [
            "I start useful tasks without waiting for a reminder.",
            "I suggest improvements when I notice a recurring problem.",
            "I seek out resources when I need to learn something new."]),
        ("Perseverance", [
            "I return to difficult tasks after an unsuccessful first attempt.",
            "I keep practising a skill when progress is slow.",
            "I work through several possible solutions before giving up."])
    ];

    private IQueryable<AssessmentAttempt> Owned(string userId) =>
        db.AssessmentAttempts.Where(a => a.UserId == userId)
            .Include(a => a.Instrument).Include(a => a.Answers).AsSplitQuery();

    public Task<List<AssessmentHistoryEntry>> HistoryAsync(string userId) =>
        db.AssessmentAttempts.AsNoTracking().Where(a => a.UserId == userId)
            .OrderByDescending(a => a.UpdatedAt).ThenByDescending(a => a.Id)
            .Select(a => new AssessmentHistoryEntry(a.Id, a.InstrumentVersion, a.UpdatedAt,
                a.SubmittedAt != null, a.SupersededAt != null)).ToListAsync();

    public async Task<AssessmentPage?> LoadAsync(string userId, Guid? id = null, bool readOnly = false)
    {
        var query = Owned(userId);
        if (readOnly) query = query.AsNoTracking();
        var attempt = id.HasValue
            ? await query.SingleOrDefaultAsync(a => a.Id == id)
            : await query.Where(a => a.SupersededAt == null)
                .OrderBy(a => a.SubmittedAt != null).ThenByDescending(a => a.SubmittedAt)
                .FirstOrDefaultAsync();
        return attempt == null ? null : new AssessmentPage(attempt);
    }

    public async Task<AssessmentPage> StartAsync(string userId)
    {
        var draft = await Owned(userId).SingleOrDefaultAsync(a => a.SubmittedAt == null && a.SupersededAt == null);
        if (draft != null) return new(draft);
        return await CreateAsync(userId);
    }

    public async Task<AssessmentPage?> ReplaceAsync(string userId, Guid id, int revision, bool retake)
    {
        var previous = await Owned(userId).SingleOrDefaultAsync(a => a.Id == id);
        if (previous == null || previous.SupersededAt != null || previous.Revision != revision ||
            previous.SubmittedAt.HasValue != retake)
            return null;

        // Release the unique active-draft slot before inserting its replacement.
        // Both saves share a transaction so a failed insert restores the original draft.
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync() : null;
        if (!retake)
        {
            previous.SupersededAt = previous.UpdatedAt = clock.GetUtcNow();
            previous.Revision++;
            await db.SaveChangesAsync();
        }
        else if (await db.AssessmentAttempts.AnyAsync(a => a.UserId == userId &&
                     a.SubmittedAt == null && a.SupersededAt == null))
        {
            return null;
        }

        var replacement = await CreateAsync(userId);
        if (transaction != null) await transaction.CommitAsync();
        return replacement;
    }

    private async Task<AssessmentPage> CreateAsync(string userId)
    {
        var now = clock.GetUtcNow();
        var instrument = await db.AssessmentInstruments.FindAsync(Version);
        if (instrument == null)
        {
            var items = Styles.SelectMany(group => group.Prompts.Select((prompt, i) =>
                new AssessmentItem($"{group.Dimension}:{i}", group.Dimension, prompt, null, false)))
                .Concat(GeneralSkillsPilot.CreateItems());
            instrument = new() { Version = Version, Definition = JsonSerializer.Serialize(items), CreatedAt = now };
        }

        var attempt = new AssessmentAttempt
        {
            UserId = userId, Instrument = instrument, CreatedAt = now, UpdatedAt = now
        };
        db.AssessmentAttempts.Add(attempt);
        await db.SaveChangesAsync();
        return new(attempt);
    }

    public async Task<bool> MoveAsync(string userId, Guid id, int revision, string action, string? response, int target = 0)
    {
        var page = await LoadAsync(userId, id);
        if (page == null || page.Attempt.SubmittedAt != null || page.Attempt.SupersededAt != null ||
            page.Attempt.Revision != revision)
            return false;

        var attempt = page.Attempt;
        var item = page.Current;
        if (action == "previous") response = null;
        if (item != null && response != null)
        {
            if (!AssessmentPage.Options(item).Contains(response))
                return false;
        }

        int next;
        switch (action)
        {
            case "previous" when page.Position > 0:
                next = page.Position - 1;
                break;
            case "next" when page.Position < page.Review && (item == null || response != null):
                next = page.Position + 1;
                break;
            case "save" when item != null && response != null:
                next = page.Position;
                break;
            case "edit" when page.Position == page.Review && target >= 1 && target < page.Review:
                next = target;
                break;
            case "review" when item != null && response != null:
                next = page.Review;
                break;
            case "submit" when page.Position == page.Review && page.Items.All(i => AssessmentPage.Options(i).Contains(page.Response(i))):
                next = page.Review;
                attempt.SubmittedAt = clock.GetUtcNow();
                foreach (var group in page.Items.Where(i => !i.Skill).GroupBy(i => i.Dimension))
                    attempt.Scores.Add(new AssessmentScore
                    {
                        AttemptId = attempt.Id,
                        Dimension = group.Key,
                        Value = group.Average(i => decimal.Parse(page.Response(i)!))
                    });
                foreach (var skill in page.Items.Where(i => i.Skill))
                    attempt.Scores.Add(new AssessmentScore
                    {
                        AttemptId = attempt.Id,
                        Dimension = skill.Key,
                        Value = int.TryParse(page.Response(skill), out var level) ? level : null
                    });
                break;
            default:
                return false;
        }

        if (item != null && response != null)
        {
            var answer = attempt.Answers.SingleOrDefault(a => a.ItemKey == item.Key);
            if (answer == null)
                attempt.Answers.Add(new AssessmentAnswer { AttemptId = attempt.Id, ItemKey = item.Key, Response = response });
            else
                answer.Response = response;
        }
        attempt.Position = next;
        attempt.UpdatedAt = clock.GetUtcNow();
        attempt.Revision++;
        await db.SaveChangesAsync();
        return true;
    }
}
