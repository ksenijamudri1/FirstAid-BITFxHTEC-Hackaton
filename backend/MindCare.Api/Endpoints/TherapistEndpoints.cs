using System.Net.Mail;
using System.Text.RegularExpressions;
using Dapper;
using MindCare.Api.Data;
using MindCare.Api.Models;
using MindCare.Api.Services;
using Npgsql;

namespace MindCare.Api.Endpoints;

/// <summary>
/// Portal za psihoterapeute: prijava, pacijenti (karton), pretraga, lista sesija i trendovi.
/// Terapeut vidi isključivo svoje pacijente (patients.therapist_id).
/// </summary>
public static class TherapistEndpoints
{
    public static void MapTherapistEndpoints(this IEndpointRouteBuilder app)
    {
        // Prijava - samo email i lozinka (registracije nema, nalozi se kreiraju pri kupovini)
        app.MapPost("/api/therapist/auth/login", Login);

        var group = app.MapGroup("/api/therapist").RequireAuthorization(p => p.RequireRole(Roles.Psychotherapist));

        group.MapGet("/me", Me);
        group.MapGet("/note-templates", () => Results.Ok(NoteTemplates.All));

        group.MapGet("/patients", SearchPatients);
        group.MapPost("/patients", CreatePatient);
        group.MapGet("/patients/{id:int}", GetPatient);
        group.MapGet("/patients/{id:int}/sessions", PatientSessions);
        group.MapGet("/patients/{id:int}/trends", PatientTrends);
    }

    // ------------------------------------------------------------------
    // Prijava
    // ------------------------------------------------------------------
    private static async Task<IResult> Login(TherapistLoginRequest req, Db db, TokenService tokens)
    {
        await using var conn = await db.OpenAsync();
        var user = await conn.QuerySingleOrDefaultAsync<UserRow>(
            "SELECT * FROM users WHERE LOWER(email) = LOWER(@email)", new { email = req.Email?.Trim() ?? "" });

        if (user is null || !PasswordHasher.Verify(req.Password ?? "", user.PasswordHash))
            return Results.Problem("Incorrect email or password.", statusCode: 401);
        if (user.Role != Roles.Psychotherapist)
            return Results.Problem("This account is not a psychotherapist account. Clients use the mobile app.",
                statusCode: 403);

        return Results.Ok(new TherapistAuthResponse(tokens.CreateToken(user), await LoadMe(conn, user.Id)));
    }

    private static async Task<IResult> Me(HttpContext http, Db db)
    {
        await using var conn = await db.OpenAsync();
        return Results.Ok(await LoadMe(conn, http.User.UserId()));
    }

    private static async Task<TherapistMeDto> LoadMe(NpgsqlConnection conn, int userId)
    {
        var row = await conn.QuerySingleAsync(
            """
            SELECT u.id, u.email, u.full_name, tp.company_name, tp.company_pib, tp.company_registration_no
            FROM users u LEFT JOIN therapist_profiles tp ON tp.user_id = u.id
            WHERE u.id = @userId
            """, new { userId });
        return new TherapistMeDto(row.id, row.email, row.full_name, row.company_name, row.company_pib,
            row.company_registration_no);
    }

    // ------------------------------------------------------------------
    // Pretraga pacijenata (prefiks imena/prezimena, paginacija)
    // ------------------------------------------------------------------
    private static async Task<IResult> SearchPatients(HttpContext http, Db db, string? q, int? page, int? pageSize)
    {
        var size = Math.Clamp(pageSize ?? 20, 5, 50);
        var current = Math.Max(page ?? 1, 1);
        var term = (q ?? "").Trim().ToLowerInvariant();
        // Escape LIKE znakova (% _ \) - korisnik pretražuje doslovan tekst
        var pattern = Regex.Replace(term, @"[\\%_]", m => "\\" + m.Value) + "%";

        const string where =
            """
            WHERE p.therapist_id = @tid
              AND (@term = ''
                   OR LOWER(p.first_name) LIKE @pattern
                   OR LOWER(p.last_name) LIKE @pattern
                   OR LOWER(p.first_name || ' ' || p.last_name) LIKE @pattern
                   OR LOWER(p.last_name || ' ' || p.first_name) LIKE @pattern)
            """;

        await using var conn = await db.OpenAsync();
        var args = new { tid = http.User.UserId(), term, pattern, size, offset = (current - 1) * size };

        var total = await conn.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM patients p {where}", args);
        var items = await conn.QueryAsync<PatientListItem>(
            $"""
            SELECT p.id, p.first_name, p.last_name, p.email, p.date_of_birth, p.gender,
                   ((SELECT COUNT(*) FROM therapy_sessions t WHERE t.patient_id = p.id)
                    + (SELECT COUNT(*) FROM chat_sessions cs JOIN users u ON u.id = cs.client_id
                       WHERE u.role = 'client' AND LOWER(u.email) = LOWER(p.email)))::int AS session_count,
                   GREATEST(
                       (SELECT MAX(t.started_at) FROM therapy_sessions t WHERE t.patient_id = p.id),
                       (SELECT MAX(cs.started_at) FROM chat_sessions cs JOIN users u ON u.id = cs.client_id
                        WHERE u.role = 'client' AND LOWER(u.email) = LOWER(p.email))) AS last_session_at
            FROM patients p
            {where}
            ORDER BY LOWER(p.first_name), LOWER(p.last_name), p.id
            LIMIT @size OFFSET @offset
            """, args);

        return Results.Ok(new PagedResult<PatientListItem>(items, total, current, size));
    }

    // ------------------------------------------------------------------
    // Dodavanje pacijenta
    // ------------------------------------------------------------------
    private static async Task<IResult> CreatePatient(CreatePatientRequest req, HttpContext http, Db db)
    {
        var errors = new Dictionary<string, string[]>();
        var email = req.Email?.Trim() ?? "";
        var first = req.FirstName?.Trim() ?? "";
        var last = req.LastName?.Trim() ?? "";
        var phone = string.IsNullOrWhiteSpace(req.Phone) ? null : req.Phone.Trim();
        var gender = req.Gender?.Trim().ToLowerInvariant();

        if (!IsValidEmail(email)) errors["email"] = new[] { "Enter a valid email address." };
        if (first.Length < 2) errors["firstName"] = new[] { "Enter a first name." };
        if (last.Length < 2) errors["lastName"] = new[] { "Enter a last name." };
        if (phone is not null && !IsValidPhone(phone)) errors["phone"] = new[] { "Enter a valid phone number." };
        if (gender is null || !Genders.All.Contains(gender)) errors["gender"] = new[] { "Choose a gender." };
        var password = req.Password;
        var confirmPassword = req.ConfirmPassword;
        if (!string.IsNullOrEmpty(password) || !string.IsNullOrEmpty(confirmPassword))
        {
            if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
                errors["password"] = new[] { "Password must be at least 8 characters long." };
            if (!string.Equals(password, confirmPassword, StringComparison.Ordinal))
                errors["confirmPassword"] = new[] { "Passwords do not match." };
        }
        if (req.DateOfBirth is null || req.DateOfBirth.Value.Date >= DateTime.Today ||
            req.DateOfBirth.Value.Date < DateTime.Today.AddYears(-120))
            errors["dateOfBirth"] = new[] { "Enter a valid date of birth." };

        var isMinor = req.DateOfBirth is not null && AgeOn(req.DateOfBirth.Value, DateTime.Today) < 18;
        var g = req.Guardian;
        if (isMinor)
        {
            if ((g?.FirstName?.Trim().Length ?? 0) < 2) errors["guardian.firstName"] = new[] { "Enter the parent's first name." };
            if ((g?.LastName?.Trim().Length ?? 0) < 2) errors["guardian.lastName"] = new[] { "Enter the parent's last name." };
            if (!IsValidPhone(g?.Phone?.Trim() ?? "")) errors["guardian.phone"] = new[] { "Enter the parent's phone number." };
        }

        if (errors.Count > 0) return Results.ValidationProblem(errors);

        await using var conn = await db.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            if (!string.IsNullOrEmpty(password))
            {
                var existingRole = await conn.QuerySingleOrDefaultAsync<string>(
                    "SELECT role FROM users WHERE LOWER(email) = LOWER(@email) FOR UPDATE", new { email }, tx);
                if (existingRole is not null)
                {
                    await tx.RollbackAsync();
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["password"] = new[] { "An account with this email address already exists. Leave the password fields empty to link the patient to the existing account." }
                    });
                }

                await conn.ExecuteAsync("""
                    INSERT INTO users (email, password_hash, full_name, date_of_birth, role)
                    VALUES (@email, @passwordHash, @fullName, @dateOfBirth, 'client')
                    """, new
                    {
                        email,
                        passwordHash = PasswordHasher.Hash(password),
                        fullName = $"{first} {last}",
                        dateOfBirth = req.DateOfBirth!.Value.Date
                    }, tx);
            }

            var id = await conn.ExecuteScalarAsync<int>(
                """
                INSERT INTO patients (therapist_id, first_name, last_name, email, phone, date_of_birth, gender)
                VALUES (@tid, @first, @last, @email, @phone, @dob, @gender) RETURNING id
                """,
                new { tid = http.User.UserId(), first, last, email, phone, dob = req.DateOfBirth!.Value.Date, gender }, tx);

            if (isMinor)
            {
                await conn.ExecuteAsync(
                    "INSERT INTO patient_guardians (patient_id, first_name, last_name, phone) VALUES (@id, @f, @l, @p)",
                    new { id, f = g!.FirstName!.Trim(), l = g.LastName!.Trim(), p = g.Phone!.Trim() }, tx);
            }

            await tx.CommitAsync();
            return Results.Ok(new { id });
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                [string.IsNullOrEmpty(password) ? "email" : "password"] = new[]
                {
                    string.IsNullOrEmpty(password)
                        ? "A patient with this email address already exists in your records."
                        : "An account or patient with this email address already exists. Leave the password fields empty for an existing account."
                }
            });
        }
    }

    // ------------------------------------------------------------------
    // Karton pacijenta
    // ------------------------------------------------------------------
    private static async Task<IResult> GetPatient(int id, HttpContext http, Db db)
    {
        await using var conn = await db.OpenAsync();
        var p = await FindPatient(conn, http.User.UserId(), id);
        if (p is null) return Results.NotFound();

        var guardian = await conn.QuerySingleOrDefaultAsync<GuardianRow>(
            "SELECT * FROM patient_guardians WHERE patient_id = @id", new { id });
        var hasAccount = await conn.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM users WHERE role = 'client' AND LOWER(email) = LOWER(@email))",
            new { email = p.Email });

        var age = AgeOn(p.DateOfBirth, DateTime.Today);
        return Results.Ok(new PatientDto(p.Id, p.FirstName, p.LastName, p.Email, p.Phone, p.DateOfBirth, p.Gender,
            age, age < 18,
            guardian is null ? null : new GuardianDto(guardian.FirstName, guardian.LastName, guardian.Phone),
            hasAccount, p.CreatedAt));
    }

    // ------------------------------------------------------------------
    // Sve sesije pacijenta: uživo + AI chat iz mobilne aplikacije
    // ------------------------------------------------------------------
    private static async Task<IResult> PatientSessions(int id, HttpContext http, Db db)
    {
        await using var conn = await db.OpenAsync();
        var p = await FindPatient(conn, http.User.UserId(), id);
        if (p is null) return Results.NotFound();

        var live = await conn.QueryAsync<TherapySessionRow>(
            "SELECT * FROM therapy_sessions WHERE patient_id = @id", new { id });
        var ai = await conn.QueryAsync<SessionRow>(
            """
            SELECT cs.*, 0 AS message_count FROM chat_sessions cs
            JOIN users u ON u.id = cs.client_id
            WHERE u.role = 'client' AND LOWER(u.email) = LOWER(@email)
            """, new { email = p.Email });

        var items = live.Select(s => new SessionListItem("live", s.Id, s.Topic, s.NoteTemplate, s.Status,
                s.StartedAt, s.EndedAt, Minutes(s.StartedAt, s.EndedAt), s.PlannedDurationMin, s.AiMoodScore,
                s.AiRiskLevel))
            .Concat(ai.Select(s =>
            {
                var end = s.EndedAt ?? s.LastMessageAt;
                return new SessionListItem("ai", s.Id, s.Title, NoteTemplates.AiCheckIn, "completed",
                    s.StartedAt, end, Minutes(s.StartedAt, end), null, s.AiMoodScore, s.AiRiskLevel);
            }))
            .OrderByDescending(s => s.StartedAt);

        return Results.Ok(items);
    }

    // ------------------------------------------------------------------
    // Trendovi - parametri zavise od AI modela za prepoznavanje emocija
    // ------------------------------------------------------------------
    private static readonly TrendParameter[] TrendParameters =
    {
        new("mood", "Mood (1-10)", "Mood estimate per session.", true),
        new("emotions", "Emotion frequency", "How often each emotion appears in the analyses.", true),
        new("risk", "Risk level", "Distribution of risk levels across sessions.", true),
        new("pitch", "Voice fundamental frequency", "Average of the median estimated voice pitch across segments (Hz); depends on the speaker and recording conditions.", true),
        new("pitch_range", "Voice pitch range", "Average range between the 95th and 5th percentile within audio segments.", true),
        new("loudness", "Relative signal level", "Average RMS level per segment (dBFS); depends on the microphone and gain.", true),
        new("speech_activity", "Speech activity", "Percentage of the segment above the silence threshold; not an emotion estimate.", true),
        new("pauses", "Pauses in speech", "Pauses of at least 250 ms: count per minute and percentage of time spent in pauses.", true),
    };

    private static async Task<IResult> PatientTrends(int id, HttpContext http, Db db)
    {
        await using var conn = await db.OpenAsync();
        var p = await FindPatient(conn, http.User.UserId(), id);
        if (p is null) return Results.NotFound();

        var mood = (await conn.QueryAsync<TrendPoint>(
            """
            SELECT started_at AS date, 'live' AS kind, id AS session_id, ai_mood_score::int AS mood_score,
                   ai_risk_level AS risk_level
            FROM therapy_sessions WHERE patient_id = @id AND ai_mood_score IS NOT NULL
            UNION ALL
            SELECT cs.started_at, 'ai', cs.id, cs.ai_mood_score::int, cs.ai_risk_level
            FROM chat_sessions cs JOIN users u ON u.id = cs.client_id
            WHERE u.role = 'client' AND LOWER(u.email) = LOWER(@email) AND cs.ai_mood_score IS NOT NULL
            ORDER BY 1
            """, new { id, email = p.Email })).ToList();

        var emotionRows = await conn.QueryAsync<(string Emotion, int Count)>(
            """
            SELECT e AS emotion, COUNT(*)::int AS count FROM (
                SELECT UNNEST(i.emotions) AS e
                FROM ai_insights i
                JOIN chat_sessions cs ON cs.id = i.session_id
                JOIN users u ON u.id = cs.client_id
                WHERE u.role = 'client' AND LOWER(u.email) = LOWER(@email)
                UNION ALL
                SELECT UNNEST(c.emotions)
                FROM session_cells c JOIN therapy_sessions t ON t.id = c.therapy_session_id
                WHERE t.patient_id = @id AND c.cell_type = 'ai' AND c.emotions IS NOT NULL
            ) x GROUP BY e ORDER BY count DESC
            """, new { id, email = p.Email });

        var risk = new Dictionary<string, int> { ["low"] = 0, ["medium"] = 0, ["high"] = 0 };
        foreach (var m in mood.Where(m => m.RiskLevel is not null)) risk[m.RiskLevel!]++;

        var voice = await conn.QueryAsync<VoiceTrendPoint>(
            """
            SELECT t.started_at AS date, t.id AS session_id,
                   AVG(c.pitch_median_hz) AS pitch_median_hz,
                   AVG(c.pitch_range_hz) AS pitch_range_hz,
                   AVG(c.rms_dbfs) AS rms_dbfs,
                   SUM(c.speech_activity_percent * c.audio_duration_seconds) /
                       NULLIF(SUM(c.audio_duration_seconds), 0) AS speech_activity_percent,
                   COALESCE(SUM(c.pause_count), 0)::double precision * 60 /
                       NULLIF(SUM(c.audio_duration_seconds), 0) AS pause_count_per_minute,
                   COALESCE(SUM(c.pause_duration_seconds), 0) * 100 /
                       NULLIF(SUM(c.audio_duration_seconds), 0) AS pause_duration_percent,
                   COUNT(*)::int AS segment_count
            FROM therapy_sessions t
            JOIN session_cells c ON c.therapy_session_id = t.id
            WHERE t.patient_id = @id AND c.cell_type = 'ai' AND c.audio_duration_seconds IS NOT NULL
            GROUP BY t.id, t.started_at
            ORDER BY t.started_at
            """, new { id });

        return Results.Ok(new TrendsDto(TrendParameters, mood,
            emotionRows.ToDictionary(r => r.Emotion, r => r.Count), risk, voice));
    }

    // ------------------------------------------------------------------
    // Pomoćne metode (koriste ih i ostali endpointi portala)
    // ------------------------------------------------------------------
    public static Task<PatientRow?> FindPatient(NpgsqlConnection conn, int therapistId, int patientId) =>
        conn.QuerySingleOrDefaultAsync<PatientRow>(
            "SELECT * FROM patients WHERE id = @patientId AND therapist_id = @therapistId",
            new { patientId, therapistId });

    public static int AgeOn(DateTime dob, DateTime day)
    {
        var age = day.Year - dob.Year;
        if (dob.Date > day.AddYears(-age)) age--;
        return age;
    }

    private static int? Minutes(DateTime start, DateTime? end) =>
        end is null ? null : (int)Math.Max(0, Math.Round((end.Value - start).TotalMinutes));

    private static bool IsValidEmail(string email)
    {
        if (email.Length is < 3 or > 255) return false;
        try { return new MailAddress(email).Address == email; }
        catch { return false; }
    }

    private static bool IsValidPhone(string phone) => Regex.IsMatch(phone, @"^\+?[0-9 /\-()]{6,20}$");
}
