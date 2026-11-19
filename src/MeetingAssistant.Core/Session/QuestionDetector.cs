using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MeetingAssistant.Core.Session;

public enum UtteranceKind { Question, Statement, GreetingOrFiller, MeetingLogistics }

public sealed record UtteranceClassification(UtteranceKind Kind, string Reason)
{
    public bool IsQuestion => Kind == UtteranceKind.Question;
}

/// <summary>
/// Local, free heuristic that recognises completed questions and requests for explanation in English, Hindi
/// (Devanagari) and Hinglish (Roman script), including imperatives without a question mark ("Explain closures").
/// It deliberately ignores greetings, filler and meeting logistics ("can you hear me?").
/// </summary>
public static partial class QuestionDetector
{
    private static readonly string[] GreetingsAndFiller =
    {
        "hi", "hello", "hey", "hii", "good morning", "good afternoon", "good evening", "thanks", "thank you", "thank you so much",
        "ok", "okay", "okay okay", "yeah", "yes", "yep", "no", "nope", "right", "sure", "alright", "all right", "great", "cool", "nice", "perfect",
        "hmm", "hm", "uh", "um", "uhh", "umm", "ah", "oh", "so", "well", "fine", "got it", "i see", "makes sense", "bye", "see you",
        "namaste", "namaskar", "haan", "han", "ji", "haan ji", "theek hai", "thik hai", "accha", "achha", "acha", "shukriya", "dhanyavaad",
        "नमस्ते", "हाँ", "हां", "जी", "ठीक है", "अच्छा", "धन्यवाद", "शुक्रिया",
        "hi everyone", "hello everyone", "hey everyone", "hi all", "hello all", "good morning everyone", "how are you", "how are you doing",
        "how's it going", "nice to meet you", "welcome", "let's begin", "let's start", "shall we start",
    };

    private static readonly string[] Logistics =
    {
        "can you hear me", "can you all hear me", "am i audible", "are you able to hear me", "is my voice clear", "can you see my screen",
        "is my screen visible", "are you able to see my screen", "you are on mute", "you're on mute", "are you there", "is everyone here",
        "can everyone hear me", "is the audio okay", "is my audio okay", "can you hear me now", "meri awaaz aa rahi hai", "awaaz aa rahi hai",
        "screen dikh rahi hai", "क्या मेरी आवाज़ आ रही है", "can i share my screen", "should i share my screen", "let me share my screen",
        "can you see me", "is my video on", "can we start", "shall we begin", "are we recording", "is this being recorded",
    };

    private static readonly HashSet<string> FirstPersonStarts = new(StringComparer.Ordinal)
    {
        "i", "we", "i'm", "we're", "i've", "we've", "i'll", "we'll", "i'd", "we'd", "let's", "let", "my", "our", "im",
    };

    private static readonly string[] FirstPersonRequests =
    {
        "want to know", "would like to know", "'d like to know", "like to understand", "want to understand", "am curious", "i'm curious",
        "want you to", "would like you to", "'d like you to", "like to hear", "want to hear", "wondering",
    };

    private static readonly string[] EnglishQuestionStarts =
    {
        "what", "what's", "whats", "why", "how", "how's", "when", "where", "which", "who", "whom", "whose",
        "is", "are", "was", "were", "do", "does", "did", "can", "could", "would", "will", "should", "shall", "have", "has", "had", "may", "might",
        "isn't", "aren't", "don't", "doesn't", "didn't", "can't", "couldn't", "wouldn't", "won't", "shouldn't",
    };

    private static readonly string[] RequestPhrases =
    {
        "explain", "describe", "tell me", "tell us", "walk me through", "walk us through", "talk about", "talk me through", "elaborate",
        "define", "compare", "contrast", "give me an example", "give an example", "give us an example", "share an example", "share your thoughts",
        "difference between", "differences between", "pros and cons", "what about", "how about", "help me understand", "clarify",
        "illustrate", "outline", "summarize", "summarise", "list the", "name some", "name a few", "write a", "implement", "design a", "how would you",
        "how do you", "how did you", "what would you", "why would you", "why did you", "can you", "could you", "would you", "i'd like to know",
        "i want to know", "i would like to know", "i'm curious", "any idea", "your thoughts on", "your view on", "your opinion on",
    };

    private static readonly string[] HinglishMarkers =
    {
        "kya", "kyaa", "kyu", "kyun", "kyon", "kaise", "kaisa", "kaisi", "kab", "kahan", "kahaan", "kaun", "kaunsa", "kaun sa", "kitna", "kitne", "kitni",
        "batao", "bataiye", "bataye", "bataen", "bataiyega", "samjhao", "samjhaiye", "samjha sakte", "samjhayein", "bata sakte", "bata sakti",
        "explain karo", "explain kariye", "explain kijiye", "kya hai", "kya hota", "kya hote", "kya aap", "kya tum", "farak", "fark", "matlab kya",
    };

    private static readonly string[] HindiMarkers =
    {
        "क्या", "क्यों", "क्यूँ", "कैसे", "कैसा", "कैसी", "कब", "कहाँ", "कहां", "कौन", "कौनसा", "कितना", "कितने", "कितनी",
        "बताइए", "बताइये", "बताओ", "बताएं", "बताएँ", "समझाइए", "समझाइये", "समझाओ", "समझाएं", "अंतर", "फर्क",
    };

    public static UtteranceClassification Classify(string? text)
    {
        var raw = (text ?? string.Empty).Trim();
        if (raw.Length == 0) return new(UtteranceKind.GreetingOrFiller, "empty");

        string norm = Normalize(raw);
        var words = norm.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool hasQuestionMark = raw.Contains('?') || raw.Contains('？');

        foreach (var l in Logistics)
        {
            if (norm == l || (norm.StartsWith(l, StringComparison.Ordinal) && words.Length <= l.Split(' ').Length + 3))
                return new(UtteranceKind.MeetingLogistics, "meeting logistics");
        }

        if (IsOnlyFiller(norm, words))
            return new(UtteranceKind.GreetingOrFiller, "greeting or filler");

        // Strip leading discourse fillers ("so", "okay so", "um") before looking at the first real word.
        var core = StripLeadingFiller(words);
        if (core.Length == 0) return new(UtteranceKind.GreetingOrFiller, "filler only");
        string coreText = string.Join(' ', core);

        if (hasQuestionMark && core.Length >= 2)
            return new(UtteranceKind.Question, "question mark");

        // First-person narration ("I can explain that later", "What I did was...") is not a question unless it
        // explicitly asks for something ("I'd like to know...", "I want you to explain...").
        bool firstPerson = FirstPersonStarts.Contains(core[0]) ||
                           (core.Length >= 2 && core[0] is "what" or "how" or "why" or "when" or "where" && FirstPersonStarts.Contains(core[1]));
        if (firstPerson)
        {
            foreach (var phrase in FirstPersonRequests)
            {
                if (coreText.Contains(phrase, StringComparison.Ordinal)) return new(UtteranceKind.Question, $"first-person request '{phrase}'");
            }
            return new(UtteranceKind.Statement, "first-person statement");
        }

        if (core.Length >= 2 && EnglishQuestionStarts.Contains(core[0]) && !LooksLikeStatementAfterAuxiliary(core))
            return new(UtteranceKind.Question, "interrogative start");

        foreach (var phrase in RequestPhrases)
        {
            if (ContainsPhrase(coreText, phrase) && core.Length >= 2)
                return new(UtteranceKind.Question, $"request phrase '{phrase}'");
        }

        foreach (var marker in HindiMarkers)
        {
            if (ContainsPhrase(coreText, marker) && core.Length >= 2)
                return new(UtteranceKind.Question, "Hindi question marker");
        }

        foreach (var marker in HinglishMarkers)
        {
            if (ContainsPhrase(coreText, marker) && core.Length >= 2)
                return new(UtteranceKind.Question, "Hinglish question marker");
        }

        return new(UtteranceKind.Statement, "no question cues");
    }

    /// <summary>"I was wondering…" style statements that start with an auxiliary but are not questions are rare; keep the hook small.</summary>
    private static bool LooksLikeStatementAfterAuxiliary(string[] core) =>
        core.Length >= 2 && core[0] is "will" or "have" or "had" or "has" && core[1] is "to" or "been";

    private static bool IsOnlyFiller(string norm, string[] words)
    {
        if (GreetingsAndFiller.Contains(norm)) return true;
        if (words.Length > 6) return false;
        // Every word (or adjacent pair) is a filler/greeting token.
        int i = 0;
        while (i < words.Length)
        {
            if (i + 1 < words.Length && GreetingsAndFiller.Contains(words[i] + " " + words[i + 1])) { i += 2; continue; }
            if (GreetingsAndFiller.Contains(words[i]) || words[i] is "everyone" or "all" or "guys" or "sir" or "ma'am" or "maam" or "team") { i++; continue; }
            return false;
        }
        return true;
    }

    private static readonly HashSet<string> LeadingFiller = new(StringComparer.Ordinal)
    {
        "so", "okay", "ok", "um", "uh", "umm", "uhh", "well", "alright", "right", "and", "now", "next", "accha", "achha", "acha",
        "toh", "haan", "great", "cool", "fine", "thanks",
    };

    private static string[] StripLeadingFiller(string[] words)
    {
        int i = 0;
        while (i < words.Length - 1 && LeadingFiller.Contains(words[i])) i++;
        return words[i..];
    }

    private static bool ContainsPhrase(string text, string phrase) =>
        text == phrase || text.StartsWith(phrase + " ", StringComparison.Ordinal) || text.EndsWith(" " + phrase, StringComparison.Ordinal)
        || text.Contains(" " + phrase + " ", StringComparison.Ordinal);

    /// <summary>Lower-case, punctuation removed (apostrophes kept), whitespace collapsed. Keeps Devanagari intact.</summary>
    public static string Normalize(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var ch in text.Normalize(NormalizationForm.FormC))
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (char.IsLetterOrDigit(ch) || cat is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark || ch is '\'' or '’')
                sb.Append(ch == '’' ? '\'' : char.ToLowerInvariant(ch));
            else
                sb.Append(' ');
        }
        return WhitespaceRegex().Replace(sb.ToString(), " ").Trim();
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
