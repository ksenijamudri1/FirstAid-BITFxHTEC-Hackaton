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
            Console.Error.WriteLine("Demo podaci se mogu kreirati samo u Development okruženju.");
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
            Console.Error.WriteLine($"Demo nalozi već postoje (pronađen {existing}); baza nije menjana.");
            return 1;
        }

        var therapistId = await conn.QuerySingleAsync<int>("""
            INSERT INTO users (email, password_hash, full_name, date_of_birth, role)
            VALUES (@email, @hash, 'Dr Ana Testović', NULL, 'psychotherapist') RETURNING id
            """, new { email = TherapistEmail, hash = PasswordHasher.Hash(Password) }, tx);

        await conn.ExecuteAsync("""
            INSERT INTO therapist_profiles (user_id, company_pib, company_registration_no, company_name)
            VALUES (@id, '123456789', '12345678', 'MindCare Demo Ordinacija')
            """, new { id = therapistId }, tx);

        var clientId = await conn.QuerySingleAsync<int>("""
            INSERT INTO users (email, password_hash, full_name, date_of_birth, role)
            VALUES (@email, @hash, 'Mila Testović', DATE '1998-04-12', 'client') RETURNING id
            """, new { email = ClientEmail, hash = PasswordHasher.Hash(Password) }, tx);

        await conn.ExecuteAsync("""
            INSERT INTO therapist_clients (therapist_id, client_id) VALUES (@therapistId, @clientId)
            """, new { therapistId, clientId }, tx);

        var patientId = await conn.QuerySingleAsync<int>("""
            INSERT INTO patients (therapist_id, first_name, last_name, email, phone, date_of_birth, gender)
            VALUES (@therapistId, 'Mila', 'Testović', @email, '+381600000001', DATE '1998-04-12', 'female')
            RETURNING id
            """, new { therapistId, email = ClientEmail }, tx);

        var minorPatientId = await conn.QuerySingleAsync<int>("""
            INSERT INTO patients (therapist_id, first_name, last_name, email, phone, date_of_birth, gender)
            VALUES (@therapistId, 'Luka', 'Primerić', 'luka.primeric@example.test', '+381600000002', DATE '2012-09-20', 'male')
            RETURNING id
            """, new { therapistId }, tx);
        await conn.ExecuteAsync("""
            INSERT INTO patient_guardians (patient_id, first_name, last_name, phone)
            VALUES (@patientId, 'Jelena', 'Primerić', '+381600000003')
            """, new { patientId = minorPatientId }, tx);

        var chatSessionId = await conn.QuerySingleAsync<int>("""
            INSERT INTO chat_sessions (client_id, title, started_at, last_message_at, ended_at,
                                      ai_summary, ai_mood_score, ai_risk_level, ai_updated_at)
            VALUES (@clientId, 'Demo: razgovor o stresu', NOW() - INTERVAL '2 days', NOW() - INTERVAL '2 days',
                    NOW() - INTERVAL '2 days', 'Testni sažetak: klijent opisuje stres na poslu.', 6, 'low', NOW() - INTERVAL '2 days')
            RETURNING id
            """, new { clientId }, tx);

        var userMessageId = await conn.QuerySingleAsync<long>("""
            INSERT INTO chat_messages (session_id, sender, content, input_type, created_at)
            VALUES (@sessionId, 'user', 'Osećam stres zbog posla i teško se opuštam.', 'text', NOW() - INTERVAL '2 days')
            RETURNING id
            """, new { sessionId = chatSessionId }, tx);
        await conn.ExecuteAsync("""
            INSERT INTO chat_messages (session_id, sender, content, input_type, created_at)
            VALUES (@sessionId, 'assistant', 'Žao mi je što prolaziš kroz to. Možemo probati kratku vežbu disanja.', 'text', NOW() - INTERVAL '2 days' + INTERVAL '1 minute')
            """, new { sessionId = chatSessionId }, tx);

        var insightId = await conn.QuerySingleAsync<long>("""
            INSERT INTO ai_insights (session_id, message_id, mood_label, mood_score, emotions, risk_level,
                                     observation, suggested_tips, model_name, created_at)
            VALUES (@sessionId, @messageId, 'napeto', 6, ARRAY['stres', 'napetost'], 'low',
                    'Testni AI uočava stres povezan sa poslom.', ARRAY['sporo disanje', 'kratka šetnja'],
                    'demo-seed', NOW() - INTERVAL '2 days')
            RETURNING id
            """, new { sessionId = chatSessionId, messageId = userMessageId }, tx);

        await conn.ExecuteAsync("""
            INSERT INTO ai_session_comments (chat_session_id, therapist_id, message_id, content)
            VALUES (@sessionId, @therapistId, @messageId, 'Demo komentar terapeuta uz poruku klijenta.')
            """, new { sessionId = chatSessionId, therapistId, messageId = userMessageId }, tx);
        await conn.ExecuteAsync("""
            INSERT INTO ai_session_comments (chat_session_id, therapist_id, insight_id, content)
            VALUES (@sessionId, @therapistId, @insightId, 'Demo komentar terapeuta uz AI uvid.')
            """, new { sessionId = chatSessionId, therapistId, insightId }, tx);

        var therapySessionId = await conn.QuerySingleAsync<int>("""
            INSERT INTO therapy_sessions (patient_id, therapist_id, topic, note_template, planned_duration_min,
                                         status, started_at, ended_at, ai_summary, ai_mood_score, ai_risk_level)
            VALUES (@patientId, @therapistId, 'Upravljanje stresom', 'SOAP', 45, 'completed',
                    NOW() - INTERVAL '1 day', NOW() - INTERVAL '1 day' + INTERVAL '45 minutes',
                    'Testni sažetak sesije uživo.', 7, 'low')
            RETURNING id
            """, new { patientId, therapistId }, tx);

        await conn.ExecuteAsync("""
            INSERT INTO session_cells (therapy_session_id, cell_type, position, section_key, title, content)
            VALUES (@sessionId, 'section', 1, 'S', 'S - Subjektivno', 'Klijent navodi napetost na poslu.')
            """, new { sessionId = therapySessionId }, tx);
        await conn.ExecuteAsync("""
            INSERT INTO session_cells (therapy_session_id, cell_type, position, speaker, content, offset_seconds)
            VALUES (@sessionId, 'transcript', 2, 'patient', 'Voleo/la bih da lakše isključim misli nakon posla.', 30)
            """, new { sessionId = therapySessionId }, tx);
        var aiCellId = await conn.QuerySingleAsync<long>("""
            INSERT INTO session_cells (therapy_session_id, cell_type, position, content, mood_label, mood_score,
                                      emotions, risk_level, model_name)
            VALUES (@sessionId, 'ai', 3, 'Testni uvid: prisutna je napetost.', 'napeto', 6,
                    ARRAY['stres'], 'low', 'demo-seed')
            RETURNING id
            """, new { sessionId = therapySessionId }, tx);
        await conn.ExecuteAsync("""
            INSERT INTO session_cells (therapy_session_id, cell_type, position, anchor_cell_id, content)
            VALUES (@sessionId, 'comment', 4, @anchorId, 'Demo komentar vezan za AI uvid.')
            """, new { sessionId = therapySessionId, anchorId = aiCellId }, tx);
        await conn.ExecuteAsync("""
            INSERT INTO session_cells (therapy_session_id, cell_type, position, section_key, title, content)
            VALUES (@sessionId, 'section', 5, 'P', 'P - Plan', 'Vežbati kratku pauzu za disanje nakon posla.')
            """, new { sessionId = therapySessionId }, tx);

        await tx.CommitAsync();
        Console.WriteLine("Demo podaci uspešno dodati u sve tabele.");
        Console.WriteLine($"Terapeut: {TherapistEmail} / {Password}");
        Console.WriteLine($"Klijent: {ClientEmail} / {Password}");
        Console.WriteLine("Lozinka za oba naloga: MindCareDemo123!");
        return 0;
    }
}
