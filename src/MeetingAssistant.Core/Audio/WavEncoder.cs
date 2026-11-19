using System.Buffers.Binary;

namespace MeetingAssistant.Core.Audio;

/// <summary>Builds in-memory RIFF/WAVE files (16-bit PCM, mono). Nothing is written to disk.</summary>
public static class WavEncoder
{
    public const int HeaderSize = 44;

    public static byte[] EncodePcm16Mono(ReadOnlySpan<float> samples, int sampleRate)
    {
        const short channels = 1;
        const short bitsPerSample = 16;
        int dataBytes = samples.Length * 2;
        var wav = new byte[HeaderSize + dataBytes];
        var span = wav.AsSpan();

        WriteAscii(span[0..4], "RIFF");
        BinaryPrimitives.WriteInt32LittleEndian(span[4..8], 36 + dataBytes);
        WriteAscii(span[8..12], "WAVE");
        WriteAscii(span[12..16], "fmt ");
        BinaryPrimitives.WriteInt32LittleEndian(span[16..20], 16);              // fmt chunk size
        BinaryPrimitives.WriteInt16LittleEndian(span[20..22], 1);               // PCM
        BinaryPrimitives.WriteInt16LittleEndian(span[22..24], channels);
        BinaryPrimitives.WriteInt32LittleEndian(span[24..28], sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(span[28..32], sampleRate * channels * bitsPerSample / 8);
        BinaryPrimitives.WriteInt16LittleEndian(span[32..34], (short)(channels * bitsPerSample / 8));
        BinaryPrimitives.WriteInt16LittleEndian(span[34..36], bitsPerSample);
        WriteAscii(span[36..40], "data");
        BinaryPrimitives.WriteInt32LittleEndian(span[40..44], dataBytes);

        for (int i = 0; i < samples.Length; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(span.Slice(HeaderSize + 2 * i, 2), SampleConverter.FloatToPcm16(samples[i]));
        }
        return wav;
    }

    private static void WriteAscii(Span<byte> dest, string text)
    {
        for (int i = 0; i < text.Length; i++) dest[i] = (byte)text[i];
    }
}

public static class AudioLevel
{
    public const double SilenceFloorDb = -90;

    public static double RmsDb(ReadOnlySpan<float> samples)
    {
        if (samples.IsEmpty) return SilenceFloorDb;
        double sum = 0;
        foreach (var s in samples) sum += (double)s * s;
        return ToDb(Math.Sqrt(sum / samples.Length));
    }

    public static double PeakDb(ReadOnlySpan<float> samples)
    {
        float peak = 0;
        foreach (var s in samples) peak = Math.Max(peak, Math.Abs(s));
        return ToDb(peak);
    }

    public static double ToDb(double linear) => linear <= 1e-9 ? SilenceFloorDb : Math.Max(SilenceFloorDb, 20 * Math.Log10(linear));
}
