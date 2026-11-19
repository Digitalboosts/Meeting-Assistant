namespace MeetingAssistant.Core.Audio;

public enum SampleEncoding
{
    Pcm,
    IeeeFloat,
}

/// <summary>Describes the raw buffer format delivered by the capture device (the WASAPI mix format).</summary>
public readonly record struct CaptureFormat(int SampleRate, int Channels, int BitsPerSample, SampleEncoding Encoding)
{
    public int BlockAlign => Channels * (BitsPerSample / 8);

    public bool IsSupported =>
        SampleRate > 0 && Channels > 0 &&
        (Encoding == SampleEncoding.IeeeFloat ? BitsPerSample is 32 or 64 : BitsPerSample is 8 or 16 or 24 or 32);

    public override string ToString() => $"{SampleRate} Hz, {Channels} ch, {BitsPerSample}-bit {(Encoding == SampleEncoding.IeeeFloat ? "float" : "PCM")}";
}

/// <summary>Converts interleaved device audio into mono float samples in [-1, 1].</summary>
public static class SampleConverter
{
    /// <summary>Number of whole frames contained in <paramref name="byteCount"/> bytes.</summary>
    public static int FrameCount(int byteCount, CaptureFormat format) => byteCount / format.BlockAlign;

    /// <summary>
    /// Down-mixes interleaved samples to mono by averaging channels. Returns the number of mono samples written.
    /// Partial trailing frames are ignored.
    /// </summary>
    public static int ToMonoFloat(ReadOnlySpan<byte> buffer, CaptureFormat format, Span<float> destination)
    {
        if (!format.IsSupported)
            throw new NotSupportedException($"Unsupported capture format: {format}");

        int frames = Math.Min(FrameCount(buffer.Length, format), destination.Length);
        int bytesPerSample = format.BitsPerSample / 8;
        int channels = format.Channels;
        float scale = 1f / channels;

        for (int f = 0; f < frames; f++)
        {
            int frameOffset = f * format.BlockAlign;
            float sum = 0f;
            for (int c = 0; c < channels; c++)
            {
                var s = buffer.Slice(frameOffset + c * bytesPerSample, bytesPerSample);
                sum += ReadSample(s, format);
            }
            destination[f] = sum * scale;
        }
        return frames;
    }

    private static float ReadSample(ReadOnlySpan<byte> s, CaptureFormat format)
    {
        if (format.Encoding == SampleEncoding.IeeeFloat)
        {
            return format.BitsPerSample == 32
                ? BitConverter.ToSingle(s)
                : (float)BitConverter.ToDouble(s);
        }

        return format.BitsPerSample switch
        {
            8 => (s[0] - 128) / 128f,
            16 => BitConverter.ToInt16(s) / 32768f,
            24 => ((s[0] | (s[1] << 8) | (s[2] << 16)) << 8 >> 8) / 8388608f,
            32 => BitConverter.ToInt32(s) / 2147483648f,
            _ => 0f,
        };
    }

    /// <summary>Converts float samples to 16-bit little-endian PCM with clipping.</summary>
    public static byte[] ToPcm16Bytes(ReadOnlySpan<float> samples)
    {
        var bytes = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            short v = FloatToPcm16(samples[i]);
            bytes[2 * i] = (byte)(v & 0xFF);
            bytes[2 * i + 1] = (byte)((v >> 8) & 0xFF);
        }
        return bytes;
    }

    public static short FloatToPcm16(float sample)
    {
        if (float.IsNaN(sample)) return 0;
        float clamped = Math.Clamp(sample, -1f, 1f);
        return (short)Math.Round(clamped * (clamped < 0 ? 32768f : 32767f));
    }
}
