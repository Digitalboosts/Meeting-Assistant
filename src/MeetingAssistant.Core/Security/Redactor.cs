using System.Text.RegularExpressions;

namespace MeetingAssistant.Core.Security;

/// <summary>Removes credentials from any text before it is displayed in an error or written to a diagnostic log.</summary>
public static partial class Redactor
{
    public const string Mask = "[REDACTED]";

    public static string Redact(string? text, string? knownSecret = null)
    {
        if (string.IsNullOrEmpty(text)) return text ?? string.Empty;
        var result = text;
        if (!string.IsNullOrEmpty(knownSecret) && knownSecret.Length >= 8)
            result = result.Replace(knownSecret, Mask, StringComparison.Ordinal);
        result = GoogleKeyRegex().Replace(result, Mask);
        result = QueryKeyRegex().Replace(result, m => m.Groups[1].Value + Mask);
        result = HeaderKeyRegex().Replace(result, m => m.Groups[1].Value + Mask);
        result = BearerRegex().Replace(result, m => m.Groups[1].Value + Mask);
        return result;
    }

    [GeneratedRegex(@"AIza[0-9A-Za-z_\-]{20,}")]
    private static partial Regex GoogleKeyRegex();

    [GeneratedRegex(@"([?&](?:key|api_key|access_token)=)[^&\s""']+", RegexOptions.IgnoreCase)]
    private static partial Regex QueryKeyRegex();

    [GeneratedRegex(@"(x-goog-api-key\s*[:=]\s*)\S+", RegexOptions.IgnoreCase)]
    private static partial Regex HeaderKeyRegex();

    [GeneratedRegex(@"((?:Bearer|Token)\s+)[A-Za-z0-9._\-]{12,}", RegexOptions.IgnoreCase)]
    private static partial Regex BearerRegex();
}

/// <summary>Supplies the user's API key on demand. Implementations must never log or persist it in plain text.</summary>
public interface IApiKeyProvider
{
    /// <summary>Returns the key or null when none is stored.</summary>
    string? GetApiKey();
}

/// <summary>Secure, user-scoped storage for the Gemini API key (Windows Credential Manager on Windows).</summary>
public interface ISecureCredentialStore : IApiKeyProvider
{
    bool HasApiKey { get; }
    void SaveApiKey(string apiKey);
    bool DeleteApiKey();
    /// <summary>A non-secret hint such as "…x7Qk" for display.</summary>
    string? GetKeyHint();
}
