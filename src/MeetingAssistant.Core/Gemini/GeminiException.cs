using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MeetingAssistant.Core.Gemini;

public enum GeminiErrorKind
{
    MissingApiKey,
    InvalidApiKey,
    PermissionDenied,
    ModelNotFound,
    UnsupportedModality,
    RateLimited,
    QuotaExhausted,
    BillingRequired,
    RegionUnsupported,
    SafetyBlocked,
    InvalidRequest,
    ServerError,
    Timeout,
    Network,
    /// <summary>Could not establish a connection; the request never reached Gemini.</summary>
    ConnectionFailed,
    MalformedResponse,
    StreamInterrupted,
    Cancelled,
}

/// <summary>A classified Gemini failure. Messages are user-facing and never contain the API key.</summary>
public sealed class GeminiException : Exception
{
    public GeminiException(GeminiErrorKind kind, string message, int? httpStatus = null, string? apiCode = null,
        TimeSpan? retryAfter = null, bool requestMayHaveBeenProcessed = false, Exception? inner = null)
        : base(message, inner)
    {
        Kind = kind;
        HttpStatus = httpStatus;
        ApiCode = apiCode;
        RetryAfter = retryAfter;
        RequestMayHaveBeenProcessed = requestMayHaveBeenProcessed;
    }

    public GeminiErrorKind Kind { get; }
    public int? HttpStatus { get; }
    public string? ApiCode { get; }
    public TimeSpan? RetryAfter { get; }

    /// <summary>True when the failure is ambiguous (e.g. timeout after sending) and the request may still be billed.</summary>
    public bool RequestMayHaveBeenProcessed { get; }

    /// <summary>Transient failures the server explicitly reported; safe to retry without double billing.</summary>
    public bool IsTransient => Kind is GeminiErrorKind.RateLimited or GeminiErrorKind.ServerError or GeminiErrorKind.ConnectionFailed
        && !RequestMayHaveBeenProcessed;

    /// <summary>Errors where retrying cannot help until the user changes something.</summary>
    public bool IsFatalForSession => Kind is GeminiErrorKind.MissingApiKey or GeminiErrorKind.InvalidApiKey
        or GeminiErrorKind.PermissionDenied or GeminiErrorKind.ModelNotFound or GeminiErrorKind.QuotaExhausted
        or GeminiErrorKind.BillingRequired or GeminiErrorKind.RegionUnsupported or GeminiErrorKind.UnsupportedModality;

    public bool IsQuotaRelated => Kind is GeminiErrorKind.RateLimited or GeminiErrorKind.QuotaExhausted or GeminiErrorKind.BillingRequired;

    /// <summary>Short machine-friendly summary for diagnostic logs (no content, no key).</summary>
    public string LogSummary => $"kind={Kind} http={HttpStatus?.ToString(CultureInfo.InvariantCulture) ?? "-"} code={ApiCode ?? "-"}";
}

/// <summary>Maps HTTP / API error payloads (Interactions style and google.rpc style) to <see cref="GeminiException"/>.</summary>
public static partial class GeminiErrorMapper
{
    public static GeminiException FromHttp(int status, string? body, TimeSpan? retryAfterHeader = null, string? modelHint = null)
    {
        var (code, message, rpcStatus, retryDelay, reason) = ParseErrorBody(body);
        var retryAfter = retryAfterHeader ?? retryDelay;
        string detail = Sanitize(message);
        string lowerAll = ((code ?? "") + " " + (rpcStatus ?? "") + " " + (reason ?? "") + " " + (message ?? "")).ToLowerInvariant();
        string model = string.IsNullOrWhiteSpace(modelHint) ? "the selected model" : $"'{modelHint}'";

        GeminiErrorKind kind;
        string userMessage;

        if (lowerAll.Contains("api_key_invalid") || lowerAll.Contains("api key not valid") || lowerAll.Contains("api key expired")
            || code == "authentication" || status == 401)
        {
            kind = GeminiErrorKind.InvalidApiKey;
            userMessage = "The Gemini API key was rejected (invalid, expired or revoked). Replace it in Settings with a key from Google AI Studio.";
        }
        else if (code == "payment_required" || status == 402)
        {
            kind = GeminiErrorKind.BillingRequired;
            userMessage = "Gemini reports that the project's prepaid credit is depleted (402). Add credit in Google AI Studio billing; the app will not retry automatically.";
        }
        else if (lowerAll.Contains("location is not supported") || lowerAll.Contains("user location"))
        {
            kind = GeminiErrorKind.RegionUnsupported;
            userMessage = "Gemini API reports that it is not available in your region for this project.";
        }
        else if (lowerAll.Contains("billing") && (code == "failed_precondition" || rpcStatus == "FAILED_PRECONDITION" || status == 400 || status == 403))
        {
            kind = GeminiErrorKind.BillingRequired;
            userMessage = $"{Cap(model)} requires billing to be enabled on the Google Cloud project behind this key. The app never enables billing for you.";
        }
        else if (status == 429 || code is "rate_limit_exceeded" or "quota_exceeded" or "too_many_requests" || rpcStatus == "RESOURCE_EXHAUSTED")
        {
            bool freeTierZero = LimitZeroRegex().IsMatch(message ?? "");
            bool daily = code == "quota_exceeded" || lowerAll.Contains("per day") || lowerAll.Contains("perday") || lowerAll.Contains("daily");
            if (freeTierZero)
            {
                kind = GeminiErrorKind.BillingRequired;
                userMessage = $"{Cap(model)} has no free-tier quota for this project (limit 0). Choose a model with free-tier access or enable billing yourself in Google AI Studio.";
            }
            else if (daily)
            {
                kind = GeminiErrorKind.QuotaExhausted;
                userMessage = $"The daily quota for {model} is exhausted. Wait for the quota to reset, choose another model, or raise limits in Google AI Studio.";
            }
            else
            {
                kind = GeminiErrorKind.RateLimited;
                userMessage = retryAfter is { } ra
                    ? $"Rate limit reached for {model}. Gemini asked to wait about {Math.Ceiling(ra.TotalSeconds):0} s."
                    : $"Rate limit reached for {model} (requests or tokens per minute).";
            }
        }
        else if (code == "permission_denied" || status == 403 || rpcStatus == "PERMISSION_DENIED")
        {
            kind = GeminiErrorKind.PermissionDenied;
            userMessage = lowerAll.Contains("service_disabled") || lowerAll.Contains("has not been used") || lowerAll.Contains("is disabled")
                ? "The Generative Language API is disabled for the project behind this key. Enable it in Google Cloud / AI Studio."
                : $"The key is not permitted to use {model} (restricted key or project permissions).";
        }
        else if (code == "model_not_found" || ((status == 404 || code == "not_found") && (lowerAll.Contains("model") || modelHint != null)))
        {
            kind = GeminiErrorKind.ModelNotFound;
            userMessage = $"{Cap(model)} was not found or is not available to this key. Pick another model in Settings.";
        }
        else if (code is "safety" or "recitation" or "prohibited_content" or "spii" or "blocklist" or "content_blocked" or "language")
        {
            kind = GeminiErrorKind.SafetyBlocked;
            userMessage = $"Gemini blocked this request or response ({code}). Rephrase the question and try again.";
        }
        else if (code == "unimplemented" || status == 501 ||
                 ((status == 400 || code is "invalid_request") && (lowerAll.Contains("modality") || lowerAll.Contains("not supported") || lowerAll.Contains("unsupported") || lowerAll.Contains("does not support"))))
        {
            kind = GeminiErrorKind.UnsupportedModality;
            userMessage = $"{Cap(model)} does not support this kind of request (for example audio input or this endpoint). Choose a compatible model in Settings.";
        }
        else if (status == 504 || code == "deadline_exceeded")
        {
            kind = GeminiErrorKind.Timeout;
            userMessage = "Gemini did not finish before its deadline (504).";
            return new GeminiException(kind, userMessage + Suffix(detail), status, code, retryAfter, requestMayHaveBeenProcessed: true);
        }
        else if (status >= 500 || code is "api_error" or "service_unavailable")
        {
            kind = GeminiErrorKind.ServerError;
            userMessage = $"Gemini service error ({status}). It is usually temporary.";
        }
        else
        {
            kind = GeminiErrorKind.InvalidRequest;
            userMessage = $"Gemini rejected the request ({status}{(code is null ? "" : ", " + code)}).";
        }

        return new GeminiException(kind, userMessage + Suffix(detail), status, code ?? rpcStatus, retryAfter);
    }

    /// <summary>Maps an error delivered inside an SSE stream (event_type == "error").</summary>
    public static GeminiException FromStreamError(string? code, string? message, string? modelHint)
    {
        int status = code switch
        {
            "authentication" => 401,
            "payment_required" => 402,
            "permission_denied" => 403,
            "not_found" or "model_not_found" => 404,
            "rate_limit_exceeded" or "quota_exceeded" or "too_many_requests" => 429,
            "api_error" => 500,
            "unimplemented" => 501,
            "service_unavailable" => 503,
            "deadline_exceeded" or "gateway_timeout" => 504,
            _ => 400,
        };
        var json = JsonSerializer.Serialize(new { error = new { code, message } });
        return FromHttp(status, json, null, modelHint);
    }

    private static (string? code, string? message, string? rpcStatus, TimeSpan? retryDelay, string? reason) ParseErrorBody(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return (null, null, null, null, null);
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0) root = root[0];
            if (!root.TryGetProperty("error", out var err) || err.ValueKind != JsonValueKind.Object)
                return (null, Truncate(body), null, null, null);

            string? code = null;
            if (err.TryGetProperty("code", out var c))
                code = c.ValueKind == JsonValueKind.String ? c.GetString() : null; // google.rpc uses numeric codes
            string? message = err.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
            string? rpcStatus = err.TryGetProperty("status", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
            TimeSpan? retry = null;
            string? reason = null;
            if (err.TryGetProperty("details", out var details) && details.ValueKind == JsonValueKind.Array)
            {
                foreach (var d in details.EnumerateArray())
                {
                    if (d.TryGetProperty("retryDelay", out var rd) && rd.ValueKind == JsonValueKind.String)
                        retry = ParseDuration(rd.GetString());
                    if (d.TryGetProperty("reason", out var r) && r.ValueKind == JsonValueKind.String)
                        reason = r.GetString();
                }
            }
            return (code, message, rpcStatus, retry, reason);
        }
        catch (JsonException)
        {
            return (null, Truncate(body), null, null, null);
        }
    }

    /// <summary>Parses protobuf JSON durations such as "17s" or "1.5s".</summary>
    public static TimeSpan? ParseDuration(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim();
        if (v.EndsWith('s') && double.TryParse(v[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var secs) && secs >= 0)
            return TimeSpan.FromSeconds(secs);
        return null;
    }

    private static string Suffix(string detail) => string.IsNullOrWhiteSpace(detail) ? "" : $"\nDetails from Gemini: {detail}";

    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private static string Sanitize(string? message) => Truncate(Security.Redactor.Redact(message ?? ""));

    private static string Truncate(string s) => s.Length <= 400 ? s : s[..400] + "…";

    [GeneratedRegex(@"limit:\s*0\b", RegexOptions.IgnoreCase)]
    private static partial Regex LimitZeroRegex();
}
