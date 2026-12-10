-- =====================================================================
--  MindCare - PostgreSQL šema
--  Pokretanje:  psql -U postgres -d mindcare -f database/schema.sql
--  Skripta je idempotentna (može se pokrenuti više puta).
--  Backend je takođe automatski izvršava pri startu (Database:ApplySchemaOnStartup).
-- =====================================================================

-- ---------------------------------------------------------------------
-- Korisnici (klijenti i psihoterapeuti)
-- ---------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS users (
    id              SERIAL PRIMARY KEY,
    email           VARCHAR(255) NOT NULL,
    password_hash   TEXT         NOT NULL,
    full_name       VARCHAR(150) NOT NULL,
    date_of_birth   DATE         NOT NULL,
    role            VARCHAR(20)  NOT NULL CHECK (role IN ('client', 'psychotherapist')),
    created_at      TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);

-- Email je jedinstven bez obzira na velika/mala slova
CREATE UNIQUE INDEX IF NOT EXISTS ux_users_email ON users (LOWER(email));

-- ---------------------------------------------------------------------
-- ZASTARELO: veza psihoterapeut <-> klijent iz prve verzije.
-- Zamenjena tabelom "patients" (podaci se automatski prenose, vidi niže).
-- ---------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS therapist_clients (
    therapist_id    INT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    client_id       INT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    PRIMARY KEY (therapist_id, client_id)
);

-- ---------------------------------------------------------------------
-- Chat sesije (jedna sesija = jedan razgovor sa AI botom)
-- Kolone ai_* čuvaju poslednji ZBIRNI zaključak AI modela za celu sesiju.
-- ---------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS chat_sessions (
    id                  SERIAL PRIMARY KEY,
    client_id           INT          NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    title               VARCHAR(200) NOT NULL DEFAULT 'New session',
    started_at          TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    last_message_at     TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    ended_at            TIMESTAMPTZ  NULL,
    ai_summary          TEXT         NULL,
    ai_mood_score       SMALLINT     NULL CHECK (ai_mood_score BETWEEN 1 AND 10),
    ai_risk_level       VARCHAR(10)  NULL CHECK (ai_risk_level IN ('low', 'medium', 'high')),
    ai_updated_at       TIMESTAMPTZ  NULL
);

CREATE INDEX IF NOT EXISTS ix_chat_sessions_client ON chat_sessions (client_id, last_message_at DESC);

-- Databases created before the English translation still have the old default title.
ALTER TABLE chat_sessions ALTER COLUMN title SET DEFAULT 'New session';

-- ---------------------------------------------------------------------
-- Poruke u sesiji
-- ---------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS chat_messages (
    id              BIGSERIAL PRIMARY KEY,
    session_id      INT          NOT NULL REFERENCES chat_sessions(id) ON DELETE CASCADE,
    sender          VARCHAR(10)  NOT NULL CHECK (sender IN ('user', 'assistant')),
    content         TEXT         NOT NULL,
    input_type      VARCHAR(10)  NOT NULL DEFAULT 'text' CHECK (input_type IN ('text', 'voice')),
    created_at      TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS ix_chat_messages_session ON chat_messages (session_id, created_at);

-- ---------------------------------------------------------------------
-- Zaključci AI modela ("mišljenje" AI-ja o osećanjima korisnika).
-- Upisuje se u pozadini za svaku poruku korisnika; vidi ih samo psihoterapeut.
-- ---------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS ai_insights (
    id                  BIGSERIAL PRIMARY KEY,
    session_id          INT          NOT NULL REFERENCES chat_sessions(id) ON DELETE CASCADE,
    message_id          BIGINT       NULL REFERENCES chat_messages(id) ON DELETE CASCADE,
    mood_label          VARCHAR(50)  NOT NULL,          -- npr. 'anksiozno', 'tužno', 'smireno'
    mood_score          SMALLINT     NOT NULL CHECK (mood_score BETWEEN 1 AND 10),
    emotions            TEXT[]       NOT NULL DEFAULT '{}',
    risk_level          VARCHAR(10)  NOT NULL DEFAULT 'low' CHECK (risk_level IN ('low', 'medium', 'high')),
    observation         TEXT         NOT NULL,          -- tekstualno mišljenje AI modela
    suggested_tips      TEXT[]       NOT NULL DEFAULT '{}',
    model_name          VARCHAR(100) NOT NULL,          -- koji model je dao zaključak
    created_at          TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS ix_ai_insights_session ON ai_insights (session_id, created_at);


-- =====================================================================
--  PORTAL ZA PSIHOTERAPEUTE (desktop)
-- =====================================================================

-- Nalozi psihoterapeuta nemaju datum rođenja (kreiraju se pri kupovini proizvoda)
ALTER TABLE users ALTER COLUMN date_of_birth DROP NOT NULL;

-- ---------------------------------------------------------------------
-- Podaci o firmi psihoterapeuta (unose se pri kupovini proizvoda)
-- PIB = 9 cifara, matični broj firme = 8 cifara
-- ---------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS therapist_profiles (
    user_id                 INT          PRIMARY KEY REFERENCES users(id) ON DELETE CASCADE,
    company_pib             CHAR(9)      NOT NULL CHECK (company_pib ~ '^[0-9]{9}$'),
    company_registration_no CHAR(8)      NOT NULL CHECK (company_registration_no ~ '^[0-9]{8}$'),
    company_name            VARCHAR(200) NULL,
    created_at              TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);

-- ---------------------------------------------------------------------
-- Pacijenti (karton) - vodi ih psihoterapeut.
-- Povezivanje sa mobilnom aplikacijom ide preko email-a: AI sesije klijenta
-- čiji se email poklapa prikazuju se u kartonu.
-- ---------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS patients (
    id              SERIAL       PRIMARY KEY,
    therapist_id    INT          NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    first_name      VARCHAR(100) NOT NULL,
    last_name       VARCHAR(100) NOT NULL,
    email           VARCHAR(255) NOT NULL,
    phone           VARCHAR(30)  NULL,
    date_of_birth   DATE         NOT NULL,
    gender          VARCHAR(10)  NULL CHECK (gender IN ('male', 'female', 'other')),
    created_at      TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_patients_therapist_email ON patients (therapist_id, LOWER(email));
CREATE INDEX IF NOT EXISTS ix_patients_first_name ON patients (therapist_id, LOWER(first_name));
CREATE INDEX IF NOT EXISTS ix_patients_last_name ON patients (therapist_id, LOWER(last_name));

-- Staratelj / roditelj (obavezan za maloletne pacijente)
CREATE TABLE IF NOT EXISTS patient_guardians (
    patient_id      INT          PRIMARY KEY REFERENCES patients(id) ON DELETE CASCADE,
    first_name      VARCHAR(100) NOT NULL,
    last_name       VARCHAR(100) NOT NULL,
    phone           VARCHAR(30)  NOT NULL
);

-- Prenos klijenata dodatih u prethodnoj verziji (tabela therapist_clients je zastarela)
INSERT INTO patients (therapist_id, first_name, last_name, email, date_of_birth)
SELECT tc.therapist_id,
       SPLIT_PART(TRIM(u.full_name), ' ', 1),
       CASE WHEN POSITION(' ' IN TRIM(u.full_name)) > 0
            THEN TRIM(SUBSTRING(TRIM(u.full_name) FROM POSITION(' ' IN TRIM(u.full_name)) + 1))
            ELSE '' END,
       u.email,
       u.date_of_birth
FROM therapist_clients tc
JOIN users u ON u.id = tc.client_id
WHERE u.date_of_birth IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM patients p
                  WHERE p.therapist_id = tc.therapist_id AND LOWER(p.email) = LOWER(u.email));

-- ---------------------------------------------------------------------
-- Sesije uživo (psihoterapeut + pacijent)
-- note_template: SOAP, DAP, BIRP, GIRP, PIE, INTAKE, FREE (vidi NoteTemplates.cs)
-- ---------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS therapy_sessions (
    id                    SERIAL       PRIMARY KEY,
    patient_id            INT          NOT NULL REFERENCES patients(id) ON DELETE CASCADE,
    therapist_id          INT          NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    topic                 VARCHAR(300) NOT NULL,
    note_template         VARCHAR(20)  NOT NULL,
    planned_duration_min  SMALLINT     NOT NULL CHECK (planned_duration_min IN (30, 45, 60, 75, 90)),
    status                VARCHAR(15)  NOT NULL DEFAULT 'in_progress' CHECK (status IN ('in_progress', 'completed')),
    started_at            TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    ended_at              TIMESTAMPTZ  NULL,
    ai_summary            TEXT         NULL,
    ai_mood_score         SMALLINT     NULL CHECK (ai_mood_score BETWEEN 1 AND 10),
    ai_risk_level         VARCHAR(10)  NULL CHECK (ai_risk_level IN ('low', 'medium', 'high'))
);

CREATE INDEX IF NOT EXISTS ix_therapy_sessions_patient ON therapy_sessions (patient_id, started_at DESC);

-- ---------------------------------------------------------------------
-- Ćelije "notebook-a" sesije uživo (kao Jupyter notebook):
--   section    - sekcija šablona beleški (npr. SOAP: S, O, A, P) - piše terapeut
--   transcript - transkript govora (NE MOŽE se menjati)
--   ai         - zaključak AI modela o emocijama (NE MOŽE se menjati)
--   comment    - komentar terapeuta ispod transkripta ili AI ćelije
-- ---------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS session_cells (
    id                  BIGSERIAL    PRIMARY KEY,
    therapy_session_id  INT          NOT NULL REFERENCES therapy_sessions(id) ON DELETE CASCADE,
    cell_type           VARCHAR(12)  NOT NULL CHECK (cell_type IN ('section', 'transcript', 'ai', 'comment')),
    position            INT          NOT NULL DEFAULT 0,
    anchor_cell_id      BIGINT       NULL REFERENCES session_cells(id) ON DELETE CASCADE,
    section_key         VARCHAR(30)  NULL,
    title               VARCHAR(200) NULL,
    content             TEXT         NOT NULL DEFAULT '',
    speaker             VARCHAR(10)  NULL CHECK (speaker IN ('patient', 'therapist')),
    offset_seconds      INT          NULL,
    -- samo za cell_type = 'ai'
    mood_label          VARCHAR(50)  NULL,
    mood_score          SMALLINT     NULL CHECK (mood_score BETWEEN 1 AND 10),
    emotions            TEXT[]       NULL,
    risk_level          VARCHAR(10)  NULL CHECK (risk_level IN ('low', 'medium', 'high')),
    model_name          VARCHAR(100) NULL,
    audio_duration_seconds DOUBLE PRECISION NULL,
    pitch_median_hz     DOUBLE PRECISION NULL,
    pitch_range_hz      DOUBLE PRECISION NULL,
    rms_dbfs            DOUBLE PRECISION NULL,
    speech_activity_percent DOUBLE PRECISION NULL,
    pause_count         INT          NULL,
    pause_duration_seconds DOUBLE PRECISION NULL,
    created_at          TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    updated_at          TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    CHECK (cell_type <> 'comment' OR anchor_cell_id IS NOT NULL)
);

ALTER TABLE session_cells ADD COLUMN IF NOT EXISTS audio_duration_seconds DOUBLE PRECISION NULL;
ALTER TABLE session_cells ADD COLUMN IF NOT EXISTS pitch_median_hz DOUBLE PRECISION NULL;
ALTER TABLE session_cells ADD COLUMN IF NOT EXISTS pitch_range_hz DOUBLE PRECISION NULL;
ALTER TABLE session_cells ADD COLUMN IF NOT EXISTS rms_dbfs DOUBLE PRECISION NULL;
ALTER TABLE session_cells ADD COLUMN IF NOT EXISTS speech_activity_percent DOUBLE PRECISION NULL;
ALTER TABLE session_cells ADD COLUMN IF NOT EXISTS pause_count INT NULL;
ALTER TABLE session_cells ADD COLUMN IF NOT EXISTS pause_duration_seconds DOUBLE PRECISION NULL;

CREATE INDEX IF NOT EXISTS ix_session_cells_session ON session_cells (therapy_session_id, position, id);

-- ---------------------------------------------------------------------
-- Komentari terapeuta na AI chat sesijama iz mobilne aplikacije
-- (ispod poruke pacijenta ili ispod AI zaključka; transkript i AI se ne menjaju)
-- ---------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS ai_session_comments (
    id                BIGSERIAL    PRIMARY KEY,
    chat_session_id   INT          NOT NULL REFERENCES chat_sessions(id) ON DELETE CASCADE,
    therapist_id      INT          NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    message_id        BIGINT       NULL REFERENCES chat_messages(id) ON DELETE CASCADE,
    insight_id        BIGINT       NULL REFERENCES ai_insights(id) ON DELETE CASCADE,
    content           TEXT         NOT NULL,
    created_at        TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    updated_at        TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    CHECK ((message_id IS NULL) <> (insight_id IS NULL))
);

CREATE INDEX IF NOT EXISTS ix_ai_session_comments_session ON ai_session_comments (chat_session_id, therapist_id);

-- ---------------------------------------------------------------------
-- Jednokratni tokeni za bezbednu promenu zaboravljene lozinke
-- ---------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS password_reset_tokens (
    id          BIGSERIAL PRIMARY KEY,
    user_id     INT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    token_hash  CHAR(64) NOT NULL UNIQUE,
    expires_at  TIMESTAMPTZ NOT NULL,
    used_at     TIMESTAMPTZ NULL,
    created_at  TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS ix_password_reset_tokens_user ON password_reset_tokens (user_id, expires_at DESC);
