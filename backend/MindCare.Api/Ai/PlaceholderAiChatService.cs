using System.Text;

namespace MindCare.Api.Ai;

/// <summary>
/// PLACEHOLDER - NOT a real AI model.
/// Uses simple keyword rules so the app works end to end:
/// it replies to the user, offers Quick Tips and records "insights" for the psychotherapist.
/// Replace with a real implementation of <see cref="IAiChatService"/>.
/// All generated text is in English.
/// </summary>
public class PlaceholderAiChatService : IAiChatService
{
    public PlaceholderAiChatService(IConfiguration config)
    {
        ModelName = config["Ai:ModelName"] ?? "placeholder-rules-v1";
    }

    public string ModelName { get; }

    // ------------------------------------------------------------------
    // Quick Tips (text only)
    // ------------------------------------------------------------------
    private static class Tips
    {
        public const string Breath =
            "🌬️ Take a deep breath: breathe in through your nose for 4 seconds, hold for 4 seconds, breathe out through your mouth for 6 seconds. Repeat 5 times.";
        public const string ShiftThinking =
            "💡 Shift your thinking: \"I can't predict the future, so there's no point in guessing.\" Try replacing the thought with one that is kinder to yourself.";
        public const string Ground =
            "🌿 Ground yourself (5-4-3-2-1): name 5 things you can see, 4 you can touch, 3 you can hear, 2 you can smell and 1 you can taste.";
        public const string Count =
            "🔢 Slowly count backwards from 100 to 0. For a challenge, subtract 7 each time.";
        public const string Walk =
            "🚶 Small step: go for a 10-minute walk and pay attention to your surroundings.";
        public const string Bite =
            "🍎 Small step: drink a glass of water and have something light to eat - body and mind are connected.";
        public const string Unwind =
            "☕ Unwind: make a cup of tea, turn off notifications for 15 minutes and just be present.";
        public const string ReachOut =
            "🤝 Reach out to someone you trust - a friend or a family member. You don't have to do everything alone.";
        public const string Sleep =
            "🌙 Before bed: an hour without screens, dim lighting and a few slow breaths.";
        public const string Gratitude =
            "✨ Write down three things that went well today, no matter how small.";
        public const string GetHelp =
            "🆘 If you are in crisis: go to the nearest hospital or call emergency services (911), contact someone close to you right away, and call or text your local crisis line (988 in the US). The \"Help\" button in the bottom right corner has more information.";
    }

    // ------------------------------------------------------------------
    // Keyword dictionary (lowercase, matched as substrings)
    // ------------------------------------------------------------------
    private record Category(string Key, string Label, int Mood, string[] Words, string[] Tips, string[] Replies);

    private static readonly string[] CrisisWords =
    {
        "suicid", "kill myself", "end my life", "want to die", "don't want to live", "dont want to live",
        "no reason to live", "hurt myself", "harm myself", "self-harm", "self harm", "cut myself", "end it all"
    };

    private static readonly Category[] Categories =
    {
        new("anxiety", "anxious", 4,
            new[] { "anxi", "nervous", "afraid", "scared", "fear", "worr", "panic", "stress", "tense", "uneasy", "restless", "overwhelm" },
            new[] { Tips.Breath, Tips.Ground, Tips.ShiftThinking },
            new[]
            {
                "It sounds like something is really weighing on you and your thoughts won't give you any peace. That's exhausting, and it's good that you're talking about it.",
                "I understand - when worry takes hold, everything seems bigger than it is. Let's start by calming your body a little."
            }),
        new("sadness", "sad", 3,
            new[] { "sad", "cry", "crying", "lonely", "alone", "empty", "depress", "unmotivated", "hopeless", "feel down", "feeling down", "not okay", "not ok", "not good", "miserable" },
            new[] { Tips.ReachOut, Tips.Walk, Tips.Gratitude },
            new[]
            {
                "I'm sorry you're feeling this way. Your feelings matter, and it's okay to be sad.",
                "Thank you for sharing this with me. Sometimes just putting what we feel into words makes the burden a little lighter."
            }),
        new("anger", "angry", 4,
            new[] { "angry", "anger", "mad at", "so mad", "i'm mad", "furious", "annoyed", "irritat", "hate", "frustrat", "pissed" },
            new[] { Tips.Breath, Tips.Walk, Tips.Count },
            new[]
            {
                "Anger is a normal reaction when something isn't right. Let's bring it down a little first, and then see what's underneath it.",
                "I understand that you're upset. It's important not to keep that energy bottled up inside."
            }),
        new("tired", "exhausted", 4,
            new[] { "tired", "exhaust", "insomnia", "can't sleep", "cant sleep", "not sleeping", "no energy", "drained", "worn out", "burned out", "burnt out" },
            new[] { Tips.Sleep, Tips.Unwind, Tips.Bite },
            new[]
            {
                "It sounds like you're worn out. Tiredness affects your mood too, so it's important to be gentle with yourself.",
                "When we're exhausted, everything feels harder. Let's look at how you can get some of your energy back."
            }),
        new("positive", "positive", 8,
            new[] { "good", "happy", "great", "excellent", "awesome", "calm", "content", "relaxed", "better", "nice", "fine", "wonderful" },
            new[] { Tips.Gratitude, Tips.Walk },
            new[]
            {
                "I'm glad to hear that! 😊 What helped you feel this way?",
                "That's great! It's worth pausing to notice the good moments."
            }),
    };

    private static readonly Random Rng = Random.Shared;

    // ------------------------------------------------------------------
    // IAiChatService
    // ------------------------------------------------------------------
    public Task<string> GetGreetingAsync(string userFirstName, CancellationToken ct = default)
    {
        var greeting =
            $"Hi {userFirstName}! 👋 I'm glad you're here. How are you feeling today? " +
            "Is there anything bothering you or anything you'd like to talk about? " +
            "You can type to me or talk using the microphone.";
        return Task.FromResult(greeting);
    }

    public Task<string> GetReplyAsync(AiChatContext context, CancellationToken ct = default)
    {
        var lastUser = LastUserMessage(context);
        var text = Normalize(lastUser);

        if (ContainsAny(text, CrisisWords))
        {
            return Task.FromResult(
                "I'm so sorry you're going through this, and I'm glad you told me. Your safety is the most important thing right now.\n\n" +
                Tips.GetHelp + "\n\nIs someone with you or nearby right now?");
        }

        var matched = Match(text);
        var sb = new StringBuilder();

        if (matched.Count == 0)
        {
            sb.Append(Pick(new[]
            {
                "Thank you for sharing. Can you tell me a bit more about how this is affecting you?",
                "I understand. How does that make you feel - more tense, sad, or something else?",
                "I'm listening. What's the hardest part for you right now?"
            }));
            sb.Append("\n\nIf you'd like, here's a small exercise:\n").Append(Tips.Breath);
            AppendContinuityQuestion(sb, context);
            return Task.FromResult(sb.ToString());
        }

        var main = matched[0];
        sb.Append(Pick(main.Replies));

        var tips = matched.SelectMany(c => c.Tips).Distinct().Take(2).ToList();
        if (main.Key != "positive")
            sb.Append("\n\nHere are a few things that can help right away:\n");
        else
            sb.Append("\n\nIf you'd like to hold on to this feeling:\n");
        sb.Append(string.Join("\n", tips));

        sb.Append("\n\n").Append(Pick(new[]
        {
            "How does that sound to you?",
            "Would you like to talk more about what happened?",
            "Let me know how you feel afterwards."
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
                "crisis", 1, new[] { "despair", "hopelessness" }, "high",
                "[PLACEHOLDER] The message contains expressions that may indicate a risk of self-harm. " +
                "Urgent contact with the client is recommended.",
                new[] { Tips.GetHelp }));
        }

        var matched = Match(text);
        if (matched.Count == 0)
        {
            return Task.FromResult(new AiMessageAnalysis(
                "neutral", 5, Array.Empty<string>(), "low",
                "[PLACEHOLDER] No pronounced emotions were detected in the message. The client describes the situation without clear emotional markers.",
                new[] { Tips.Breath }));
        }

        var main = matched[0];
        var score = (int)Math.Round(matched.Average(c => c.Mood));
        var negativeCount = matched.Count(c => c.Key != "positive");
        var risk = negativeCount >= 2 || score <= 3 ? "medium" : "low";
        var emotions = matched.Select(c => c.Label).ToArray();

        var observation =
            $"[PLACEHOLDER] The client appears {main.Label} (mood estimate {score}/10). " +
            $"Detected emotions: {string.Join(", ", emotions)}. " +
            (risk == "medium"
                ? "Several negative signals in the same message - monitor how this develops in upcoming sessions."
                : "No signs of acute risk.");

        return Task.FromResult(new AiMessageAnalysis(
            main.Label, score, emotions, risk, observation,
            matched.SelectMany(c => c.Tips).Distinct().Take(2).ToArray()));
    }

    public Task<AiSessionSummary> SummarizeSessionAsync(AiChatContext context,
        IReadOnlyList<AiMessageAnalysis> analyses, CancellationToken ct = default)
    {
        if (analyses.Count == 0)
            return Task.FromResult(new AiSessionSummary("[PLACEHOLDER] Not enough data yet.", 5, "low"));

        var avg = (int)Math.Round(analyses.Average(a => a.MoodScore));
        var risk = analyses.Any(a => a.RiskLevel == "high") ? "high"
                 : analyses.Any(a => a.RiskLevel == "medium") ? "medium" : "low";

        var dominant = analyses.SelectMany(a => a.Emotions)
            .GroupBy(e => e).OrderByDescending(g => g.Count()).Take(3).Select(g => g.Key).ToList();

        var first = analyses[0].MoodScore;
        var last = analyses[^1].MoodScore;
        var trend = last > first ? "mood improved during the session"
                  : last < first ? "mood worsened during the session"
                  : "mood was stable during the session";

        var summary =
            $"[PLACEHOLDER] {analyses.Count} {(analyses.Count == 1 ? "message" : "messages")} analyzed. Average mood {avg}/10; {trend}. " +
            (dominant.Count > 0 ? $"Dominant emotions: {string.Join(", ", dominant)}. " : "") +
            (risk == "high" ? "WARNING: high-risk signals detected." : "");

        return Task.FromResult(new AiSessionSummary(summary.Trim(), avg, risk));
    }

    // ------------------------------------------------------------------
    // Helpers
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

        reply.Append("\n\nTo connect this with our earlier AI conversations: ");
        if (previousTheme is null)
        {
            reply.Append("does anything we talked about before relate to what's happening now?");
            return;
        }

        reply.Append(currentThemes.Contains(previousTheme.Key)
            ? $"you mentioned before that you were feeling {previousTheme.Label}. Is this connected to that, or has something changed?"
            : $"we talked before about you feeling {previousTheme.Label}. Do you see any connection between that and what's happening now?");
    }

    // Negations that cancel out "positive" words (e.g. "not good", "not happy")
    private static readonly string[] Negations =
    {
        "not good", "not great", "not happy", "not okay", "not ok", "not fine", "not well", "not feeling well",
        "don't feel good", "dont feel good", "not calm", "unhappy", "no good"
    };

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

    // Lowercase and normalize typographic apostrophes so "can’t" matches "can't".
    private static string Normalize(string s) =>
        s.ToLowerInvariant().Replace('’', '\'').Replace('‘', '\'');
}
