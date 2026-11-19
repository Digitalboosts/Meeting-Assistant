using MeetingAssistant.Core.Diagnostics;
using MeetingAssistant.Core.Gemini;

namespace MeetingAssistant.Core.Session;

/// <summary>Marshals work to the UI thread. Implementations must run actions in posting order.</summary>
public interface IUiDispatcher
{
    void Post(Action action);
}

public sealed record AnswerJob(long JobId, long? QuestionId, string Question, long Epoch, AnswerRequest Request, bool Automatic, long ContextVersion = 0);

/// <summary>
/// Runs answer generation with a strict bound: at most one active request and one pending request (latest wins).
/// Automatic questions queue behind the active answer; a newer automatic question replaces an older pending one
/// (which is reported as superseded, never silently lost). A manual request interrupts the active one.
/// All public members and all events run on the UI thread. Results from cancelled, superseded or stale-epoch jobs
/// are discarded before they reach the UI.
/// </summary>
public sealed class AnswerCoordinator
{
    private readonly IAnswerGenerator _generator;
    private readonly IUiDispatcher _ui;
    private readonly SessionEpoch _epoch;
    private readonly IDiagnosticLog _log;
    private readonly HashSet<long> _handledQuestionIds = new();
    private CancellationTokenSource? _activeCts;
    private long _nextJobId;

    public AnswerCoordinator(IAnswerGenerator generator, IUiDispatcher ui, SessionEpoch epoch, IDiagnosticLog log)
    {
        _generator = generator;
        _ui = ui;
        _epoch = epoch;
        _log = log;
    }

    /// <summary>Version of the applied profile context that new answers must use.</summary>
    public long ContextVersion { get; private set; }

    public AnswerJob? Active { get; private set; }
    public AnswerJob? Pending { get; private set; }
    public bool IsBusy => Active is not null;

    public event Action<AnswerJob>? JobStarted;
    public event Action<AnswerJob, string>? Delta;
    public event Action<AnswerJob, AnswerResult>? Completed;
    public event Action<AnswerJob, GeminiException>? Failed;
    /// <summary>A pending automatic question was replaced by a newer one before it started.</summary>
    public event Action<AnswerJob>? Superseded;
    public event Action? QueueChanged;
    /// <summary>Jobs cancelled because the profile context changed (applied, disabled or removed).</summary>
    public event Action<IReadOnlyList<AnswerJob>>? ContextInvalidated;

    public AnswerJob CreateJob(long? questionId, string question, AnswerRequest request, bool automatic) =>
        new(Interlocked.Increment(ref _nextJobId), questionId, question, _epoch.Current, request, automatic, ContextVersion);

    /// <summary>Returns false when the request was ignored (duplicate automatic question or stale epoch).</summary>
    public bool Submit(AnswerJob job)
    {
        if (!_epoch.IsCurrent(job.Epoch) || job.ContextVersion != ContextVersion) return false;
        if (job.Automatic && job.QuestionId is { } qid && !_handledQuestionIds.Add(qid)) return false;
        if (!job.Automatic && job.QuestionId is { } mqid) _handledQuestionIds.Add(mqid);

        if (Active is null)
        {
            Start(job);
        }
        else if (!job.Automatic)
        {
            // Explicit user request: replace whatever is running and drop the automatic backlog.
            CancelActive("replaced by a manual request");
            if (Pending is { } old) { Pending = null; Superseded?.Invoke(old); }
            Start(job);
        }
        else
        {
            if (Pending is { } old) Superseded?.Invoke(old);
            Pending = job;
        }
        QueueChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// Moves to a new profile-context version: answers built with an older snapshot are cancelled (active) or dropped
    /// (pending), and their late results are ignored. Returns the invalidated jobs.
    /// </summary>
    public IReadOnlyList<AnswerJob> InvalidateContext(long newVersion)
    {
        ContextVersion = newVersion;
        var invalidated = new List<AnswerJob>();
        if (Active is { } active && active.ContextVersion != newVersion)
        {
            invalidated.Add(active);
            CancelActive("invalidated by a profile context change");
        }
        if (Pending is { } pending && pending.ContextVersion != newVersion)
        {
            invalidated.Add(pending);
            Pending = null;
        }
        if (invalidated.Count > 0)
        {
            ContextInvalidated?.Invoke(invalidated);
            QueueChanged?.Invoke();
        }
        return invalidated;
    }

    /// <summary>Cancels the active job and drops the pending one (Stop / Clear).</summary>
    public void CancelAll(bool forgetHandledQuestions)
    {
        CancelActive("cancelled");
        Pending = null;
        if (forgetHandledQuestions) _handledQuestionIds.Clear();
        QueueChanged?.Invoke();
    }

    private void CancelActive(string reason)
    {
        if (Active is null) return;
        _log.Info($"Answer job {Active.JobId} {reason}.");
        Active = null;
        _activeCts?.Cancel();
        _activeCts?.Dispose();
        _activeCts = null;
    }

    private bool IsLive(AnswerJob job) => Active?.JobId == job.JobId && _epoch.IsCurrent(job.Epoch) && job.ContextVersion == ContextVersion;

    private void Start(AnswerJob job)
    {
        Active = job;
        var cts = new CancellationTokenSource();
        _activeCts = cts;
        JobStarted?.Invoke(job);
        var token = cts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                var result = await _generator.GenerateAsync(job.Request,
                    delta => _ui.Post(() => { if (IsLive(job)) Delta?.Invoke(job, delta); }), token).ConfigureAwait(false);
                _ui.Post(() => Finish(job, () => Completed?.Invoke(job, result)));
            }
            catch (GeminiException ex)
            {
                _ui.Post(() => Finish(job, () => Failed?.Invoke(job, ex)));
            }
            catch (OperationCanceledException)
            {
                // Cancelled jobs are no longer Active, so nothing is reported.
                _ui.Post(() => Finish(job, () => Failed?.Invoke(job, new GeminiException(GeminiErrorKind.Cancelled, "Answer generation cancelled."))));
            }
            catch (Exception ex)
            {
                _log.Error("Unexpected answer generation failure", ex);
                _ui.Post(() => Finish(job, () => Failed?.Invoke(job,
                    new GeminiException(GeminiErrorKind.MalformedResponse, "Unexpected error while generating the answer.", inner: ex))));
            }
        });
    }

    private void Finish(AnswerJob job, Action report)
    {
        if (!IsLive(job)) return; // stale: cancelled, replaced, stopped or cleared
        Active = null;
        _activeCts?.Dispose();
        _activeCts = null;
        report();
        if (Pending is { } next && _epoch.IsCurrent(next.Epoch) && next.ContextVersion == ContextVersion)
        {
            Pending = null;
            Start(next);
        }
        else
        {
            Pending = null;
        }
        QueueChanged?.Invoke();
    }
}
