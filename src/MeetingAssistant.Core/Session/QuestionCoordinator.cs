using System.Text.RegularExpressions;

namespace MeetingAssistant.Core.Session;

public sealed record DetectedQuestion(long Id, string Text, IReadOnlyList<long> TranscriptIds, DateTimeOffset At);

/// <summary>
/// Groups finalised transcript utterances into complete questions. A question is held for a short settle period so that
/// multi-part questions ("What is a closure? And when would you use one?") and utterances split at the maximum segment
/// length are answered once, as a whole. Recently emitted questions are de-duplicated. Single-threaded (UI thread).
/// </summary>
public sealed partial class QuestionCoordinator
{
    private static readonly string[] ContinuationStarts =
    {
        "and", "also", "or", "plus", "but", "then", "so", "specifically", "particularly", "for example", "like", "as in", "i mean",
        "aur", "ya", "phir", "matlab", "yaani", "और", "या", "फिर", "मतलब",
    };

    private readonly List<(long Id, string Text, bool IsQuestion)> _parts = new();
    private readonly LinkedList<(string Norm, DateTimeOffset At)> _recentQuestions = new();
    private DateTimeOffset _lastPartAt;
    private bool _lastEndsAtForcedCut;
    private long _nextId;

    public QuestionCoordinator(TimeSpan settle, TimeSpan? duplicateWindow = null)
    {
        Settle = settle;
        DuplicateWindow = duplicateWindow ?? TimeSpan.FromMinutes(2);
    }

    public TimeSpan Settle { get; set; }
    public TimeSpan DuplicateWindow { get; }
    public bool HasPending => _parts.Count > 0;

    /// <summary>Feeds a final transcript utterance. Returns any questions that became complete.</summary>
    public IReadOnlyList<DetectedQuestion> OnUtterance(long transcriptId, string text, bool continuesPrevious, bool endsAtForcedCut, DateTimeOffset now)
    {
        var emitted = new List<DetectedQuestion>();
        if (string.IsNullOrWhiteSpace(text)) return emitted;
        var cls = QuestionDetector.Classify(text);

        if (_parts.Count > 0)
        {
            bool continuation = _lastEndsAtForcedCut || continuesPrevious || cls.IsQuestion || StartsWithContinuation(text)
                                || (!EndsSentence(_parts[^1].Text) && now - _lastPartAt <= Settle);
            bool meaningful = cls.Kind is not UtteranceKind.GreetingOrFiller and not UtteranceKind.MeetingLogistics;
            if ((continuation && meaningful) || _lastEndsAtForcedCut)
            {
                _parts.Add((transcriptId, text.Trim(), cls.IsQuestion));
                _lastPartAt = now;
                _lastEndsAtForcedCut = endsAtForcedCut;
                return emitted;
            }

            if (FinalizePending(now) is { } q) emitted.Add(q);
        }

        // A long utterance cut at the maximum length may be the beginning of a question: hold it too.
        if (cls.IsQuestion || endsAtForcedCut)
        {
            _parts.Add((transcriptId, text.Trim(), cls.IsQuestion));
            _lastPartAt = now;
            _lastEndsAtForcedCut = endsAtForcedCut;
        }
        return emitted;
    }

    /// <summary>Call periodically; completes a pending question once the speaker has been quiet for the settle period.</summary>
    public DetectedQuestion? Tick(DateTimeOffset now)
    {
        if (_parts.Count == 0) return null;
        // When the last part was cut at the maximum duration, wait longer for its continuation.
        var wait = _lastEndsAtForcedCut ? Settle * 3 : Settle;
        return now - _lastPartAt >= wait ? FinalizePending(now) : null;
    }

    /// <summary>Completes any pending question immediately (e.g. when the user stops listening and wants it kept).</summary>
    public DetectedQuestion? Flush(DateTimeOffset now) => _parts.Count == 0 ? null : FinalizePending(now);

    public void Reset()
    {
        _parts.Clear();
        _recentQuestions.Clear();
        _lastEndsAtForcedCut = false;
    }

    private DetectedQuestion? FinalizePending(DateTimeOffset now)
    {
        var parts = _parts.ToList();
        _parts.Clear();
        _lastEndsAtForcedCut = false;

        string text = Regex.Replace(string.Join(' ', parts.Select(p => p.Text)), @"\s+", " ").Trim();
        if (text.Length == 0) return null;
        if (!parts.Any(p => p.IsQuestion) && !QuestionDetector.Classify(text).IsQuestion) return null;

        while (_recentQuestions.First is { } f && now - f.Value.At > DuplicateWindow) _recentQuestions.RemoveFirst();
        var norm = QuestionDetector.Normalize(text);
        foreach (var (prev, _) in _recentQuestions)
        {
            if (prev == norm || TranscriptDeduplicator.Similarity(prev, norm) >= 0.85) return null;
        }
        _recentQuestions.AddLast((norm, now));

        return new DetectedQuestion(++_nextId, text, parts.Select(p => p.Id).ToList(), now);
    }

    private static bool StartsWithContinuation(string text)
    {
        var norm = QuestionDetector.Normalize(text);
        return ContinuationStarts.Any(c => norm == c || norm.StartsWith(c + " ", StringComparison.Ordinal));
    }

    private static bool EndsSentence(string text)
    {
        var t = text.TrimEnd();
        return t.Length > 0 && t[^1] is '.' or '?' or '!' or '।' or '？' or '…';
    }
}
