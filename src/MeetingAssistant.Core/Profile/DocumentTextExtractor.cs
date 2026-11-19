using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Exceptions;

namespace MeetingAssistant.Core.Profile;

public enum ExtractionFailure
{
    None,
    Unsupported,
    TooLarge,
    Empty,
    Corrupt,
    PasswordProtected,
    NoExtractableText,
    MacroEnabled,
    TooMuchText,
}

public sealed record ExtractionResult(
    bool Success,
    string Text,
    string SourceName,
    string Format,
    int? PageCount,
    IReadOnlyList<string> Warnings,
    ExtractionFailure Failure,
    string? Message)
{
    public static ExtractionResult Fail(string source, string format, ExtractionFailure failure, string message) =>
        new(false, "", source, format, null, Array.Empty<string>(), failure, message);
}

/// <summary>
/// Local, offline text extraction for PDF (PdfPig), DOCX (Open XML SDK) and TXT. Nothing is executed: PDF JavaScript,
/// actions and annotations are ignored, DOCX macros are never loaded (macro-enabled packages are rejected), embedded
/// objects are skipped, and the document text itself is only data. No OCR is performed.
/// Methods are CPU-bound; call them off the UI thread.
/// </summary>
public static partial class DocumentTextExtractor
{
    public const long MaxFileBytes = 10 * 1024 * 1024;
    public const int MaxTextChars = 300_000;
    public const int MaxPdfPages = 200;
    private const int MinMeaningfulChars = 40;

    public static readonly IReadOnlyList<string> SupportedExtensions = new[] { ".pdf", ".docx", ".txt" };
    public const string FileDialogFilter = "Resume / job description (*.pdf;*.docx;*.txt)|*.pdf;*.docx;*.txt|PDF (*.pdf)|*.pdf|Word document (*.docx)|*.docx|Text (*.txt)|*.txt";

    private static readonly byte[] PdfMagic = "%PDF-"u8.ToArray();
    private static readonly byte[] ZipMagic = { 0x50, 0x4B, 0x03, 0x04 };
    private static readonly byte[] CfbMagic = { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 };

    /// <summary>Checks the extension and size before the file is read.</summary>
    public static ExtractionResult? Precheck(string fileName, long length)
    {
        string ext = Path.GetExtension(fileName).ToLowerInvariant();
        string name = Path.GetFileName(fileName);
        if (ext is ".doc")
            return ExtractionResult.Fail(name, ext, ExtractionFailure.Unsupported,
                "Legacy .doc files are not supported. Open the file in Word and save it as .docx, or paste the text.");
        if (ext is ".docm" or ".dotm")
            return ExtractionResult.Fail(name, ext, ExtractionFailure.MacroEnabled,
                "Macro-enabled Word files are not accepted. Save a copy as a normal .docx (macros are removed), or paste the text.");
        if (!SupportedExtensions.Contains(ext))
            return ExtractionResult.Fail(name, ext, ExtractionFailure.Unsupported,
                $"'{ext}' files are not supported. Use PDF, DOCX or TXT, or paste the text.");
        if (length > MaxFileBytes)
            return ExtractionResult.Fail(name, ext, ExtractionFailure.TooLarge,
                $"The file is {length / 1024.0 / 1024.0:0.0} MB; the limit is {MaxFileBytes / 1024 / 1024} MB. Use a smaller, text-based file or paste the text.");
        if (length == 0)
            return ExtractionResult.Fail(name, ext, ExtractionFailure.Empty, "The file is empty.");
        return null;
    }

    public static ExtractionResult Extract(string fileName, byte[] bytes)
    {
        if (Precheck(fileName, bytes.LongLength) is { } early) return early;
        string ext = Path.GetExtension(fileName).ToLowerInvariant();
        string name = Path.GetFileName(fileName);

        if (StartsWith(bytes, CfbMagic))
        {
            return ExtractionResult.Fail(name, ext, ExtractionFailure.PasswordProtected,
                "This file is password-protected or encrypted (or is an old binary Office file renamed). Remove the password in Word " +
                "(File → Info → Protect Document → Encrypt with Password → clear it), save as .docx, or paste the text.");
        }

        return ext switch
        {
            ".pdf" => ExtractPdf(name, bytes),
            ".docx" => ExtractDocx(name, bytes),
            ".txt" => ExtractTxt(name, bytes),
            _ => ExtractionResult.Fail(name, ext, ExtractionFailure.Unsupported, "Unsupported file type."),
        };
    }

    /// <summary>Normalises pasted or edited text the same way as extracted text.</summary>
    public static ExtractionResult FromPastedText(string? text, string label = "Pasted text")
    {
        var normalized = Normalize(text ?? "");
        if (normalized.Length == 0)
            return ExtractionResult.Fail(label, "text", ExtractionFailure.Empty, "There is no text to use.");
        if (normalized.Length > MaxTextChars)
            return ExtractionResult.Fail(label, "text", ExtractionFailure.TooMuchText,
                $"The text has {normalized.Length:N0} characters; the limit is {MaxTextChars:N0}. Remove unrelated content and try again.");
        return new ExtractionResult(true, normalized, label, "text", null, Array.Empty<string>(), ExtractionFailure.None, null);
    }

    // ------------------------------------------------------------------ PDF

    private static ExtractionResult ExtractPdf(string name, byte[] bytes)
    {
        if (IndexOf(bytes, PdfMagic, 1024) < 0)
            return ExtractionResult.Fail(name, ".pdf", ExtractionFailure.Corrupt, "This file does not look like a PDF (missing %PDF header). It may be damaged or renamed.");

        var warnings = new List<string>();
        var sb = new StringBuilder();
        int pages;
        int emptyPages = 0;
        int imagePages = 0;
        try
        {
            using var document = PdfDocument.Open(bytes, new ParsingOptions());
            pages = document.NumberOfPages;
            int limit = Math.Min(pages, MaxPdfPages);
            if (pages > MaxPdfPages)
                warnings.Add($"Only the first {MaxPdfPages} of {pages} pages were read.");

            for (int i = 1; i <= limit; i++)
            {
                var page = document.GetPage(i);
                string pageText = PdfPageToText(page);
                if (pageText.Count(c => !char.IsWhiteSpace(c)) < 5)
                {
                    emptyPages++;
                    if (SafeHasImages(page)) imagePages++;
                    continue;
                }
                if (sb.Length > 0) sb.Append("\n\n");
                sb.Append(pageText);
            }
        }
        catch (PdfDocumentEncryptedException)
        {
            return ExtractionResult.Fail(name, ".pdf", ExtractionFailure.PasswordProtected,
                "This PDF is password-protected. Save an unprotected copy (or print to PDF) and upload that, or paste the text.");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (ex.Message.Contains("encrypt", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase))
                return ExtractionResult.Fail(name, ".pdf", ExtractionFailure.PasswordProtected,
                    "This PDF is password-protected or encrypted in a way that cannot be read. Save an unprotected copy, or paste the text.");
            return ExtractionResult.Fail(name, ".pdf", ExtractionFailure.Corrupt,
                $"The PDF could not be read (it may be damaged or use an unsupported structure: {ex.GetType().Name}). Re-export it from the original app, or paste the text.");
        }

        var text = Normalize(sb.ToString());
        if (text.Count(c => !char.IsWhiteSpace(c)) < MinMeaningfulChars)
        {
            return ExtractionResult.Fail(name, ".pdf", ExtractionFailure.NoExtractableText,
                "No selectable text was found in this PDF" + (imagePages > 0 ? " (its pages contain only images)" : "") +
                ". It is probably a scanned document. This app does not do OCR: paste the text, or upload a text-based PDF or DOCX exported from your editor.");
        }
        if (emptyPages > 0)
            warnings.Add($"{emptyPages} page(s) had no selectable text (possibly scanned images). Content on those pages is missing — paste it if it matters.");
        if (text.Length > MaxTextChars)
            return ExtractionResult.Fail(name, ".pdf", ExtractionFailure.TooMuchText,
                $"The PDF contains {text.Length:N0} characters of text; the limit is {MaxTextChars:N0}. Upload just the relevant part, or paste it.");
        warnings.Add("Check the preview: multi-column PDF layouts can come out in a mixed reading order.");
        return new ExtractionResult(true, text, name, ".pdf", pages, warnings, ExtractionFailure.None, null);
    }

    private static bool SafeHasImages(Page page)
    {
        try { return page.GetImages().Any(); }
        catch (Exception) { return false; }
    }

    /// <summary>Rebuilds reading-order lines from word positions; large vertical gaps become blank lines.</summary>
    private static string PdfPageToText(Page page)
    {
        var words = page.GetWords().Where(w => !string.IsNullOrWhiteSpace(w.Text)).ToList();
        if (words.Count == 0) return "";

        var lines = new List<List<Word>>();
        foreach (var w in words.OrderByDescending(w => w.BoundingBox.Bottom).ThenBy(w => w.BoundingBox.Left))
        {
            double mid = (w.BoundingBox.Bottom + w.BoundingBox.Top) / 2;
            var line = lines.LastOrDefault();
            if (line is not null)
            {
                var first = line[0].BoundingBox;
                double lineMid = (first.Bottom + first.Top) / 2;
                double height = Math.Max(1, Math.Max(first.Height, w.BoundingBox.Height));
                if (Math.Abs(mid - lineMid) <= height * 0.5)
                {
                    line.Add(w);
                    continue;
                }
            }
            lines.Add(new List<Word> { w });
        }

        var sb = new StringBuilder();
        double? previousBottom = null;
        double previousHeight = 0;
        foreach (var line in lines)
        {
            var ordered = line.OrderBy(w => w.BoundingBox.Left).ToList();
            double top = ordered.Max(w => w.BoundingBox.Top);
            double height = Math.Max(1, ordered.Max(w => w.BoundingBox.Height));
            if (previousBottom is { } pb && pb - top > Math.Max(height, previousHeight) * 1.2) sb.Append('\n');

            var lineText = new StringBuilder();
            Word? prev = null;
            foreach (var w in ordered)
            {
                if (prev is not null)
                {
                    double gap = w.BoundingBox.Left - prev.BoundingBox.Right;
                    double charWidth = Math.Max(1, prev.BoundingBox.Width / Math.Max(1, prev.Text.Length));
                    lineText.Append(gap > charWidth * 4 ? "    " : " ");
                }
                lineText.Append(w.Text);
                prev = w;
            }
            sb.Append(lineText).Append('\n');
            previousBottom = ordered.Min(w => w.BoundingBox.Bottom);
            previousHeight = height;
        }
        return sb.ToString();
    }

    // ------------------------------------------------------------------ DOCX

    private static ExtractionResult ExtractDocx(string name, byte[] bytes)
    {
        if (!StartsWith(bytes, ZipMagic))
            return ExtractionResult.Fail(name, ".docx", ExtractionFailure.Corrupt, "This file is not a valid .docx (it is not a Word Open XML package). It may be damaged or renamed.");

        var warnings = new List<string>();
        var sb = new StringBuilder();
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            using var doc = WordprocessingDocument.Open(stream, false, new OpenSettings { AutoSave = false });
            if (doc.DocumentType is WordprocessingDocumentType.MacroEnabledDocument or WordprocessingDocumentType.MacroEnabledTemplate)
                return ExtractionResult.Fail(name, ".docx", ExtractionFailure.MacroEnabled,
                    "This document is macro-enabled. Save a copy as a normal .docx (without macros), or paste the text.");

            var main = doc.MainDocumentPart;
            var body = main?.Document?.Body;
            if (body is null)
                return ExtractionResult.Fail(name, ".docx", ExtractionFailure.Corrupt, "The document has no readable body.");

            // Contact details are often placed in the page header.
            foreach (var header in main!.HeaderParts)
            {
                var headerText = string.Join("\n", header.Header?.Descendants<Paragraph>().Select(ParagraphText).Where(t => t.Trim().Length > 0) ?? Enumerable.Empty<string>());
                if (headerText.Trim().Length > 0 && !sb.ToString().Contains(headerText, StringComparison.Ordinal))
                    sb.Append(headerText).Append("\n\n");
            }

            AppendBlocks(body, sb);
            if (main.EmbeddedObjectParts.Any() || main.EmbeddedPackageParts.Any())
                warnings.Add("Embedded objects in the document were ignored (only the document text is used).");
        }
        catch (Exception ex) when (ex is OpenXmlPackageException or InvalidDataException or FileFormatException or IOException or InvalidOperationException or System.Xml.XmlException or ArgumentException)
        {
            return ExtractionResult.Fail(name, ".docx", ExtractionFailure.Corrupt,
                $"The .docx could not be read (it may be damaged: {ex.GetType().Name}). Re-save it in Word, or paste the text.");
        }

        var text = Normalize(sb.ToString());
        if (text.Length == 0)
            return ExtractionResult.Fail(name, ".docx", ExtractionFailure.NoExtractableText,
                "No text was found in this document (it may contain only images or text boxes that could not be read). Paste the text instead.");
        if (text.Length > MaxTextChars)
            return ExtractionResult.Fail(name, ".docx", ExtractionFailure.TooMuchText,
                $"The document contains {text.Length:N0} characters; the limit is {MaxTextChars:N0}. Upload just the relevant part, or paste it.");
        return new ExtractionResult(true, text, name, ".docx", null, warnings, ExtractionFailure.None, null);
    }

    private static void AppendBlocks(OpenXmlElement container, StringBuilder sb)
    {
        foreach (var element in container.ChildElements)
        {
            switch (element)
            {
                case Paragraph p:
                {
                    string text = ParagraphText(p).Trim();
                    if (text.Length == 0) { sb.Append('\n'); break; }
                    string? style = p.ParagraphProperties?.ParagraphStyleId?.Val?.Value;
                    bool heading = style is not null && (style.StartsWith("Heading", StringComparison.OrdinalIgnoreCase) || style.Equals("Title", StringComparison.OrdinalIgnoreCase));
                    bool listItem = p.ParagraphProperties?.NumberingProperties is not null || (style?.Contains("List", StringComparison.OrdinalIgnoreCase) ?? false);
                    if (heading) sb.Append("\n## ").Append(text).Append('\n');
                    else if (listItem) sb.Append("- ").Append(text).Append('\n');
                    else sb.Append(text).Append('\n');
                    break;
                }
                case Table table:
                    foreach (var row in table.Elements<TableRow>())
                    {
                        var cells = row.Elements<TableCell>()
                            .Select(c => string.Join(" ", c.Descendants<Paragraph>().Select(ParagraphText).Where(t => t.Trim().Length > 0)).Trim());
                        sb.Append("| ").Append(string.Join(" | ", cells)).Append(" |\n");
                    }
                    sb.Append('\n');
                    break;
                case SdtBlock sdt when sdt.SdtContentBlock is { } content:
                    AppendBlocks(content, sb);
                    break;
            }
        }
    }

    private static string ParagraphText(Paragraph p)
    {
        var sb = new StringBuilder();
        foreach (var node in p.Descendants())
        {
            switch (node)
            {
                case Text t: sb.Append(t.Text); break;          // DeletedText and FieldCode are different types and are skipped
                case TabChar: sb.Append('\t'); break;
                case Break or CarriageReturn: sb.Append('\n'); break;
                case NoBreakHyphen: sb.Append('-'); break;
            }
        }
        return sb.ToString();
    }

    // ------------------------------------------------------------------ TXT

    private static ExtractionResult ExtractTxt(string name, byte[] bytes)
    {
        if (StartsWith(bytes, PdfMagic) || StartsWith(bytes, ZipMagic))
            return ExtractionResult.Fail(name, ".txt", ExtractionFailure.Corrupt, "This file is named .txt but contains a PDF or Office document. Rename it with the correct extension.");

        var warnings = new List<string>();
        string text;
        if (bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF)))
        {
            text = (bytes[0] == 0xFF ? Encoding.Unicode : Encoding.BigEndianUnicode).GetString(bytes, 2, bytes.Length - 2);
        }
        else
        {
            int offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            int sampleLength = Math.Min(bytes.Length, 8192);
            int nulls = 0;
            for (int i = 0; i < sampleLength; i++) if (bytes[i] == 0) nulls++;
            if (nulls > sampleLength / 100 + 1)
                return ExtractionResult.Fail(name, ".txt", ExtractionFailure.Unsupported, "This file looks like binary data, not plain text.");
            try
            {
                text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes, offset, bytes.Length - offset);
            }
            catch (DecoderFallbackException)
            {
                text = Encoding.Latin1.GetString(bytes);
                warnings.Add("The file is not UTF-8; it was read as Western (Latin-1). Check special characters in the preview, or re-save the file as UTF-8.");
            }
        }

        text = Normalize(text);
        if (text.Length == 0)
            return ExtractionResult.Fail(name, ".txt", ExtractionFailure.Empty, "The file contains no text.");
        if (text.Length > MaxTextChars)
            return ExtractionResult.Fail(name, ".txt", ExtractionFailure.TooMuchText, $"The file has {text.Length:N0} characters; the limit is {MaxTextChars:N0}.");
        return new ExtractionResult(true, text, name, ".txt", null, warnings, ExtractionFailure.None, null);
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>Unifies line endings, removes control characters, trims line ends and collapses runs of blank lines.</summary>
    public static string Normalize(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder(text.Length);
        foreach (char c in text.Replace("\r\n", "\n").Replace('\r', '\n'))
        {
            if (c is '\n' or '\t') sb.Append(c);
            else if (c is ' ' or ' ' or ' ') sb.Append(' ');
            else if (c is '​' or '﻿') continue;
            else if (char.IsControl(c)) continue;
            else sb.Append(c);
        }
        var lines = sb.ToString().Split('\n').Select(l => l.TrimEnd());
        var joined = string.Join('\n', lines);
        return BlankLines().Replace(joined, "\n\n").Trim();
    }

    private static bool StartsWith(byte[] bytes, byte[] prefix) => bytes.Length >= prefix.Length && bytes.AsSpan(0, prefix.Length).SequenceEqual(prefix);

    private static int IndexOf(byte[] bytes, byte[] pattern, int searchLimit) =>
        bytes.AsSpan(0, Math.Min(bytes.Length, searchLimit)).IndexOf(pattern);

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex BlankLines();
}
