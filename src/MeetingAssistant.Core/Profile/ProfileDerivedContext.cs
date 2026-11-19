using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace MeetingAssistant.Core.Profile;

public enum ProfileSectionKind { Resume, JobDescription, AdditionalBackground }

public sealed record ProfileChunk(int Index, string Heading, string Text, int EstimatedTokens);

/// <summary>
/// Reusable derived form of one document: section-aware chunks for excerpt retrieval and a local extractive outline
/// (headings, role/date lines, skills). The outline copies original lines verbatim so names, dates and qualifications are
/// never paraphrased. Built once per content hash and cached.
/// </summary>
public sealed class DerivedDocument
{
    public required string Hash { get; init; }
    public required IReadOnlyList<ProfileChunk> Chunks { get; init; }
    public required string Outline { get; init; }
    public required int TotalTokens { get; init; }
    public required int OutlineTokens { get; init; }
}

public static partial class TokenEstimator
{
    /// <summary>
    /// Conservative token estimate (over-counts rather than under-counts): the larger of characters/3 and UTF-8 bytes/4.
    /// Gemini averages roughly 4 characters per token for English; Devanagari uses more bytes per character.
    /// </summary>
    public static int Estimate(string? text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        int byChars = (int)Math.Ceiling(text.Length / 3.0);
        int byBytes = (int)Math.Ceiling(Encoding.UTF8.GetByteCount(text) / 4.0);
        return Math.Max(byChars, byBytes);
    }
}

public static partial class DocumentDeriver
{
    public const int TargetChunkChars = 1200;

    private static readonly string[] KnownHeadings =
    {
        "summary", "professional summary", "profile", "objective", "about me", "experience", "work experience", "professional experience",
        "employment", "employment history", "work history", "projects", "key projects", "personal projects", "skills", "technical skills",
        "core skills", "education", "certifications", "certificates", "achievements", "awards", "publications", "languages", "interests",
        "responsibilities", "key responsibilities", "requirements", "qualifications", "minimum qualifications", "preferred qualifications",
        "nice to have", "about the role", "about us", "about the company", "what you'll do", "what you will do", "what we're looking for",
        "who you are", "benefits", "the role", "role overview", "job description", "duties", "tech stack", "contact",
    };

    public static string Hash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text ?? "")));

    public static DerivedDocument Derive(string text)
    {
        var lines = (text ?? "").Split('\n');
        var sections = new List<(string Heading, List<string> Lines)>();
        var current = (Heading: "Top", Lines: new List<string>());
        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();
            if (IsHeading(line))
            {
                if (current.Lines.Any(l => l.Trim().Length > 0) || current.Heading != "Top") sections.Add(current);
                current = (CleanHeading(line), new List<string>());
                continue;
            }
            current.Lines.Add(line);
        }
        sections.Add(current);

        var chunks = new List<ProfileChunk>();
        var outline = new StringBuilder();
        foreach (var (heading, sectionLines) in sections)
        {
            var nonEmpty = sectionLines.Where(l => l.Trim().Length > 0).ToList();
            if (nonEmpty.Count == 0 && heading == "Top") continue;

            // Outline: heading + verbatim key lines.
            outline.Append("## ").Append(heading).Append('\n');
            var keyLines = new List<string>();
            bool isSkills = heading.Contains("skill", StringComparison.OrdinalIgnoreCase) || heading.Contains("tech stack", StringComparison.OrdinalIgnoreCase);
            for (int i = 0; i < nonEmpty.Count; i++)
            {
                var l = nonEmpty[i].Trim();
                bool key = i == 0 || DateRegex().IsMatch(l) || (isSkills && i < 6) || (heading == "Top" && i < 4) || LooksLikeRoleLine(l);
                if (key && !keyLines.Contains(l)) keyLines.Add(l);
                if (keyLines.Count >= 14) break;
            }
            foreach (var k in keyLines) outline.Append(k).Append('\n');
            int omitted = nonEmpty.Count - keyLines.Count;
            if (omitted > 0) outline.Append($"(+{omitted} more line(s) in this section)\n");

            // Chunks: split the section on paragraphs/lines into ~TargetChunkChars pieces, each labelled with its heading.
            var buffer = new StringBuilder();
            void Flush()
            {
                var body = buffer.ToString().Trim();
                if (body.Length == 0) return;
                var chunkText = $"[{heading}]\n{body}";
                chunks.Add(new ProfileChunk(chunks.Count, heading, chunkText, TokenEstimator.Estimate(chunkText)));
                buffer.Clear();
            }
            foreach (var l in sectionLines)
            {
                if (buffer.Length + l.Length + 1 > TargetChunkChars && buffer.Length > 0 && (l.Trim().Length == 0 || l.TrimStart().StartsWith('-') || buffer.Length > TargetChunkChars * 1.5))
                    Flush();
                buffer.Append(l).Append('\n');
            }
            Flush();
        }

        var outlineText = outline.ToString().Trim();
        return new DerivedDocument
        {
            Hash = Hash(text ?? ""),
            Chunks = chunks,
            Outline = outlineText,
            TotalTokens = TokenEstimator.Estimate(text),
            OutlineTokens = TokenEstimator.Estimate(outlineText),
        };
    }

    internal static bool IsHeading(string line)
    {
        var t = line.Trim();
        if (t.Length == 0 || t.Length > 60) return false;
        if (t.StartsWith("#", StringComparison.Ordinal)) return true;
        var bare = t.TrimEnd(':').Trim().ToLowerInvariant();
        if (KnownHeadings.Contains(bare)) return true;
        int letters = t.Count(char.IsLetter);
        return letters >= 4 && t.Length <= 40 && t.Where(char.IsLetter).All(char.IsUpper) && !DateRegex().IsMatch(t);
    }

    private static string CleanHeading(string line) => line.Trim().TrimStart('#').Trim().TrimEnd(':').Trim();

    private static bool LooksLikeRoleLine(string l) =>
        l.Length <= 120 && !l.StartsWith('-') && !l.StartsWith('•') &&
        (l.Contains(" | ", StringComparison.Ordinal) || l.Contains(" — ", StringComparison.Ordinal) || l.Contains(" – ", StringComparison.Ordinal) || l.Contains(" at ", StringComparison.Ordinal));

    [GeneratedRegex(@"\b(19|20)\d{2}\b|\b(present|current|till date|ongoing)\b|\b(jan|feb|mar|apr|may|jun|jul|aug|sep|sept|oct|nov|dec)[a-z]*\.?\s+\d{2,4}\b", RegexOptions.IgnoreCase)]
    internal static partial Regex DateRegex();
}

/// <summary>Picks the most relevant chunks for a question using simple keyword overlap (BM25-like, local, free).</summary>
public static partial class ExcerptRetriever
{
    private static readonly HashSet<string> Stopwords = new(StringComparer.Ordinal)
    {
        "the", "a", "an", "and", "or", "of", "to", "in", "on", "for", "with", "is", "are", "was", "were", "be", "you", "your", "me", "my", "i",
        "what", "how", "why", "when", "where", "which", "who", "can", "could", "would", "will", "do", "does", "did", "tell", "about", "explain",
        "this", "that", "it", "as", "at", "by", "from", "we", "our", "us", "please", "describe", "give", "some", "any", "have", "has", "had",
        "kya", "hai", "ka", "ki", "ke", "mein", "aur", "aap", "apne", "batao", "bataiye",
    };

    private static readonly string[] PersonalCues =
        { "yourself", "your experience", "your project", "your role", "contribution", "you did", "you worked", "resume", "background", "achievement", "tell me about", "walk me through", "why should", "strength", "weakness", "challenge", "conflict" };

    public static IReadOnlyList<string> Terms(string text) =>
        WordRegex().Matches((text ?? "").ToLowerInvariant()).Select(m => m.Value).Where(w => w.Length > 1 && !Stopwords.Contains(w)).ToList();

    public static double Score(ProfileChunk chunk, IReadOnlyList<string> queryTerms, bool personalQuestion)
    {
        var chunkTerms = Terms(chunk.Text);
        if (chunkTerms.Count == 0) return 0;
        var counts = chunkTerms.GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());
        double score = 0;
        foreach (var q in queryTerms.Distinct())
        {
            if (counts.TryGetValue(q, out var tf)) score += (tf * 2.2) / (tf + 1.2);
        }
        if (personalQuestion)
        {
            var h = chunk.Heading.ToLowerInvariant();
            if (h.Contains("experience") || h.Contains("project") || h.Contains("employment") || h.Contains("work")) score += 1.5;
            if (h.Contains("summary") || h.Contains("profile") || h == "top") score += 1.0;
        }
        return score;
    }

    public static bool IsPersonalQuestion(string question)
    {
        var q = (question ?? "").ToLowerInvariant();
        return PersonalCues.Any(c => q.Contains(c, StringComparison.Ordinal));
    }

    [GeneratedRegex(@"[\p{L}\p{M}\p{Nd}+#.]+")]
    private static partial Regex WordRegex();
}
