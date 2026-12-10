using Dapper;
using MindCare.Api.Ai;
using MindCare.Api.Data;
using MindCare.Api.Models;
using MindCare.Api.Services;
using Microsoft.AspNetCore.Http.Features;
using Npgsql;

namespace MindCare.Api.Endpoints;

/// <summary>
/// Sesije u portalu za psihoterapeute:
///  - sesije UŽIVO: pokretanje, transkript, audio analiza emocija, notebook beleške, završetak
///  - pregled AI CHAT sesija iz mobilne aplikacije + komentari terapeuta
/// Pravilo: transkript i AI zaključci se NIKAD ne menjaju - terapeut dodaje samo svoje komentare
/// i popunjava sekcije šablona beleški.
/// </summary>
public static class TherapySessionEndpoints
{
    public static void MapTherapySessionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/therapist").RequireAuthorization(p => p.RequireRole(Roles.Psychotherapist));

        // Sesije uživo
        group.MapPost("/sessions", StartSession);
        group.MapGet("/sessions/{id:int}", GetLiveSession);
        group.MapPost("/sessions/{id:int}/transcript", AddTranscript);
        group.MapPost("/sessions/{id:int}/emotion-audio", AnalyzeEmotionAudio);
        group.MapPut("/sessions/{id:int}/notebook", SaveLiveNotebook);
        group.MapPost("/sessions/{id:int}/end", EndSession);

        // AI chat sesije iz mobilne aplikacije
        group.MapGet("/ai-sessions/{id:int}", GetAiSession);
        group.MapPut("/ai-sessions/{id:int}/notebook", SaveAiNotebook);
    }

    // ==================================================================
    //  SESIJE UŽIVO
    // ==================================================================

    private static async Task<IResult> StartSession(StartSessionRequest req, HttpContext http, Db db)
    {
        var tid = http.User.UserId();
        var topic = req.Topic?.Trim() ?? "";
        var template = NoteTemplates.Find(req.NoteTemplate);

        var errors = new Dictionary<string, string[]>();
        if (topic.Length < 3) errors["topic"] = new[] { "Unesite temu sesije (jedna rečenica)." };
        if (topic.Length > 300) errors["topic"] = new[] { "Tema može imati najviše 300 karaktera." };
        if (template is null) errors["noteTemplate"] = new[] { "Izaberite tip beleški." };
        if (req.PlannedDurationMin is not (30 or 45 or 60 or 75 or 90))
            errors["plannedDurationMin"] = new[] { "Izaberite trajanje sesije." };
        if (errors.Count > 0) return Results.ValidationProblem(errors);

        await using var conn = await db.OpenAsync();
        if (await TherapistEndpoints.FindPatient(conn, tid, req.PatientId) is null) return Results.NotFound();

        await using var tx = await conn.BeginTransactionAsync();
        var id = await conn.ExecuteScalarAsync<int>(
            """
            INSERT INTO therapy_sessions (patient_id, therapist_id, topic, note_template, planned_duration_min)
            VALUES (@PatientId, @tid, @topic, @code, @PlannedDurationMin) RETURNING id
            """, new { req.PatientId, tid, topic, code = template!.Code, req.PlannedDurationMin }, tx);

        // Ćelije šablona (struktura notebook-a zavisi od izabranog tipa beleški)
        var position = 0;
        foreach (var s in template.Sections)
        {
            await conn.ExecuteAsync(
                """
                INSERT INTO session_cells (therapy_session_id, cell_type, position, section_key, title)
                VALUES (@id, 'section', @position, @Key, @Title)
                """, new { id, position = position++, s.Key, s.Title }, tx);
        }
        await tx.CommitAsync();

        return Results.Ok(new { id });
    }

    private static async Task<IResult> GetLiveSession(int id, HttpContext http, Db db)
    {
        await using var conn = await db.OpenAsync();
        var session = await FindLiveSession(conn, http.User.UserId(), id);
        if (session is null) return Results.NotFound();

        var patient = await conn.QuerySingleAsync<PatientRow>("SELECT * FROM patients WHERE id = @PatientId", session);
        var cells = await LoadCells(conn, id);
        var template = NoteTemplates.Find(session.NoteTemplate);

        return Results.Ok(new
        {
            session,
            template,
            patient = new { patient.Id, patient.FirstName, patient.LastName, patient.Email, patient.DateOfBirth },
            cells
        });
    }

    /// <summary>Novi segment transkripta. Sačuvanje transkripta ne zavisi od servisa za analizu emocija.</summary>
    private static async Task<IResult> AddTranscript(int id, TranscriptRequest req, HttpContext http, Db db,
        CancellationToken ct)
    {
        var content = req.Content?.Trim() ?? "";
        var speaker = req.Speaker == "therapist" ? "therapist" : "patient";
        if (content.Length == 0) return Results.ValidationProblem(new Dictionary<string, string[]>
            { ["content"] = new[] { "Transkript je prazan." } });
        if (content.Length > 8000) content = content[..8000];

        await using var conn = await db.OpenAsync(ct);
        var session = await FindLiveSession(conn, http.User.UserId(), id);
        if (session is null) return Results.NotFound();
        if (session.Status != "in_progress")
            return Results.Problem("Sesija je završena - transkript se više ne može dopunjavati.", statusCode: 409);

        var transcript = await conn.QuerySingleAsync<SessionCellRow>(
            """
            INSERT INTO session_cells (therapy_session_id, cell_type, position, speaker, content, offset_seconds)
            VALUES (@id, 'transcript', (SELECT COALESCE(MAX(position), 0) + 1 FROM session_cells WHERE therapy_session_id = @id),
                    @speaker, @content, @offset)
            RETURNING *
            """, new { id, speaker, content, offset = req.OffsetSeconds });

        return Results.Ok(new[] { transcript });
    }

    /// <summary>Analizira kratak audio segment pacijenta; sam audio se ne čuva u bazi.</summary>
    private static async Task<IResult> AnalyzeEmotionAudio(int id, HttpContext http, Db db,
        IAudioEmotionRecognizer recognizer, ILogger<Program> logger, CancellationToken ct)
    {
        if (!http.Request.HasFormContentType)
            return Results.Problem("Očekivan je multipart audio zahtev.", statusCode: 415);

        var maxBodySize = http.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (maxBodySize is { IsReadOnly: false }) maxBodySize.MaxRequestBodySize = 3 * 1024 * 1024;
        if (http.Request.ContentLength > 3 * 1024 * 1024)
            return Results.Problem("Audio zahtev je veći od dozvoljene veličine.", statusCode: 413);

        var form = await http.Request.ReadFormAsync(ct);
        var audio = form.Files.GetFile("audio");
        if (audio is null || audio.Length == 0)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["audio"] = new[] { "Audio segment je prazan." } });
        if (audio.Length > 2 * 1024 * 1024)
            return Results.Problem("Audio segment je veći od dozvoljenih 2 MB.", statusCode: 413);
        if (!audio.ContentType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase))
            return Results.Problem("Poslat fajl nije audio zapis.", statusCode: 415);
        if (!string.Equals(form["speaker"], "patient", StringComparison.Ordinal))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["speaker"] = new[] { "Analiza je dozvoljena samo za govor pacijenta." } });
        if (!int.TryParse(form["offsetSeconds"], out var offset) || offset < 0)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["offsetSeconds"] = new[] { "Vreme segmenta nije ispravno." } });

        await using (var conn = await db.OpenAsync(ct))
        {
            var session = await FindLiveSession(conn, http.User.UserId(), id);
            if (session is null) return Results.NotFound();
            if (session.Status != "in_progress")
                return Results.Problem("Sesija je završena - audio se više ne može analizirati.", statusCode: 409);
        }

        AudioEmotionAnalysis analysis;
        try
        {
            await using var audioStream = audio.OpenReadStream();
            analysis = await recognizer.AnalyzeAsync(audioStream, audio.FileName, audio.ContentType, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or System.Text.Json.JsonException ||
                                   ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Emotion2vec analiza audio segmenta nije uspela (sesija {Id})", id);
            return Results.Problem("Analiza emocija trenutno nije dostupna. Transkript je sačuvan; pokušajte ponovo kasnije.", statusCode: 503);
        }

        if (!analysis.VoiceMetrics.SpeechDetected)
            return Results.NoContent();

        var label = analysis.Emotions[0];
        var emotionSuggestion = label == "neizvesno"
            ? "Model nije prepoznao jasnu moguću emociju."
            : $"Model sugeriše moguću emociju: {string.Join(", ", analysis.Emotions)}.";

        await using (var conn = await db.OpenAsync(ct))
        {
            var session = await FindLiveSession(conn, http.User.UserId(), id);
            if (session is null) return Results.NotFound();
            if (session.Status != "in_progress")
                return Results.Problem("Sesija je završena - analiza nije sačuvana.", statusCode: 409);

            var historicalRows = (await conn.QueryAsync<VoiceMetricValues>(
                """
                SELECT AVG(c.pitch_median_hz) AS pitch_median_hz,
                       AVG(c.pitch_range_hz) AS pitch_range_hz,
                       AVG(c.rms_dbfs) AS rms_dbfs,
                       SUM(c.speech_activity_percent * c.audio_duration_seconds) /
                           NULLIF(SUM(c.audio_duration_seconds), 0) AS speech_activity_percent,
                       SUM(c.pause_count)::double precision * 60 /
                           NULLIF(SUM(c.audio_duration_seconds), 0) AS pause_count_per_minute,
                       SUM(c.pause_duration_seconds) * 100 /
                           NULLIF(SUM(c.audio_duration_seconds), 0) AS pause_duration_percent
                FROM therapy_sessions t
                JOIN session_cells c ON c.therapy_session_id = t.id
                WHERE t.patient_id = @patientId AND t.id <> @id AND t.started_at < @startedAt
                  AND c.cell_type = 'ai' AND c.audio_duration_seconds > 0
                GROUP BY t.id
                ORDER BY t.started_at
                """, new { patientId = session.PatientId, id, startedAt = session.StartedAt })).ToList();
            var historicalReference = historicalRows.Count >= 3 ? MedianValues(historicalRows) : null;

            var sessionRows = (await conn.QueryAsync<VoiceMetricValues>(
                """
                SELECT pitch_median_hz, pitch_range_hz, rms_dbfs, speech_activity_percent,
                       pause_count::double precision * 60 / NULLIF(audio_duration_seconds, 0) AS pause_count_per_minute,
                       pause_duration_seconds * 100 / NULLIF(audio_duration_seconds, 0) AS pause_duration_percent
                FROM session_cells
                WHERE therapy_session_id = @id AND cell_type = 'ai' AND audio_duration_seconds > 0
                ORDER BY created_at, id
                LIMIT 3
                """, new { id })).ToList();
            var sessionReference = sessionRows.Count >= 3 ? MedianValues(sessionRows) : null;
            var currentMetrics = ToMetricValues(analysis.VoiceMetrics);
            var observation = BuildAudioObservation(emotionSuggestion, label, currentMetrics, historicalReference,
                sessionReference);

            var cell = await conn.QuerySingleAsync<SessionCellRow>(
                """
                WITH nearest AS (
                    SELECT id, position
                    FROM session_cells
                    WHERE therapy_session_id = @id AND cell_type = 'transcript' AND speaker = 'patient'
                      AND offset_seconds IS NOT NULL AND ABS(offset_seconds - @offset) <= 12
                    ORDER BY ABS(offset_seconds - @offset), id
                    LIMIT 1
                )
                INSERT INTO session_cells (therapy_session_id, cell_type, position, anchor_cell_id, content,
                                           mood_label, emotions, model_name, audio_duration_seconds, pitch_median_hz,
                                           pitch_range_hz, rms_dbfs, speech_activity_percent, pause_count, pause_duration_seconds)
                SELECT @id, 'ai', COALESCE(nearest.position,
                    (SELECT COALESCE(MAX(position), 0) + 1 FROM session_cells WHERE therapy_session_id = @id)),
                    nearest.id, @observation, @label, @emotions, @model, @duration, @pitchMedian, @pitchRange,
                    @rmsDbfs, @speechActivity, @pauseCount, @pauseDuration
                FROM (VALUES (1)) AS seed(value)
                LEFT JOIN nearest ON TRUE
                RETURNING *
                """,
                new
                {
                    id, offset, observation, label, emotions = analysis.Emotions,
                    model = recognizer.ModelName,
                    duration = analysis.VoiceMetrics.DurationSeconds,
                    pitchMedian = analysis.VoiceMetrics.PitchMedianHz,
                    pitchRange = analysis.VoiceMetrics.PitchRangeHz,
                    rmsDbfs = analysis.VoiceMetrics.RmsDbfs,
                    speechActivity = analysis.VoiceMetrics.SpeechActivityPercent,
                    pauseCount = analysis.VoiceMetrics.PauseCount,
                    pauseDuration = analysis.VoiceMetrics.PauseDurationSeconds
                });

            var analyzedSegments = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(*)::int FROM session_cells WHERE therapy_session_id = @id AND cell_type = 'ai'",
                new { id });
            var dominantEmotion = await conn.ExecuteScalarAsync<string?>(
                """
                SELECT mood_label FROM session_cells
                WHERE therapy_session_id = @id AND cell_type = 'ai'
                  AND mood_label IS NOT NULL AND mood_label <> 'neizvesno'
                GROUP BY mood_label ORDER BY COUNT(*) DESC, MAX(id) DESC LIMIT 1
                """, new { id });
            var summary = dominantEmotion is null
                ? $"Emotion2vec je analizirao {analyzedSegments} audio segmenata; nije prepoznao jasnu moguću emociju."
                : $"Emotion2vec je analizirao {analyzedSegments} audio segmenata; najčešći mogući signal bio je {dominantEmotion}. Ovo je samo sugestija terapeutu.";
            await conn.ExecuteAsync("UPDATE therapy_sessions SET ai_summary = @summary WHERE id = @id", new { summary, id });

            return Results.Ok(cell);
        }
    }

    /// <summary>Čuvanje sekcija šablona i komentara terapeuta (transkript i AI ćelije se ne diraju).</summary>
    private static async Task<IResult> SaveLiveNotebook(int id, NotebookChanges changes, HttpContext http, Db db)
    {
        await using var conn = await db.OpenAsync();
        var session = await FindLiveSession(conn, http.User.UserId(), id);
        if (session is null) return Results.NotFound();

        await using var tx = await conn.BeginTransactionAsync();

        foreach (var s in changes.Sections ?? Array.Empty<SectionUpdate>())
        {
            var n = await conn.ExecuteAsync(
                """
                UPDATE session_cells SET content = @content, updated_at = NOW()
                WHERE id = @Id AND therapy_session_id = @sid AND cell_type = 'section'
                """, new { s.Id, content = Limit(s.Content), sid = id }, tx);
            if (n == 0) return Results.Problem($"Sekcija {s.Id} ne postoji ili se ne može menjati.", statusCode: 400);
        }

        var results = new List<CommentSaveResult>();
        foreach (var c in changes.Create ?? Array.Empty<CommentCreate>())
        {
            var content = c.Content?.Trim() ?? "";
            if (content.Length == 0) continue;
            if (!TryParseAnchor(c.Anchor, 'c', out var anchorId))
                return Results.Problem("Neispravno mesto komentara.", statusCode: 400);

            // Komentar ide samo ispod transkripta ili AI ćelije iste sesije
            var anchor = await conn.QuerySingleOrDefaultAsync<SessionCellRow>(
                "SELECT * FROM session_cells WHERE id = @anchorId AND therapy_session_id = @id", new { anchorId, id }, tx);
            if (anchor is null || anchor.CellType is not ("transcript" or "ai"))
                return Results.Problem("Komentar se može dodati samo ispod transkripta ili AI komentara.", statusCode: 400);

            var newId = await conn.ExecuteScalarAsync<long>(
                """
                INSERT INTO session_cells (therapy_session_id, cell_type, position, anchor_cell_id, content)
                VALUES (@id, 'comment', @Position, @anchorId, @content) RETURNING id
                """, new { id, anchor.Position, anchorId, content = Limit(content) }, tx);
            results.Add(new CommentSaveResult(c.ClientKey, newId));
        }

        foreach (var u in changes.Update ?? Array.Empty<CommentUpdate>())
        {
            await conn.ExecuteAsync(
                """
                UPDATE session_cells SET content = @content, updated_at = NOW()
                WHERE id = @Id AND therapy_session_id = @id AND cell_type = 'comment'
                """, new { u.Id, content = Limit(u.Content), id }, tx);
        }

        if (changes.Delete is { Length: > 0 })
        {
            await conn.ExecuteAsync(
                "DELETE FROM session_cells WHERE id = ANY(@ids) AND therapy_session_id = @id AND cell_type = 'comment'",
                new { ids = changes.Delete, id }, tx);
        }

        await tx.CommitAsync();
        return Results.Ok(new { created = results });
    }

    private static async Task<IResult> EndSession(int id, HttpContext http, Db db)
    {
        await using var conn = await db.OpenAsync();
        var n = await conn.ExecuteAsync(
            """
            UPDATE therapy_sessions SET status = 'completed', ended_at = NOW()
            WHERE id = @id AND therapist_id = @tid AND status = 'in_progress'
            """, new { id, tid = http.User.UserId() });
        if (n == 0 && await FindLiveSession(conn, http.User.UserId(), id) is null) return Results.NotFound();
        return Results.NoContent();
    }

    // ==================================================================
    //  AI CHAT SESIJE (iz mobilne aplikacije pacijenta)
    // ==================================================================

    private static async Task<IResult> GetAiSession(int id, HttpContext http, Db db)
    {
        var tid = http.User.UserId();
        await using var conn = await db.OpenAsync();
        var patient = await FindPatientForAiSession(conn, tid, id);
        if (patient is null) return Results.NotFound();

        var session = await conn.QuerySingleAsync<SessionRow>(
            "SELECT *, 0 AS message_count FROM chat_sessions WHERE id = @id", new { id });
        var messages = await conn.QueryAsync<MessageRow>(
            "SELECT * FROM chat_messages WHERE session_id = @id ORDER BY created_at, id", new { id });
        var insights = await conn.QueryAsync<InsightRow>(
            "SELECT * FROM ai_insights WHERE session_id = @id ORDER BY created_at, id", new { id });
        var comments = await conn.QueryAsync<AiCommentRow>(
            "SELECT * FROM ai_session_comments WHERE chat_session_id = @id AND therapist_id = @tid ORDER BY id",
            new { id, tid });

        return Results.Ok(new
        {
            session = new
            {
                session.Id, session.Title, session.StartedAt, EndedAt = session.EndedAt ?? session.LastMessageAt,
                session.AiSummary, session.AiMoodScore, session.AiRiskLevel
            },
            patient = new { patient.Id, patient.FirstName, patient.LastName, patient.Email, patient.DateOfBirth },
            messages = messages.Select(MessageDto.From),
            insights = insights.Select(InsightDto.From),
            comments
        });
    }

    private static async Task<IResult> SaveAiNotebook(int id, NotebookChanges changes, HttpContext http, Db db)
    {
        var tid = http.User.UserId();
        await using var conn = await db.OpenAsync();
        if (await FindPatientForAiSession(conn, tid, id) is null) return Results.NotFound();

        await using var tx = await conn.BeginTransactionAsync();
        var results = new List<CommentSaveResult>();

        foreach (var c in changes.Create ?? Array.Empty<CommentCreate>())
        {
            var content = c.Content?.Trim() ?? "";
            if (content.Length == 0) continue;

            long? messageId = null, insightId = null;
            if (TryParseAnchor(c.Anchor, 'm', out var mid))
            {
                // Komentar ide ispod poruke PACIJENTA
                var ok = await conn.ExecuteScalarAsync<bool>(
                    "SELECT EXISTS (SELECT 1 FROM chat_messages WHERE id = @mid AND session_id = @id AND sender = 'user')",
                    new { mid, id }, tx);
                if (!ok) return Results.Problem("Komentar se može dodati ispod poruke pacijenta ili AI zaključka.", statusCode: 400);
                messageId = mid;
            }
            else if (TryParseAnchor(c.Anchor, 'i', out var iid))
            {
                var ok = await conn.ExecuteScalarAsync<bool>(
                    "SELECT EXISTS (SELECT 1 FROM ai_insights WHERE id = @iid AND session_id = @id)", new { iid, id }, tx);
                if (!ok) return Results.Problem("AI zaključak ne postoji.", statusCode: 400);
                insightId = iid;
            }
            else return Results.Problem("Neispravno mesto komentara.", statusCode: 400);

            var newId = await conn.ExecuteScalarAsync<long>(
                """
                INSERT INTO ai_session_comments (chat_session_id, therapist_id, message_id, insight_id, content)
                VALUES (@id, @tid, @messageId, @insightId, @content) RETURNING id
                """, new { id, tid, messageId, insightId, content = Limit(content) }, tx);
            results.Add(new CommentSaveResult(c.ClientKey, newId));
        }

        foreach (var u in changes.Update ?? Array.Empty<CommentUpdate>())
        {
            await conn.ExecuteAsync(
                """
                UPDATE ai_session_comments SET content = @content, updated_at = NOW()
                WHERE id = @Id AND chat_session_id = @id AND therapist_id = @tid
                """, new { u.Id, content = Limit(u.Content), id, tid }, tx);
        }

        if (changes.Delete is { Length: > 0 })
        {
            await conn.ExecuteAsync(
                "DELETE FROM ai_session_comments WHERE id = ANY(@ids) AND chat_session_id = @id AND therapist_id = @tid",
                new { ids = changes.Delete, id, tid }, tx);
        }

        await tx.CommitAsync();
        return Results.Ok(new { created = results });
    }

    // ==================================================================
    //  Pomoćne metode
    // ==================================================================

    private static Task<TherapySessionRow?> FindLiveSession(NpgsqlConnection conn, int therapistId, int id) =>
        conn.QuerySingleOrDefaultAsync<TherapySessionRow>(
            "SELECT * FROM therapy_sessions WHERE id = @id AND therapist_id = @therapistId", new { id, therapistId });

    private static VoiceMetricValues ToMetricValues(AudioVoiceMetrics metrics)
    {
        var duration = metrics.DurationSeconds.GetValueOrDefault();
        return new VoiceMetricValues(metrics.PitchMedianHz, metrics.PitchRangeHz, metrics.RmsDbfs,
            metrics.SpeechActivityPercent,
            duration > 0 ? metrics.PauseCount * 60d / duration : null,
            duration > 0 && metrics.PauseDurationSeconds.HasValue
                ? metrics.PauseDurationSeconds.Value * 100 / duration
                : null);
    }

    private static VoiceMetricValues MedianValues(IEnumerable<VoiceMetricValues> rows) => new(
        Median(rows.Select(row => row.PitchMedianHz)),
        Median(rows.Select(row => row.PitchRangeHz)),
        Median(rows.Select(row => row.RmsDbfs)),
        Median(rows.Select(row => row.SpeechActivityPercent)),
        Median(rows.Select(row => row.PauseCountPerMinute)),
        Median(rows.Select(row => row.PauseDurationPercent)));

    private static double? Median(IEnumerable<double?> values)
    {
        var ordered = values.Where(value => value.HasValue).Select(value => value!.Value).Order().ToArray();
        if (ordered.Length == 0) return null;
        var middle = ordered.Length / 2;
        return ordered.Length % 2 == 0 ? (ordered[middle - 1] + ordered[middle]) / 2 : ordered[middle];
    }

    private static string BuildAudioObservation(string emotionSuggestion, string emotionLabel, VoiceMetricValues current,
        VoiceMetricValues? historical, VoiceMetricValues? sameSession)
    {
        var report = new List<string> { emotionSuggestion };
        if (historical is not null)
            report.Add("U odnosu na uobičajeni nivo: " + DescribeVoiceChanges(current, historical));
        if (sameSession is not null)
            report.Add("U odnosu na početak ove sesije: " + DescribeVoiceChanges(current, sameSession));

        var questions = SuggestedTherapistQuestions(emotionLabel);
        report.Add("Moguća otvorena pitanja za dalje (predlozi prema glasovnoj proceni):\n- " +
                   string.Join("\n- ", questions));
        return string.Join("\n", report);
    }

    private static string[] SuggestedTherapistQuestions(string emotionLabel) => emotionLabel switch
    {
        "ljutnja" => new[]
        {
            "Šta vam je u toj situaciji bilo najteže?",
            "Šta biste želeli da druga osoba razume o tome?"
        },
        "strah" => new[]
        {
            "Šta vam prolazi kroz glavu kada se to dogodi?",
            "Šta bi vam pomoglo da se osećate dovoljno sigurno da nastavimo razgovor?"
        },
        "tuga" => new[]
        {
            "Kako ovo utiče na vas u svakodnevnom životu?",
            "Šta biste želeli da bude drugačije, makar za mali korak?"
        },
        "radost" => new[]
        {
            "Šta je doprinelo tome da se osećate ovako?",
            "Šta biste voleli da ponesete iz ovog iskustva?"
        },
        "gađenje" => new[]
        {
            "Šta vam je u vezi s tim najneprijatnije?",
            "Šta bi vam pomoglo da o ovome pričamo na način koji vam odgovara?"
        },
        "iznenađenje" => new[]
        {
            "Šta vas je u toj situaciji najviše iznenadilo?",
            "Kako sada gledate na to što se dogodilo?"
        },
        _ => new[]
        {
            "Šta vam je trenutno najvažnije u vezi s ovom temom?",
            "Da li postoji nešto o čemu biste želeli da vas dodatno pitam?"
        }
    };

    private static string DescribeVoiceChanges(VoiceMetricValues current, VoiceMetricValues reference)
    {
        var changes = new List<string>();
        AddDirectionalChange(changes, current.PitchMedianHz, reference.PitchMedianHz, 15,
            "niži ton glasa", "viši ton glasa");
        AddDirectionalChange(changes, current.PitchRangeHz, reference.PitchRangeHz, 15,
            "manje promenljiv ton", "izraženije promenljiv ton");
        AddDirectionalChange(changes, current.RmsDbfs, reference.RmsDbfs, 3,
            "tiši glasovni signal", "jači glasovni signal");
        AddDirectionalChange(changes, current.SpeechActivityPercent, reference.SpeechActivityPercent, 10,
            "manje govorne aktivnosti", "više govorne aktivnosti");

        var pauseDurationChange = AddDirectionalChange(changes, current.PauseDurationPercent,
            reference.PauseDurationPercent, 8, "kraće pauze", "duže pauze");
        if (!pauseDurationChange)
            AddDirectionalChange(changes, current.PauseCountPerMinute, reference.PauseCountPerMinute, 2,
                "ređe pauze", "češće pauze");

        return changes.Count == 0
            ? "glas je sličan referenci, bez izraženih promena."
            : string.Join(", ", changes) + ". Vredi otvoreno proveriti sa pacijentom kako se oseća u ovom trenutku.";
    }

    private static bool AddDirectionalChange(List<string> changes, double? current, double? reference,
        double threshold, string lower, string higher)
    {
        if (!current.HasValue || !reference.HasValue) return false;
        var difference = current.Value - reference.Value;
        if (Math.Abs(difference) < threshold) return false;
        changes.Add(difference < 0 ? lower : higher);
        return true;
    }

    private sealed record VoiceMetricValues(double? PitchMedianHz, double? PitchRangeHz, double? RmsDbfs,
        double? SpeechActivityPercent, double? PauseCountPerMinute, double? PauseDurationPercent);

    /// <summary>AI sesija je dostupna terapeutu ako ima pacijenta sa istim email-om kao klijent iz aplikacije.</summary>
    private static Task<PatientRow?> FindPatientForAiSession(NpgsqlConnection conn, int therapistId, int sessionId) =>
        conn.QueryFirstOrDefaultAsync<PatientRow>(
            """
            SELECT p.* FROM chat_sessions cs
            JOIN users u ON u.id = cs.client_id AND u.role = 'client'
            JOIN patients p ON LOWER(p.email) = LOWER(u.email) AND p.therapist_id = @therapistId
            WHERE cs.id = @sessionId
            ORDER BY p.id LIMIT 1
            """, new { therapistId, sessionId });

    private static Task<IEnumerable<SessionCellRow>> LoadCells(NpgsqlConnection conn, int sessionId) =>
        conn.QueryAsync<SessionCellRow>(
            "SELECT * FROM session_cells WHERE therapy_session_id = @sessionId ORDER BY position, id",
            new { sessionId });

    private static bool TryParseAnchor(string? anchor, char prefix, out long id)
    {
        id = 0;
        return anchor is { Length: > 2 } && anchor[0] == prefix && anchor[1] == ':' &&
               long.TryParse(anchor.AsSpan(2), out id);
    }

    private static string Limit(string? s)
    {
        s ??= "";
        return s.Length > 20000 ? s[..20000] : s;
    }
}
