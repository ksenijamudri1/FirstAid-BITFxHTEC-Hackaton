using Dapper;
using MindCare.Api.Ai;
using MindCare.Api.Data;
using MindCare.Api.Models;
using MindCare.Api.Services;
using Npgsql;

namespace MindCare.Api.Endpoints;

/// <summary>Chat sesije klijenta sa AI botom.</summary>
public static class SessionEndpoints
{
    private const string SessionSelect =
        """
        SELECT s.*, (SELECT COUNT(*) FROM chat_messages m WHERE m.session_id = s.id)::int AS message_count
        FROM chat_sessions s
        """;

    public static void MapSessionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/sessions").RequireAuthorization(p => p.RequireRole(Roles.Client));

        group.MapGet("/", ListSessions);
        group.MapPost("/", StartSession);
        group.MapGet("/{id:int}", GetSession);
        group.MapPost("/{id:int}/messages", SendMessage);
        group.MapPost("/{id:int}/end", EndSession);
    }

    // GET /api/sessions  - "View check-in summary": spisak prethodnih sesija
    private static async Task<IResult> ListSessions(HttpContext http, Db db)
    {
        await using var conn = await db.OpenAsync();
        var rows = await conn.QueryAsync<SessionRow>(
            SessionSelect + " WHERE s.client_id = @uid ORDER BY s.last_message_at DESC",
            new { uid = http.User.UserId() });
        return Results.Ok(rows.Select(ToClientDto));
    }

    // POST /api/sessions  - "Započni sesiju": nova sesija + pozdravna poruka bota
    private static async Task<IResult> StartSession(HttpContext http, Db db, IAiChatService ai)
    {
        var uid = http.User.UserId();
        await using var conn = await db.OpenAsync();

        var fullName = await conn.ExecuteScalarAsync<string>("SELECT full_name FROM users WHERE id = @uid", new { uid });
        var greeting = await ai.GetGreetingAsync(FirstName(fullName));

        await using var tx = await conn.BeginTransactionAsync();
        var sessionId = await conn.ExecuteScalarAsync<int>(
            "INSERT INTO chat_sessions (client_id) VALUES (@uid) RETURNING id", new { uid }, tx);
        await conn.ExecuteAsync(
            "INSERT INTO chat_messages (session_id, sender, content) VALUES (@sessionId, 'assistant', @greeting)",
            new { sessionId, greeting }, tx);
        await tx.CommitAsync();

        return Results.Ok(await LoadDetail(conn, sessionId, uid));
    }

    // GET /api/sessions/{id}  - otvaranje postojeće sesije
    private static async Task<IResult> GetSession(int id, HttpContext http, Db db)
    {
        await using var conn = await db.OpenAsync();
        var detail = await LoadDetail(conn, id, http.User.UserId());
        return detail is null ? Results.NotFound() : Results.Ok(detail);
    }

    // POST /api/sessions/{id}/messages  - poruka korisnika -> odgovor bota + pozadinska AI analiza
    private static async Task<IResult> SendMessage(int id, SendMessageRequest req, HttpContext http, Db db,
        IAiChatService ai, ILogger<Program> logger, CancellationToken ct)
    {
        var uid = http.User.UserId();
        var content = req.Content?.Trim() ?? "";
        if (content.Length == 0) return Results.ValidationProblem(new Dictionary<string, string[]>
            { ["content"] = new[] { "The message cannot be empty." } });
        if (content.Length > 4000) content = content[..4000];
        var inputType = req.InputType == "voice" ? "voice" : "text";

        await using var conn = await db.OpenAsync(ct);
        var session = await conn.QuerySingleOrDefaultAsync<SessionRow>(
            SessionSelect + " WHERE s.id = @id AND s.client_id = @uid", new { id, uid });
        if (session is null) return Results.NotFound();

        // 1) Sačuvaj poruku korisnika
        var userMsg = await conn.QuerySingleAsync<MessageRow>(
            """
            INSERT INTO chat_messages (session_id, sender, content, input_type)
            VALUES (@id, 'user', @content, @inputType) RETURNING *
            """, new { id, content, inputType });

        // Naslov sesije = početak prve poruke korisnika (kao u Claude-u)
        if (session.Title is "New session" or "Nova sesija")
        {
            var title = content.Length > 60 ? content[..57].TrimEnd() + "..." : content;
            await conn.ExecuteAsync("UPDATE chat_sessions SET title = @title WHERE id = @id", new { title, id });
        }

        // 2) Kontekst trenutne sesije i ograničen istorijski kontekst samo iz AI-chat sesija istog pacijenta.
        var history = (await conn.QueryAsync<MessageRow>(
                "SELECT * FROM chat_messages WHERE session_id = @id ORDER BY created_at, id", new { id }))
            .Select(m => new AiChatMessage(m.Sender, m.Content)).ToList();
        var previousSessions = (await conn.QueryAsync<PreviousAiSessionRow>(
            """
            SELECT COALESCE((
                       SELECT array_agg(recent.content ORDER BY recent.created_at, recent.id)
                       FROM (
                           SELECT m.id, m.created_at, LEFT(m.content, 500) AS content
                           FROM chat_messages m
                           WHERE m.session_id = s.id AND m.sender = 'user'
                           ORDER BY m.created_at DESC, m.id DESC
                           LIMIT 4
                       ) recent
                   ), ARRAY[]::text[]) AS recent_user_messages
            FROM chat_sessions s
            WHERE s.client_id = @uid AND s.id <> @id AND s.started_at < @startedAt
              AND EXISTS (SELECT 1 FROM chat_messages m WHERE m.session_id = s.id AND m.sender = 'user')
            ORDER BY s.last_message_at DESC, s.id DESC
            LIMIT 3
            """, new { uid, id, startedAt = session.StartedAt }))
            .Select(s => new AiPreviousSession(s.RecentUserMessages))
            .ToList();
        var fullName = await conn.ExecuteScalarAsync<string>("SELECT full_name FROM users WHERE id = @uid", new { uid });
        var context = new AiChatContext(FirstName(fullName), history, previousSessions);

        // 3) Odgovor bota
        var reply = await ai.GetReplyAsync(context, ct);
        var botMsg = await conn.QuerySingleAsync<MessageRow>(
            """
            INSERT INTO chat_messages (session_id, sender, content) VALUES (@id, 'assistant', @reply) RETURNING *
            """, new { id, reply });

        await conn.ExecuteAsync(
            "UPDATE chat_sessions SET last_message_at = NOW(), ended_at = NULL WHERE id = @id", new { id });

        // 4) Pozadinska analiza - greška u analizi ne sme da sruši chat
        try
        {
            await AnalyzeAsync(conn, ai, context, id, userMsg.Id, ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "AI analysis failed for session {SessionId}", id);
        }

        return Results.Ok(new SendMessageResponse(MessageDto.From(userMsg), MessageDto.From(botMsg)));
    }

    // POST /api/sessions/{id}/end  - korisnik napušta chat (strelica nazad)
    private static async Task<IResult> EndSession(int id, HttpContext http, Db db)
    {
        await using var conn = await db.OpenAsync();
        var n = await conn.ExecuteAsync(
            "UPDATE chat_sessions SET ended_at = NOW() WHERE id = @id AND client_id = @uid",
            new { id, uid = http.User.UserId() });
        return n == 0 ? Results.NotFound() : Results.NoContent();
    }

    // ------------------------------------------------------------------

    private static async Task AnalyzeAsync(NpgsqlConnection conn, IAiChatService ai, AiChatContext context,
        int sessionId, long messageId, CancellationToken ct)
    {
        var analysis = await ai.AnalyzeMessageAsync(context, ct);

        await conn.ExecuteAsync(
            """
            INSERT INTO ai_insights (session_id, message_id, mood_label, mood_score, emotions, risk_level,
                                     observation, suggested_tips, model_name)
            VALUES (@sessionId, @messageId, @MoodLabel, @MoodScore, @Emotions, @RiskLevel,
                    @Observation, @SuggestedTips, @model)
            """,
            new
            {
                sessionId, messageId, analysis.MoodLabel, MoodScore = (short)Math.Clamp(analysis.MoodScore, 1, 10),
                analysis.Emotions, analysis.RiskLevel, analysis.Observation, analysis.SuggestedTips,
                model = ai.ModelName
            });

        var all = (await conn.QueryAsync<InsightRow>(
                "SELECT * FROM ai_insights WHERE session_id = @sessionId ORDER BY created_at, id", new { sessionId }))
            .Select(i => new AiMessageAnalysis(i.MoodLabel, i.MoodScore, i.Emotions, i.RiskLevel, i.Observation,
                i.SuggestedTips))
            .ToList();

        var summary = await ai.SummarizeSessionAsync(context, all, ct);
        await conn.ExecuteAsync(
            """
            UPDATE chat_sessions
            SET ai_summary = @Summary, ai_mood_score = @score, ai_risk_level = @RiskLevel, ai_updated_at = NOW()
            WHERE id = @sessionId
            """,
            new { summary.Summary, score = (short)Math.Clamp(summary.MoodScore, 1, 10), summary.RiskLevel, sessionId });
    }

    private static async Task<ClientSessionDetailDto?> LoadDetail(NpgsqlConnection conn, int sessionId, int uid)
    {
        var session = await conn.QuerySingleOrDefaultAsync<SessionRow>(
            SessionSelect + " WHERE s.id = @sessionId AND s.client_id = @uid", new { sessionId, uid });
        if (session is null) return null;

        var messages = await conn.QueryAsync<MessageRow>(
            "SELECT * FROM chat_messages WHERE session_id = @sessionId ORDER BY created_at, id", new { sessionId });
        return new ClientSessionDetailDto(ToClientDto(session), messages.Select(MessageDto.From));
    }

    private static ClientSessionDto ToClientDto(SessionRow s) =>
        new(s.Id, s.Title, s.StartedAt, s.LastMessageAt, s.EndedAt, s.MessageCount);

    private static string FirstName(string? fullName) =>
        (fullName ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";

    private sealed class PreviousAiSessionRow
    {
        public string Title { get; set; } = "";
        public string[] RecentUserMessages { get; set; } = Array.Empty<string>();
    }
}
