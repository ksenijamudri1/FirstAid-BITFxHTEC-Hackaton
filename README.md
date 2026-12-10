# MindCare 🟣

Dve aplikacije nad istom bazom i istim backendom:

1. **Mobilna aplikacija za klijente:** klijent razgovara sa AI chatbotom o svom raspoloženju, a AI u pozadini beleži svoje mišljenje o osećanjima.
2. **Portal za psihoterapeute (samo desktop):** pretraga pacijenata, karton, sesije uživo sa notebook beleškama u stilu Jupyter-a, transkript i AI analiza emocija, pregled AI chat sesija iz mobilne aplikacije sa komentarima terapeuta i trendovi.

- **Baza:** PostgreSQL (`database/schema.sql`)
- **Backend:** C# .NET 8 Minimal API (`backend/MindCare.Api`)
- **Frontend:** HTML + CSS + JavaScript, bez build koraka (`frontend/` = klijenti, `frontend/therapist/` = psihoterapeuti)
- **AI:** `emotion2vec+ large` analizira kratke audio segmente pacijenta u sesijama uživo; tekstualni chatbot i dalje koristi placeholder

Spisak potrebnog softvera i funkcionalnih zahteva: [REQUIREMENTS.md](REQUIREMENTS.md).

---

## Struktura projekta

```
Hackaton/
├─ database/
│  └─ schema.sql                    # sve tabele (idempotentno, backend je izvršava pri startu)
├─ backend/
│  └─ MindCare.Api/
│     ├─ Program.cs                 # konfiguracija, JWT, CORS, serviranje frontenda
│     ├─ appsettings.json           # connection string, JWT ključ, port, putanje
│     ├─ Ai/
│     │  ├─ IAiChatService.cs               # ugovor za tekstualni AI chat
│     │  ├─ PlaceholderAiChatService.cs     # privremeni chat / tekstualna analiza
│     │  ├─ IAudioEmotionRecognizer.cs       # ugovor za analizu audio emocija
│     │  └─ Emotion2VecClient.cs             # klijent lokalnog emotion2vec servisa
│     ├─ Data/                      # konekcija + automatsko kreiranje baze/šeme
│     ├─ Endpoints/                 # API rute za klijente i terapeute
│     ├─ Models/                    # DTO-ovi
│     └─ Services/                  # lozinke, JWT, šabloni beleški
├─ emotion-service/
│  ├─ app.py                        # FastAPI servis za emotion2vec+ large
│  └─ requirements.txt              # Python zavisnosti
└─ frontend/
   ├─ index.html, home.html, chat.html, history.html, help.html   # MOBILNA APP ZA KLIJENTE
   ├─ css/styles.css                # zajednička paleta boja (koristi je i portal)
   ├─ js/ (api.js, ui.js, auth.js, chat.js)
   ├─ therapist.html                # preusmerenje na portal za terapeute
   └─ therapist/                    # PORTAL ZA PSIHOTERAPEUTE (desktop)
      ├─ index.html                 # prijava (email + lozinka)
      ├─ home.html                  # dugmad: Pretraga pacijenata / Dodaj pacijenta
      ├─ search.html                # živa pretraga + paginacija
      ├─ add-patient.html           # dodavanje pacijenta (+ roditelj za maloletne)
      ├─ patient.html               # karton: podaci, staratelj, Sesije, Trendovi, Započni sesiju
      ├─ live-session.html          # započeta sesija: notebook levo, kontrole snimanja desno
      ├─ notebook.html              # prikaz i izmena završene sesije (Sačuvaj / Otkaži)
      ├─ desktop-only.html          # poruka za telefone
      ├─ css/portal.css
      └─ js/ (device-guard.js, core.js, audio-api.js, search.js, patient.js, charts.js,
              notebook.js, live-session.js, notebook-page.js)
```

---

## Pokretanje (korak po korak)

### 1. Instaliraj preduslove
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [PostgreSQL](https://www.postgresql.org/download/) (zapamti lozinku za korisnika `postgres` iz instalacije)

Provera:
```powershell
dotnet --list-sdks
```

### 2. Podesi konekciju ka bazi
Otvori `backend/MindCare.Api/appsettings.json` i upiši svoju lozinku za PostgreSQL:

```json
"ConnectionStrings": {
  "Default": "Host=localhost;Port=5432;Database=mindcare;Username=postgres;Password=TVOJA_LOZINKA"
}
```

Preporučeno: promeni i `Jwt:Key` u neki dugačak tajni string (najmanje 32 znaka).

> Bazu **ne moraš ručno da praviš**. Backend pri startu sam kreira bazu `mindcare` ako ne postoji i izvrši `database/schema.sql`. Šema je idempotentna: postojeća baza se samo dopunjuje novim tabelama, a podaci ostaju.
>
> Ako ipak želiš ručno (npr. u pgAdmin-u), napravi bazu `mindcare`, pokreni `database/schema.sql` nad njom i u `appsettings.json` postavi `"ApplySchemaOnStartup": false`.

### 3. Napravi nalog psihoterapeuta
Psihoterapeuti **nemaju registraciju** u aplikaciji. Nalog se kreira prilikom kupovine proizvoda, uz email, lozinku, PIB (9 cifara) i matični broj firme (8 cifara):

```powershell
cd backend/MindCare.Api
```
```powershell
dotnet run -- create-therapist --email dr.ana@ordinacija.rs --password "Lozinka123" --pib 123456789 --mb 12345678 --name "Ana Marković" --company "Psiho Centar d.o.o."
```

`--name` i `--company` su opcioni.

### Zaboravljena lozinka
Obe stranice za prijavu koriste bezbednu promenu lozinke: šalje se jednokratni link koji ističe za 30 minuta; postojeća lozinka se nikada ne šalje emailom. Za slanje podesi SMTP vrednosti kao promenljive okruženja (tajne ne upisuj u `appsettings.json`):

```powershell
$env:Email__SmtpHost = "smtp.example.com"
$env:Email__SmtpPort = "587"
$env:Email__EnableSsl = "true"
$env:Email__Username = "your-smtp-user"
$env:Email__Password = "your-smtp-password"
$env:Email__From = "MindCare <no-reply@example.com>"
$env:Email__PublicBaseUrl = "http://localhost:5080"
```

U produkciji podesi `Email__PublicBaseUrl` na javni HTTPS URL aplikacije. Zahtevi za slanje linka ograničeni su po IP adresi.

### Pokreni emotion2vec+ servis (za emocije u sesijama uživo)
U posebnom PowerShell prozoru, iz korena projekta:

```powershell
cd emotion-service
py -3.11 -m venv .venv
.\.venv\Scripts\python.exe -m pip install --upgrade pip
.\.venv\Scripts\python.exe -m pip install torch torchaudio --index-url https://download.pytorch.org/whl/cpu
.\.venv\Scripts\python.exe -m pip install -r requirements.txt
.\.venv\Scripts\python.exe -c "import torch, torchaudio; print('PyTorch', torch.__version__)"
.\.venv\Scripts\python.exe -m uvicorn app:app --host 127.0.0.1 --port 8001
```

A Python 3.11 virtual environment is recommended for FunASR. If you already made `.venv`, run this from `emotion-service` to install PyTorch into that same environment: `.\.venv\Scripts\python.exe -m pip install torch torchaudio --index-url https://download.pytorch.org/whl/cpu`. Then rerun the requirements and import-check commands. The CPU build needs no CUDA setup. For an NVIDIA GPU, choose a matching PyTorch CUDA build instead of the CPU index and set `EMOTION2VEC_DEVICE=cuda:0`. First startup downloads the model weights from ModelScope. Backend podešava adresu kroz `Ai:EmotionServiceUrl` (podrazumevano `http://127.0.0.1:8001/`). Bez ovog servisa transkripcija i ostale funkcije rade, ali AI predlog emocije neće biti dostupan.

Model analizira do 10 sekundi govora pacijenta odjednom. Audio segmenti se prosleđuju podešenom servisu i privremeno normalizuju u WAV; sirovi audio se ne čuva u bazi, dok se oznaka emocije i izvedene metrike po segmentu (procena visine glasa, RMS nivo, govorna aktivnost i pauze) čuvaju radi prikaza trendova po sesiji. Izveštaj poredi segment sa medijanom sesijskih proseka iz najmanje tri ranije sesije i sa medijanom prva tri analizirana segmenta tekuće sesije; poređenja bez dovoljno podataka se izostavljaju. Tišina i pozadinski šum bez dovoljno pouzdanih glasovnih okvira preskaču se bez AI izveštaja; tihi/šapatni govor može biti teže detektovati. Metrike opisuju snimljeni signal i zavise od mikrofona/okruženja, pa ne utvrđuju emociju ili kliničko stanje. Pokreni servis samo na poverenom računaru/mreži i pribavi odgovarajući pristanak pre obrade osetljivog terapijskog zvuka.

### 4. Pokreni backend
```powershell
cd backend/MindCare.Api
dotnet run
```

Backend radi na **http://localhost:5080** i istovremeno servira oba frontenda.

### 5. Otvori aplikacije
| Aplikacija | Adresa | Napomena |
|------------|--------|----------|
| Zajednička prijava | http://localhost:5080 | Automatski prepoznaje ulogu; klijentska aplikacija je prilagođena telefonu, terapeutski portal računaru |

> Frontend može da se otvori i posebno (npr. VS Code *Live Server*). Tada automatski šalje zahteve API-ju na `http://localhost:5080`. Drugu adresu API-ja možeš postaviti sa `window.MINDCARE_API_BASE`.

### 6. Isprobaj ceo tok
1. **Klijent (telefon):** registruj se, klikni „Započni sesiju” i napiši npr. *„Baš sam nervozna zbog posla i ne mogu da spavam”*.
2. **Terapeut (računar):** prijavi se na `http://localhost:5080`, izaberi „Dodaj pacijenta” i unesi **isti email** koji klijent koristi u aplikaciji.
3. Otvori karton pacijenta. Pod „Sesije” je AI chat sesija iz mobilne aplikacije (roze oznaka). Otvori je, dodaj komentar ispod poruke pacijenta ili ispod AI analize i klikni „Sačuvaj”.
4. U kartonu klikni **„Započni sesiju”**, popuni temu, tip beleški i trajanje, pa klikni „Pokreni”. Na stranici sesije:
   - levo se popunjavaju sekcije šablona beleški (npr. SOAP); čuvaju se automatski,
   - desno „Započni snimanje”: govor se pretvara u tekst (Chrome/Edge); približno svakih 10 sekundi glas pacijenta šalje se emotion2vec+ servisu za oprezan predlog emocije,
   - transkripcija se čuva nezavisno od modela; ako model nije dostupan, transkript i ostale funkcije nastavljaju da rade,
   - „Ručni unos u transkript” radi u svakom pregledaču,
   - „Završi sesiju” zamućuje pozadinu i nudi „Zatvori sesiju” ili „Uredi beleške”.
5. Kartica **„Trendovi”**: raspoloženje kroz vreme, nivoi rizika, učestalost emocija i spisak parametara koje će dati pravi AI model.

**Mikrofon** radi u Chrome/Edge na `localhost` ili `https` adresi (pregledač traži dozvolu).

---

## Pravila u portalu za psihoterapeute

- **Samo desktop:** `therapist/js/device-guard.js` se učitava pre prikaza svake stranice portala i preusmerava telefone i tablete na `desktop-only.html`.
- **Transkript i AI komentari se ne mogu menjati.** Ni frontend (ćelije su „samo za čitanje”) ni backend (odbija izmenu bilo čega osim sekcija beleški i komentara terapeuta) to ne dozvoljavaju.
- **Komentari terapeuta** idu ispod onoga što je pacijent rekao ili ispod AI komentara. Terapeut ih dodaje u toku sesije (automatsko čuvanje) ili kasnije kroz karton (dugmad „Sačuvaj” / „Otkaži”).
- **Povezivanje sa mobilnom aplikacijom ide preko email-a.** AI chat sesije klijenta prikazuju se u kartonu pacijenta koji ima isti email. Klijent ništa ne menja u aplikaciji.
- **Nalog klijenta pri dodavanju pacijenta je opcionalan.** Unos lozinke i potvrde (najmanje 8 karaktera) kreira nalog za mobilnu aplikaciju; lozinka se čuva kao PBKDF2 hash. Ako klijent već ima nalog, oba polja ostavite prazna — postojeći nalog se ne menja.
- **Terapeut vidi samo svoje pacijente.**
- **Tipovi beleški** (`Services/NoteTemplates.cs`): SOAP, DAP, BIRP, GIRP, PIE, prvi intervju (Intake) i slobodne beleške. Svaki šablon određuje ćelije notebook-a.

---

## API (kratak pregled)

### Mobilna aplikacija (klijent)
| Metoda | Putanja | Opis |
|--------|---------|------|
| POST | `/api/auth/register` | Registracija klijenta `{ email, password, confirmPassword, fullName, dateOfBirth, role: "client" }` |
| POST | `/api/auth/login` | Zajednička prijava `{ email, password }` (uloga se prepoznaje iz naloga; `role` je opcionalan) → `{ token, user }` |
| GET | `/api/me` | Trenutni korisnik |
| GET / POST | `/api/sessions` | Spisak sesija / nova sesija + pozdrav bota |
| GET | `/api/sessions/{id}` | Sesija sa porukama |
| POST | `/api/sessions/{id}/messages` | `{ content, inputType }` → odgovor bota (+ pozadinska AI analiza) |
| POST | `/api/sessions/{id}/end` | Korisnik napustio chat |

### Portal za psihoterapeute
| Metoda | Putanja | Opis |
|--------|---------|------|
| POST | `/api/therapist/auth/login` | Zastarela kompatibilna ruta za prijavu terapeuta; frontend koristi zajedničku `/api/auth/login` rutu |
| GET | `/api/therapist/me` | Terapeut + podaci o firmi |
| GET | `/api/therapist/note-templates` | Šabloni beleški |
| GET | `/api/therapist/patients?q=&page=&pageSize=` | Pretraga po početku imena/prezimena, paginacija |
| POST | `/api/therapist/patients` | Dodaj pacijenta (+ `guardian` za maloletne) |
| GET | `/api/therapist/patients/{id}` | Karton |
| GET | `/api/therapist/patients/{id}/sessions` | Sve sesije (uživo + AI chat) |
| GET | `/api/therapist/patients/{id}/trends` | Podaci za trendove |
| POST | `/api/therapist/sessions` | Započni sesiju uživo `{ patientId, topic, noteTemplate, plannedDurationMin }` |
| GET | `/api/therapist/sessions/{id}` | Sesija uživo + ćelije notebook-a |
| POST | `/api/therapist/sessions/{id}/transcript` | Segment transkripta `{ speaker, content, offsetSeconds }` |
| POST | `/api/therapist/sessions/{id}/emotion-audio` | Multipart audio pacijenta `{ audio, speaker, offsetSeconds }` → AI predlog emocije |
| PUT | `/api/therapist/sessions/{id}/notebook` | Čuvanje beleški i komentara |
| POST | `/api/therapist/sessions/{id}/end` | Kraj sesije |
| GET | `/api/therapist/ai-sessions/{id}` | AI chat sesija pacijenta + komentari terapeuta |
| PUT | `/api/therapist/ai-sessions/{id}/notebook` | Čuvanje komentara na AI chat sesiji |

Zaštićene rute traže zaglavlje `Authorization: Bearer <token>`. `GET /api/health` služi za proveru rada servera.

---

## Baza podataka

| Tabela | Sadržaj |
|--------|---------|
| `users` | Klijenti i psihoterapeuti (email, heš lozinke, ime, datum rođenja, uloga) |
| `therapist_profiles` | PIB i matični broj firme psihoterapeuta |
| `patients` | Karton: ime, prezime, email, telefon, datum rođenja, pol (vodi ga terapeut) |
| `patient_guardians` | Roditelj/staratelj maloletnog pacijenta |
| `chat_sessions` | AI chat sesije iz mobilne aplikacije + zbirni AI zaključak |
| `chat_messages` | Poruke AI chata (korisnik / asistent, tekst ili glas) |
| `ai_insights` | Mišljenje AI modela za svaku poruku klijenta |
| `ai_session_comments` | Komentari terapeuta na AI chat sesijama (ispod poruke ili AI zaključka) |
| `therapy_sessions` | Sesije uživo: tema, tip beleški, planirano trajanje, početak/kraj, zbirni AI zaključak |
| `session_cells` | Ćelije notebook-a: `section` (beleške), `transcript`, `ai` (analiza emocija), `comment` |
| `therapist_clients` | *Zastarelo* (prva verzija). Podaci se automatski prenose u `patients` |

---

## AI modeli

### Emocije iz govora u sesijama uživo
`emotion-service/app.py` pokreće FunASR/ModelScope `iic/emotion2vec_plus_large` kao lokalni servis. Backend šalje samo audio segmente koji su označeni kao govor pacijenta na `/api/therapist/sessions/{id}/emotion-audio`; transkript i govorna prepoznatljivost ostaju na postojećem Web Speech API toku. Neuspešna analiza ne blokira čuvanje transkripta. Modelov rezultat je samo moguća emocija, bez izmišljenog raspoloženja, nivoa rizika ili kliničkog zaključka.

Model nije validiran za srpski jezik niti kliničku upotrebu u ovom projektu. Procene treba tretirati kao neobaveznu pomoć terapeutu, a ne kao činjenicu ili dijagnozu. Audio se ne čuva u aplikacionoj bazi; Python servis koristi privremene fajlove koji se brišu posle analize. Servis radi lokalno podrazumevano, ali proveri `Ai:EmotionServiceUrl` ako menjaš mrežno podešavanje.

### Tekstualni AI chat
`IAiChatService` i `PlaceholderAiChatService` i dalje upravljaju pozdravom, odgovorima chatbota i tekstualnim analizama mobilnih chat poruka. Pri odgovoru chatbotu se prosleđuju najviše tri prethodne AI-chat sesije istog klijenta, sa najviše četiri skraćene korisničke poruke po sesiji; placeholder koristi ponavljane teme da bi predložio pitanje za povezivanje sa ranijim razgovorima. Ovo je pravilo bazirano na ključnim rečima, nije generativni model niti klinička procena. Zaseban interfejs `IAudioEmotionRecognizer` upravlja emotion2vec analizom govora; zamena jednog servisa ne menja drugi. Prilikom dodavanja drugog tekstualnog chat modela, zadrži odgovarajući API ključ van koda (npr. `dotnet user-secrets` ili promenljiva okruženja).

---

## Česti problemi

| Problem | Rešenje |
|---------|---------|
| `password authentication failed for user "postgres"` | Pogrešna lozinka u `appsettings.json` → `ConnectionStrings:Default`. |
| `Failed to connect to 127.0.0.1:5432` | PostgreSQL servis nije pokrenut (Windows: *Services* → `postgresql-x64-…` → Start). |
| Port 5080 je zauzet | Promeni `Urls` u `appsettings.json` i `applicationUrl` u `Properties/launchSettings.json`, kao i adresu u `frontend/js/api.js` i `frontend/therapist/js/core.js`. |
| Ne mogu da se prijavim na portal | Nalog terapeuta mora biti napravljen komandom `create-therapist` (korak 3). Klijentski nalozi ne rade na portalu. |
| Portal na računaru prikazuje „samo na računaru” | Isključi emulaciju telefona u DevTools-u (`F12`, pa ikonica telefona). |
| AI sesije klijenta se ne vide u kartonu | Email pacijenta u kartonu mora biti isti kao email naloga u mobilnoj aplikaciji. |
| Mikrofon / transkripcija ne radi | Koristi Chrome ili Edge preko `http://localhost:5080` i dozvoli mikrofon. Ručni unos u transkript radi uvek. |
| „Server nije dostupan” na frontendu | Backend nije pokrenut ili radi na drugom portu. |

---

## Napomene
- Aplikacija **nije zamena za stručnu pomoć**; stranica „Pomoć” sadrži uputstva za krizne situacije.
- Automatska transkripcija koristi Web Speech API pregledača. Noviji Chrome uzima izabrani mikrofon; stariji pregledači koriste podrazumevani mikrofon sistema, a indikator nivoa uvek prikazuje izabrani.
- Za produkciju: promeni `Jwt:Key`, ograniči CORS (`AllowAnyOrigin` je samo za razvoj), koristi HTTPS i dodaj pristanak klijenta pre nego što terapeut vidi njegove AI sesije (sada je veza samo preko email-a).
