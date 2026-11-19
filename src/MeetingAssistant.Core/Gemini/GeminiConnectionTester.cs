using System.Text.Json;
using System.Text.Json.Nodes;
using MeetingAssistant.Core.Audio;
using MeetingAssistant.Core.Settings;

namespace MeetingAssistant.Core.Gemini;

public enum CheckOutcome { Passed, Failed, Skipped }

public sealed record CheckResult(string Name, CheckOutcome Outcome, string Detail, GeminiErrorKind? ErrorKind = null);

/// <summary>
/// Validates the key and each selected model separately. Authentication is checked with a free metadata call
/// (GET models). Model access is checked with a metadata lookup and, when requested, one tiny real request
/// per workflow, because a model can be listed but still unusable (no free-tier quota, modality not supported, ...).
/// </summary>
public sealed class GeminiConnectionTester
{
    private readonly GeminiRestClient _client;
    private readonly ITranscriber _transcriber;
    private readonly IAnswerGenerator _answers;
    private readonly ILiveTranscriber _live;

    public GeminiConnectionTester(GeminiRestClient client, ITranscriber transcriber, IAnswerGenerator answers, ILiveTranscriber live)
    {
        _client = client;
        _transcriber = transcriber;
        _answers = answers;
        _live = live;
    }

    public async Task<CheckResult> CheckAuthenticationAsync(CancellationToken ct)
    {
        try
        {
            string json = await _client.GetAsync("models?pageSize=1", TimeSpan.FromSeconds(15), null, ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            return new CheckResult("API key", CheckOutcome.Passed, "Key accepted by the Gemini API (model list request succeeded). This does not prove that every model is usable.");
        }
        catch (GeminiException ex)
        {
            return new CheckResult("API key", CheckOutcome.Failed, ex.Message, ex.Kind);
        }
        catch (JsonException)
        {
            return new CheckResult("API key", CheckOutcome.Failed, "Unexpected response from the model list endpoint.", GeminiErrorKind.MalformedResponse);
        }
    }

    public async Task<CheckResult> CheckModelMetadataAsync(string label, string model, CancellationToken ct)
    {
        try
        {
            string json = await _client.GetAsync("models/" + Uri.EscapeDataString(model), TimeSpan.FromSeconds(15), model, ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            string methods = doc.RootElement.TryGetProperty("supportedGenerationMethods", out var m) && m.ValueKind == JsonValueKind.Array
                ? string.Join(", ", m.EnumerateArray().Select(x => x.GetString()))
                : "not listed";
            return new CheckResult($"{label}: {model}", CheckOutcome.Passed, $"Model is visible to this key (listed methods: {methods}).");
        }
        catch (GeminiException ex)
        {
            return new CheckResult($"{label}: {model}", CheckOutcome.Failed, ex.Message, ex.Kind);
        }
        catch (JsonException)
        {
            return new CheckResult($"{label}: {model}", CheckOutcome.Failed, "Unexpected model metadata response.", GeminiErrorKind.MalformedResponse);
        }
    }

    /// <summary>Sends one second of near-silent audio. Billable (about 25-32 audio tokens) but proves real access.</summary>
    public async Task<CheckResult> CheckTranscriptionAsync(TranscriptionRequestOptions options, CancellationToken ct)
    {
        var segment = new AudioSegment
        {
            Id = 0,
            Samples = new float[16000],
            SampleRate = 16000,
            Start = TimeSpan.Zero,
            VoicedMs = 0,
        };
        try
        {
            var result = await _transcriber.TranscribeAsync(segment, options, ct).ConfigureAwait(false);
            return new CheckResult($"Transcription request: {options.Model}", CheckOutcome.Passed,
                $"Audio request accepted (silent test clip; transcript {(result.IsEmpty ? "empty as expected" : "non-empty")}).");
        }
        catch (GeminiException ex)
        {
            return new CheckResult($"Transcription request: {options.Model}", CheckOutcome.Failed, ex.Message, ex.Kind);
        }
    }

    /// <summary>Sends a tiny prompt to the answer model. Billable (a few dozen tokens).</summary>
    public async Task<CheckResult> CheckAnswerAsync(string model, string thinkingLevel, CancellationToken ct)
    {
        try
        {
            var request = new AnswerRequest { Question = "Connection test: reply with the single word OK.", Model = model, ThinkingLevel = thinkingLevel };
            var result = await _answers.GenerateAsync(request, _ => { }, ct).ConfigureAwait(false);
            return new CheckResult($"Answer request: {model}", CheckOutcome.Passed, "Streaming text generation works.");
        }
        catch (GeminiException ex)
        {
            return new CheckResult($"Answer request: {model}", CheckOutcome.Failed, ex.Message, ex.Kind);
        }
    }

    /// <summary>Opens and closes a Live session (setup only, no audio).</summary>
    public async Task<CheckResult> CheckLiveAsync(LiveTranscriptionOptions options, CancellationToken ct)
    {
        try
        {
            await _live.TestAsync(options, ct).ConfigureAwait(false);
            return new CheckResult($"Live session: {options.Model}", CheckOutcome.Passed, "Live API session setup completed.");
        }
        catch (GeminiException ex)
        {
            return new CheckResult($"Live session: {options.Model}", CheckOutcome.Failed, ex.Message, ex.Kind);
        }
    }
}
