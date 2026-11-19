using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MeetingAssistant.Core.Diagnostics;
using MeetingAssistant.Core.Security;

namespace MeetingAssistant.Core.Gemini;

public sealed record GeminiEndpoints
{
    public Uri RestBase { get; init; } = new("https://generativelanguage.googleapis.com/v1beta/");
    public Uri LiveWebSocket { get; init; } = new("wss://generativelanguage.googleapis.com/ws/google.ai.generativelanguage.v1beta.GenerativeService.BidiGenerateContent");
}

public sealed record RetryPolicy
{
    /// <summary>Total attempts including the first one.</summary>
    public int MaxAttempts { get; init; } = 3;
    public TimeSpan BaseDelay { get; init; } = TimeSpan.FromSeconds(1);
    /// <summary>If Gemini asks us to wait longer than this, fail fast and surface "Quota Limited" instead.</summary>
    public TimeSpan MaxDelay { get; init; } = TimeSpan.FromSeconds(12);

    public static readonly RetryPolicy None = new() { MaxAttempts = 1 };
}

/// <summary>
/// Thin HTTP wrapper for the Gemini REST API. Sends the key only in the documented <c>x-goog-api-key</c> header
/// (never in URLs), applies per-request timeouts, and retries only failures that the server explicitly reported
/// as transient (429 rate limit, 500/503) or connection failures that happened before the request was sent.
/// Ambiguous failures (timeouts, connection drops after sending) are never retried automatically, to avoid
/// duplicate billable submissions.
/// </summary>
public sealed class GeminiRestClient
{
    private readonly HttpClient _http;
    private readonly IApiKeyProvider _keys;
    private readonly IDiagnosticLog _log;
    private readonly GeminiEndpoints _endpoints;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    public GeminiRestClient(HttpClient http, IApiKeyProvider keys, IDiagnosticLog log, GeminiEndpoints? endpoints = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _http = http;
        _keys = keys;
        _log = log;
        _endpoints = endpoints ?? new GeminiEndpoints();
        _delay = delay ?? Task.Delay;
    }

    public GeminiEndpoints Endpoints => _endpoints;

    public static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    public string RequireApiKey()
    {
        var key = _keys.GetApiKey();
        if (string.IsNullOrWhiteSpace(key))
            throw new GeminiException(GeminiErrorKind.MissingApiKey, "No Gemini API key is saved. Open Settings and save your key from Google AI Studio to use transcription and answers.");
        return key;
    }

    public Task<string> GetAsync(string relativePath, TimeSpan timeout, string? modelHint, CancellationToken ct) =>
        SendWithRetryAsync(() => new HttpRequestMessage(HttpMethod.Get, new Uri(_endpoints.RestBase, relativePath)),
            timeout, RetryPolicy.None with { MaxAttempts = 2 }, modelHint, operation: "GET " + relativePath, ct);

    public Task<string> PostJsonAsync(string relativePath, JsonNode body, TimeSpan timeout, RetryPolicy policy, string? modelHint, string operation, CancellationToken ct)
    {
        string json = body.ToJsonString(JsonOptions);
        return SendWithRetryAsync(() => new HttpRequestMessage(HttpMethod.Post, new Uri(_endpoints.RestBase, relativePath))
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        }, timeout, policy, modelHint, operation, ct);
    }

    /// <summary>
    /// Opens a streaming (SSE) POST. Retries only before any response body was consumed and only for transient,
    /// server-reported errors. The caller owns the returned response.
    /// </summary>
    public async Task<HttpResponseMessage> PostStreamAsync(string relativePath, JsonNode body, TimeSpan firstByteTimeout, RetryPolicy policy,
        string? modelHint, string operation, CancellationToken ct)
    {
        string json = body.ToJsonString(JsonOptions);
        for (int attempt = 1; ; attempt++)
        {
            string key = RequireApiKey();
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(_endpoints.RestBase, relativePath))
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };
            Authorize(request, key);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

            using var headerCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            headerCts.CancelAfter(firstByteTimeout);
            HttpResponseMessage response;
            try
            {
                response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, headerCts.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not GeminiException)
            {
                var mapped = MapTransportException(ex, ct, operation);
                if (await ShouldRetryAsync(mapped, attempt, policy, operation, ct).ConfigureAwait(false)) continue;
                throw mapped;
            }

            if (response.IsSuccessStatusCode) return response;

            GeminiException error;
            using (response)
            {
                string errorBody = await SafeReadAsync(response, ct).ConfigureAwait(false);
                error = GeminiErrorMapper.FromHttp((int)response.StatusCode, errorBody, RetryAfter(response), modelHint);
            }
            if (await ShouldRetryAsync(error, attempt, policy, operation, ct).ConfigureAwait(false)) continue;
            throw error;
        }
    }

    private async Task<string> SendWithRetryAsync(Func<HttpRequestMessage> factory, TimeSpan timeout, RetryPolicy policy,
        string? modelHint, string operation, CancellationToken ct)
    {
        for (int attempt = 1; ; attempt++)
        {
            string key = RequireApiKey();
            using var request = factory();
            Authorize(request, key);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(timeout);
            GeminiException error;
            try
            {
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, timeoutCts.Token).ConfigureAwait(false);
                string body = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
                if (response.IsSuccessStatusCode) return body;
                error = GeminiErrorMapper.FromHttp((int)response.StatusCode, body, RetryAfter(response), modelHint);
            }
            catch (Exception ex) when (ex is not GeminiException)
            {
                error = MapTransportException(ex, ct, operation);
            }

            if (await ShouldRetryAsync(error, attempt, policy, operation, ct).ConfigureAwait(false)) continue;
            throw error;
        }
    }

    private async Task<bool> ShouldRetryAsync(GeminiException error, int attempt, RetryPolicy policy, string operation, CancellationToken ct)
    {
        if (!error.IsTransient || attempt >= policy.MaxAttempts) return false;
        TimeSpan delay = error.RetryAfter ?? TimeSpan.FromMilliseconds(policy.BaseDelay.TotalMilliseconds * Math.Pow(2, attempt - 1) * (0.8 + Random.Shared.NextDouble() * 0.4));
        if (delay > policy.MaxDelay) return false;
        _log.Warn($"{operation}: transient failure, retrying attempt {attempt + 1}/{policy.MaxAttempts} after {delay.TotalSeconds:0.0}s ({error.LogSummary})");
        await _delay(delay, ct).ConfigureAwait(false);
        return true;
    }

    internal static GeminiException MapTransportException(Exception ex, CancellationToken userToken, string operation)
    {
        if (userToken.IsCancellationRequested)
            return new GeminiException(GeminiErrorKind.Cancelled, "Request cancelled.", inner: ex);

        switch (ex)
        {
            case OperationCanceledException:
                return new GeminiException(GeminiErrorKind.Timeout,
                    "Gemini did not respond in time. The request may still have been processed (and billed) by Google, so it was not retried automatically.",
                    requestMayHaveBeenProcessed: true, inner: ex);
            case HttpRequestException hre when hre.HttpRequestError is HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError
                    or HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError:
                // Failed while establishing the connection: the request never reached Gemini, so a retry is safe.
                return new GeminiException(GeminiErrorKind.ConnectionFailed, "Could not connect to Gemini. Check your internet connection or proxy/firewall.", inner: ex);
            case HttpRequestException:
            case IOException:
                return new GeminiException(GeminiErrorKind.Network,
                    "The network connection to Gemini was interrupted. The request may have been processed (and billed), so it was not retried automatically.",
                    requestMayHaveBeenProcessed: true, inner: ex);
            default:
                return new GeminiException(GeminiErrorKind.Network, $"Unexpected network error during {operation} ({ex.GetType().Name}).",
                    requestMayHaveBeenProcessed: true, inner: ex);
        }
    }

    private static void Authorize(HttpRequestMessage request, string key)
    {
        request.Headers.Remove("x-goog-api-key");
        request.Headers.TryAddWithoutValidation("x-goog-api-key", key);
    }

    private static TimeSpan? RetryAfter(HttpResponseMessage response)
    {
        var ra = response.Headers.RetryAfter;
        if (ra?.Delta is { } d) return d;
        if (ra?.Date is { } date)
        {
            var delta = date - DateTimeOffset.UtcNow;
            return delta > TimeSpan.Zero ? delta : TimeSpan.Zero;
        }
        return null;
    }

    private static async Task<string> SafeReadAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(10));
            return await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return string.Empty;
        }
    }

    public static bool IsSuccess(HttpStatusCode code) => (int)code is >= 200 and < 300;
}
