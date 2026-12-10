namespace MindCare.Api.Models;

// =====================================================================
//  Portal za psihoterapeute - redovi iz baze i DTO-ovi
// =====================================================================

public static class Genders
{
    public static readonly string[] All = { "male", "female", "other" };
}

public class PatientRow
{
    public int Id { get; set; }
    public int TherapistId { get; set; }
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Email { get; set; } = "";
    public string? Phone { get; set; }
    public DateTime DateOfBirth { get; set; }
    public string? Gender { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class GuardianRow
{
    public int PatientId { get; set; }
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Phone { get; set; } = "";
}

public class TherapySessionRow
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public int TherapistId { get; set; }
    public string Topic { get; set; } = "";
    public string NoteTemplate { get; set; } = "";
    public int PlannedDurationMin { get; set; }
    public string Status { get; set; } = "";
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public string? AiSummary { get; set; }
    public int? AiMoodScore { get; set; }
    public string? AiRiskLevel { get; set; }
}

public class SessionCellRow
{
    public long Id { get; set; }
    public int TherapySessionId { get; set; }
    public string CellType { get; set; } = "";
    public int Position { get; set; }
    public long? AnchorCellId { get; set; }
    public string? SectionKey { get; set; }
    public string? Title { get; set; }
    public string Content { get; set; } = "";
    public string? Speaker { get; set; }
    public int? OffsetSeconds { get; set; }
    public string? MoodLabel { get; set; }
    public int? MoodScore { get; set; }
    public string[]? Emotions { get; set; }
    public string? RiskLevel { get; set; }
    public string? ModelName { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class AiCommentRow
{
    public long Id { get; set; }
    public int ChatSessionId { get; set; }
    public int TherapistId { get; set; }
    public long? MessageId { get; set; }
    public long? InsightId { get; set; }
    public string Content { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

// ---------------------------------------------------------------------
// Zahtevi
// ---------------------------------------------------------------------
public record TherapistLoginRequest(string Email, string Password);

public record GuardianInput(string? FirstName, string? LastName, string? Phone);

public record CreatePatientRequest(
    string? Email, string? FirstName, string? LastName, string? Phone,
    DateTime? DateOfBirth, string? Gender, GuardianInput? Guardian,
    string? Password = null, string? ConfirmPassword = null);

public record StartSessionRequest(int PatientId, string? Topic, string? NoteTemplate, int PlannedDurationMin);

public record TranscriptRequest(string? Speaker, string? Content, int? OffsetSeconds);

public record SectionUpdate(long Id, string? Content);

/// <summary>Novi komentar. ClientKey je privremeni ključ sa frontenda (vraća se uz novi id).</summary>
public record CommentCreate(string ClientKey, string? Anchor, string? Content);

public record CommentUpdate(long Id, string? Content);

/// <summary>
/// Izmene notebook-a koje se čuvaju odjednom (dugme "Sačuvaj" ili automatsko čuvanje tokom sesije).
/// Anchor: "c:{id}" ćelija sesije uživo, "m:{id}" poruka AI chata, "i:{id}" AI zaključak.
/// </summary>
public record NotebookChanges(
    SectionUpdate[]? Sections,
    CommentCreate[]? Create,
    CommentUpdate[]? Update,
    long[]? Delete);

// ---------------------------------------------------------------------
// Odgovori
// ---------------------------------------------------------------------
public record TherapistMeDto(int Id, string Email, string FullName, string? CompanyName, string? CompanyPib,
    string? CompanyRegistrationNo);

public record TherapistAuthResponse(string Token, TherapistMeDto User);

public class PatientListItem
{
    public int Id { get; set; }
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Email { get; set; } = "";
    public DateTime DateOfBirth { get; set; }
    public string? Gender { get; set; }
    public int SessionCount { get; set; }
    public DateTime? LastSessionAt { get; set; }
}

public record PagedResult<T>(IEnumerable<T> Items, int Total, int Page, int PageSize);

public record GuardianDto(string FirstName, string LastName, string Phone);

public record PatientDto(int Id, string FirstName, string LastName, string Email, string? Phone,
    DateTime DateOfBirth, string? Gender, int Age, bool IsMinor, GuardianDto? Guardian,
    bool HasAppAccount, DateTime CreatedAt);

/// <summary>Jedna vrsta u listi sesija kartona (uživo ili AI chat).</summary>
public record SessionListItem(string Kind, int Id, string Title, string NoteTemplate, string Status,
    DateTime StartedAt, DateTime? EndedAt, int? DurationMinutes, int? PlannedDurationMin,
    int? AiMoodScore, string? AiRiskLevel);

public record CommentSaveResult(string ClientKey, long Id);

public record TrendPoint(DateTime Date, string Kind, int SessionId, int MoodScore, string? RiskLevel);

public record TrendParameter(string Key, string Name, string Description, bool Available);

public record VoiceTrendPoint(DateTime Date, int SessionId, double? PitchMedianHz, double? PitchRangeHz,
    double? RmsDbfs, double? SpeechActivityPercent, double PauseCountPerMinute,
    double PauseDurationPercent, int SegmentCount);

public record TrendsDto(IEnumerable<TrendParameter> Parameters, IEnumerable<TrendPoint> Mood,
    IDictionary<string, int> Emotions, IDictionary<string, int> Risk, IEnumerable<VoiceTrendPoint> Voice);
