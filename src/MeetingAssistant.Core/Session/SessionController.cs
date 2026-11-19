using System.Threading.Channels;
using MeetingAssistant.Core.Audio;
using MeetingAssistant.Core.Diagnostics;
using MeetingAssistant.Core.Gemini;
using MeetingAssistant.Core.Profile;
using MeetingAssistant.Core.Security;
using MeetingAssistant.Core.Settings;

namespace MeetingAssistant.Core.Session;

/// <summary>Mono float audio as delivered by the device (device sample rate).</summary>
public sealed record CapturedAudio(float[] Samples, int SampleRate);

public sealed record CaptureInfo(string DeviceId, string DeviceName, CaptureFormat Format);

/// <summary>Playback-device loopback capture. Events fire on the capture thread and must stay cheap (no I/O).</summary>
public interface IAudioCaptureSource : IDisposable
{
    event Action<CapturedAudio>? AudioCaptured;
    /// <summary>Raised when capture ends without Stop() being called (device removed, format change, driver error).</summary>
    event Action<Exception?>? CaptureFaulted;
    /// <param name="deviceId">WASAPI endpoint ID, or null for the current default playback device.</param>
    Task<CaptureInfo> StartAsync(string? deviceId, CancellationToken ct);
    void Stop();
    bool IsCapturing { get; }
}

public enum SessionStatus { Idle, AudioTest, Listening, Transcribing, Generating, QuotaLimited, Error }
public enum NoticeLevel { Info, Warning, Error }

public sealed record WorkQueueState(int QueuedSegments, int InFlightTranscriptions, long SkippedSegments, bool AnswerPending);

/// <summary>
/// Orchestrates one listening session. Threading model: the capture callback only enqueues audio; a processing task
/// resamples and segments it (CPU only); a transcription worker performs network I/O; every state change that the UI
/// sees is posted to the UI thread through <see cref="IUiDispatcher"/> and checked against the <see cref="SessionEpoch"/>
/// there. Public methods must be called on the UI thread.
/// </summary>
public sealed class SessionController : IDisposable
{
    public const int TargetSampleRate = 16000;

    private readonly IAudioCaptureSource _capture;
    private readonly ITranscriber _transcriber;
    private readonly ILiveTranscriber _live;
    private readonly ISettingsService _settings;
    private readonly IApiKeyProvider _keys;
    private readonly IUiDispatcher _ui;
    private readonly IDiagnosticLog _log;
    private readonly TimeProvider _time;
    private readonly ProfileContextService? _profile;
    private readonly SessionEpoch _epoch = new();
    private readonly UsageTracker _usage = new();
    private readonly BoundedWorkQueue<QueuedSegment> _segmentQueue;
    private readonly TranscriptDeduplicator _dedup = new();
    private readonly QuestionCoordinator _questions;
    private readonly LiveTranscriptAssembler _assembler = new();
    private readonly List<TranscriptItem> _transcript = new();
    private readonly List<QaPair> _qaHistory = new();
    private readonly Dictionary<long, AudioSegment> _retryableSegments = new();

    private RunState? _run;
    private CancellationTokenSource _workCts = new();
    private volatile ChannelWriter<CapturedAudio>? _captureWriter;
    private volatile ChannelReader<CapturedAudio>? _captureReader;
    private volatile bool _resetSegmenter;
    private long _nextTranscriptId;
    private int _inFlight;
    private long _captureOverflowChunks;
    private long _liveDroppedChunks;
    private DateTimeOffset _cooldownUntil = DateTimeOffset.MinValue;
    private string? _errorMessage;
    private bool _quotaLimited;
    private bool _awaitingDevice;
    private SessionStatus _lastStatus = SessionStatus.Idle;
    private string _lastStatusDetail = "";
    private DateTimeOffset _lastOverflowNotice = DateTimeOffset.MinValue;

    private sealed record QueuedSegment(long TranscriptId, AudioSegment Segment, long Epoch);

    private sealed class RunState
    {
        public required bool AudioTestOnly { get; init; }
        public required AppSettings Settings { get; init; }
        public required CancellationTokenSource Cts { get; init; }
        private volatile Channel<LiveAudioMessage>? _liveChannel;
        public Channel<LiveAudioMessage>? LiveChannel { get => _liveChannel; set => _liveChannel = value; }
        public DateTimeOffset StartedAt { get; init; }
        public CancellationTokenSource? LiveCts { get; set; }
        public CaptureInfo? Capture { get; set; }
        public bool Restarting { get; set; }
    }

    public SessionController(IAudioCaptureSource capture, ITranscriber transcriber, ILiveTranscriber live, IAnswerGenerator answers,
        ISettingsService settings, IApiKeyProvider keys, IUiDispatcher ui, IDiagnosticLog log, TimeProvider? time = null,
        ProfileContextService? profile = null)
    {
        _profile = profile;
        _capture = capture;
        _transcriber = transcriber;
        _live = live;
        _settings = settings;
        _keys = keys;
        _ui = ui;
        _log = log;
        _time = time ?? TimeProvider.System;
        _segmentQueue = new BoundedWorkQueue<QueuedSegment>(settings.Current.MaxPendingSegments);
        _questions = new QuestionCoordinator(TimeSpan.FromMilliseconds(settings.Current.QuestionSettleMs));
        Answers = new AnswerCoordinator(answers, ui, _epoch, log);
        Answers.Completed += OnAnswerCompleted;
        Answers.Failed += OnAnswerFailed;
        Answers.QueueChanged += () => { RaiseQueue(); RefreshStatus(); };
        if (_profile is not null)
        {
            Answers.InvalidateContext(_profile.Applied.Version);
            _profile.AppliedChanged += OnProfileApplied;
        }
        _capture.AudioCaptured += OnAudioCaptured;
        _capture.CaptureFaulted += ex => _ui.Post(() => _ = HandleCaptureFaultAsync(ex));
    }

    // ---- Events (always raised on the UI thread) ----
    public event Action<SessionStatus, string>? StatusChanged;
    public event Action<double, double, bool>? LevelChanged;
    public event Action<TranscriptItem>? TranscriptChanged;
    public event Action? SessionCleared;
    public event Action<string>? PartialTranscriptChanged;
    public event Action<DetectedQuestion>? QuestionDetected;
    public event Action<string, NoticeLevel>? Notice;
    public event Action<UsageSnapshot>? UsageChanged;
    public event Action<WorkQueueState>? WorkQueueChanged;
    public event Action<CaptureInfo?>? CaptureChanged;
    public event Action<AudioSegment>? AudioTestSegment;

    public AnswerCoordinator Answers { get; }
    public SessionEpoch Epoch => _epoch;
    public IReadOnlyList<TranscriptItem> Transcript => _transcript;
    public bool IsRunning => _run is not null;
    public bool IsAudioTest => _run?.AudioTestOnly == true;
    public bool IsListening => _run is { AudioTestOnly: false };
    public SessionStatus Status => _lastStatus;
    public UsageSnapshot Usage => _usage.Snapshot;
    public string? CurrentDeviceId => _run?.Capture?.DeviceId;

    /// <summary>Captured audio chunks not yet processed (tests use this to avoid outrunning the real-time pipeline).</summary>
    internal int PendingCaptureChunks => _captureReader is { CanCount: true } reader ? reader.Count : 0;

    /// <summary>Starts capture and transcription. Returns false (with a notice) when it cannot start.</summary>
    public Task<bool> StartListeningAsync() => StartAsync(audioTestOnly: false);

    /// <summary>Starts capture with the level meter and local segmentation only. Never contacts Gemini.</summary>
    public Task<bool> StartAudioTestAsync() => StartAsync(audioTestOnly: true);

    private async Task<bool> StartAsync(bool audioTestOnly)
    {
        if (_run is not null) return true;
        var settings = _settings.Current;
        if (!audioTestOnly && string.IsNullOrWhiteSpace(_keys.GetApiKey()))
        {
            RaiseNotice("A Gemini API key is required for transcription and answers. Save it in Settings. You can still use Test Audio without a key.", NoticeLevel.Warning);
            return false;
        }

        _errorMessage = null;
        _quotaLimited = false;
        _awaitingDevice = false;
        _segmentQueue.Capacity = settings.MaxPendingSegments;
        _questions.Settle = TimeSpan.FromMilliseconds(settings.QuestionSettleMs);

        _cooldownUntil = DateTimeOffset.MinValue;
        var run = new RunState { AudioTestOnly = audioTestOnly, Settings = settings, Cts = new CancellationTokenSource(), StartedAt = _time.GetLocalNow() };
        var channel = Channel.CreateBounded<CapturedAudio>(
            new BoundedChannelOptions(500) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true, SingleWriter = true },
            _ => Interlocked.Increment(ref _captureOverflowChunks));
        _run = run;

        try
        {
            _captureWriter = channel.Writer;
            _captureReader = channel.Reader;
            run.Capture = await _capture.StartAsync(settings.PlaybackDeviceId, run.Cts.Token);
        }
        catch (Exception ex)
        {
            _captureWriter = null;
            _run = null;
            run.Cts.Dispose();
            _log.Error("Capture start failed", ex);
            _errorMessage = "Could not start audio capture: " + ex.Message;
            RaiseNotice(_errorMessage + " Check that the selected playback device is connected and enabled, or click Refresh.", NoticeLevel.Error);
            RefreshStatus();
            return false;
        }

        if (!ReferenceEquals(_run, run)) return false; // stopped while starting
        _log.Info($"Capture started: mode={(audioTestOnly ? "audio-test" : settings.TranscriptionMode.ToString())} format={run.Capture.Format}");
        CaptureChanged?.Invoke(run.Capture);

        bool live = !audioTestOnly && settings.TranscriptionMode == TranscriptionMode.Live;
        var segmenterOptions = settings.ToSegmenterOptions(emitSpeechAudio: live);
        long epoch = _epoch.Current;
        if (!audioTestOnly)
        {
            if (live) StartLive(run, epoch);
            else _ = Task.Run(() => TranscriptionWorkerAsync(run, run.Cts.Token));
        }
        _ = Task.Run(() => ProcessLoopAsync(run, channel.Reader, segmenterOptions, run.Cts.Token));

        RaiseNotice(audioTestOnly
            ? $"Audio test running on \"{run.Capture.DeviceName}\". Play something through this device; nothing is sent to Gemini."
            : $"Listening to \"{run.Capture.DeviceName}\" ({(live ? "Live mode: streaming transcription" : "Utterance mode: transcript appears after each pause")}). " +
              "Device loopback captures ALL audio played through this device, including other apps.", NoticeLevel.Info);
        RefreshStatus();
        return true;
    }

    /// <summary>
    /// Ends capture immediately, stops new submissions, clears queues, cancels in-flight requests and invalidates late results.
    /// </summary>
    public void Stop(string? reason = null, bool isError = false)
    {
        var run = _run;
        bool hadAnswerWork = Answers.IsBusy || Answers.Pending is not null;
        _epoch.Advance();
        _captureWriter = null;
        _capture.Stop();
        CancelWork();
        Answers.CancelAll(forgetHandledQuestions: false);

        if (run is not null)
        {
            _run = null;
            run.LiveCts?.Cancel();
            run.LiveChannel?.Writer.TryComplete();
            run.Cts.Cancel();
            run.Cts.Dispose();

            // Text already received from a live session is not late: keep it.
            if (_assembler.Commit() is { } liveText) CommitTranscriptText(liveText, _time.GetUtcNow(), false, false, autoAnswer: false);
            if (_questions.Flush(_time.GetUtcNow()) is { } q) PublishQuestion(q, autoAnswer: false);
        }
        _assembler.Reset();
        PartialTranscriptChanged?.Invoke("");
        MarkUnfinishedItems("Stopped before transcription finished.");

        if (isError) _errorMessage = reason;
        else _errorMessage = null;
        _awaitingDevice = false;
        _resetSegmenter = true;
        LevelChanged?.Invoke(AudioLevel.SilenceFloorDb, AudioLevel.SilenceFloorDb, false);
        CaptureChanged?.Invoke(null);

        if (run is not null || hadAnswerWork)
        {
            string msg = (reason is null ? "Stopped." : reason) +
                         (run is { AudioTestOnly: true } && !hadAnswerWork
                             ? ""
                             : " Capture ended, pending audio was discarded and active requests were cancelled. Requests already sent to Gemini may still be processed and billed by Google.");
            RaiseNotice(msg, isError ? NoticeLevel.Error : NoticeLevel.Info);
            _log.Info(isError ? "Session stopped due to error" : "Session stopped by user");
        }
        RaiseQueue();
        RefreshStatus();
    }

    /// <summary>Discards transcript, questions and answers; late results from earlier work can no longer appear.</summary>
    public void ClearSession()
    {
        _epoch.Advance();
        CancelWork();
        Answers.CancelAll(forgetHandledQuestions: true);
        _transcript.Clear();
        _qaHistory.Clear();
        _retryableSegments.Clear();
        _dedup.Reset();
        _questions.Reset();
        _assembler.Reset();
        _resetSegmenter = true;
        _errorMessage = null;
        PartialTranscriptChanged?.Invoke("");
        SessionCleared?.Invoke();

        if (_run is { } run && run.LiveChannel is not null)
        {
            // Restart the live stream so text spoken before Clear cannot arrive afterwards.
            run.LiveCts?.Cancel();
            run.LiveChannel.Writer.TryComplete();
            StartLive(run, _epoch.Current);
        }
        _log.Info("Session cleared");
        RaiseQueue();
        RefreshStatus();
    }

    /// <summary>Queues a user-initiated answer (interrupts any running answer).</summary>
    public bool GenerateAnswer(string question, long? questionId = null)
    {
        if (string.IsNullOrWhiteSpace(question))
        {
            RaiseNotice("Type or select a question first.", NoticeLevel.Warning);
            return false;
        }
        if (string.IsNullOrWhiteSpace(_keys.GetApiKey()))
        {
            RaiseNotice("A Gemini API key is required to generate answers. Save it in Settings.", NoticeLevel.Warning);
            return false;
        }
        var job = Answers.CreateJob(questionId, question.Trim(), BuildAnswerRequest(question.Trim()), automatic: false);
        bool submitted = Answers.Submit(job);
        RefreshStatus();
        return submitted;
    }

    /// <summary>Re-submits a failed segment (explicit user action, so a possible duplicate charge is the user's choice).</summary>
    public void RetryTranscription(long transcriptId)
    {
        if (!_retryableSegments.Remove(transcriptId, out var segment)) return;
        if (_run is not { AudioTestOnly: false } || _run.LiveChannel is not null)
        {
            RaiseNotice("Start listening in Utterance mode to retry a failed segment.", NoticeLevel.Warning);
            _retryableSegments[transcriptId] = segment;
            return;
        }
        UpdateItem(transcriptId, i => i with { Status = TranscriptStatus.Pending, Error = null, CanRetry = false, Epoch = _epoch.Current });
        EnqueueSegment(transcriptId, segment, _epoch.Current);
    }

    /// <summary>Called by the device service when an endpoint becomes available again.</summary>
    public async Task OnDeviceAvailableAsync(string deviceId)
    {
        if (_run is not { } run || !_awaitingDevice || run.Restarting) return;
        if (run.Settings.PlaybackDeviceId is { } wanted && !string.Equals(wanted, deviceId, StringComparison.OrdinalIgnoreCase)) return;
        await TryRestartCaptureAsync(run, "device available again");
    }

    /// <summary>Called when the Windows default playback device changes.</summary>
    public async Task OnDefaultDeviceChangedAsync()
    {
        if (_run is not { } run || run.Settings.PlaybackDeviceId is not null || run.Restarting) return;
        _capture.Stop();
        await TryRestartCaptureAsync(run, "default playback device changed");
    }

    public string ExportTranscriptText(string? currentQuestion, string? currentAnswer)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"Meeting Assistant session export — {DateTimeOffset.Now:yyyy-MM-dd HH:mm zzz}");
        sb.AppendLine("Contains transcribed speech of meeting participants. Share only with their permission.");
        sb.AppendLine();
        sb.AppendLine("== Transcript ==");
        foreach (var t in _transcript.Where(t => t.Status == TranscriptStatus.Final))
            sb.AppendLine($"[{t.At:HH:mm:ss}] {t.Text}");
        if (_qaHistory.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("== Questions and suggested answers ==");
            foreach (var qa in _qaHistory)
            {
                sb.AppendLine("Q: " + qa.Question);
                sb.AppendLine("A: " + qa.Answer);
                sb.AppendLine();
            }
        }
        if (!string.IsNullOrWhiteSpace(currentQuestion) && !string.IsNullOrWhiteSpace(currentAnswer) && !_qaHistory.Any(q => q.Answer == currentAnswer))
        {
            sb.AppendLine("Q: " + currentQuestion);
            sb.AppendLine("A: " + currentAnswer);
        }
        return sb.ToString();
    }

    public void Dispose()
    {
        if (_profile is not null) _profile.AppliedChanged -= OnProfileApplied;
        Stop();
        _capture.AudioCaptured -= OnAudioCaptured;
    }

    // ---------------------------------------------------------------- capture & processing

    private void OnAudioCaptured(CapturedAudio audio)
    {
        // Capture thread: no I/O, no locks beyond the channel.
        _captureWriter?.TryWrite(audio);
    }

    private async Task ProcessLoopAsync(RunState run, ChannelReader<CapturedAudio> reader, SegmenterOptions options, CancellationToken ct)
    {
        var segmenter = new AudioSegmenter(options);
        StreamingResampler? resampler = null;
        var lastFeed = _time.GetUtcNow();
        var lastLevel = DateTimeOffset.MinValue;
        var lastTick = DateTimeOffset.MinValue;
        long reportedOverflow = 0;
        double levelRms = AudioLevel.SilenceFloorDb, levelPeak = AudioLevel.SilenceFloorDb;

        try
        {
            while (!ct.IsCancellationRequested)
            {
                if (_resetSegmenter)
                {
                    _resetSegmenter = false;
                    segmenter.Reset();
                    resampler?.Reset();
                }

                CapturedAudio? chunk = null;
                using (var waitCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    waitCts.CancelAfter(TimeSpan.FromMilliseconds(100));
                    try
                    {
                        if (await reader.WaitToReadAsync(waitCts.Token).ConfigureAwait(false)) reader.TryRead(out chunk);
                        else return;
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
                }

                var now = _time.GetUtcNow();
                IReadOnlyList<SegmenterEvent> events;
                if (chunk is not null)
                {
                    if (resampler is null || resampler.InputRate != chunk.SampleRate)
                        resampler = new StreamingResampler(chunk.SampleRate, TargetSampleRate);
                    var mono = resampler.Process(chunk.Samples);
                    events = segmenter.Process(mono);
                    lastFeed = now;
                    levelRms = Math.Max(levelRms, AudioLevel.RmsDb(chunk.Samples));
                    levelPeak = Math.Max(levelPeak, AudioLevel.PeakDb(chunk.Samples));
                }
                else
                {
                    // WASAPI loopback delivers no packets while nothing is playing: synthesise the silence so
                    // utterances still finalise after the configured pause.
                    var gap = now - lastFeed;
                    if (gap < TimeSpan.FromMilliseconds(100)) continue;
                    events = segmenter.ProcessSilence(gap > TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : gap);
                    lastFeed = now;
                }

                HandleSegmenterEvents(run, events);

                if (now - lastLevel >= TimeSpan.FromMilliseconds(66))
                {
                    double rms = levelRms, peak = levelPeak;
                    bool speech = segmenter.InSpeech;
                    _ui.Post(() => { if (ReferenceEquals(_run, run)) LevelChanged?.Invoke(rms, peak, speech); });
                    levelRms = levelPeak = AudioLevel.SilenceFloorDb;
                    lastLevel = now;
                }

                if (now - lastTick >= TimeSpan.FromMilliseconds(250))
                {
                    lastTick = now;
                    long overflow = Interlocked.Read(ref _captureOverflowChunks);
                    bool newOverflow = overflow != reportedOverflow;
                    reportedOverflow = overflow;
                    _ui.Post(() => UiTick(run, newOverflow));
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            _log.Error("Audio processing loop failed", ex);
            _ui.Post(() => { if (ReferenceEquals(_run, run)) Stop("Audio processing failed unexpectedly (" + ex.GetType().Name + ").", isError: true); });
        }
    }

    private void HandleSegmenterEvents(RunState run, IReadOnlyList<SegmenterEvent> events)
    {
        foreach (var ev in events)
        {
            switch (ev)
            {
                case SegmentCompleted { Segment: var seg } when run.AudioTestOnly:
                    _ui.Post(() => { if (ReferenceEquals(_run, run)) AudioTestSegment?.Invoke(seg); });
                    break;
                case SegmentCompleted { Segment: var seg } when run.LiveChannel is null:
                {
                    long epoch = _epoch.Current;
                    long id = Interlocked.Increment(ref _nextTranscriptId);
                    _ui.Post(() =>
                    {
                        if (!_epoch.IsCurrent(epoch) || !ReferenceEquals(_run, run)) return;
                        AddOrReplace(new TranscriptItem
                        {
                            Id = id, Epoch = epoch, At = run.StartedAt + seg.Start, Duration = seg.Duration, Status = TranscriptStatus.Pending,
                            ContinuesPrevious = seg.ContinuesPrevious, EndsAtForcedCut = seg.EndsAtForcedCut,
                        });
                        EnqueueSegment(id, seg, epoch);
                    });
                    break;
                }
                case SpeechAudio { Samples: var samples } when run.LiveChannel is { } ch:
                    ch.Writer.TryWrite(new LiveAudioChunk(samples));
                    _usage.RecordLiveAudio(TimeSpan.FromSeconds((double)samples.Length / TargetSampleRate));
                    break;
                case SpeechEnded when run.LiveChannel is { } ch:
                    ch.Writer.TryWrite(new LiveAudioPause());
                    break;
            }
        }
    }

    private void UiTick(RunState run, bool captureOverflow)
    {
        if (!ReferenceEquals(_run, run)) return;
        var now = _time.GetUtcNow();
        if (captureOverflow) RaiseNotice("Some captured audio was skipped because processing could not keep up (CPU busy).", NoticeLevel.Warning, throttle: true);
        long liveDropped = Interlocked.Exchange(ref _liveDroppedChunks, 0);
        if (liveDropped > 0) RaiseNotice($"Live mode skipped {liveDropped} audio chunk(s) while the connection was busy or reconnecting.", NoticeLevel.Warning, throttle: true);

        if (_assembler.Tick(now) is { } text) CommitTranscriptText(text, now, false, false, autoAnswer: true);
        if (_questions.Tick(now) is { } q) PublishQuestion(q, autoAnswer: true);
        if (_quotaLimited && now >= _cooldownUntil && _cooldownUntil != DateTimeOffset.MaxValue) _quotaLimited = false;
        RefreshStatus();
    }

    private async Task HandleCaptureFaultAsync(Exception? ex)
    {
        if (_run is not { } run || run.Restarting) return;
        _log.Warn($"Capture faulted: {ex?.GetType().Name ?? "unknown"} hr=0x{ex?.HResult ?? 0:X8}");
        RaiseNotice("The playback device stopped delivering audio (removed, disabled or its format changed). Trying to recover…", NoticeLevel.Warning);
        await TryRestartCaptureAsync(run, "capture fault");
    }

    private async Task TryRestartCaptureAsync(RunState run, string reason)
    {
        run.Restarting = true;
        try
        {
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                if (!ReferenceEquals(_run, run)) return;
                try
                {
                    _resetSegmenter = true; // a gap in audio: do not glue old and new speech together
                    var info = await _capture.StartAsync(run.Settings.PlaybackDeviceId, run.Cts.Token);
                    if (!ReferenceEquals(_run, run)) { _capture.Stop(); return; }
                    run.Capture = info;
                    _awaitingDevice = false;
                    if (_errorMessage is not null && _errorMessage.StartsWith("Playback device", StringComparison.Ordinal)) _errorMessage = null;
                    CaptureChanged?.Invoke(info);
                    RaiseNotice($"Audio capture resumed on \"{info.DeviceName}\" ({reason}).", NoticeLevel.Info);
                    _log.Info($"Capture restarted ({reason}) format={info.Format}");
                    RefreshStatus();
                    return;
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex)
                {
                    _log.Warn($"Capture restart attempt {attempt} failed: {ex.GetType().Name}");
                    await Task.Delay(TimeSpan.FromSeconds(attempt));
                }
            }

            if (!ReferenceEquals(_run, run)) return;
            _awaitingDevice = true;
            _errorMessage = "Playback device unavailable. Reconnect it (capture resumes automatically), choose another device, or press Stop.";
            RaiseNotice(_errorMessage, NoticeLevel.Error);
            RefreshStatus();
        }
        finally
        {
            run.Restarting = false;
        }
    }

    // ---------------------------------------------------------------- utterance transcription

    private void EnqueueSegment(long transcriptId, AudioSegment segment, long epoch)
    {
        var dropped = _segmentQueue.Enqueue(new QueuedSegment(transcriptId, segment, epoch));
        foreach (var d in dropped)
        {
            UpdateItem(d.TranscriptId, i => i with
            {
                Status = TranscriptStatus.Skipped,
                Error = "Skipped: transcription could not keep up (queue full). Part of the conversation is missing here.",
            });
            _log.Warn("Segment skipped: transcription queue full");
        }
        if (dropped.Count > 0)
        {
            // Make the gap visible on the next item too, so a question is never silently stitched across missing audio.
            UpdateItem(transcriptId, i => i with { PrecededByGap = true });
            RaiseNotice("Audio skipped: transcription is slower than the conversation. Consider Utterance mode with a longer silence setting or a faster model.", NoticeLevel.Warning, throttle: true);
        }
        RaiseQueue();
        RefreshStatus();
    }

    private async Task TranscriptionWorkerAsync(RunState run, CancellationToken runToken)
    {
        var options = new TranscriptionRequestOptions(
            run.Settings.TranscriptionEngine,
            run.Settings.TranscriptionEngine == TranscriptionEngine.DedicatedTranscribeModel ? run.Settings.TranscriptionModel : run.Settings.GeneralAudioModel,
            run.Settings.LanguageCodes,
            run.Settings.SmartTranscription);

        while (!runToken.IsCancellationRequested)
        {
            QueuedSegment item;
            try { item = await _segmentQueue.DequeueAsync(runToken).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }

            if (!_epoch.IsCurrent(item.Epoch)) continue;

            var wait = _cooldownUntil - _time.GetUtcNow();
            if (wait > TimeSpan.Zero && wait < TimeSpan.FromMinutes(5))
            {
                try { await Task.Delay(wait, runToken).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }
                if (!_epoch.IsCurrent(item.Epoch)) continue;
            }

            CancellationToken workToken;
            try { workToken = _workCts.Token; }
            catch (ObjectDisposedException) { continue; }
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(runToken, workToken);

            Interlocked.Increment(ref _inFlight);
            _ui.Post(() => { RaiseQueue(); RefreshStatus(); });
            try
            {
                var result = await _transcriber.TranscribeAsync(item.Segment, options, linked.Token).ConfigureAwait(false);
                var usage = _usage.RecordTranscription(options.Model, result.Usage, result.AudioDuration,
                    options.Engine == TranscriptionEngine.DedicatedTranscribeModel);
                _ui.Post(() =>
                {
                    UsageChanged?.Invoke(usage);
                    if (_epoch.IsCurrent(item.Epoch)) OnTranscribed(item, result);
                });
            }
            catch (GeminiException ex) when (ex.Kind == GeminiErrorKind.Cancelled || linked.IsCancellationRequested)
            {
                // Stop/Clear: the item has already been marked; nothing else to report.
            }
            catch (GeminiException ex)
            {
                _log.Warn($"Transcription failed. {ex.LogSummary}");
                if (ex.Kind == GeminiErrorKind.RateLimited)
                    _cooldownUntil = _time.GetUtcNow() + (ex.RetryAfter ?? TimeSpan.FromSeconds(20));
                _ui.Post(() => OnTranscriptionFailed(item, ex));
            }
            catch (Exception ex)
            {
                _log.Error("Unexpected transcription failure", ex);
                var wrapped = new GeminiException(GeminiErrorKind.MalformedResponse, "Unexpected error while transcribing (" + ex.GetType().Name + ").", inner: ex);
                _ui.Post(() => OnTranscriptionFailed(item, wrapped));
            }
            finally
            {
                Interlocked.Decrement(ref _inFlight);
                _ui.Post(() => { RaiseQueue(); RefreshStatus(); });
            }
        }
    }

    private void OnTranscribed(QueuedSegment item, TranscriptionResult result)
    {
        var now = _time.GetUtcNow();
        if (result.IsEmpty)
        {
            UpdateItem(item.TranscriptId, i => i with { Status = TranscriptStatus.Empty, Text = "", Error = null });
            // An empty continuation still means the speaker paused: let a held question complete normally.
            return;
        }
        CommitTranscriptText(result.Text, now, item.Segment.ContinuesPrevious, item.Segment.EndsAtForcedCut, autoAnswer: true,
            existingId: item.TranscriptId);
    }

    private void OnTranscriptionFailed(QueuedSegment item, GeminiException ex)
    {
        if (!_epoch.IsCurrent(item.Epoch)) return;
        bool retryable = !ex.IsFatalForSession && ex.Kind != GeminiErrorKind.SafetyBlocked;
        if (retryable)
        {
            _retryableSegments[item.TranscriptId] = item.Segment;
            while (_retryableSegments.Count > 5) _retryableSegments.Remove(_retryableSegments.Keys.Min());
        }
        UpdateItem(item.TranscriptId, i => i with
        {
            Status = TranscriptStatus.Failed,
            Error = ex.Message,
            CanRetry = retryable,
        });

        if (ex.IsQuotaRelated)
        {
            _quotaLimited = true;
            if (ex.Kind == GeminiErrorKind.RateLimited)
            {
                RaiseNotice(ex.Message + " New audio stays queued (bounded) and is sent when the limit allows.", NoticeLevel.Warning, throttle: true);
            }
            else
            {
                _cooldownUntil = DateTimeOffset.MaxValue;
                Stop(ex.Message, isError: true);
                _quotaLimited = true;
                RefreshStatus();
            }
            return;
        }

        if (ex.IsFatalForSession)
        {
            Stop(ex.Message, isError: true);
            return;
        }
        RaiseNotice("Transcription failed for one segment: " + ex.Message, NoticeLevel.Warning, throttle: true);
    }

    // ---------------------------------------------------------------- live transcription

    private void StartLive(RunState run, long epoch)
    {
        var channel = Channel.CreateBounded<LiveAudioMessage>(
            new BoundedChannelOptions(300) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true, SingleWriter = false },
            _ => Interlocked.Increment(ref _liveDroppedChunks));
        var liveCts = CancellationTokenSource.CreateLinkedTokenSource(run.Cts.Token);
        run.LiveChannel = channel;
        run.LiveCts = liveCts;
        var s = run.Settings;
        var options = new LiveTranscriptionOptions(s.LiveTranscriptionModel, s.LanguageCodes, s.SmartTranscription);

        _ = Task.Run(async () =>
        {
            try
            {
                await _live.RunAsync(channel.Reader, options, ev => _ui.Post(() => OnLiveEvent(run, epoch, ev)), liveCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (GeminiException ex) when (ex.Kind == GeminiErrorKind.Cancelled) { }
            catch (GeminiException ex)
            {
                _log.Warn($"Live transcription stopped. {ex.LogSummary}");
                _ui.Post(() =>
                {
                    if (!ReferenceEquals(_run, run) || !_epoch.IsCurrent(epoch)) return;
                    if (ex.IsQuotaRelated) _quotaLimited = true;
                    Stop("Live transcription stopped: " + ex.Message +
                         (ex.Kind is GeminiErrorKind.UnsupportedModality or GeminiErrorKind.ModelNotFound or GeminiErrorKind.BillingRequired
                             ? " Switch Transcription mode to Utterance in Settings to use the standard transcription model."
                             : ""), isError: true);
                    if (ex.IsQuotaRelated) { _quotaLimited = true; RefreshStatus(); }
                });
            }
            catch (Exception ex)
            {
                _log.Error("Live transcription crashed", ex);
                _ui.Post(() => { if (ReferenceEquals(_run, run)) Stop("Live transcription failed unexpectedly.", isError: true); });
            }
        });
    }

    private void OnLiveEvent(RunState run, long epoch, LiveEvent ev)
    {
        if (!ReferenceEquals(_run, run) || !_epoch.IsCurrent(epoch)) return;
        var now = _time.GetUtcNow();
        switch (ev)
        {
            case LiveInterim i:
                _assembler.OnInterim(i.Text);
                PartialTranscriptChanged?.Invoke(i.Text);
                break;
            case LiveFinal f:
                _assembler.OnFinal(f.Text, now);
                PartialTranscriptChanged?.Invoke("");
                break;
            case LiveTurnComplete:
                if (_assembler.Commit() is { } text) CommitTranscriptText(text, now, false, false, autoAnswer: true);
                break;
            case LiveUsage u:
                UsageChanged?.Invoke(_usage.RecordLiveUsage(run.Settings.LiveTranscriptionModel, u.Usage));
                break;
            case LiveReconnecting r:
                RaiseNotice("Live transcription session is reconnecting (" + r.Reason + ").", NoticeLevel.Info, throttle: true);
                break;
            case LiveConnected:
                _log.Info("Live session connected");
                break;
        }
    }

    // ---------------------------------------------------------------- transcript, questions, answers

    private void CommitTranscriptText(string text, DateTimeOffset now, bool continuesPrevious, bool endsAtForcedCut, bool autoAnswer, long? existingId = null)
    {
        var kept = _dedup.Filter(text, now);
        if (kept is null)
        {
            if (existingId is { } eid)
                UpdateItem(eid, i => i with { Status = TranscriptStatus.Empty, Text = "", Error = "Duplicate of earlier text (removed)." });
            return;
        }

        var cls = QuestionDetector.Classify(kept);
        long id = existingId ?? Interlocked.Increment(ref _nextTranscriptId);
        var existing = _transcript.FirstOrDefault(t => t.Id == id);
        var item = (existing ?? new TranscriptItem { Id = id, Epoch = _epoch.Current, At = now.ToLocalTime() }) with
        {
            Text = kept,
            Status = TranscriptStatus.Final,
            Error = null,
            IsQuestionLike = cls.IsQuestion,
            ContinuesPrevious = continuesPrevious,
            EndsAtForcedCut = endsAtForcedCut,
            CanRetry = false,
        };
        AddOrReplace(item);

        foreach (var q in _questions.OnUtterance(id, kept, continuesPrevious, endsAtForcedCut, now))
            PublishQuestion(q, autoAnswer);
    }

    private void PublishQuestion(DetectedQuestion q, bool autoAnswer)
    {
        foreach (var tid in q.TranscriptIds) UpdateItem(tid, i => i with { QuestionId = q.Id });
        QuestionDetected?.Invoke(q);
        var settings = _settings.Current;
        if (autoAnswer && settings.TriggerMode == AnswerTriggerMode.Automatic && IsListening && _keys.GetApiKey() is { Length: > 0 })
        {
            var job = Answers.CreateJob(q.Id, q.Text, BuildAnswerRequest(q.Text), automatic: true);
            Answers.Submit(job);
            RefreshStatus();
        }
    }

    private AnswerRequest BuildAnswerRequest(string question)
    {
        var s = _settings.Current;
        var recent = _transcript.Where(t => t.Status == TranscriptStatus.Final).TakeLast(8).Select(t => t.Text).ToList();
        return new AnswerRequest
        {
            Question = question,
            Model = s.AnswerModel,
            Language = s.AnswerLanguage,
            Length = s.AnswerLength,
            Profile = _profile is null
                ? null
                : ProfileContextService.BuildPromptContext(_profile.Applied, question, recent, ModelCatalog.ProfileTokenBudget(s.AnswerModel)),
            RecentTranscript = recent,
            PreviousQa = _qaHistory.TakeLast(3).ToList(),
            ThinkingLevel = s.AnswerThinkingLevel,
        };
    }

    /// <summary>Profile context changed (UI thread): answers built from an older snapshot must not be shown.</summary>
    private void OnProfileApplied(AppliedProfile applied)
    {
        var invalidated = Answers.InvalidateContext(applied.Version);
        _log.Info($"Profile context v{applied.Version} applied (active={applied.IsActive}, sections={applied.Sections.Count}); invalidated {invalidated.Count} answer job(s)");
        if (invalidated.Count > 0)
        {
            RaiseNotice("Profile context changed, so the answer that was being generated with the previous context was cancelled. " +
                        "Use Regenerate (or Detected questions) to answer with the current context.", NoticeLevel.Info);
        }
        RefreshStatus();
    }

    private void OnAnswerCompleted(AnswerJob job, AnswerResult result)
    {
        _qaHistory.Add(new QaPair(job.Question, result.Text));
        while (_qaHistory.Count > 20) _qaHistory.RemoveAt(0);
        UsageChanged?.Invoke(_usage.RecordAnswer(result.Model, result.Usage));
        RefreshStatus();
    }

    private void OnAnswerFailed(AnswerJob job, GeminiException ex)
    {
        if (ex.Kind == GeminiErrorKind.Cancelled) return;
        _log.Warn($"Answer failed. {ex.LogSummary}");
        if (ex.Kind is not GeminiErrorKind.MissingApiKey and not GeminiErrorKind.InvalidApiKey && ex.RequestMayHaveBeenProcessed)
            UsageChanged?.Invoke(_usage.RecordAnswer(job.Request.Model, null));
        if (ex.IsQuotaRelated)
        {
            _quotaLimited = true;
            if (ex.Kind == GeminiErrorKind.RateLimited) _cooldownUntil = _time.GetUtcNow() + (ex.RetryAfter ?? TimeSpan.FromSeconds(20));
        }
        RefreshStatus();
    }

    // ---------------------------------------------------------------- helpers

    private void CancelWork()
    {
        var old = _workCts;
        _workCts = new CancellationTokenSource();
        old.Cancel();
        old.Dispose();
        foreach (var q in _segmentQueue.Clear())
        {
            UpdateItem(q.TranscriptId, i => i with { Status = TranscriptStatus.Skipped, Error = "Cancelled before it was sent to Gemini." });
        }
    }

    private void MarkUnfinishedItems(string reason)
    {
        foreach (var item in _transcript.Where(t => t.Status == TranscriptStatus.Pending).ToList())
            UpdateItem(item.Id, i => i with { Status = TranscriptStatus.Skipped, Error = reason });
    }

    private void AddOrReplace(TranscriptItem item)
    {
        int index = _transcript.FindIndex(t => t.Id == item.Id);
        if (index >= 0) _transcript[index] = item;
        else
        {
            _transcript.Add(item);
            while (_transcript.Count > 500) _transcript.RemoveAt(0); // bounded memory for long meetings
        }
        TranscriptChanged?.Invoke(item);
    }

    private void UpdateItem(long id, Func<TranscriptItem, TranscriptItem> update)
    {
        int index = _transcript.FindIndex(t => t.Id == id);
        if (index < 0) return;
        _transcript[index] = update(_transcript[index]);
        TranscriptChanged?.Invoke(_transcript[index]);
    }

    private void RaiseQueue() => WorkQueueChanged?.Invoke(new WorkQueueState(_segmentQueue.Count, Volatile.Read(ref _inFlight),
        _segmentQueue.DroppedCount, Answers.Pending is not null));

    private void RaiseNotice(string message, NoticeLevel level, bool throttle = false)
    {
        var now = _time.GetUtcNow();
        if (throttle && level != NoticeLevel.Error && now - _lastOverflowNotice < TimeSpan.FromSeconds(5)) return;
        if (throttle) _lastOverflowNotice = now;
        Notice?.Invoke(message, level);
    }

    private void RefreshStatus()
    {
        SessionStatus status;
        string detail;
        if (_errorMessage is not null && !_quotaLimited) { status = SessionStatus.Error; detail = _errorMessage; }
        else if (_quotaLimited) { status = SessionStatus.QuotaLimited; detail = _errorMessage ?? "Gemini rate/quota limit reached; waiting before sending more requests."; }
        else if (Answers.IsBusy) { status = SessionStatus.Generating; detail = Answers.Pending is null ? "Generating answer…" : "Generating answer (1 more question waiting)…"; }
        else if (Volatile.Read(ref _inFlight) > 0 || _segmentQueue.Count > 0) { status = SessionStatus.Transcribing; detail = $"Transcribing ({_segmentQueue.Count} queued)…"; }
        else if (_run is { AudioTestOnly: true }) { status = SessionStatus.AudioTest; detail = "Local audio test (no network)"; }
        else if (_run is not null) { status = SessionStatus.Listening; detail = _run.LiveChannel is null ? "Listening (utterance mode)" : "Listening (live mode)"; }
        else { status = SessionStatus.Idle; detail = "Idle"; }

        if (status == _lastStatus && detail == _lastStatusDetail) return;
        _lastStatus = status;
        _lastStatusDetail = detail;
        StatusChanged?.Invoke(status, detail);
    }
}
