using System.ComponentModel.DataAnnotations;

namespace SmartCareer.Web.Models;

public sealed class AssessmentInstrument
{
    [Key, MaxLength(64)]
    public string Version { get; set; } = "";
    public string Definition { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class AssessmentAttempt
{
    public Guid Id { get; set; }
    public string UserId { get; set; } = "";
    public ApplicationUser User { get; set; } = null!;
    public string InstrumentVersion { get; set; } = "";
    public bool IsInterest { get; set; }
    // Only the interest attempt owns the active slot. Historical attempts are unlinked.
    public Guid? JourneyId { get; set; }
    public bool IsJourneyActive { get; set; }
    public AssessmentInstrument Instrument { get; set; } = null!;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }
    public DateTimeOffset? SupersededAt { get; set; }
    public int Position { get; set; }
    [ConcurrencyCheck]
    public int Revision { get; set; }
    public List<AssessmentAnswer> Answers { get; set; } = [];
    public List<AssessmentScore> Scores { get; set; } = [];
}

public sealed class AssessmentAnswer
{
    public Guid AttemptId { get; set; }
    [MaxLength(80)]
    public string ItemKey { get; set; } = "";
    [MaxLength(20)]
    public string Response { get; set; } = "";
}

public sealed class AssessmentScore
{
    public Guid AttemptId { get; set; }
    [MaxLength(80)]
    public string Dimension { get; set; } = "";
    public decimal? Value { get; set; }
}
