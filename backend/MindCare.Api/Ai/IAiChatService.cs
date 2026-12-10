namespace MindCare.Api.Ai;

/// <summary>Jedna poruka iz istorije razgovora koja se šalje AI modelu.</summary>
public record AiChatMessage(string Role, string Content); // Role: "user" | "assistant"

/// <summary>Sažet kontekst pacijentovih poruka iz ranijih AI-chat sesija.</summary>
public record AiPreviousSession(IReadOnlyList<string> RecentUserMessages);

/// <summary>Kontekst koji AI dobija za generisanje odgovora / analize.</summary>
public record AiChatContext(string UserFirstName, IReadOnlyList<AiChatMessage> History,
    IReadOnlyList<AiPreviousSession>? PreviousSessions = null);

/// <summary>Mišljenje AI modela o jednoj poruci korisnika (upisuje se u tabelu ai_insights).</summary>
public record AiMessageAnalysis(
    string MoodLabel,          // npr. "anksiozno"
    int MoodScore,             // 1 (veoma loše) - 10 (odlično)
    string[] Emotions,
    string RiskLevel,          // low | medium | high
    string Observation,        // tekst za psihoterapeuta
    string[] SuggestedTips);

/// <summary>Zbirni zaključak za celu sesiju (kolone ai_* u chat_sessions).</summary>
public record AiSessionSummary(string Summary, int MoodScore, string RiskLevel);

/// <summary>
/// UGOVOR ZA AI MODEL.
/// Trenutno je registrovan <see cref="PlaceholderAiChatService"/>.
/// Za pravi model (OpenAI, Claude, lokalni LLM...) napravite novu klasu koja implementira
/// ovaj interfejs i registrujte je u Program.cs umesto placeholder-a.
/// </summary>
public interface IAiChatService
{
    /// <summary>Naziv modela - upisuje se uz svaki zaključak (ai_insights.model_name).</summary>
    string ModelName { get; }

    /// <summary>Prva poruka bota kada se otvori nova sesija.</summary>
    Task<string> GetGreetingAsync(string userFirstName, CancellationToken ct = default);

    /// <summary>Odgovor bota na poslednju poruku korisnika (History sadrži i nju).</summary>
    Task<string> GetReplyAsync(AiChatContext context, CancellationToken ct = default);

    /// <summary>Pozadinska analiza poslednje poruke korisnika - vidljiva samo psihoterapeutu.</summary>
    Task<AiMessageAnalysis> AnalyzeMessageAsync(AiChatContext context, CancellationToken ct = default);

    /// <summary>Zbirni zaključak na osnovu svih analiza u sesiji.</summary>
    Task<AiSessionSummary> SummarizeSessionAsync(AiChatContext context, IReadOnlyList<AiMessageAnalysis> analyses,
        CancellationToken ct = default);
}
