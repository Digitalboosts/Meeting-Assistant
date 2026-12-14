using MeetingAssistant.Core.Audio;
using MeetingAssistant.Core.Session;
using MeetingAssistant.Desktop.Audio;

namespace MeetingAssistant.Desktop.Services;

/// <summary>
/// Capture → resample to 16 kHz → segment speech → transcribe (server) →
/// detect questions → stream an answer (server). Reuses MeetingAssistant.Core.
/// </summary>
public sealed class MeetingPipeline : IDisposable
{
    private readonly BackendClient _client;
    private readonly string _token;
    private volatile MeetingConfig _config;

    private readonly object _audioLock = new();
    private IAudioCapture? _capture;
    private StreamingResampler? _resampler;
    private AudioSegmenter? _segmenter;
    private readonly TranscriptDeduplicator _dedup = new();

    private CancellationTokenSource? _silenceCts;
    private DateTime _lastSamplesUtc = DateTime.UtcNow;
    private readonly SemaphoreSlim _transcribeGate = new(1, 1);
    private CancellationTokenSource? _answerCts;

    public event Action<string>? Status;
    public event Action<string>? Failed;
    public event Action<string>? QuestionDetected;
    public event Action<string>? AnswerStarted;   // the question being answered
    public event Action<string>? AnswerDelta;      // streamed text chunk
    public event Action<string?>? AnswerFinished;  // error message or null

    public MeetingPipeline(BackendClient client, string token, MeetingConfig config)
    {
        _client = client;
        _token = token;
        _config = config;
    }

    public bool LiveSupported => CaptureFactory.LiveListeningSupported;

    public void UpdateConfig(MeetingConfig config) => _config = config;

    public void Start()
    {
        if (!CaptureFactory.LiveListeningSupported)
        {
            Status?.Invoke("Live listening not supported here — type a question below.");
            return;
        }
        lock (_audioLock)
        {
            _segmenter = new AudioSegmenter(new SegmenterOptions { SampleRate = 16000 });
            _capture = CaptureFactory.Create();
            _capture.Error += ex => Failed?.Invoke(ex.Message);
            _capture.Samples += OnSamples;
            _capture.Start();
            _resampler = new StreamingResampler(_capture.SampleRate, 16000);
        }
        StartSilenceLoop();
        Status?.Invoke("Listening…");
    }

    private void OnSamples(float[] native)
    {
        lock (_audioLock)
        {
            if (_resampler is null || _segmenter is null) return;
            _lastSamplesUtc = DateTime.UtcNow;
            var at16k = _resampler.Process(native);
            if (at16k.Length == 0) return;
            HandleEvents(_segmenter.Process(at16k));
        }
    }

    private void StartSilenceLoop()
    {
        _silenceCts = new CancellationTokenSource();
        var ct = _silenceCts.Token;
        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try { await Task.Delay(100, ct); } catch { break; }
                lock (_audioLock)
                {
                    if (_segmenter is null) continue;
                    if ((DateTime.UtcNow - _lastSamplesUtc).TotalMilliseconds > 120)
                        HandleEvents(_segmenter.ProcessSilence(TimeSpan.FromMilliseconds(100)));
                }
            }
        }, ct);
    }

    // Called under _audioLock.
    private void HandleEvents(IReadOnlyList<SegmenterEvent> events)
    {
        foreach (var ev in events)
            if (ev is SegmentCompleted done)
            {
                var wav = WavEncoder.EncodePcm16Mono(done.Segment.Samples, done.Segment.SampleRate);
                var seconds = done.Segment.Samples.Length / (double)done.Segment.SampleRate;
                _ = TranscribeAndMaybeAnswer(wav, seconds);
            }
    }

    private async Task TranscribeAndMaybeAnswer(byte[] wav, double seconds)
    {
        await _transcribeGate.WaitAsync();
        try
        {
            var (text, error) = await _client.TranscribeAsync(_token, wav, seconds);
            if (error is not null) { Status?.Invoke(error); return; }
            if (string.IsNullOrWhiteSpace(text)) return;

            var filtered = _dedup.Filter(text!, DateTimeOffset.UtcNow);
            if (filtered is null) return; // duplicate of a recent line

            var cls = QuestionDetector.Classify(filtered);
            if (!cls.IsQuestion) return;

            QuestionDetected?.Invoke(filtered);
            if (_config.AutoAnswer) await TriggerAnswer(filtered);
        }
        catch (Exception ex) { Status?.Invoke(ex.Message); }
        finally { _transcribeGate.Release(); }
    }

    /// <summary>Answer a question (detected or typed). Cancels any in-flight answer.</summary>
    public async Task TriggerAnswer(string question)
    {
        _answerCts?.Cancel();
        var cts = _answerCts = new CancellationTokenSource();
        AnswerStarted?.Invoke(question);
        var error = await _client.AnswerAsync(_token, question, delta => AnswerDelta?.Invoke(delta), cts.Token);
        if (!cts.IsCancellationRequested) AnswerFinished?.Invoke(error);
    }

    public void Stop()
    {
        _silenceCts?.Cancel();
        _answerCts?.Cancel();
        lock (_audioLock)
        {
            try { _capture?.Stop(); _capture?.Dispose(); } catch { }
            _capture = null;
            _resampler = null;
            _segmenter = null;
        }
        Status?.Invoke("Stopped.");
    }

    public void Dispose() => Stop();
}
