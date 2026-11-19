using MeetingAssistant.Core.Diagnostics;
using MeetingAssistant.Core.Gemini;
using MeetingAssistant.Core.Session;
using MeetingAssistant.Core.Settings;

namespace MeetingAssistant.Core.Tests;

public class AnswerCoordinatorTests
{
    private readonly QueueDispatcher _ui = new();
    private readonly SessionEpoch _epoch = new();
    private readonly ControlledAnswers _gen = new();
    private readonly AnswerCoordinator _c;
    private readonly List<string> _log = new();

    public AnswerCoordinatorTests()
    {
        _c = new AnswerCoordinator(_gen, _ui, _epoch, NullDiagnosticLog.Instance);
        _c.Completed += (j, r) => _log.Add($"done:{j.Question}:{r.Text}");
        _c.Failed += (j, e) => _log.Add($"fail:{j.Question}:{e.Kind}");
        _c.Superseded += j => _log.Add($"superseded:{j.Question}");
        _c.Delta += (j, d) => _log.Add($"delta:{j.Question}:{d}");
    }

    private AnswerJob Job(string q, bool auto, long? qid = null) => _c.CreateJob(qid, q, new AnswerRequest { Question = q, Model = "m" }, auto);

    private static AnswerResult Result(string text) => new(text, null, "m", false);

    [Fact]
    public void Automatic_questions_queue_with_latest_wins_and_superseded_reporting()
    {
        _c.Submit(Job("q1", true, 1));
        var call1 = _gen.Next();
        _c.Submit(Job("q2", true, 2));
        _c.Submit(Job("q3", true, 3));
        Assert.Equal("q3", _c.Pending!.Question);
        Assert.Contains("superseded:q2", _log);
        Assert.Equal(1, _gen.CallCount); // never more than one request in flight

        call1.Completion.SetResult(Result("a1"));
        Assert.True(_ui.PumpUntil(() => _gen.CallCount == 2));
        Assert.Contains("done:q1:a1", _log);
        var call3 = _gen.Next();
        Assert.Equal("q3", call3.Request.Question);
    }

    [Fact]
    public void Same_automatic_question_is_answered_only_once()
    {
        Assert.True(_c.Submit(Job("q1", true, 7)));
        Assert.False(_c.Submit(Job("q1 again", true, 7)));
        _gen.Next();
        Thread.Sleep(50);
        Assert.Equal(1, _gen.CallCount);
        Assert.Null(_c.Pending);
    }

    [Fact]
    public void Manual_request_interrupts_active_and_its_late_result_is_ignored()
    {
        _c.Submit(Job("auto", true, 1));
        var first = _gen.Next();
        _c.Submit(Job("manual", false));
        var second = _gen.Next();
        Assert.True(first.Token.IsCancellationRequested);

        first.OnDelta("late delta");
        first.Completion.SetResult(Result("late"));
        second.OnDelta("fresh");
        second.Completion.SetResult(Result("fresh answer"));
        _ui.PumpUntil(() => _log.Contains("done:manual:fresh answer"));

        Assert.DoesNotContain(_log, l => l.Contains("late"));
        Assert.Contains("delta:manual:fresh", _log);
    }

    [Fact]
    public void CancelAll_with_epoch_advance_rejects_stale_results()
    {
        _c.Submit(Job("q", true, 1));
        var call = _gen.Next();
        _epoch.Advance();
        _c.CancelAll(forgetHandledQuestions: true);
        Assert.True(call.Token.IsCancellationRequested);

        call.OnDelta("stale");
        call.Completion.SetResult(Result("stale"));
        Thread.Sleep(50);
        _ui.Pump();
        Assert.Empty(_log);
        Assert.False(_c.IsBusy);
    }

    [Fact]
    public void Failure_keeps_queue_moving()
    {
        _c.Submit(Job("q1", true, 1));
        var call1 = _gen.Next();
        _c.Submit(Job("q2", true, 2));
        call1.Completion.SetException(new GeminiException(GeminiErrorKind.ServerError, "boom"));
        Assert.True(_ui.PumpUntil(() => _gen.CallCount == 2));
        Assert.Contains("fail:q1:ServerError", _log);
    }
}

public class SessionControllerTests : IDisposable
{
    private readonly QueueDispatcher _ui = new();
    private readonly FakeCapture _capture = new();
    private readonly ControlledTranscriber _transcriber = new();
    private readonly ControlledAnswers _answers = new();
    private readonly FixedKeyProvider _keys = new("key-not-real-0123456789");
    private readonly InMemorySettings _settings;
    private readonly SessionController _session;
    private readonly List<(string Message, NoticeLevel Level)> _notices = new();
    private readonly List<DetectedQuestion> _questions = new();

    public SessionControllerTests()
    {
        _settings = new InMemorySettings(new AppSettings { MaxPendingSegments = 2, SilenceMs = 400, QuestionSettleMs = 300 });
        _session = new SessionController(_capture, _transcriber, new NoopLive(), _answers, _settings, _keys, _ui, NullDiagnosticLog.Instance);
        _session.Notice += (m, l) => _notices.Add((m, l));
        _session.QuestionDetected += q => _questions.Add(q);
    }

    public void Dispose() => _session.Dispose();

    private bool Start(bool test = false)
    {
        var task = test ? _session.StartAudioTestAsync() : _session.StartListeningAsync();
        Assert.True(_ui.PumpUntil(() => task.IsCompleted));
        return task.Result;
    }

    /// <summary>Plays one utterance (tone) followed by enough silence to finalise it.</summary>
    private void Utterance(double seconds = 0.8)
    {
        _capture.Push(Signals.Tone(seconds, 48000));
        _capture.Push(Signals.Silence(0.6, 48000));
        // Real capture is paced in real time; tests push much faster, so wait until the pipeline has consumed the audio
        // instead of letting the (intentionally bounded, drop-oldest) capture buffer overflow on a busy machine.
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (_session.PendingCaptureChunks > 0 && DateTime.UtcNow < deadline) Thread.Sleep(5);
    }

    private ControlledAnswers.Call WaitForAnswerCall()
    {
        ControlledAnswers.Call? call = null;
        Assert.True(_ui.PumpUntil(() => _answers.Calls.TryDequeue(out call)), "answer generator was not called");
        return call!;
    }

    private ControlledTranscriber.Call WaitForTranscriptionCall()
    {
        ControlledTranscriber.Call? call = null;
        Assert.True(_ui.PumpUntil(() => _transcriber.Calls.TryDequeue(out call)), "transcriber was not called");
        return call!;
    }

    [Fact]
    public void Listening_requires_a_key_but_local_audio_test_does_not()
    {
        _keys.Key = null;
        Assert.False(Start());
        Assert.Contains(_notices, n => n.Message.Contains("API key is required"));

        var segments = new List<Core.Audio.AudioSegment>();
        _session.AudioTestSegment += s => segments.Add(s);
        Assert.True(Start(test: true));
        Assert.Equal(SessionStatus.AudioTest, _session.Status);
        Utterance();
        Assert.True(_ui.PumpUntil(() => segments.Count == 1));
        Assert.Equal(0, _transcriber.CallCount); // nothing sent to Gemini
    }

    [Fact]
    public void Utterance_is_transcribed_and_shown()
    {
        Assert.True(Start());
        Utterance();
        var call = WaitForTranscriptionCall();
        Assert.Contains(_session.Transcript, t => t.Status == TranscriptStatus.Pending);
        call.Completion.SetResult(new TranscriptionResult("Hello from Zoom.", null, "m", call.Segment.Duration));
        Assert.True(_ui.PumpUntil(() => _session.Transcript.Any(t => t.Status == TranscriptStatus.Final && t.Text == "Hello from Zoom.")));
    }

    [Fact]
    public void Stop_cancels_in_flight_work_and_late_results_never_appear()
    {
        Assert.True(Start());
        Utterance();
        var call = WaitForTranscriptionCall();

        _session.Stop();
        Assert.False(_capture.IsCapturing);
        Assert.True(call.Token.IsCancellationRequested);
        Assert.Contains(_notices, n => n.Message.Contains("may still be processed and billed"));

        call.Completion.SetResult(new TranscriptionResult("LATE TEXT", null, "m", call.Segment.Duration));
        Thread.Sleep(100);
        _ui.Pump();
        Assert.DoesNotContain(_session.Transcript, t => t.Text.Contains("LATE TEXT"));
        Assert.All(_session.Transcript, t => Assert.NotEqual(TranscriptStatus.Pending, t.Status));
        Assert.Equal(SessionStatus.Idle, _session.Status);

        // No new audio is submitted after Stop.
        _capture.Push(Signals.Tone(1, 48000));
        Thread.Sleep(200);
        _ui.Pump();
        Assert.Equal(1, _transcriber.CallCount);
    }

    [Fact]
    public void Clear_session_invalidates_old_work_while_listening_continues()
    {
        Assert.True(Start());
        Utterance();
        var oldCall = WaitForTranscriptionCall();
        _session.ClearSession();
        Assert.Empty(_session.Transcript);
        Assert.True(oldCall.Token.IsCancellationRequested);

        oldCall.Completion.SetResult(new TranscriptionResult("OLD TEXT", null, "m", oldCall.Segment.Duration));
        Thread.Sleep(100);
        _ui.Pump();
        Assert.Empty(_session.Transcript);

        // New speech after Clear is still processed.
        Utterance();
        var newCall = WaitForTranscriptionCall();
        newCall.Completion.SetResult(new TranscriptionResult("NEW TEXT", null, "m", newCall.Segment.Duration));
        Assert.True(_ui.PumpUntil(() => _session.Transcript.Any(t => t.Text == "NEW TEXT")));
        Assert.DoesNotContain(_session.Transcript, t => t.Text == "OLD TEXT");
    }

    [Fact]
    public void Transcription_backlog_is_bounded_and_skips_are_visible()
    {
        Assert.True(Start());
        for (int i = 0; i < 5; i++) Utterance(0.6);
        // The transcriber blocks, so at most 1 request is in flight and MaxPendingSegments (2) wait; the rest are skipped.
        Assert.True(_ui.PumpUntil(() => _session.Transcript.Count == 5, 15000), $"expected 5 segments, got {_session.Transcript.Count}");
        Assert.True(_ui.PumpUntil(() => _session.Transcript.Count(t => t.Status == TranscriptStatus.Skipped) >= 2, 15000),
            "statuses: " + string.Join(",", _session.Transcript.Select(t => t.Status)));
        Assert.InRange(_session.Transcript.Count(t => t.Status == TranscriptStatus.Pending), 1, 3);
        Assert.True(_ui.PumpUntil(() => _transcriber.CallCount >= 1)); // the worker may start late on a busy machine
        Thread.Sleep(100);
        Assert.Equal(1, _transcriber.CallCount);                         // ...but never runs more than one request at a time
        Assert.All(_session.Transcript.Where(t => t.Status == TranscriptStatus.Skipped), t => Assert.Contains("could not keep up", t.Error));
        Assert.Contains(_notices, n => n.Message.StartsWith("Audio skipped"));
        Assert.Contains(_session.Transcript, t => t.PrecededByGap);
        WaitForTranscriptionCall().Completion.SetResult(new TranscriptionResult("one", null, "m", TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void Automatic_mode_answers_a_detected_question_once()
    {
        _settings.Save(_settings.Current with { TriggerMode = AnswerTriggerMode.Automatic });
        _transcriber.AutoRespond = _ => "What is a closure?";
        Assert.True(Start());
        Utterance();
        var call = WaitForAnswerCall();
        Assert.Equal("What is a closure?", call.Request.Question);
        Assert.Single(_questions);

        // The same question repeated (e.g. overlapping audio) is de-duplicated and not answered again.
        Utterance();
        Thread.Sleep(800);
        _ui.Pump();
        Assert.Equal(1, _answers.CallCount);
        call.Completion.SetResult(new AnswerResult("A function with captured scope.", null, "m", false));
    }

    [Fact]
    public void Manual_mode_detects_but_does_not_answer_until_requested()
    {
        _transcriber.AutoRespond = _ => "Explain dependency injection";
        Assert.True(Start());
        Utterance();
        Assert.True(_ui.PumpUntil(() => _questions.Count == 1));
        Thread.Sleep(200);
        Assert.Equal(0, _answers.CallCount);

        Assert.True(_session.GenerateAnswer(_questions[0].Text, _questions[0].Id));
        var call = _answers.Next();
        Assert.Contains("dependency injection", call.Request.Question);
    }

    [Fact]
    public void Fatal_credential_error_stops_the_session_with_an_explanation()
    {
        Assert.True(Start());
        Utterance();
        var call = WaitForTranscriptionCall();
        call.Completion.SetException(GeminiErrorMapper.FromHttp(401, """{"error":{"code":"authentication","message":"bad"}}"""));
        Assert.True(_ui.PumpUntil(() => !_session.IsRunning));
        Assert.Equal(SessionStatus.Error, _session.Status);
        Assert.Contains(_notices, n => n.Level == NoticeLevel.Error && n.Message.Contains("rejected"));
    }

    [Fact]
    public void Exhausted_quota_shows_quota_limited_and_stops_submitting()
    {
        Assert.True(Start());
        Utterance();
        var call = WaitForTranscriptionCall();
        call.Completion.SetException(GeminiErrorMapper.FromHttp(429, """{"error":{"code":"quota_exceeded","message":"daily limit"}}"""));
        Assert.True(_ui.PumpUntil(() => _session.Status == SessionStatus.QuotaLimited));
        Assert.False(_session.IsRunning);
    }

    [Fact]
    public void Capture_fault_is_recovered_by_restarting_the_device()
    {
        Assert.True(Start());
        Assert.Equal(1, _capture.StartCount);
        _capture.Fault(new InvalidOperationException("AUDCLNT_E_DEVICE_INVALIDATED"));
        Assert.True(_ui.PumpUntil(() => _capture.StartCount == 2));
        Assert.True(_ui.PumpUntil(() => _notices.Any(n => n.Message.Contains("resumed"))));
        Assert.True(_session.IsRunning);
    }
}
