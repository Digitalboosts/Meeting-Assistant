using System.Collections.Concurrent;
using System.Net;
using MeetingAssistant.Core.Audio;
using MeetingAssistant.Core.Gemini;
using MeetingAssistant.Core.Security;
using MeetingAssistant.Core.Session;
using MeetingAssistant.Core.Settings;

namespace MeetingAssistant.Core.Tests;

internal static class Signals
{
    public static float[] Tone(double seconds, int sampleRate = 16000, double frequency = 440, double amplitude = 0.3)
    {
        var s = new float[(int)(seconds * sampleRate)];
        for (int i = 0; i < s.Length; i++) s[i] = (float)(amplitude * Math.Sin(2 * Math.PI * frequency * i / sampleRate));
        return s;
    }

    public static float[] Silence(double seconds, int sampleRate = 16000) => new float[(int)(seconds * sampleRate)];

    public static float[] Concat(params float[][] parts) => parts.SelectMany(p => p).ToArray();
}

/// <summary>Collects posted actions; the test thread acts as the UI thread and pumps them in order.</summary>
internal sealed class QueueDispatcher : IUiDispatcher
{
    private readonly ConcurrentQueue<Action> _actions = new();
    public void Post(Action action) => _actions.Enqueue(action);

    public int Pump()
    {
        int n = 0;
        while (_actions.TryDequeue(out var a)) { a(); n++; }
        return n;
    }

    /// <summary>Pumps until the condition holds or the timeout expires.</summary>
    public bool PumpUntil(Func<bool> condition, int timeoutMs = 10000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            Pump();
            if (condition()) return true;
            Thread.Sleep(5);
        }
        Pump();
        return condition();
    }
}

internal sealed class FixedKeyProvider : IApiKeyProvider
{
    public string? Key { get; set; }
    public FixedKeyProvider(string? key) => Key = key;
    public string? GetApiKey() => Key;
}

internal sealed class InMemorySettings : ISettingsService
{
    public InMemorySettings(AppSettings? settings = null) => Current = settings ?? new AppSettings();
    public AppSettings Current { get; private set; }
    public string SettingsFilePath => "(memory)";
    public void Save(AppSettings settings) => Current = settings.Sanitized();
    public void DeleteAll() => Current = new AppSettings();
}

internal sealed class FakeCapture : IAudioCaptureSource
{
    public event Action<CapturedAudio>? AudioCaptured;
    public event Action<Exception?>? CaptureFaulted;
    public bool IsCapturing { get; private set; }
    public int StartCount { get; private set; }
    public int SampleRate { get; set; } = 48000;
    public Exception? FailNextStart { get; set; }

    public Task<CaptureInfo> StartAsync(string? deviceId, CancellationToken ct)
    {
        StartCount++;
        if (FailNextStart is { } ex) { FailNextStart = null; throw ex; }
        IsCapturing = true;
        return Task.FromResult(new CaptureInfo(deviceId ?? "default", "Fake Speakers", new CaptureFormat(SampleRate, 2, 32, SampleEncoding.IeeeFloat)));
    }

    public void Stop() => IsCapturing = false;

    /// <summary>Pushes mono samples at the device rate in 10 ms packets, as WASAPI would.</summary>
    public void Push(float[] mono)
    {
        int packet = SampleRate / 100;
        for (int i = 0; i < mono.Length; i += packet)
        {
            if (!IsCapturing) return;
            var slice = mono.AsSpan(i, Math.Min(packet, mono.Length - i)).ToArray();
            AudioCaptured?.Invoke(new CapturedAudio(slice, SampleRate));
        }
    }

    public void Fault(Exception? ex) => CaptureFaulted?.Invoke(ex);
    public void Dispose() { }
}

/// <summary>Transcriber whose calls block until the test completes them.</summary>
internal sealed class ControlledTranscriber : ITranscriber
{
    public sealed record Call(AudioSegment Segment, CancellationToken Token, TaskCompletionSource<TranscriptionResult> Completion);

    public readonly ConcurrentQueue<Call> Calls = new();
    public int CallCount;
    public Func<AudioSegment, string>? AutoRespond { get; set; }

    public Task<TranscriptionResult> TranscribeAsync(AudioSegment segment, TranscriptionRequestOptions options, CancellationToken ct)
    {
        Interlocked.Increment(ref CallCount);
        if (AutoRespond is { } auto)
            return Task.FromResult(new TranscriptionResult(auto(segment), null, options.Model, segment.Duration));
        var tcs = new TaskCompletionSource<TranscriptionResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        Calls.Enqueue(new Call(segment, ct, tcs));
        return tcs.Task; // deliberately ignores cancellation, like a request already on the wire
    }
}

internal sealed class ControlledAnswers : IAnswerGenerator
{
    public sealed record Call(AnswerRequest Request, Action<string> OnDelta, CancellationToken Token, TaskCompletionSource<AnswerResult> Completion);

    public readonly ConcurrentQueue<Call> Calls = new();
    public int CallCount;

    public Task<AnswerResult> GenerateAsync(AnswerRequest request, Action<string> onDelta, CancellationToken ct)
    {
        Interlocked.Increment(ref CallCount);
        var tcs = new TaskCompletionSource<AnswerResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        Calls.Enqueue(new Call(request, onDelta, ct, tcs));
        return tcs.Task;
    }

    public Call Next(int timeoutMs = 3000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (Calls.TryDequeue(out var c)) return c;
            Thread.Sleep(5);
        }
        throw new TimeoutException("No answer call arrived.");
    }
}

internal sealed class NoopLive : ILiveTranscriber
{
    public Task RunAsync(System.Threading.Channels.ChannelReader<LiveAudioMessage> audio, LiveTranscriptionOptions options, Action<LiveEvent> onEvent, CancellationToken ct)
        => Task.Delay(Timeout.Infinite, ct);
    public Task TestAsync(LiveTranscriptionOptions options, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>Scripted HTTP handler for REST client tests.</summary>
internal sealed class ScriptedHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>> _responses = new();
    public readonly List<(HttpRequestMessage Request, string? Body)> Requests = new();

    public ScriptedHandler Respond(HttpStatusCode status, string body, string mediaType = "application/json", Action<HttpResponseMessage>? configure = null)
    {
        _responses.Enqueue((_, _) =>
        {
            var r = new HttpResponseMessage(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, mediaType) };
            configure?.Invoke(r);
            return Task.FromResult(r);
        });
        return this;
    }

    public ScriptedHandler Throw(Exception ex)
    {
        _responses.Enqueue((_, _) => Task.FromException<HttpResponseMessage>(ex));
        return this;
    }

    public ScriptedHandler Hang()
    {
        _responses.Enqueue(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException();
        });
        return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string? body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add((request, body));
        if (_responses.Count == 0) throw new InvalidOperationException("Unexpected extra request");
        return await _responses.Dequeue()(request, cancellationToken);
    }
}
