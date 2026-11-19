using System.Text;

namespace MeetingAssistant.Core.Session;

public enum MdBlockKind { Paragraph, Heading, Bullet, Numbered, Code }

public enum MdInlineKind { Text, Bold, Italic, Code }

public sealed record MdInline(MdInlineKind Kind, string Text);

public sealed record MdBlock(MdBlockKind Kind, IReadOnlyList<MdInline> Inlines, string? CodeLanguage = null, string? Code = null, int Level = 0, string? Marker = null);

/// <summary>
/// Deliberately small Markdown subset for rendering answers: headings, bullet/numbered lists, fenced code blocks,
/// **bold**, *italic* and `inline code`. Links and HTML are shown as plain text (nothing is ever executed or opened).
/// Tolerates incomplete input while an answer is still streaming (an unclosed fence renders as code).
/// </summary>
public static class MarkdownLite
{
    public static IReadOnlyList<MdBlock> Parse(string? markdown)
    {
        var blocks = new List<MdBlock>();
        if (string.IsNullOrEmpty(markdown)) return blocks;

        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var paragraph = new StringBuilder();

        void FlushParagraph()
        {
            if (paragraph.Length == 0) return;
            blocks.Add(new MdBlock(MdBlockKind.Paragraph, ParseInline(paragraph.ToString().Trim())));
            paragraph.Clear();
        }

        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var trimmed = line.TrimStart();

            if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                FlushParagraph();
                string fence = trimmed[..3];
                string lang = trimmed[3..].Trim();
                var code = new StringBuilder();
                i++;
                while (i < lines.Length && !lines[i].TrimStart().StartsWith(fence, StringComparison.Ordinal))
                {
                    if (code.Length > 0) code.Append('\n');
                    code.Append(lines[i]);
                    i++;
                }
                blocks.Add(new MdBlock(MdBlockKind.Code, Array.Empty<MdInline>(), lang.Length == 0 ? null : lang, code.ToString()));
                continue;
            }

            if (trimmed.Length == 0)
            {
                FlushParagraph();
                continue;
            }

            if (trimmed.StartsWith('#'))
            {
                int level = trimmed.TakeWhile(c => c == '#').Count();
                if (level <= 6 && trimmed.Length > level && trimmed[level] == ' ')
                {
                    FlushParagraph();
                    blocks.Add(new MdBlock(MdBlockKind.Heading, ParseInline(trimmed[(level + 1)..].Trim()), Level: level));
                    continue;
                }
            }

            int indent = line.Length - trimmed.Length;
            if (trimmed.Length > 2 && (trimmed[0] is '-' or '*' or '+' or '•') && trimmed[1] == ' ')
            {
                FlushParagraph();
                blocks.Add(new MdBlock(MdBlockKind.Bullet, ParseInline(trimmed[2..].Trim()), Level: indent / 2, Marker: "•"));
                continue;
            }

            int digits = trimmed.TakeWhile(char.IsDigit).Count();
            if (digits is > 0 and <= 3 && trimmed.Length > digits + 1 && trimmed[digits] is '.' or ')' && trimmed[digits + 1] == ' ')
            {
                FlushParagraph();
                blocks.Add(new MdBlock(MdBlockKind.Numbered, ParseInline(trimmed[(digits + 2)..].Trim()), Level: indent / 2, Marker: trimmed[..(digits + 1)]));
                continue;
            }

            if (paragraph.Length > 0) paragraph.Append(' ');
            paragraph.Append(trimmed.TrimEnd());
        }
        FlushParagraph();
        return blocks;
    }

    public static IReadOnlyList<MdInline> ParseInline(string text)
    {
        var result = new List<MdInline>();
        var plain = new StringBuilder();
        int i = 0;

        void FlushPlain()
        {
            if (plain.Length == 0) return;
            result.Add(new MdInline(MdInlineKind.Text, plain.ToString()));
            plain.Clear();
        }

        while (i < text.Length)
        {
            if (text[i] == '`')
            {
                int end = text.IndexOf('`', i + 1);
                if (end > i)
                {
                    FlushPlain();
                    result.Add(new MdInline(MdInlineKind.Code, text[(i + 1)..end]));
                    i = end + 1;
                    continue;
                }
            }
            else if (i + 1 < text.Length && ((text[i] == '*' && text[i + 1] == '*') || (text[i] == '_' && text[i + 1] == '_')))
            {
                string marker = text.Substring(i, 2);
                int end = text.IndexOf(marker, i + 2, StringComparison.Ordinal);
                if (end > i + 2)
                {
                    FlushPlain();
                    result.Add(new MdInline(MdInlineKind.Bold, text[(i + 2)..end]));
                    i = end + 2;
                    continue;
                }
            }
            else if (text[i] == '*' && i + 1 < text.Length && text[i + 1] != ' ')
            {
                int end = text.IndexOf('*', i + 1);
                if (end > i + 1 && text[end - 1] != ' ')
                {
                    FlushPlain();
                    result.Add(new MdInline(MdInlineKind.Italic, text[(i + 1)..end]));
                    i = end + 1;
                    continue;
                }
            }
            plain.Append(text[i]);
            i++;
        }
        FlushPlain();
        return result;
    }
}
