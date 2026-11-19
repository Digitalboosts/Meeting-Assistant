using System.Buffers.Binary;
using MeetingAssistant.Core.Audio;

namespace MeetingAssistant.Core.Tests;

public class AudioSegmenterTests
{
    private static readonly SegmenterOptions Defaults = new()
    {
        SpeechThresholdDb = -45, StartFrames = 3, PreRollMs = 400, SilenceMs = 800, TrailMs = 240, MinSpeechMs = 350, MaxSegmentMs = 20000,
    };

    private static List<SegmenterEvent> Run(AudioSegmenter seg, float[] audio, int chunk = 333)
    {
        var events = new List<SegmenterEvent>();
        for (int i = 0; i < audio.Length; i += chunk)
            events.AddRange(seg.Process(audio.AsSpan(i, Math.Min(chunk, audio.Length - i))));
        return events;
    }

    [Fact]
    public void PreRoll_preserves_the_start_of_speech()
    {
        var seg = new AudioSegmenter(Defaults);
        var audio = Signals.Concat(Signals.Silence(1.0), Signals.Tone(1.0), Signals.Silence(1.5));
        var completed = Run(seg, audio).OfType<SegmentCompleted>().Single().Segment;

        Assert.Equal(TimeSpan.FromMilliseconds(600), completed.Start); // 1000 ms onset - 400 ms pre-roll
        // 400 ms of pre-roll silence, then the speech onset with its very first samples intact.
        Assert.All(completed.Samples.Take(400 * 16), s => Assert.Equal(0f, s));
        Assert.Equal(audio.Skip(16000).Take(2000), completed.Samples.Skip(400 * 16).Take(2000));
        Assert.False(completed.ContinuesPrevious);
        Assert.False(completed.EndsAtForcedCut);
    }

    [Fact]
    public void Utterance_finalizes_after_silence_and_keeps_only_a_short_trail()
    {
        var seg = new AudioSegmenter(Defaults);
        var events = Run(seg, Signals.Concat(Signals.Silence(0.5), Signals.Tone(1.0), Signals.Silence(2.0)));
        var completed = events.OfType<SegmentCompleted>().Single().Segment;
        // pre-roll (400) + speech (1000) + trail (240)
        Assert.InRange(completed.Duration.TotalMilliseconds, 1620, 1660);
        Assert.Contains(events, e => e is SpeechEnded);
        Assert.False(seg.InSpeech);
    }

    [Fact]
    public void Utterance_is_not_finalized_before_the_silence_interval()
    {
        var seg = new AudioSegmenter(Defaults);
        var events = Run(seg, Signals.Concat(Signals.Tone(1.0), Signals.Silence(0.5), Signals.Tone(1.0), Signals.Silence(0.7)));
        Assert.Empty(events.OfType<SegmentCompleted>()); // 0.5 s and 0.7 s pauses < 0.8 s
        Assert.True(seg.InSpeech);
        events = Run(seg, Signals.Silence(0.2));
        Assert.Single(events.OfType<SegmentCompleted>());
    }

    [Fact]
    public void Silence_and_low_noise_are_never_emitted()
    {
        var seg = new AudioSegmenter(Defaults);
        var noise = Signals.Tone(30, amplitude: 0.003); // about -53 dBFS RMS, below the -45 dBFS threshold
        var events = Run(seg, Signals.Concat(Signals.Silence(10), noise));
        Assert.DoesNotContain(events, e => e is SegmentCompleted or SpeechStarted);
    }

    [Fact]
    public void Short_clicks_are_discarded_as_noise()
    {
        var seg = new AudioSegmenter(Defaults);
        var events = Run(seg, Signals.Concat(Signals.Silence(0.5), Signals.Tone(0.12), Signals.Silence(1.5)));
        Assert.Empty(events.OfType<SegmentCompleted>());
        Assert.Single(events.OfType<SegmentDiscarded>());
    }

    [Fact]
    public void Long_speech_is_split_into_contiguous_flagged_segments_without_losing_audio()
    {
        var seg = new AudioSegmenter(Defaults with { SoftCutFraction = 1.0 });
        var events = Run(seg, Signals.Concat(Signals.Silence(1), Signals.Tone(45), Signals.Silence(2)));
        var segments = events.OfType<SegmentCompleted>().Select(e => e.Segment).ToList();

        Assert.Equal(3, segments.Count);
        Assert.True(segments[0].EndsAtForcedCut);
        Assert.False(segments[0].ContinuesPrevious);
        Assert.True(segments[1].ContinuesPrevious);
        Assert.True(segments[1].EndsAtForcedCut);
        Assert.True(segments[2].ContinuesPrevious);
        Assert.False(segments[2].EndsAtForcedCut);
        Assert.All(segments, s => Assert.True(s.Duration <= TimeSpan.FromSeconds(20)));
        Assert.Equal(segments[0].End, segments[1].Start);
        Assert.Equal(segments[1].End, segments[2].Start);
        // All 45 s of speech + 0.4 s pre-roll + 0.24 s trail are present exactly once.
        Assert.Equal((int)((45 + 0.4 + 0.24) * 16000), segments.Sum(s => s.Samples.Length));
    }

    [Fact]
    public void Soft_cut_prefers_a_quiet_frame_near_the_limit()
    {
        var seg = new AudioSegmenter(Defaults with { SoftCutFraction = 0.8 });
        var audio = Signals.Concat(Signals.Tone(17), Signals.Silence(0.1), Signals.Tone(4), Signals.Silence(2));
        var segments = Run(seg, audio).OfType<SegmentCompleted>().Select(e => e.Segment).ToList();
        Assert.Equal(2, segments.Count);
        Assert.True(segments[0].EndsAtForcedCut);
        Assert.InRange(segments[0].Duration.TotalSeconds, 17.0, 17.1); // cut in the 100 ms dip, not at 20 s
        Assert.True(segments[1].ContinuesPrevious);
    }

    [Fact]
    public void ProcessSilence_finalizes_when_loopback_delivers_no_packets()
    {
        var seg = new AudioSegmenter(Defaults);
        Run(seg, Signals.Tone(1));
        var events = seg.ProcessSilence(TimeSpan.FromSeconds(1));
        Assert.Single(events.OfType<SegmentCompleted>());
    }

    [Fact]
    public void Reset_drops_in_progress_speech()
    {
        var seg = new AudioSegmenter(Defaults);
        Run(seg, Signals.Tone(1));
        Assert.True(seg.InSpeech);
        seg.Reset();
        var events = Run(seg, Signals.Silence(2));
        Assert.Empty(events.OfType<SegmentCompleted>());
    }

    [Fact]
    public void Live_mode_emits_gated_speech_audio_including_preroll()
    {
        var seg = new AudioSegmenter(Defaults with { EmitSpeechAudio = true });
        var events = Run(seg, Signals.Concat(Signals.Silence(1), Signals.Tone(1), Signals.Silence(1.5), Signals.Silence(5)));
        int streamed = events.OfType<SpeechAudio>().Sum(a => a.Samples.Length);
        // pre-roll + speech + silence until finalisation (800 ms); trailing silence afterwards is not streamed
        Assert.Equal((int)((0.4 + 1.0 + 0.8) * 16000), streamed);
        Assert.Single(events.OfType<SpeechEnded>());
    }
}

public class ResamplerTests
{
    private static int ZeroCrossings(float[] s, int skip)
    {
        int n = 0;
        for (int i = skip + 1; i < s.Length - skip; i++) if ((s[i - 1] < 0) != (s[i] < 0)) n++;
        return n;
    }

    [Fact]
    public void Downsamples_48k_to_16k_preserving_frequency_and_level()
    {
        var r = new StreamingResampler(48000, 16000);
        var input = Signals.Tone(1.0, 48000, 1000, 0.5);
        var output = new List<float>();
        for (int i = 0; i < input.Length; i += 480) output.AddRange(r.Process(input.AsSpan(i, Math.Min(480, input.Length - i))));

        Assert.InRange(output.Count, 15950, 16000);
        var steady = output.Skip(200).Take(15000).ToArray();
        double crossingsPerSecond = ZeroCrossings(steady, 0) / (steady.Length / 16000.0);
        Assert.InRange(crossingsPerSecond, 1990, 2010); // 1 kHz tone = 2000 zero crossings / s
        double rms = Math.Sqrt(steady.Average(x => (double)x * x));
        Assert.InRange(rms, 0.5 / Math.Sqrt(2) * 0.95, 0.5 / Math.Sqrt(2) * 1.05);
    }

    [Fact]
    public void Content_above_the_new_nyquist_is_attenuated_instead_of_aliasing()
    {
        var r = new StreamingResampler(48000, 16000);
        var output = r.Process(Signals.Tone(1.0, 48000, 12000, 0.5));
        var steady = output.Skip(200).Take(15000).ToArray();
        double rms = Math.Sqrt(steady.Average(x => (double)x * x));
        Assert.True(rms < 0.01, $"12 kHz tone leaked with RMS {rms}");
    }

    [Fact]
    public void Handles_44_1k_input_and_chunking_does_not_change_output()
    {
        var input = Signals.Tone(0.5, 44100, 440, 0.4);
        var whole = new StreamingResampler(44100, 16000).Process(input);
        var r2 = new StreamingResampler(44100, 16000);
        var chunked = new List<float>();
        for (int i = 0; i < input.Length; i += 137) chunked.AddRange(r2.Process(input.AsSpan(i, Math.Min(137, input.Length - i))));
        Assert.Equal(whole.Length, chunked.Count);
        for (int i = 0; i < whole.Length; i++) Assert.Equal(whole[i], chunked[i], 5);
        Assert.InRange(whole.Length, 7900, 8000);
    }

    [Fact]
    public void Same_rate_is_passthrough()
    {
        var input = Signals.Tone(0.1);
        Assert.Equal(input, new StreamingResampler(16000, 16000).Process(input));
    }
}

public class SampleConversionTests
{
    [Fact]
    public void Pcm16_stereo_is_downmixed_by_averaging()
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(0), 16384);   // L = 0.5
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(2), 0);       // R = 0
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(4), -32768);  // L = -1
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(6), -32768);  // R = -1
        var dest = new float[2];
        int n = SampleConverter.ToMonoFloat(bytes, new CaptureFormat(48000, 2, 16, SampleEncoding.Pcm), dest);
        Assert.Equal(2, n);
        Assert.Equal(0.25f, dest[0], 4);
        Assert.Equal(-1f, dest[1], 4);
    }

    [Fact]
    public void Float32_and_pcm24_are_decoded()
    {
        var f = new byte[8];
        BinaryPrimitives.WriteSingleLittleEndian(f.AsSpan(0), 0.75f);
        BinaryPrimitives.WriteSingleLittleEndian(f.AsSpan(4), -0.25f);
        var dest = new float[1];
        SampleConverter.ToMonoFloat(f, new CaptureFormat(48000, 2, 32, SampleEncoding.IeeeFloat), dest);
        Assert.Equal(0.25f, dest[0], 5);

        byte[] pcm24 = { 0x00, 0x00, 0xC0 }; // -0.5 * 2^23 = 0xC00000
        SampleConverter.ToMonoFloat(pcm24, new CaptureFormat(48000, 1, 24, SampleEncoding.Pcm), dest);
        Assert.Equal(-0.5f, dest[0], 5);
    }

    [Fact]
    public void Wav_header_describes_16k_mono_pcm16()
    {
        var wav = WavEncoder.EncodePcm16Mono(new float[] { 0f, 1f, -1f, 2f }, 16000);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal("WAVE", System.Text.Encoding.ASCII.GetString(wav, 8, 4));
        Assert.Equal(36 + 8, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(4)));
        Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(20)));      // PCM
        Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(22)));      // mono
        Assert.Equal(16000, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(24)));
        Assert.Equal(32000, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(28)));  // byte rate
        Assert.Equal(16, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(34)));
        Assert.Equal(8, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(40)));
        Assert.Equal(32767, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(46)));
        Assert.Equal(-32768, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(48)));
        Assert.Equal(32767, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(50)));  // clipped
    }
}
