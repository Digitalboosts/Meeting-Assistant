using System.Buffers;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using MeetingAssistant.Core.Audio;
using MeetingAssistant.Core.Diagnostics;

namespace MeetingAssistant.Core.Gemini;

public sealed record LiveTranscriptionOptions(string Model, IReadOnlyList<string> LanguageCodes, bool Smart);

public abstract record LiveAudioMessage;
/// <summary>16 kHz mono float audio to stream.</summary>
public sealed record LiveAudioChunk(float[] Samples) : LiveAudioMessage;
/// <summary>Local VAD detected the end of speech; tells the server the audio stream paused.</summary>
public sealed record LiveAudioPause : LiveAudioMessage;

public abstract record LiveEvent;
public sealed record LiveConnected : LiveEvent;
public sealed record LiveInterim(string Text) : LiveEvent;
public sealed record LiveFinal(string Text) : LiveEvent;
public sealed record LiveTurnComplete : LiveEvent;
public sealed record LiveUsage(UsageInfo Usage) : LiveEvent;
public sealed record LiveReconnecting(string Reason) : LiveEvent;

public interface ILiveTranscriber
{
    /// <summary>Streams audio until cancelled. Throws <see cref="GeminiException"/> for non-recoverable errors.</summary>
    Task RunAsync(ChannelReader<LiveAudioMessage> audio, LiveTranscriptionOptions options, Action<LiveEvent> onEvent, CancellationToken ct);

    /// <summary>Opens a session, waits for setupComplete and closes it. Sends no audio.</summary>
    Task TestAsync(LiveTranscriptionOptions options, CancellationToken ct);
}

/// <summary>
/// Live transcription over the documented Live API WebSocket
/// (wss://generativelanguage.googleapis.com/ws/google.ai.generativelanguage.v1beta.GenerativeService.BidiGenerateContent).
/// Setup: responseModalities ["TEXT"] + inputAudioTranscription; audio: realtimeInput.audio (audio/pcm;rate=16000, 100 ms chunks);
/// results: serverContent.interimInputTranscription (partial) and serverContent.inputTranscription (final).
/// The key is sent in the x-goog-api-key handshake header, never in the URL.
/// Sessions are limited (10 minutes for gemini-3.5-transcribe-live); on goAway/close the session is re-established.
/// </summary>
public sealed class GeminiLiveTranscriber : ILiveTranscriber
{
    private const int ChunkSamples = 1600; // 100 ms at 16 kHz
    private const int MaxConsecutiveFailures = 4;

    private readonly GeminiRestClient _rest;
    private readonly IDiagnosticLog _log;
    private readonly Func<ClientWebSocket> _socketFactory;

    public GeminiLiveTranscriber(GeminiRestClient rest, IDiagnosticLog log, Func<ClientWebSocket>? socketFactory = null)
    {
        _rest = rest;
        _log = log;
        _socketFactory = socketFactory ?? (() => new ClientWebSocket());
    }

    public static JsonObject BuildSetup(LiveTranscriptionOptions options)
    {
        var transcription = new JsonObject
        {
            ["languageCodes"] = new JsonArray(options.LanguageCodes.Select(c => (JsonNode)JsonValue.Create(c)!).ToArray()),
        };
        if (options.Smart) transcription["mode"] = "SMART";
        return new JsonObject
        {
            ["setup"] = new JsonObject
            {
                ["model"] = options.Model.StartsWith("models/", StringComparison.Ordinal) ? options.Model : "models/" + options.Model,
                ["generationConfig"] = new JsonObject { ["responseModalities"] = new JsonArray("TEXT") },
                ["inputAudioTranscription"] = transcription,
            },
        };
    }

    public static string BuildAudioMessage(ReadOnlySpan<float> samples) =>
        new JsonObject
        {
            ["realtimeInput"] = new JsonObject
            {
                ["audio"] = new JsonObject
                {
                    ["data"] = Convert.ToBase64String(SampleConverter.ToPcm16Bytes(samples)),
                    ["mimeType"] = "audio/pcm;rate=16000",
                },
            },
        }.ToJsonString();

    public const string AudioStreamEndMessage = "{\"realtimeInput\":{\"audioStreamEnd\":true}}";

    /// <summary>Parses one server message into zero or more events. Exposed for tests.</summary>
    public static IReadOnlyList<LiveEvent> ParseServerMessage(string json, out bool setupComplete, out bool goAway)
    {
        setupComplete = false;
        goAway = false;
        var events = new List<LiveEvent>();
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException ex) { throw new GeminiException(GeminiErrorKind.MalformedResponse, "Live API sent malformed JSON.", inner: ex); }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return events;
            if (Has(root, "setupComplete", "setup_complete")) setupComplete = true;
            if (Has(root, "goAway", "go_away")) goAway = true;

            if (TryGet(root, out var sc, "serverContent", "server_content") && sc.ValueKind == JsonValueKind.Object)
            {
                if (TryGet(sc, out var interim, "interimInputTranscription", "interim_input_transcription")
                    && InteractionParser.GetString(interim, "text") is { Length: > 0 } it)
                    events.Add(new LiveInterim(it));
                if (TryGet(sc, out var fin, "inputTranscription", "input_transcription")
                    && InteractionParser.GetString(fin, "text") is { Length: > 0 } ft)
                    events.Add(new LiveFinal(ft));
                if (TryGet(sc, out var tc, "turnComplete", "turn_complete") && tc.ValueKind == JsonValueKind.True)
                    events.Add(new LiveTurnComplete());
            }

            if (TryGet(root, out var um, "usageMetadata", "usage_metadata") && um.ValueKind == JsonValueKind.Object)
            {
                long prompt = InteractionParser.GetLong(um, "promptTokenCount");
                long response = InteractionParser.GetLong(um, "responseTokenCount");
                long thoughts = InteractionParser.GetLong(um, "thoughtsTokenCount");
                long total = InteractionParser.GetLong(um, "totalTokenCount");
                long audio = 0;
                if (TryGet(um, out var details, "promptTokensDetails", "prompt_tokens_details") && details.ValueKind == JsonValueKind.Array)
                {
                    foreach (var d in details.EnumerateArray())
                        if (InteractionParser.GetString(d, "modality") is "AUDIO" or "audio") audio += InteractionParser.GetLong(d, "tokenCount");
                }
                events.Add(new LiveUsage(new UsageInfo(prompt, response, thoughts, audio, total == 0 ? prompt + response + thoughts : total)));
            }
        }
        return events;
    }

    public async Task TestAsync(LiveTranscriptionOptions options, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(15));
        using var ws = await ConnectAsync(options, cts.Token).ConfigureAwait(false);
        try { await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "test complete", CancellationToken.None).ConfigureAwait(false); }
        catch (WebSocketException) { }
    }

    public async Task RunAsync(ChannelReader<LiveAudioMessage> audio, LiveTranscriptionOptions options, Action<LiveEvent> onEvent, CancellationToken ct)
    {
        int failures = 0;
        while (!ct.IsCancellationRequested)
        {
            // Connect lazily: wait until there is audio to send.
            if (!await audio.WaitToReadAsync(ct).ConfigureAwait(false)) return;
            if (audio.TryPeek(out var first) && first is LiveAudioPause)
            {
                audio.TryRead(out _);
                continue;
            }

            ClientWebSocket? ws = null;
            try
            {
                ws = await ConnectAsync(options, ct).ConfigureAwait(false);
                failures = 0;
                onEvent(new LiveConnected());
                string reason = await RunSessionAsync(ws, audio, onEvent, ct).ConfigureAwait(false);
                if (ct.IsCancellationRequested) return;
                _log.Info($"Live session ended ({reason}); reconnecting when audio arrives.");
                onEvent(new LiveReconnecting(reason));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (GeminiException ex) when (!ex.IsFatalForSession && ex.Kind != GeminiErrorKind.Cancelled && ++failures < MaxConsecutiveFailures)
            {
                _log.Warn($"Live session error, will reconnect (attempt {failures}). {ex.LogSummary}");
                onEvent(new LiveReconnecting(ex.Message));
                var delay = ex.RetryAfter ?? TimeSpan.FromSeconds(Math.Min(8, Math.Pow(2, failures)));
                await Task.Delay(delay, ct).ConfigureAwait(false);
            }
            finally
            {
                if (ws is not null)
                {
                    if (ws.State == WebSocketState.Open)
                    {
                        try
                        {
                            using var closeCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                            await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "client stop", closeCts.Token).ConfigureAwait(false);
                        }
                        catch (Exception) { /* best effort */ }
                    }
                    ws.Dispose();
                }
            }
        }
    }

    private async Task<ClientWebSocket> ConnectAsync(LiveTranscriptionOptions options, CancellationToken ct)
    {
        string key = _rest.RequireApiKey();
        var ws = _socketFactory();
        ws.Options.SetRequestHeader("x-goog-api-key", key);
        ws.Options.CollectHttpResponseDetails = true;
        ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
        try
        {
            using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            connectCts.CancelAfter(TimeSpan.FromSeconds(15));
            await ws.ConnectAsync(_rest.Endpoints.LiveWebSocket, connectCts.Token).ConfigureAwait(false);
            await SendTextAsync(ws, BuildSetup(options).ToJsonString(), connectCts.Token).ConfigureAwait(false);

            // Wait for setupComplete (or an early close that explains the failure).
            while (true)
            {
                var (message, closeStatus, closeDescription) = await ReceiveMessageAsync(ws, connectCts.Token).ConfigureAwait(false);
                if (message is null)
                    throw MapClose(closeStatus, closeDescription, options.Model, beforeSetup: true);
                ParseServerMessage(message, out bool setupComplete, out _);
                if (setupComplete) return ws;
            }
        }
        catch (WebSocketException ex)
        {
            var status = ws.HttpStatusCode;
            ws.Dispose();
            if (status != 0 && status != HttpStatusCode.SwitchingProtocols)
                throw GeminiErrorMapper.FromHttp((int)status, null, null, options.Model);
            throw new GeminiException(GeminiErrorKind.ConnectionFailed, "Could not open the Live API WebSocket connection.", inner: ex);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            ws.Dispose();
            throw new GeminiException(GeminiErrorKind.Timeout, "The Live API did not complete session setup in time.", inner: ex);
        }
        catch
        {
            ws.Dispose();
            throw;
        }
    }

    private async Task<string> RunSessionAsync(ClientWebSocket ws, ChannelReader<LiveAudioMessage> audio, Action<LiveEvent> onEvent, CancellationToken ct)
    {
        using var sessionCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var goAwayTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var receive = Task.Run(async () =>
        {
            while (!sessionCts.Token.IsCancellationRequested)
            {
                var (message, status, description) = await ReceiveMessageAsync(ws, sessionCts.Token).ConfigureAwait(false);
                if (message is null)
                {
                    if (status is null or WebSocketCloseStatus.NormalClosure or WebSocketCloseStatus.EndpointUnavailable)
                        return $"session closed ({status?.ToString() ?? "no status"})";
                    throw MapClose(status, description, null, beforeSetup: false);
                }
                var events = ParseServerMessage(message, out _, out bool goAway);
                foreach (var ev in events) onEvent(ev);
                if (goAway) goAwayTcs.TrySetResult();
            }
            return "cancelled";
        }, CancellationToken.None);

        var send = Task.Run(async () =>
        {
            var pending = new List<float>(ChunkSamples * 2);
            while (await audio.WaitToReadAsync(sessionCts.Token).ConfigureAwait(false))
            {
                while (audio.TryRead(out var msg))
                {
                    if (msg is LiveAudioChunk chunk)
                    {
                        pending.AddRange(chunk.Samples);
                        while (pending.Count >= ChunkSamples)
                        {
                            var slice = pending.GetRange(0, ChunkSamples).ToArray();
                            pending.RemoveRange(0, ChunkSamples);
                            await SendTextAsync(ws, BuildAudioMessage(slice), sessionCts.Token).ConfigureAwait(false);
                        }
                    }
                    else if (msg is LiveAudioPause)
                    {
                        if (pending.Count > 0)
                        {
                            await SendTextAsync(ws, BuildAudioMessage(pending.ToArray()), sessionCts.Token).ConfigureAwait(false);
                            pending.Clear();
                        }
                        await SendTextAsync(ws, AudioStreamEndMessage, sessionCts.Token).ConfigureAwait(false);
                        if (goAwayTcs.Task.IsCompleted) return "server requested reconnect (goAway)";
                    }
                }
            }
            return "audio input completed";
        }, CancellationToken.None);

        Task<string> finished = await Task.WhenAny(receive, send).ConfigureAwait(false);
        sessionCts.Cancel();
        Task<string> other = finished == receive ? send : receive;
        try { await other.ConfigureAwait(false); }
        catch (Exception) { /* secondary failure caused by ending the session; inspected below */ }

        // A server close reason (e.g. quota) is more informative than a send failure on the dying socket.
        if (receive.IsFaulted)
        {
            var receiveError = receive.Exception?.GetBaseException();
            if (receiveError is GeminiException closeError) throw closeError;
        }

        try
        {
            return await finished.ConfigureAwait(false);
        }
        catch (GeminiException) { throw; }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (WebSocketException wse)
        {
            throw new GeminiException(GeminiErrorKind.StreamInterrupted, "The Live API connection dropped.", requestMayHaveBeenProcessed: true, inner: wse);
        }
        catch (Exception ex)
        {
            throw new GeminiException(GeminiErrorKind.StreamInterrupted, "The Live API session failed unexpectedly.", requestMayHaveBeenProcessed: true, inner: ex);
        }
    }

    private static GeminiException MapClose(WebSocketCloseStatus? status, string? description, string? model, bool beforeSetup)
    {
        string desc = description ?? "";
        string lower = desc.ToLowerInvariant();
        int http = status switch
        {
            WebSocketCloseStatus.PolicyViolation => lower.Contains("quota") || lower.Contains("resource_exhausted") ? 429
                : lower.Contains("not found") || lower.Contains("not supported") ? 404
                : lower.Contains("api key") ? 401 : 400,
            WebSocketCloseStatus.InternalServerError => lower.Contains("quota") || lower.Contains("resource_exhausted") ? 429 : 500,
            WebSocketCloseStatus.InvalidPayloadData or WebSocketCloseStatus.InvalidMessageType => 400,
            _ => lower.Contains("quota") ? 429 : 503,
        };
        var body = JsonSerializer.Serialize(new { error = new { message = desc } });
        var mapped = GeminiErrorMapper.FromHttp(http, body, null, model);
        if (beforeSetup && mapped.Kind == GeminiErrorKind.InvalidRequest)
        {
            return new GeminiException(GeminiErrorKind.UnsupportedModality,
                $"The Live API rejected the session setup for '{model}'. The model may not support live transcription for this key. {mapped.Message}",
                mapped.HttpStatus, mapped.ApiCode);
        }
        return mapped;
    }

    private static async Task SendTextAsync(ClientWebSocket ws, string text, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        await ws.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct).ConfigureAwait(false);
    }

    /// <summary>Receives one complete message (text or binary JSON). Returns null message when the socket closed.</summary>
    private static async Task<(string? message, WebSocketCloseStatus? status, string? description)> ReceiveMessageAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            using var ms = new MemoryStream();
            while (true)
            {
                var result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), ct).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close)
                    return (null, ws.CloseStatus ?? result.CloseStatus, ws.CloseStatusDescription ?? result.CloseStatusDescription);
                ms.Write(buffer, 0, result.Count);
                if (ms.Length > 8 * 1024 * 1024)
                    throw new GeminiException(GeminiErrorKind.MalformedResponse, "Live API message too large.");
                if (result.EndOfMessage) return (Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length), null, null);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static bool Has(JsonElement e, params string[] names) => TryGet(e, out _, names);

    private static bool TryGet(JsonElement e, out JsonElement value, params string[] names)
    {
        foreach (var n in names)
        {
            if (e.TryGetProperty(n, out value)) return true;
        }
        value = default;
        return false;
    }
}

/// <summary>
/// Turns streamed live transcription events into committed utterances: final pieces are accumulated and committed on
/// turnComplete, local end-of-speech, or after a quiet period, so that both incremental and whole-utterance final events work.
/// </summary>
public sealed class LiveTranscriptAssembler
{
    private readonly TimeSpan _commitAfter;
    private readonly StringBuilder _pending = new();
    private DateTimeOffset _lastFinalAt;

    public LiveTranscriptAssembler(TimeSpan? commitAfter = null) => _commitAfter = commitAfter ?? TimeSpan.FromMilliseconds(1200);

    public string Interim { get; private set; } = "";
    public bool HasPending => _pending.Length > 0;

    public void OnInterim(string text) => Interim = text;

    public void OnFinal(string text, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        if (_pending.Length > 0 && !char.IsWhiteSpace(_pending[^1]) && !char.IsWhiteSpace(text[0]) && !char.IsPunctuation(text[0]))
            _pending.Append(' ');
        _pending.Append(text);
        _lastFinalAt = now;
        Interim = "";
    }

    /// <summary>Commits pending text when it has been quiet long enough (call periodically).</summary>
    public string? Tick(DateTimeOffset now) => _pending.Length > 0 && now - _lastFinalAt >= _commitAfter ? Commit() : null;

    /// <summary>Commits immediately (turn complete / end of speech / stop).</summary>
    public string? Commit()
    {
        if (_pending.Length == 0) return null;
        var text = System.Text.RegularExpressions.Regex.Replace(_pending.ToString(), @"\s+", " ").Trim();
        _pending.Clear();
        Interim = "";
        return text.Length == 0 ? null : text;
    }

    public void Reset()
    {
        _pending.Clear();
        Interim = "";
    }
}
