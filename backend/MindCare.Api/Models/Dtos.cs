namespace MindCare.Api.Models;

// ---------------------------------------------------------------------
// Uloge
// ---------------------------------------------------------------------
public static class Roles
{
    public const string Client = "client";
    public const string Psychotherapist = "psychotherapist";

    public static bool IsValid(string? role) => role is Client or Psychotherapist;
}

// ---------------------------------------------------------------------
// Redovi iz baze (Dapper mapira snake_case -> PascalCase)
// ---------------------------------------------------------------------
public class UserRow
{
    public int Id { get; set; }
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string FullName { get; set; } = "";
    public DateTime? DateOfBirth { get; set; } // NULL za psihoterapeute
    public string Role { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public class SessionRow
{
    public int Id { get; set; }
    public int ClientId { get; set; }
    public string Title { get; set; } = "";
    public DateTime StartedAt { get; set; }
    public DateTime LastMessageAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public string? AiSummary { get; set; }
    public int? AiMoodScore { get; set; }
    public string? AiRiskLevel { get; set; }
    public DateTime? AiUpdatedAt { get; set; }
    public int MessageCount { get; set; }
}

public class MessageRow
{
    public long Id { get; set; }
    public int SessionId { get; set; }
    public string Sender { get; set; } = "";
    public string Content { get; set; } = "";
    public string InputType { get; set; } = "text";
    public DateTime CreatedAt { get; set; }
}

public class InsightRow
{
    public long Id { get; set; }
    public int SessionId { get; set; }
    public long? MessageId { get; set; }
    public string MoodLabel { get; set; } = "";
    public int MoodScore { get; set; }
    public string[] Emotions { get; set; } = Array.Empty<string>();
    public string RiskLevel { get; set; } = "low";
    public string Observation { get; set; } = "";
    public string[] SuggestedTips { get; set; } = Array.Empty<string>();
    public string ModelName { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

// ---------------------------------------------------------------------
// Zahtevi / odgovori API-ja
// ---------------------------------------------------------------------
public record RegisterRequest(
    string Email,
    string Password,
    string ConfirmPassword,
    string FullName,
    DateTime? DateOfBirth,
    string Role);

public record LoginRequest(string Email, string Password, string? Role = null);

public record UserDto(int Id, string Email, string FullName, DateTime? DateOfBirth, string Role)
{
    public static UserDto From(UserRow u) => new(u.Id, u.Email, u.FullName, u.DateOfBirth, u.Role);
}

public record AuthResponse(string Token, UserDto User);

public record SendMessageRequest(string Content, string? InputType);

/// <summary>Sesija kako je vidi klijent (bez AI zaključaka).</summary>
public record ClientSessionDto(int Id, string Title, DateTime StartedAt, DateTime LastMessageAt, DateTime? EndedAt, int MessageCount);

public record MessageDto(long Id, string Sender, string Content, string InputType, DateTime CreatedAt)
{
    public static MessageDto From(MessageRow m) => new(m.Id, m.Sender, m.Content, m.InputType, m.CreatedAt);
}

public record ClientSessionDetailDto(ClientSessionDto Session, IEnumerable<MessageDto> Messages);

public record SendMessageResponse(MessageDto UserMessage, MessageDto AssistantMessage);

// --- AI zaključak (koristi ga portal za psihoterapeute) ---
public record InsightDto(long Id, long? MessageId, string MoodLabel, int MoodScore, string[] Emotions,
    string RiskLevel, string Observation, string[] SuggestedTips, string ModelName, DateTime CreatedAt)
{
    public static InsightDto From(InsightRow i) => new(i.Id, i.MessageId, i.MoodLabel, i.MoodScore, i.Emotions,
        i.RiskLevel, i.Observation, i.SuggestedTips, i.ModelName, i.CreatedAt);
}
