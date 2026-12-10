using System.Text;

namespace MindCare.Api.Ai;

/// <summary>
/// PLACEHOLDER - NIJE pravi AI model.
/// Koristi jednostavna pravila (ključne reči) da bi aplikacija radila od početka do kraja:
/// odgovara korisniku, nudi brze savete (Quick Tips) i upisuje "zaključke" za psihoterapeuta.
/// Zameniti pravom implementacijom <see cref="IAiChatService"/>.
/// </summary>
public class PlaceholderAiChatService : IAiChatService
{
    public PlaceholderAiChatService(IConfiguration config)
    {
        ModelName = config["Ai:ModelName"] ?? "placeholder-rules-v1";
    }

    public string ModelName { get; }

    // ------------------------------------------------------------------
    // Brzi saveti (po uzoru na "Quick Tips" - isključivo tekstualno)
    // ------------------------------------------------------------------
    private static class Tips
    {
        public const string Breath =
            "🌬️ Udahni duboko: udah kroz nos 4 sekunde, zadrži dah 4 sekunde, izdah kroz usta 6 sekundi. Ponovi 5 puta.";
        public const string ShiftThinking =
            "💡 Promeni tok misli: \"Ne mogu da predvidim budućnost, pa nema smisla da nagađam.\" Pokušaj da misao zameniš onom koja je blaža prema tebi.";
        public const string Ground =
            "🌿 Uzemlji se (5-4-3-2-1): imenuj 5 stvari koje vidiš, 4 koje možeš da dodirneš, 3 koje čuješ, 2 koje mirišeš i 1 koju možeš da okusiš.";
        public const string Count =
            "🔢 Polako broj unazad od 100 do 0. Za izazov, oduzimaj po 7.";
        public const string Walk =
            "🚶 Mali korak: izađi u šetnju od 10 minuta i obrati pažnju na okolinu.";
        public const string Bite =
            "🍎 Mali korak: popij čašu vode i pojedi nešto lagano - telo i um su povezani.";
        public const string Unwind =
            "☕ Opusti se: skuvaj čaj, isključi obaveštenja na 15 minuta i samo budi tu.";
        public const string ReachOut =
            "🤝 Javi se nekome kome veruješ - prijatelju ili članu porodice. Ne moraš sve sam/a.";
        public const string Sleep =
            "🌙 Pred spavanje: sat vremena bez ekrana, prigušeno svetlo i nekoliko sporih udisaja.";
        public const string Gratitude =
            "✨ Zapiši tri stvari koje su danas bile dobre, ma koliko male bile.";
        public const string GetHelp =
            "🆘 Ako si u krizi: idi u najbližu bolnicu ili hitnu službu (194), odmah se javi bliskoj osobi i pozovi lokalnu kriznu liniju. Dugme \"Pomoć\" u donjem desnom uglu ima više informacija.";
    }

    // ------------------------------------------------------------------
    // Rečnik ključnih reči (bez dijakritika, mala slova)
    // ------------------------------------------------------------------
    private record Category(string Key, string Label, int Mood, string[] Words, string[] Tips, string[] Replies);

    private static readonly string[] CrisisWords =
    {
        "samoubist", "ubijem se", "ubiti se", "ne zelim da zivim", "nema smisla ziveti", "nauditi sebi",
        "povredim sebe", "secem se", "kraj svemu", "suicid", "kill myself", "end my life"
    };

    private static readonly Category[] Categories =
    {
        new("anxiety", "anksiozno", 4,
            new[] { "anksio", "nervoz", "strah", "plasim", "brin", "panik", "stres", "napet", "uznemir", "nemir", "anxious", "worried" },
            new[] { Tips.Breath, Tips.Ground, Tips.ShiftThinking },
            new[]
            {
                "Zvuči kao da te nešto baš pritiska i da ti misli ne daju mira. To je naporno, i dobro je što o tome pričaš.",
                "Razumem - kada nas uhvati briga, sve izgleda veće nego što jeste. Hajde da prvo malo smirimo telo."
            }),
        new("sadness", "tužno", 3,
            new[] { "tuz", "plac", "usamlj", "sam sam", "sama sam", "prazn", "depres", "bezvolj", "beznad", "lose", "nisam dobro", "nije dobro", "lonely" },
            new[] { Tips.ReachOut, Tips.Walk, Tips.Gratitude },
            new[]
            {
                "Žao mi je što se tako osećaš. Tvoja osećanja su važna i u redu je biti tužan/tužna.",
                "Hvala ti što deliš ovo sa mnom. Ponekad samo izgovaranje onoga što osećamo malo olakša teret."
            }),
        new("anger", "ljutito", 4,
            new[] { "ljut", "besan", "besn", "iznervir", "mrzim", "frustr", "angry" },
            new[] { Tips.Breath, Tips.Walk, Tips.Count },
            new[]
            {
                "Ljutnja je normalna reakcija kada nešto nije u redu. Hajde da je prvo malo spustimo, pa da vidimo šta je ispod nje.",
                "Razumem da si iznerviran/a. Važno je da tu energiju ne zadržiš u sebi."
            }),
        new("tired", "iscrpljeno", 4,
            new[] { "umor", "iscrp", "nesanic", "ne mogu da spavam", "ne spavam", "bez energij", "tired", "exhausted" },
            new[] { Tips.Sleep, Tips.Unwind, Tips.Bite },
            new[]
            {
                "Zvuči kao da si potrošen/a. Umor utiče i na raspoloženje, pa je važno da budeš blag/a prema sebi.",
                "Kada smo iscrpljeni, sve deluje teže. Hajde da vidimo kako da ti malo vratiš energiju."
            }),
        new("positive", "pozitivno", 8,
            new[] { "dobro", "srecn", "odlicn", "super", "mirn", "zadovolj", "opust", "bolje", "lepo", "good", "happy", "great" },
            new[] { Tips.Gratitude, Tips.Walk },
            new[]
            {
                "Drago mi je da to čujem! 😊 Šta je doprinelo tome da se osećaš ovako?",
                "To je odlično! Vredi zastati i primetiti dobre trenutke."
            }),
    };

    private static readonly Random Rng = Random.Shared;

    // ------------------------------------------------------------------
    // IAiChatService
    // ------------------------------------------------------------------
    public Task<string> GetGreetingAsync(string userFirstName, CancellationToken ct = default)
    {
        var greeting =
            $"Zdravo {userFirstName}! 👋 Drago mi je što si tu. Kako se osećaš danas? " +
            "Da li postoji nešto što te muči ili o čemu bi želeo/la da pričamo? " +
            "Možeš da mi pišeš ili da pričaš preko mikrofona.";
        return Task.FromResult(greeting);
    }

    public Task<string> GetReplyAsync(AiChatContext context, CancellationToken ct = default)
    {
        var lastUser = LastUserMessage(context);
        var text = Normalize(lastUser);

        if (ContainsAny(text, CrisisWords))
        {
            return Task.FromResult(
                "Veoma mi je žao što prolaziš kroz ovo i drago mi je što si mi rekao/la. Tvoja bezbednost je sada najvažnija.\n\n" +
                Tips.GetHelp + "\n\nDa li je neko sada sa tobom ili u blizini?");
        }

        var matched = Match(text);
        var sb = new StringBuilder();

        if (matched.Count == 0)
        {
            sb.Append(Pick(new[]
            {
                "Hvala ti što deliš. Možeš li mi reći malo više o tome kako se to odražava na tebe?",
                "Razumem. Kako se zbog toga osećaš - više napeto, tužno, ili nešto treće?",
                "Slušam te. Šta ti je u ovom trenutku najteže?"
            }));
            sb.Append("\n\nAko ti prija, evo jedne male vežbe:\n").Append(Tips.Breath);
            AppendContinuityQuestion(sb, context);
            return Task.FromResult(sb.ToString());
        }

        var main = matched[0];
        sb.Append(Pick(main.Replies));

        var tips = matched.SelectMany(c => c.Tips).Distinct().Take(2).ToList();
        if (main.Key != "positive")
            sb.Append("\n\nEvo nekoliko stvari koje mogu da pomognu odmah:\n");
        else
            sb.Append("\n\nAko želiš da zadržiš ovaj osećaj:\n");
        sb.Append(string.Join("\n", tips));

        sb.Append("\n\n").Append(Pick(new[]
        {
            "Kako ti ovo zvuči?",
            "Da li želiš da pričamo još o tome šta se desilo?",
            "Javi mi kako se osećaš nakon toga."
        }));
        AppendContinuityQuestion(sb, context);

        return Task.FromResult(sb.ToString());
    }

    public Task<AiMessageAnalysis> AnalyzeMessageAsync(AiChatContext context, CancellationToken ct = default)
    {
        var lastUser = LastUserMessage(context);
        var text = Normalize(lastUser);

        if (ContainsAny(text, CrisisWords))
        {
            return Task.FromResult(new AiMessageAnalysis(
                "krizno", 1, new[] { "očaj", "beznađe" }, "high",
                "[PLACEHOLDER] Poruka sadrži izraze koji mogu ukazivati na rizik od samopovređivanja. " +
                "Preporučuje se hitan kontakt sa klijentom.",
                new[] { Tips.GetHelp }));
        }

        var matched = Match(text);
        if (matched.Count == 0)
        {
            return Task.FromResult(new AiMessageAnalysis(
                "neutralno", 5, Array.Empty<string>(), "low",
                "[PLACEHOLDER] Nisu prepoznate izražene emocije u poruci. Klijent opisuje situaciju bez jasnih emotivnih markera.",
                new[] { Tips.Breath }));
        }

        var main = matched[0];
        var score = (int)Math.Round(matched.Average(c => c.Mood));
        var negativeCount = matched.Count(c => c.Key != "positive");
        var risk = negativeCount >= 2 || score <= 3 ? "medium" : "low";
        var emotions = matched.Select(c => c.Label).ToArray();

        var observation =
            $"[PLACEHOLDER] Klijent deluje {main.Label} (procena raspoloženja {score}/10). " +
            $"Prepoznate emocije: {string.Join(", ", emotions)}. " +
            (risk == "medium"
                ? "Više negativnih signala u istoj poruci - pratiti razvoj u narednim sesijama."
                : "Nema znakova akutnog rizika.");

        return Task.FromResult(new AiMessageAnalysis(
            main.Label, score, emotions, risk, observation,
            matched.SelectMany(c => c.Tips).Distinct().Take(2).ToArray()));
    }

    public Task<AiSessionSummary> SummarizeSessionAsync(AiChatContext context,
        IReadOnlyList<AiMessageAnalysis> analyses, CancellationToken ct = default)
    {
        if (analyses.Count == 0)
            return Task.FromResult(new AiSessionSummary("[PLACEHOLDER] Još nema dovoljno podataka.", 5, "low"));

        var avg = (int)Math.Round(analyses.Average(a => a.MoodScore));
        var risk = analyses.Any(a => a.RiskLevel == "high") ? "high"
                 : analyses.Any(a => a.RiskLevel == "medium") ? "medium" : "low";

        var dominant = analyses.SelectMany(a => a.Emotions)
            .GroupBy(e => e).OrderByDescending(g => g.Count()).Take(3).Select(g => g.Key).ToList();

        var first = analyses[0].MoodScore;
        var last = analyses[^1].MoodScore;
        var trend = last > first ? "raspoloženje se tokom sesije popravilo"
                  : last < first ? "raspoloženje se tokom sesije pogoršalo"
                  : "raspoloženje je bilo stabilno tokom sesije";

        var summary =
            $"[PLACEHOLDER] {analyses.Count} poruka analizirano. Prosečno raspoloženje {avg}/10; {trend}. " +
            (dominant.Count > 0 ? $"Dominantne emocije: {string.Join(", ", dominant)}. " : "") +
            (risk == "high" ? "UPOZORENJE: detektovani signali visokog rizika." : "");

        return Task.FromResult(new AiSessionSummary(summary.Trim(), avg, risk));
    }

    // ------------------------------------------------------------------
    // Pomoćne metode
    // ------------------------------------------------------------------
    private static string LastUserMessage(AiChatContext ctx) =>
        ctx.History.LastOrDefault(m => m.Role == "user")?.Content ?? "";

    private static void AppendContinuityQuestion(StringBuilder reply, AiChatContext context)
    {
        var previousSessions = context.PreviousSessions;
        if (previousSessions is not { Count: > 0 }) return;

        var previousTheme = previousSessions
            .SelectMany(session => session.RecentUserMessages)
            .SelectMany(message => Match(Normalize(message)))
            .GroupBy(category => category.Key)
            .OrderByDescending(group => group.Count())
            .Select(group => group.First())
            .FirstOrDefault();

        var currentThemes = Match(Normalize(LastUserMessage(context)))
            .Select(category => category.Key)
            .ToHashSet(StringComparer.Ordinal);

        reply.Append("\n\nDa povežemo sa ranijim AI razgovorima: ");
        if (previousTheme is null)
        {
            reply.Append("da li se nešto o čemu smo ranije pričali nadovezuje na ovo što se dešava sada?");
            return;
        }

        reply.Append(currentThemes.Contains(previousTheme.Key)
            ? $"ranije si pominjao/la da se osećaš {previousTheme.Label}. Da li je ovo povezano s tim ili se sada nešto promenilo?"
            : $"ranije smo razgovarali o tome da se osećaš {previousTheme.Label}. Da li vidiš neku vezu između toga i ovoga što se dešava sada?");
    }

    // Negacije koje poništavaju "pozitivne" reči (npr. "nisam dobro", "nemirno")
    private static readonly string[] Negations =
        { "nisam dobro", "nije dobro", "ne bas", "nije mi dobro", "nisam srecn", "nemir", "ne osecam se dobro", "nije lepo" };

    private static List<Category> Match(string normalized)
    {
        var negated = ContainsAny(normalized, Negations);
        return Categories
            .Where(c => !(negated && c.Key == "positive"))
            .Select(c => (c, hits: c.Words.Count(w => normalized.Contains(w))))
            .Where(x => x.hits > 0)
            .OrderByDescending(x => x.hits)
            .Select(x => x.c)
            .ToList();
    }

    private static bool ContainsAny(string text, IEnumerable<string> words) => words.Any(text.Contains);

    private static string Pick(string[] options) => options[Rng.Next(options.Length)];

    private static string Normalize(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s.ToLowerInvariant())
        {
            sb.Append(ch switch
            {
                'č' or 'ć' => "c",
                'š' => "s",
                'ž' => "z",
                'đ' => "dj",
                _ => ch.ToString()
            });
        }
        return sb.ToString();
    }
}
