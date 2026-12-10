using Dapper;
using MindCare.Api.Services;
using Npgsql;

namespace MindCare.Api.Data;

/// <summary>Creates linked, fictional demo records. Run only against a development database.</summary>
public static class DemoDataSeeder
{
    public const string Command = "seed-demo";
    public const string TherapistEmail = "test.therapist@mindcare.local";
    public const string ClientEmail = "test.client@mindcare.local";
    public const string Password = "MindCareDemo123!";

    public static async Task<int> RunAsync(string[] args, string connectionString, IHostEnvironment env)
    {
        if (!env.IsDevelopment())
        {
            Console.Error.WriteLine("Demo data can only be created in the Development environment.");
            return 1;
        }

        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();

        var existing = await conn.QuerySingleOrDefaultAsync<string>(
            "SELECT email FROM users WHERE LOWER(email) IN (LOWER(@therapist), LOWER(@client)) LIMIT 1",
            new { therapist = TherapistEmail, client = ClientEmail }, tx);
        if (existing is not null)
        {
            Console.Error.WriteLine($"Demo accounts already exist (found {existing}); the database was not changed.");
            return 1;
        }

        var therapistId = await conn.QuerySingleAsync<int>("""
            INSERT INTO users (email, password_hash, full_name, date_of_birth, role)
            VALUES (@email, @hash, 'Dr. Anna Tester', NULL, 'psychotherapist') RETURNING id
            """, new { email = TherapistEmail, hash = PasswordHasher.Hash(Password) }, tx);

        await conn.ExecuteAsync("""
            INSERT INTO therapist_profiles (user_id, company_pib, company_registration_no, company_name)
            VALUES (@id, '123456789', '12345678', 'MindCare Demo Practice')
            """, new { id = therapistId }, tx);

        var clientId = await conn.QuerySingleAsync<int>("""
            INSERT INTO users (email, password_hash, full_name, date_of_birth, role)
            VALUES (@email, @hash, 'Mia Tester', DATE '1998-04-12', 'client') RETURNING id
            """, new { email = ClientEmail, hash = PasswordHasher.Hash(Password) }, tx);

        await conn.ExecuteAsync("""
            INSERT INTO therapist_clients (therapist_id, client_id) VALUES (@therapistId, @clientId)
            """, new { therapistId, clientId }, tx);

        var patientId = await conn.QuerySingleAsync<int>("""
            INSERT INTO patients (therapist_id, first_name, last_name, email, phone, date_of_birth, gender)
            VALUES (@therapistId, 'Mia', 'Tester', @email, '+15550000001', DATE '1998-04-12', 'female')
            RETURNING id
            """, new { therapistId, email = ClientEmail }, tx);

        var minorPatientId = await conn.QuerySingleAsync<int>("""
            INSERT INTO patients (therapist_id, first_name, last_name, email, phone, date_of_birth, gender)
            VALUES (@therapistId, 'Luke', 'Example', 'luke.example@example.test', '+15550000002', DATE '2012-09-20', 'male')
            RETURNING id
            """, new { therapistId }, tx);
        await conn.ExecuteAsync("""
            INSERT INTO patient_guardians (patient_id, first_name, last_name, phone)
            VALUES (@patientId, 'Helen', 'Example', '+15550000003')
            """, new { patientId = minorPatientId }, tx);

        var chatSessionId = await conn.QuerySingleAsync<int>("""
            INSERT INTO chat_sessions (client_id, title, started_at, last_message_at, ended_at,
                                      ai_summary, ai_mood_score, ai_risk_level, ai_updated_at)
            VALUES (@clientId, 'Demo: a conversation about stress', NOW() - INTERVAL '2 days', NOW() - INTERVAL '2 days',
                    NOW() - INTERVAL '2 days', 'Test summary: the client describes stress at work.', 6, 'low', NOW() - INTERVAL '2 days')
            RETURNING id
            """, new { clientId }, tx);

        var userMessageId = await conn.QuerySingleAsync<long>("""
            INSERT INTO chat_messages (session_id, sender, content, input_type, created_at)
            VALUES (@sessionId, 'user', 'I feel stressed about work and find it hard to relax.', 'text', NOW() - INTERVAL '2 days')
            RETURNING id
            """, new { sessionId = chatSessionId }, tx);
        await conn.ExecuteAsync("""
            INSERT INTO chat_messages (session_id, sender, content, input_type, created_at)
            VALUES (@sessionId, 'assistant', 'I''m sorry you''re going through that. We can try a short breathing exercise.', 'text', NOW() - INTERVAL '2 days' + INTERVAL '1 minute')
            """, new { sessionId = chatSessionId }, tx);

        var insightId = await conn.QuerySingleAsync<long>("""
            INSERT INTO ai_insights (session_id, message_id, mood_label, mood_score, emotions, risk_level,
                                     observation, suggested_tips, model_name, created_at)
            VALUES (@sessionId, @messageId, 'tense', 6, ARRAY['stress', 'tension'], 'low',
                    'Test AI notices work-related stress.', ARRAY['slow breathing', 'a short walk'],
                    'demo-seed', NOW() - INTERVAL '2 days')
            RETURNING id
            """, new { sessionId = chatSessionId, messageId = userMessageId }, tx);

        await conn.ExecuteAsync("""
            INSERT INTO ai_session_comments (chat_session_id, therapist_id, message_id, content)
            VALUES (@sessionId, @therapistId, @messageId, 'Demo therapist comment on the client''s message.')
            """, new { sessionId = chatSessionId, therapistId, messageId = userMessageId }, tx);
        await conn.ExecuteAsync("""
            INSERT INTO ai_session_comments (chat_session_id, therapist_id, insight_id, content)
            VALUES (@sessionId, @therapistId, @insightId, 'Demo therapist comment on the AI insight.')
            """, new { sessionId = chatSessionId, therapistId, insightId }, tx);

        var therapySessionId = await conn.QuerySingleAsync<int>("""
            INSERT INTO therapy_sessions (patient_id, therapist_id, topic, note_template, planned_duration_min,
                                         status, started_at, ended_at, ai_summary, ai_mood_score, ai_risk_level)
            VALUES (@patientId, @therapistId, 'Stress management', 'SOAP', 45, 'completed',
                    NOW() - INTERVAL '1 day', NOW() - INTERVAL '1 day' + INTERVAL '45 minutes',
                    'Test summary of the in-person session.', 7, 'low')
            RETURNING id
            """, new { patientId, therapistId }, tx);

        await conn.ExecuteAsync("""
            INSERT INTO session_cells (therapy_session_id, cell_type, position, section_key, title, content)
            VALUES (@sessionId, 'section', 1, 'S', 'S - Subjective', 'The client reports tension at work.')
            """, new { sessionId = therapySessionId }, tx);
        await conn.ExecuteAsync("""
            INSERT INTO session_cells (therapy_session_id, cell_type, position, speaker, content, offset_seconds)
            VALUES (@sessionId, 'transcript', 2, 'patient', 'I would like to be able to switch off my thoughts more easily after work.', 30)
            """, new { sessionId = therapySessionId }, tx);
        var aiCellId = await conn.QuerySingleAsync<long>("""
            INSERT INTO session_cells (therapy_session_id, cell_type, position, content, mood_label, mood_score,
                                      emotions, risk_level, model_name)
            VALUES (@sessionId, 'ai', 3, 'Test insight: tension is present.', 'tense', 6,
                    ARRAY['stress'], 'low', 'demo-seed')
            RETURNING id
            """, new { sessionId = therapySessionId }, tx);
        await conn.ExecuteAsync("""
            INSERT INTO session_cells (therapy_session_id, cell_type, position, anchor_cell_id, content)
            VALUES (@sessionId, 'comment', 4, @anchorId, 'Demo comment about the AI insight.')
            """, new { sessionId = therapySessionId, anchorId = aiCellId }, tx);
        await conn.ExecuteAsync("""
            INSERT INTO session_cells (therapy_session_id, cell_type, position, section_key, title, content)
            VALUES (@sessionId, 'section', 5, 'P', 'P - Plan', 'Practice a short breathing break after work.')
            """, new { sessionId = therapySessionId }, tx);

        await tx.CommitAsync();
        Console.WriteLine("Demo data successfully added to all tables.");
        Console.WriteLine($"Therapist: {TherapistEmail} / {Password}");
        Console.WriteLine($"Client: {ClientEmail} / {Password}");
        Console.WriteLine("Password for both accounts: MindCareDemo123!");
        return 0;
    }
}
