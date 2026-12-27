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

public record AssessmentHistoryEntry(Guid Id, string Version, DateTimeOffset UpdatedAt, bool Submitted, bool Superseded,
    Guid? JourneyId = null);

public sealed class AssessmentPage(AssessmentAttempt attempt)
{
    public AssessmentAttempt Attempt { get; } = attempt;
    public string? PendingResponse { get; set; }
    public AssessmentItem[] Items { get; } = ReadItems(attempt.Instrument);

    private static AssessmentItem[] ReadItems(AssessmentInstrument instrument)
    {
        if (instrument.Version == MiniIpPilot.Version) return MiniIpPilot.Read(instrument);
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
    // The shared v2 attempt uses two extra positions for the section boundary.
    public int StylesReview => Review + 1;
    public int SkillsIntro => Review + 2;
    public bool StylesConfirmed => !Attempt.IsInterest && Attempt.Scores.Count != 0;
    public bool CompleteAnswers(IEnumerable<AssessmentItem> items) =>
        items.All(item => Options(item).Contains(Response(item)));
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
        { Scale: not null } => item.Scale.Options.Select(o => o.Value).ToArray(),
        { Skill: false } => ["1", "2", "3", "4", "5"],
        { SkillDescriptions: null } => ["1", "2", "3", "4", "5", "Not Learned Yet", "Not Sure"],
        _ => ["0", "1", "2", "3", "4", "5", "6", "7", "Not Sure"]
    };

    public static string Label(AssessmentItem item, string value)
    {
        if (item.Scale != null)
        {
            var choice = item.Scale.Options.Single(o => o.Value == value);
            if (item.Scale.Name == MiniIpPilot.ScaleName) return choice.Guidance;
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

    private IQueryable<AssessmentAttempt> Owned(string userId, bool interest) =>
        db.AssessmentAttempts.Where(a => a.UserId == userId && a.IsInterest == interest)
            .Include(a => a.Instrument).Include(a => a.Answers).Include(a => a.Scores).AsSplitQuery();

    public Task<List<AssessmentHistoryEntry>> HistoryAsync(string userId, bool interest = false) =>
        db.AssessmentAttempts.AsNoTracking().Where(a => a.UserId == userId && a.IsInterest == interest)
            .OrderByDescending(a => a.UpdatedAt).ThenByDescending(a => a.Id)
            .Select(a => new AssessmentHistoryEntry(a.Id, a.InstrumentVersion, a.UpdatedAt,
                a.SubmittedAt != null, a.SupersededAt != null, a.JourneyId)).ToListAsync();

    public async Task<AssessmentPage?> LoadAsync(string userId, Guid? id = null, bool readOnly = false, bool interest = false)
    {
        var query = Owned(userId, interest);
        if (readOnly) query = query.AsNoTracking();
        var attempt = id.HasValue
            ? await query.SingleOrDefaultAsync(a => a.Id == id)
            : await query.Where(a => a.SupersededAt == null)
                .OrderBy(a => a.SubmittedAt != null).ThenByDescending(a => a.SubmittedAt)
                .FirstOrDefaultAsync();
        if (attempt != null && interest && (attempt.InstrumentVersion != MiniIpPilot.Version ||
            attempt.Instrument.Version != MiniIpPilot.Version || attempt.Position is < 1 or > 31))
            throw new InvalidDataException("Unexpected interest instrument.");
        return attempt == null ? null : new AssessmentPage(attempt);
    }

    public async Task<AssessmentJourney> JourneyAsync(string userId, Guid? journeyId = null)
    {
        var root = await Owned(userId, true).AsNoTracking()
            .SingleOrDefaultAsync(a => a.JourneyId != null &&
                (journeyId == null ? a.IsJourneyActive : a.JourneyId == journeyId));
        if (root == null) return new(null, null);
        var supplement = await Owned(userId, false).AsNoTracking()
            .SingleOrDefaultAsync(a => a.JourneyId == root.JourneyId);
        return ReadJourney(root, supplement);
    }

    private static AssessmentJourney ReadJourney(AssessmentAttempt root, AssessmentAttempt? supplement)
    {
        if (root.InstrumentVersion != MiniIpPilot.Version || root.SupersededAt != null ||
            root.Id != root.JourneyId || (root.SubmittedAt != null) != (supplement != null) ||
            supplement != null && (supplement.InstrumentVersion != Version || supplement.SupersededAt != null))
            throw new InvalidDataException("Invalid assessment journey.");
        var journey = new AssessmentJourney(new(root), supplement == null ? null : new(supplement));
        if (journey.Complete == root.IsJourneyActive || journey.Current == null ||
            journey.Current.ReadOnly != journey.Complete)
            throw new InvalidDataException("Inconsistent assessment status.");
        return journey;
    }

    public async Task<SubmittedAssessment?> LatestSubmissionAsync(string userId)
    {
        var interest = await Owned(userId, true).AsNoTracking()
            .Where(a => a.JourneyId != null && !a.IsJourneyActive && a.SubmittedAt != null &&
                a.SupersededAt == null && a.InstrumentVersion == MiniIpPilot.Version)
            .OrderByDescending(a => a.SubmittedAt).ThenByDescending(a => a.Id).FirstOrDefaultAsync();
        return interest == null ? null : (await JourneyAsync(userId, interest.JourneyId)).Submission;
    }

    internal async Task<AssessmentPage?> LatestSupplementAsync(string userId, Guid? journeyId = null)
    {
        var latest = await Owned(userId, false).AsNoTracking()
            .Where(a => a.SubmittedAt != null && a.SupersededAt == null && a.JourneyId == journeyId)
            .OrderByDescending(a => a.SubmittedAt).ThenByDescending(a => a.Id).FirstOrDefaultAsync();
        return latest == null ? null : new AssessmentPage(latest);
    }

    public async Task<AssessmentPage> StartAsync(string userId, bool interest = false, bool beginStyles = false)
    {
        var draft = await Owned(userId, interest).SingleOrDefaultAsync(a => a.JourneyId == null && a.SubmittedAt == null && a.SupersededAt == null);
        if (draft != null) return new(draft);
        return await CreateAsync(userId, interest, beginStyles);
    }

    public async Task<AssessmentPage?> ReplaceAsync(string userId, Guid id, int revision, bool retake, bool interest = false)
    {
        var previous = await Owned(userId, interest).SingleOrDefaultAsync(a => a.Id == id);
        if (previous == null || previous.JourneyId != null || previous.SupersededAt != null || previous.Revision != revision ||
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
        else if (await db.AssessmentAttempts.AnyAsync(a => a.UserId == userId && a.IsInterest == interest &&
                     a.SubmittedAt == null && a.SupersededAt == null))
        {
            return null;
        }

        var replacement = await CreateAsync(userId, interest);
        if (transaction != null) await transaction.CommitAsync();
        return replacement;
    }

    private async Task<AssessmentPage> CreateAsync(string userId, bool interest, bool beginStyles = false)
    {
        var attempt = await BuildAttemptAsync(userId, interest, beginStyles);
        await db.SaveChangesAsync();
        return new(attempt);
    }

    private async Task<AssessmentAttempt> BuildAttemptAsync(string userId, bool interest, bool beginStyles = false)
    {
        var now = clock.GetUtcNow();
        var version = interest ? MiniIpPilot.Version : Version;
        var instrument = await db.AssessmentInstruments.FindAsync(version);
        if (instrument == null)
        {
            var definition = interest ? MiniIpPilot.Definition : JsonSerializer.Serialize(
                Styles.SelectMany(group => group.Prompts.Select((prompt, i) =>
                    new AssessmentItem($"{group.Dimension}:{i}", group.Dimension, prompt, null, false)))
                .Concat(GeneralSkillsPilot.CreateItems()));
            instrument = new() { Version = version, Definition = definition, CreatedAt = now };
        }
        if (interest) MiniIpPilot.Read(instrument);

        var attempt = new AssessmentAttempt
        {
            UserId = userId, Instrument = instrument, CreatedAt = now, UpdatedAt = now,
            IsInterest = interest, Position = interest || beginStyles ? 1 : 0
        };
        db.AssessmentAttempts.Add(attempt);
        return attempt;
    }

    public async Task<Guid> StartJourneyAsync(string owner)
    {
        var active = await db.AssessmentAttempts.AsNoTracking()
            .SingleOrDefaultAsync(a => a.UserId == owner && a.IsJourneyActive);
        if (active != null) return active.JourneyId!.Value;
        // Existing v2 definitions are immutable. Reject a mismatched snapshot rather than
        // starting a journey that could later present the wrong proficiency scale.
        var existing = await db.AssessmentInstruments.FindAsync(Version);
        if (existing != null)
        {
            var page = new AssessmentPage(new AssessmentAttempt { Instrument = existing });
            var approved = GeneralSkillsPilot.CreateItems();
            if (page.StyleCount != 18 || page.SkillCount != 15 ||
                JsonSerializer.Serialize(page.Items.Skip(18)) != JsonSerializer.Serialize(approved))
                throw new InvalidDataException("The saved General Skills instrument differs from the approved v2 version.");
        }
        var root = await BuildAttemptAsync(owner, true);
        root.JourneyId = root.Id;
        root.IsJourneyActive = true;
        await db.SaveChangesAsync();
        return root.Id;
    }

    public async Task<Guid?> DiscardJourneyAsync(string owner, Guid id, int revision, bool restart, Guid? attemptId = null)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync() : null;
        var root = await Owned(owner, true).SingleOrDefaultAsync(a => a.IsJourneyActive && a.JourneyId == id);
        if (root == null) return null;
        var supplement = await Owned(owner, false).SingleOrDefaultAsync(a => a.JourneyId == id);
        var journey = ReadJourney(root, supplement);
        if (journey.Current!.Attempt.Revision != revision ||
            attemptId.HasValue && journey.Current.Attempt.Id != attemptId) return null;
        foreach (var attempt in new[] { root, supplement }.OfType<AssessmentAttempt>())
        {
            db.RemoveRange(attempt.Answers);
            db.RemoveRange(attempt.Scores);
            db.Remove(attempt);
        }
        if (restart && transaction != null) await db.SaveChangesAsync();
        var fresh = restart ? await BuildAttemptAsync(owner, true) : null;
        if (fresh != null)
        {
            fresh.JourneyId = fresh.Id;
            fresh.IsJourneyActive = true;
        }
        await db.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
        return fresh?.Id ?? id;
    }

    public async Task<bool> MoveAsync(string userId, Guid id, int revision, string action, string? response,
        int target = 0, bool interest = false, bool unified = false)
    {
        var page = await LoadAsync(userId, id, interest: interest);
        if (page == null || page.Attempt.SubmittedAt != null || page.Attempt.SupersededAt != null ||
            page.Attempt.Revision != revision)
            return false;

        var attempt = page.Attempt;
        if (attempt.JourneyId != null && !unified) return false;
        if (attempt.JourneyId != null && interest && !attempt.IsJourneyActive) return false;
        var item = page.Current;
        var sectional = unified && !interest && attempt.InstrumentVersion == Version;
        var styles = page.Items.Take(page.StyleCount);
        var skills = page.Items.Skip(page.StyleCount);
        if (sectional && page.StylesConfirmed && !AssessmentJourney.ValidStyles(page)) return false;
        if (sectional && page.StylesConfirmed && item is { Skill: false }) return false;
        if (sectional && !page.StylesConfirmed && item is { Skill: true }) return false;
        if (item == null && response != null) return false;
        if (action == "previous") response = null;
        if (item != null && response != null)
        {
            if (!AssessmentPage.Options(item).Contains(response))
                return false;
        }

        int next;
        switch (action)
        {
            case "confirm-styles" when sectional && page.Position == page.StylesReview &&
                !page.StylesConfirmed && page.CompleteAnswers(styles):
                AddStyleScores(page);
                next = page.SkillsIntro;
                break;
            case "next" when sectional && page.Position == page.SkillsIntro && page.StylesConfirmed:
                next = page.StyleCount + 1;
                break;
            case "previous" when sectional && page.Position == page.StylesReview:
                next = page.StyleCount;
                break;
            case "previous" when sectional && page.Position == page.StyleCount + 1 && page.StylesConfirmed:
                next = page.SkillsIntro;
                break;
            case "previous" when sectional && page.Position == page.SkillsIntro:
                return false;
            case "previous" when page.Position > (interest ? 1 : 0):
                next = page.Position - 1;
                break;
            case "next" when page.Position < page.Review && (item == null || response != null):
                next = page.Position + 1;
                if (sectional && page.Position == page.StyleCount) next = page.StylesReview;
                if (next == page.Review || next == page.StylesReview)
                {
                    var section = next == page.StylesReview ? styles : page.Items.AsEnumerable();
                    if (!page.CompleteAnswers(section.Where(i => i != item))) return false;
                }
                break;
            case "save" when item != null && response != null:
                next = page.Position;
                break;
            case "edit" when sectional && page.Position == page.StylesReview && !page.StylesConfirmed &&
                target >= 1 && target <= page.StyleCount && page.CompleteAnswers(styles):
                next = target;
                break;
            case "edit" when page.Position == page.Review && target >= 1 && target < page.Review &&
                page.CompleteAnswers(page.Items) && (!sectional || page.StylesConfirmed && target > page.StyleCount):
                next = target;
                break;
            case "review" when item != null && response != null:
                var reviewingStyles = sectional && !item.Skill;
                var sectionItems = reviewingStyles ? styles : sectional ? skills : page.Items.AsEnumerable();
                if (!page.CompleteAnswers(sectionItems.Where(i => i != item))) return false;
                next = reviewingStyles ? page.StylesReview : page.Review;
                break;
            case "submit" when page.Position == page.Review && page.Items.All(i => AssessmentPage.Options(i).Contains(page.Response(i))):
                next = page.Review;
                if (interest)
                {
                    if (attempt.Scores.Count != 0 || attempt.Answers.Count != 30) return false;
                    var totals = MiniIpPilot.Score(page.Items, attempt.Answers);
                    foreach (var (dimension, value) in totals)
                        attempt.Scores.Add(new AssessmentScore { AttemptId = attempt.Id, Dimension = dimension, Value = value });
                    attempt.SubmittedAt = clock.GetUtcNow();
                    if (attempt.JourneyId != null)
                    {
                        var supplement = await BuildAttemptAsync(userId, false);
                        supplement.JourneyId = attempt.JourneyId;
                    }
                    break;
                }
                if (sectional && !page.StylesConfirmed) return false;
                if (attempt.JourneyId != null)
                {
                    var root = await Owned(userId, true).SingleOrDefaultAsync(a =>
                        a.JourneyId == attempt.JourneyId && a.IsJourneyActive);
                    if (root == null || !AssessmentJourney.ValidStyles(page) || attempt.Answers.Count != 33) return false;
                    MiniIpPilot.VerifiedTotals(new(root));
                    root.IsJourneyActive = false;
                    root.Revision++;
                    root.UpdatedAt = clock.GetUtcNow();
                }
                if (!page.StylesConfirmed) AddStyleScores(page);
                attempt.SubmittedAt = clock.GetUtcNow();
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

    private static void AddStyleScores(AssessmentPage page)
    {
        foreach (var group in page.Items.Where(i => !i.Skill).GroupBy(i => i.Dimension))
            page.Attempt.Scores.Add(new AssessmentScore
            {
                AttemptId = page.Attempt.Id,
                Dimension = group.Key,
                Value = AssessmentJourney.StyleAverage(page, group)
            });
    }
}
