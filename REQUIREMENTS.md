# MindCare - zahtevi (requirements)

## 1. Softver potreban za pokretanje

| Alat | Verzija | Napomena |
|------|---------|----------|
| .NET SDK | **8.0** ili noviji | https://dotnet.microsoft.com/download/dotnet/8.0 — proveri sa `dotnet --list-sdks` |
| PostgreSQL | **14+** (testirano sa 18) | https://www.postgresql.org/download/ — potreban korisnik sa pravom `CREATE DATABASE` (npr. `postgres`) |
| Python | **3.11 preporučen** (samo za emotion2vec) | Lokalni FastAPI servis, FunASR i PyTorch; instaliraj PyTorch build za OS/GPU |
| Web pregledač | Chrome / Edge (preporučeno) | Unos glasom i transkripcija sesija koriste Web Speech API koji podržavaju Chrome i Edge |
| Računar (desktop/laptop) | širina ekrana ≥ 1024 px | Portal za psihoterapeute ne radi na telefonu i tabletu |
| Internet (samo prvi put) | — | Za `dotnet restore` (NuGet paketi) i Google font *Nunito* (bez interneta se koristi sistemski font) |

## 2. NuGet paketi (backend)

Instaliraju se automatski komandom `dotnet restore` / `dotnet run` (definisani u `backend/MindCare.Api/MindCare.Api.csproj`):

| Paket | Verzija | Namena |
|-------|---------|--------|
| `Npgsql` | 8.0.5 | PostgreSQL drajver |
| `Dapper` | 2.1.35 | Mapiranje SQL rezultata u C# objekte |
| `Microsoft.AspNetCore.Authentication.JwtBearer` | 8.0.11 | JWT autentifikacija |

Frontend nema zavisnosti (čist HTML, CSS i JavaScript, bez build koraka).

## 3. Funkcionalni zahtevi (iz specifikacije)

### Login i registracija (mobilna aplikacija)
- Jedan ekran za prijavu na kom korisnik bira ulogu: **Klijent** ili **Psihoterapeut**. Izbor „Psihoterapeut” vodi na portal za psihoterapeute; registracija psihoterapeuta ovde nije dozvoljena.
- Prijava: email + lozinka (+ izabrana uloga; nalog mora imati tu ulogu).
- Registracija: email, lozinka, potvrda lozinke, ime, datum rođenja (+ uloga).
- Lozinke se čuvaju heširane (PBKDF2-SHA256, 100.000 iteracija); sesija preko JWT tokena (24h).

### Uvodna strana (klijent)
- Na vrhu: „Zdravo, *Ime*!”.
- Veliko dugme **„Započni sesiju”** na sredini ekrana.
- Dugme **„Pregled check-in sesija”** (View check-in summary) centrirano na dnu ekrana.

### Check-in sesije
- Spisak prethodnih sesija (kao u Claude-u), grupisan po vremenu (Danas, Juče, ...).
- Klik na sesiju otvara chat te sesije.

### Chat sesija
- Klik na „Započni sesiju” odmah otvara novi chat; bot prvi pita kako se korisnik oseća i da li ga nešto muči.
- Korisnik piše tekst ili priča preko mikrofona (govor se pretvara u tekst).
- Bot odgovara i nudi brze smernice (vežbe disanja, promena toka misli, uzemljenje, šetnja...) — **isključivo tekstualno**.
- Strelica nazad u gornjem levom uglu.
- **U pozadini**: za svaku poruku korisnika AI upisuje svoje mišljenje o osećanjima (tabela `ai_insights`) i ažurira zbirni zaključak sesije (kolone `ai_*` u `chat_sessions`). Klijent ovo ne vidi; vidi ga psihoterapeut.

### Pomoć (Get Help)
- Dugme **„Pomoć”** u donjem desnom uglu na svakoj stranici.
- Otvara stranicu sa uputstvima za krizne situacije i dugmetom za poziv hitne pomoći (194).

### Psihoterapeut: portal (samo desktop, `/therapist/`)
- **Samo računar:** telefon ili tablet se preusmerava na stranicu sa porukom da je potrebna prijava preko računara.
- **Prijava:** email i lozinka. **Registracije nema.** Nalog se kreira pri kupovini proizvoda (email, lozinka, PIB i matični broj firme) komandom `create-therapist`.
- **Početna:** dugmad „Pretraga pacijenata” i „Dodaj pacijenta”.
- **Topbar** na svim ostalim stranicama: pretraga, dodavanje pacijenta, a desno odjava.
- **Pretraga pacijenata:**
  - centriran search bar pri vrhu;
  - lista se ažurira dok se kuca, po početku imena ili prezimena („Mar” daje Marko i Marijana, „Mari” samo Marijana);
  - paginacija po 15 ili 20 redova, zavisno od visine ekrana;
  - klik na red otvara karton.
- **Dodavanje pacijenta:**
  - email, ime, prezime, datum rođenja, pol i opcioni telefon;
  - za maloletne (< 18) se pojavljuju obavezna polja za jednog roditelja: ime, prezime i telefon.
- **Karton pacijenta:**
  - lični podaci; za maloletne sekcija „Podaci o staratelju” koja se otvara i zatvara klikom (strelica se okreće);
  - kartica **Sesije**: sve sesije uživo i AI chat, različitih boja. Filteri: tip sesije, datum od/do i tip beleški. Svaka vrsta prikazuje naslov, početak, završetak i trajanje;
  - kartica **Trendovi**: prikazuje raspoloženje/rizik/emocije i po sesiji audio metrike (visina i raspon glasa, RMS nivo, govorna aktivnost i pauze); sirovi audio se ne čuva, a metrike zavise i od uslova snimanja;
  - dugme **Započni sesiju** na desnoj ivici.
- **Kartica „Nova sesija”** na zamućenoj pozadini:
  - sama popunjava pacijenta, datum i vreme;
  - terapeut bira temu (jedna rečenica), tip beleški i trajanje (30/45/60/75/90 min);
  - dugmad „Pokreni” i „Otkaži”.
- **Stranica započete sesije:**
  - levo notebook u stilu Jupyter-a, sa ćelijama prema izabranom šablonu beleški;
  - desno tajmer, podsetnik za kraj sesije (zvuk i/ili automatski kraj), izbor mikrofona sa indikatorom nivoa, „Ko govori” (pacijent/terapeut), snimanje i ručni unos;
  - AI piše transkript i za govor pacijenta dodaje svoje mišljenje o emocijama, kao sugestiju terapeutu;
  - terapeut dodaje komentare u toku sesije;
  - po završetku se pozadina zamuti, a terapeut bira „Zatvori sesiju” ili „Uredi beleške”.
- **Prikaz i izmena sesije:**
  - notebook preko celog ekrana;
  - transkript i AI komentari se ne mogu menjati;
  - terapeut dodaje komentar ispod onoga što je rekao pacijent ili ispod AI komentara;
  - dugmad „Sačuvaj” i „Otkaži”;
  - isto važi i za AI chat sesije iz mobilne aplikacije.
- **Veza sa mobilnom aplikacijom:** AI chat sesije klijenta prikazuju se u kartonu pacijenta sa istim email-om. Klijentska aplikacija nije menjana.

### AI modeli
- Emocije iz govora u sesijama uživo koriste `emotion2vec+ large` preko lokalnog Python servisa (`emotion-service/`); preporučen je Python 3.11 i prvi download modela.
- Tekstualni AI chat i dalje koristi `IAiChatService` / `PlaceholderAiChatService`. Audio model daje samo neobaveznu sugestiju terapeutu; nije validiran za srpski jezik ili kliničku upotrebu.
