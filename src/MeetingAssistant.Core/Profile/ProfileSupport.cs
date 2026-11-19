using System.Text.RegularExpressions;
using MeetingAssistant.Core.Settings;

namespace MeetingAssistant.Core.Profile;

/// <summary>
/// Local, heuristic safety net (not a guarantee): flags numbers/percentages/money amounts in a generated answer that do not
/// appear in the user's resume, additional background, job description or the question. These are candidates for
/// fabricated metrics and are shown to the user as a warning.
/// </summary>
public static partial class AnswerFactCheck
{
    public static IReadOnlyList<string> FindUnsupportedNumbers(string answer, ProfilePromptContext? profile, string question)
    {
        if (string.IsNullOrWhiteSpace(answer)) return Array.Empty<string>();
        var sources = (question ?? "") + "\n" + string.Join("\n", profile?.Blocks.Select(b => b.Text) ?? Enumerable.Empty<string>());
        var known = NumberRegex().Matches(sources).Select(m => Canon(m.Value)).ToHashSet(StringComparer.Ordinal);

        // Ignore numbers inside code blocks and placeholders like [metric].
        var prose = CodeFence().Replace(answer, " ");
        prose = Placeholder().Replace(prose, " ");
        var flagged = new List<string>();
        foreach (Match m in NumberRegex().Matches(prose))
        {
            var canon = Canon(m.Value);
            if (canon.Length == 0 || known.Contains(canon)) continue;
            if (IsTrivial(m.Value)) continue;
            if (!flagged.Contains(m.Value.Trim())) flagged.Add(m.Value.Trim());
        }
        return flagged;
    }

    private static bool IsTrivial(string value)
    {
        // Single small integers ("2 services", "STAR has 4 parts", list numbering) are too noisy to flag.
        var digits = new string(value.Where(char.IsDigit).ToArray());
        bool hasUnit = value.Contains('%') || value.Contains('$') || value.Contains('₹') || value.Contains('x', StringComparison.OrdinalIgnoreCase)
                       || value.Contains('k', StringComparison.OrdinalIgnoreCase) || value.Contains("lakh", StringComparison.OrdinalIgnoreCase)
                       || value.Contains("crore", StringComparison.OrdinalIgnoreCase) || value.Contains('m', StringComparison.OrdinalIgnoreCase);
        return !hasUnit && digits.Length <= 1;
    }

    private static string Canon(string value) => new string(value.Where(c => char.IsDigit(c) || c is '.' or '%').ToArray()).Trim('.');

    [GeneratedRegex(@"(?:[$₹€£]\s?)?\d[\d,]*(?:\.\d+)?\s?(?:%|x\b|k\b|m\b|lakh|crore|million|billion)?", RegexOptions.IgnoreCase)]
    private static partial Regex NumberRegex();

    [GeneratedRegex(@"```[\s\S]*?(```|$)")]
    private static partial Regex CodeFence();

    [GeneratedRegex(@"\[[^\]\n]{1,40}\]")]
    private static partial Regex Placeholder();
}

public static class ProfileMigration
{
    /// <summary>
    /// v1.0 stored an optional plain-text "background" in settings.json. Move it into the profile's Additional Background
    /// (applied and enabled, so answers behave as before), persist it encrypted if the user had asked to remember it, and
    /// remove the plain-text copy. Returns true when something was migrated.
    /// </summary>
    public static bool MigrateLegacyBackground(ISettingsService settings, ProfileContextService profile, ProfileStore? store)
    {
        var s = settings.Current;
        if (string.IsNullOrWhiteSpace(s.Background)) return false;

        if (string.IsNullOrWhiteSpace(profile.AdditionalText))
        {
            profile.SetText(ProfileSectionKind.AdditionalBackground, DocumentTextExtractor.Normalize(s.Background));
            profile.SetEnabled(true);
            profile.Apply();
        }

        bool remember = s.RememberBackground || s.RememberProfile;
        if (remember && store is not null) store.Save(profile.ToPersisted());
        settings.Save(settings.Current with { Background = "", RememberBackground = false, RememberProfile = remember && store is not null });
        return true;
    }
}
