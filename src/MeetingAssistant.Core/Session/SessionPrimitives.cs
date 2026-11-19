namespace MeetingAssistant.Core.Session;

/// <summary>
/// Monotonic session generation. Stop and Clear advance it; any result produced for an older generation is stale and must
/// be dropped. Advance and the checks happen on the UI thread, so a late result can never repopulate a cleared session.
/// </summary>
public sealed class SessionEpoch
{
    private long _value;

    public long Current => Interlocked.Read(ref _value);
    public long Advance() => Interlocked.Increment(ref _value);
    public bool IsCurrent(long epoch) => epoch == Current;
}

/// <summary>
/// Bounded FIFO with drop-oldest overflow. Dropped items are returned to the caller so the loss can be shown to the user
/// (never silently discarded). Thread-safe.
/// </summary>
public sealed class BoundedWorkQueue<T>
{
    private readonly object _gate = new();
    private readonly LinkedList<T> _items = new();
    private readonly SemaphoreSlim _signal = new(0);
    private int _capacity;
    private long _dropped;

    public BoundedWorkQueue(int capacity)
    {
        if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
        _capacity = capacity;
    }

    public int Capacity
    {
        get { lock (_gate) return _capacity; }
        set { lock (_gate) _capacity = Math.Max(1, value); }
    }

    public int Count
    {
        get { lock (_gate) return _items.Count; }
    }

    public long DroppedCount => Interlocked.Read(ref _dropped);

    /// <summary>Adds an item. If the queue is full, the oldest item is removed and returned.</summary>
    public IReadOnlyList<T> Enqueue(T item)
    {
        List<T>? dropped = null;
        lock (_gate)
        {
            _items.AddLast(item);
            while (_items.Count > _capacity)
            {
                dropped ??= new List<T>();
                dropped.Add(_items.First!.Value);
                _items.RemoveFirst();
                Interlocked.Increment(ref _dropped);
            }
        }
        if (dropped is null) _signal.Release();
        return (IReadOnlyList<T>?)dropped ?? Array.Empty<T>();
    }

    public bool TryDequeue(out T item)
    {
        lock (_gate)
        {
            if (_items.Count > 0)
            {
                item = _items.First!.Value;
                _items.RemoveFirst();
                return true;
            }
        }
        item = default!;
        return false;
    }

    public async Task<T> DequeueAsync(CancellationToken ct)
    {
        while (true)
        {
            await _signal.WaitAsync(ct).ConfigureAwait(false);
            if (TryDequeue(out var item)) return item;
            // Signal belonged to an item removed by Clear/overflow; wait again.
        }
    }

    /// <summary>Removes all pending items and returns them.</summary>
    public IReadOnlyList<T> Clear()
    {
        lock (_gate)
        {
            var all = _items.ToList();
            _items.Clear();
            return all;
        }
    }
}

public enum TranscriptStatus { Pending, Final, Empty, Failed, Skipped }

/// <summary>An immutable transcript entry. Updates replace the entry with the same Id.</summary>
public sealed record TranscriptItem
{
    public required long Id { get; init; }
    public required long Epoch { get; init; }
    /// <summary>Local wall-clock time at which the speech started (utterance mode) or was finalised (live mode).</summary>
    public required DateTimeOffset At { get; init; }
    public TimeSpan Duration { get; init; }
    public string Text { get; init; } = "";
    public TranscriptStatus Status { get; init; }
    public string? Error { get; init; }
    public bool ContinuesPrevious { get; init; }
    public bool EndsAtForcedCut { get; init; }
    public bool IsQuestionLike { get; init; }
    public long? QuestionId { get; init; }
    public bool CanRetry { get; init; }
    public bool PrecededByGap { get; init; }
}

/// <summary>
/// Suppresses duplicate transcript text caused by transcript revisions, repeated live finals or overlapping segments.
/// Exact/near-exact repeats within a time window are dropped; text that starts with the tail of the previous utterance
/// has the overlapping words removed.
/// </summary>
public sealed class TranscriptDeduplicator
{
    private readonly TimeSpan _window;
    private readonly int _maxRemembered;
    private readonly LinkedList<(string Norm, DateTimeOffset At)> _recent = new();

    public TranscriptDeduplicator(TimeSpan? window = null, int maxRemembered = 20)
    {
        _window = window ?? TimeSpan.FromSeconds(30);
        _maxRemembered = maxRemembered;
    }

    /// <summary>Returns the text to keep (possibly trimmed) or null when it is a duplicate.</summary>
    public string? Filter(string text, DateTimeOffset now)
    {
        var trimmed = (text ?? "").Trim();
        if (trimmed.Length == 0) return null;
        var norm = QuestionDetector.Normalize(trimmed);
        if (norm.Length == 0) return null;

        while (_recent.First is { } f && now - f.Value.At > _window) _recent.RemoveFirst();

        foreach (var (prev, _) in _recent)
        {
            if (prev == norm) return null;
            if (norm.Length >= 12 && prev.Contains(norm, StringComparison.Ordinal)) return null; // revision that is a subset of what we already have
            if (Similarity(prev, norm) >= 0.9) return null;
        }

        string result = trimmed;
        if (_recent.Last is { } last)
        {
            result = RemoveOverlap(last.Value.Norm, trimmed);
            if (result.Length == 0) return null;
        }

        _recent.AddLast((QuestionDetector.Normalize(result), now));
        while (_recent.Count > _maxRemembered) _recent.RemoveFirst();
        return result;
    }

    public void Reset() => _recent.Clear();

    /// <summary>Removes leading words of <paramref name="text"/> that repeat the trailing words of the previous utterance (≥3 words).</summary>
    internal static string RemoveOverlap(string previousNorm, string text)
    {
        var prevWords = previousNorm.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rawWords = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var normWords = rawWords.Select(QuestionDetector.Normalize).ToArray();
        int max = Math.Min(prevWords.Length, normWords.Length);
        for (int n = max; n >= 3; n--)
        {
            bool match = true;
            for (int i = 0; i < n && match; i++)
                match = prevWords[prevWords.Length - n + i] == normWords[i];
            if (match) return string.Join(' ', rawWords.Skip(n)).Trim();
        }
        return text;
    }

    /// <summary>Jaccard similarity over word sets.</summary>
    public static double Similarity(string aNorm, string bNorm)
    {
        var a = aNorm.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        var b = bNorm.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        if (a.Count == 0 && b.Count == 0) return 1;
        int inter = a.Count(b.Contains);
        int union = a.Count + b.Count - inter;
        return union == 0 ? 0 : (double)inter / union;
    }
}
