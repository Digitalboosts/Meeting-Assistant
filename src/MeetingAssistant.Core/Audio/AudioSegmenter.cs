namespace MeetingAssistant.Core.Audio;

public sealed record SegmenterOptions
{
    public int SampleRate { get; init; } = 16000;
    public int FrameMs { get; init; } = 20;

    /// <summary>Frames whose RMS level is at or above this value (dBFS) count as speech.</summary>
    public double SpeechThresholdDb { get; init; } = -45;

    /// <summary>Consecutive speech frames required before a segment starts (debounces clicks).</summary>
    public int StartFrames { get; init; } = 3;

    /// <summary>Audio kept from before the detected speech onset so the first syllable is not clipped.</summary>
    public int PreRollMs { get; init; } = 400;

    /// <summary>Continuous silence that finalises an utterance.</summary>
    public int SilenceMs { get; init; } = 800;

    /// <summary>Silence retained after the last speech frame.</summary>
    public int TrailMs { get; init; } = 240;

    /// <summary>Segments with less voiced audio than this are discarded as noise.</summary>
    public int MinSpeechMs { get; init; } = 350;

    /// <summary>Hard upper bound. Long speech is split into contiguous segments flagged as continuations.</summary>
    public int MaxSegmentMs { get; init; } = 20000;

    /// <summary>After this fraction of MaxSegmentMs, cut at the first quiet frame instead of waiting for the hard limit.</summary>
    public double SoftCutFraction { get; init; } = 0.8;

    /// <summary>When true, gated speech audio is emitted as <see cref="SpeechAudio"/> events (used by live streaming).</summary>
    public bool EmitSpeechAudio { get; init; }

    public SegmenterOptions Normalized() => this with
    {
        FrameMs = Math.Clamp(FrameMs, 10, 50),
        SpeechThresholdDb = Math.Clamp(SpeechThresholdDb, -80, -5),
        StartFrames = Math.Clamp(StartFrames, 1, 20),
        PreRollMs = Math.Clamp(PreRollMs, 0, 2000),
        SilenceMs = Math.Clamp(SilenceMs, 200, 5000),
        TrailMs = Math.Clamp(TrailMs, 0, 1000),
        MinSpeechMs = Math.Clamp(MinSpeechMs, 0, 5000),
        MaxSegmentMs = Math.Clamp(MaxSegmentMs, 3000, 120000),
        SoftCutFraction = Math.Clamp(SoftCutFraction, 0.5, 1.0),
    };
}

/// <summary>A finalised chunk of speech audio (16 kHz mono float by default), held only in memory.</summary>
public sealed class AudioSegment
{
    public required long Id { get; init; }
    public required float[] Samples { get; init; }
    public required int SampleRate { get; init; }
    public required TimeSpan Start { get; init; }
    public required int VoicedMs { get; init; }

    /// <summary>This segment directly continues the previous one (previous was cut at the maximum duration).</summary>
    public bool ContinuesPrevious { get; init; }

    /// <summary>This segment was cut because of the maximum duration; speech probably continues in the next segment.</summary>
    public bool EndsAtForcedCut { get; init; }

    public TimeSpan Duration => TimeSpan.FromSeconds((double)Samples.Length / SampleRate);
    public TimeSpan End => Start + Duration;
}

public abstract record SegmenterEvent;
public sealed record SpeechStarted(TimeSpan At) : SegmenterEvent;
public sealed record SpeechEnded(TimeSpan At) : SegmenterEvent;
public sealed record SpeechAudio(float[] Samples) : SegmenterEvent;
public sealed record SegmentCompleted(AudioSegment Segment) : SegmenterEvent;
public sealed record SegmentDiscarded(TimeSpan Duration, string Reason) : SegmenterEvent;

/// <summary>
/// Local, network-free voice activity segmentation based on frame RMS energy with hysteresis.
/// Feed contiguous mono audio (silence gaps must be fed as zeros). Not thread-safe.
/// </summary>
public sealed class AudioSegmenter
{
    private readonly SegmenterOptions _o;
    private readonly int _frameSize;
    private readonly int _ringCapacity;
    private readonly Queue<float[]> _ring = new();
    private readonly List<float[]> _segment = new();
    private readonly float[] _partial;
    private int _partialCount;

    private long _framesProcessed;
    private long _segmentStartFrame;
    private long _nextId;
    private int _startRun;
    private int _voicedFrames;
    private int _silenceRun;
    private int _lastVoicedIndex;
    private bool _inSpeech;
    private bool _continuesPrevious;

    public AudioSegmenter(SegmenterOptions options)
    {
        _o = options.Normalized();
        _frameSize = _o.SampleRate * _o.FrameMs / 1000;
        _ringCapacity = _o.PreRollMs / _o.FrameMs + _o.StartFrames;
        _partial = new float[_frameSize];
    }

    public SegmenterOptions Options => _o;
    public bool InSpeech => _inSpeech;
    public TimeSpan Position => FramesToTime(_framesProcessed);

    /// <summary>Last frame level, useful for diagnostics/UI.</summary>
    public double LastFrameDb { get; private set; } = AudioLevel.SilenceFloorDb;

    public IReadOnlyList<SegmenterEvent> Process(ReadOnlySpan<float> samples)
    {
        var events = new List<SegmenterEvent>();
        int offset = 0;
        while (offset < samples.Length)
        {
            int take = Math.Min(_frameSize - _partialCount, samples.Length - offset);
            samples.Slice(offset, take).CopyTo(_partial.AsSpan(_partialCount));
            _partialCount += take;
            offset += take;
            if (_partialCount == _frameSize)
            {
                var frame = (float[])_partial.Clone();
                _partialCount = 0;
                ProcessFrame(frame, events);
            }
        }
        return events;
    }

    /// <summary>Feeds a duration of digital silence (used when the loopback device delivers no packets).</summary>
    public IReadOnlyList<SegmenterEvent> ProcessSilence(TimeSpan duration)
    {
        int count = (int)Math.Min(int.MaxValue, duration.TotalSeconds * _o.SampleRate);
        return count <= 0 ? Array.Empty<SegmenterEvent>() : Process(new float[count]);
    }

    /// <summary>Drops any in-progress speech without emitting it (Stop / Clear).</summary>
    public void Reset()
    {
        _ring.Clear();
        _segment.Clear();
        _partialCount = 0;
        _startRun = 0;
        _voicedFrames = 0;
        _silenceRun = 0;
        _inSpeech = false;
        _continuesPrevious = false;
    }

    private void ProcessFrame(float[] frame, List<SegmenterEvent> events)
    {
        _framesProcessed++;
        double db = AudioLevel.RmsDb(frame);
        LastFrameDb = db;
        bool isSpeech = db >= _o.SpeechThresholdDb;

        if (!_inSpeech)
        {
            _ring.Enqueue(frame);
            while (_ring.Count > _ringCapacity) _ring.Dequeue();
            _startRun = isSpeech ? _startRun + 1 : 0;
            if (_startRun >= _o.StartFrames)
            {
                _inSpeech = true;
                _continuesPrevious = false;
                _segment.Clear();
                _segment.AddRange(_ring);
                _ring.Clear();
                _segmentStartFrame = _framesProcessed - _segment.Count;
                _voicedFrames = _startRun;
                _silenceRun = 0;
                _lastVoicedIndex = _segment.Count - 1;
                events.Add(new SpeechStarted(FramesToTime(_segmentStartFrame)));
                if (_o.EmitSpeechAudio) events.Add(new SpeechAudio(Concat(_segment, _segment.Count)));
            }
            return;
        }

        _segment.Add(frame);
        if (_o.EmitSpeechAudio) events.Add(new SpeechAudio(frame));
        if (isSpeech)
        {
            _voicedFrames++;
            _silenceRun = 0;
            _lastVoicedIndex = _segment.Count - 1;
        }
        else
        {
            _silenceRun++;
        }

        int durationMs = _segment.Count * _o.FrameMs;
        if (_silenceRun * _o.FrameMs >= _o.SilenceMs)
        {
            FinishSegment(events, forced: false);
        }
        else if (durationMs >= _o.MaxSegmentMs ||
                 (durationMs >= _o.MaxSegmentMs * _o.SoftCutFraction && !isSpeech))
        {
            FinishSegment(events, forced: true);
        }
    }

    private void FinishSegment(List<SegmenterEvent> events, bool forced)
    {
        int keep = _segment.Count;
        if (!forced)
        {
            int trailFrames = _o.TrailMs / _o.FrameMs;
            keep = Math.Min(_segment.Count, _lastVoicedIndex + 1 + trailFrames);
        }

        var samples = Concat(_segment, keep);
        int voicedMs = _voicedFrames * _o.FrameMs;
        var start = FramesToTime(_segmentStartFrame);

        if (voicedMs < _o.MinSpeechMs && !(_continuesPrevious && voicedMs > 0))
        {
            events.Add(new SegmentDiscarded(TimeSpan.FromMilliseconds(keep * _o.FrameMs), "too little speech"));
        }
        else
        {
            events.Add(new SegmentCompleted(new AudioSegment
            {
                Id = Interlocked.Increment(ref _nextId),
                Samples = samples,
                SampleRate = _o.SampleRate,
                Start = start,
                VoicedMs = voicedMs,
                ContinuesPrevious = _continuesPrevious,
                EndsAtForcedCut = forced,
            }));
        }

        if (forced)
        {
            // Speech is still in progress: start a contiguous continuation segment without re-using audio.
            _segmentStartFrame = _framesProcessed;
            _segment.Clear();
            _voicedFrames = 0;
            _silenceRun = 0;
            _lastVoicedIndex = -1;
            _continuesPrevious = true;
            return;
        }

        // Frames after the kept trail become pre-roll candidates for the next utterance.
        _ring.Clear();
        for (int i = keep; i < _segment.Count; i++) _ring.Enqueue(_segment[i]);
        while (_ring.Count > _ringCapacity) _ring.Dequeue();
        _segment.Clear();
        _inSpeech = false;
        _startRun = 0;
        _continuesPrevious = false;
        events.Add(new SpeechEnded(FramesToTime(_framesProcessed)));
    }

    private TimeSpan FramesToTime(long frames) => TimeSpan.FromMilliseconds(frames * _o.FrameMs);

    private static float[] Concat(IReadOnlyList<float[]> frames, int count)
    {
        int total = 0;
        for (int i = 0; i < count; i++) total += frames[i].Length;
        var result = new float[total];
        int pos = 0;
        for (int i = 0; i < count; i++)
        {
            frames[i].CopyTo(result, pos);
            pos += frames[i].Length;
        }
        return result;
    }
}
