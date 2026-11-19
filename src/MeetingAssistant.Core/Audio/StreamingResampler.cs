namespace MeetingAssistant.Core.Audio;

/// <summary>
/// Streaming mono resampler using a Blackman-windowed sinc low-pass kernel (table-driven).
/// When downsampling (e.g. 48 kHz to 16 kHz) the cutoff is placed below the output Nyquist frequency
/// so that content above 8 kHz does not alias into the speech band.
/// Not thread-safe: feed it from a single processing thread.
/// </summary>
public sealed class StreamingResampler
{
    private const int TableOversampling = 512;

    private readonly int _inputRate;
    private readonly int _outputRate;
    private readonly double _step;         // input samples advanced per output sample
    private readonly int _halfWidth;       // kernel half-width in input samples
    private readonly float[] _kernel;      // kernel sampled at 1/TableOversampling input-sample spacing, offsets [0, halfWidth]
    private readonly bool _passthrough;

    // History of input samples. _buffer[0] corresponds to absolute input index _bufferStart.
    private float[] _buffer = new float[8192];
    private int _bufferCount;
    private long _bufferStart;
    private long _inputCount;
    private double _nextOutputPosition;    // absolute input position of the next output sample

    public StreamingResampler(int inputRate, int outputRate, int zeroCrossings = 16)
    {
        if (inputRate <= 0) throw new ArgumentOutOfRangeException(nameof(inputRate));
        if (outputRate <= 0) throw new ArgumentOutOfRangeException(nameof(outputRate));
        _inputRate = inputRate;
        _outputRate = outputRate;
        _passthrough = inputRate == outputRate;
        _step = (double)inputRate / outputRate;

        // Normalised cutoff in cycles per input sample (0.5 == input Nyquist). Leave ~8% transition band.
        double cutoff = 0.5 * Math.Min(1.0, (double)outputRate / inputRate) * 0.92;
        _halfWidth = (int)Math.Ceiling(zeroCrossings / (2.0 * cutoff));
        _kernel = new float[_halfWidth * TableOversampling + 2];
        for (int i = 0; i < _kernel.Length; i++)
        {
            double x = (double)i / TableOversampling; // distance in input samples
            if (x > _halfWidth) { _kernel[i] = 0; continue; }
            double arg = 2.0 * cutoff * x;
            double sinc = x == 0 ? 1.0 : Math.Sin(Math.PI * arg) / (Math.PI * arg);
            double n = 0.5 + x / (2.0 * _halfWidth); // Blackman window, centred at x = 0
            double window = 0.42 - 0.5 * Math.Cos(2 * Math.PI * n) + 0.08 * Math.Cos(4 * Math.PI * n);
            _kernel[i] = (float)(2.0 * cutoff * sinc * window);
        }
    }

    public int InputRate => _inputRate;
    public int OutputRate => _outputRate;

    /// <summary>Resamples a block of input. Output may be slightly delayed (kernel latency) relative to input.</summary>
    public float[] Process(ReadOnlySpan<float> input)
    {
        if (_passthrough) return input.ToArray();
        Append(input);

        var output = new List<float>((int)(input.Length / _step) + 4);
        while (true)
        {
            long center = (long)Math.Floor(_nextOutputPosition);
            if (center + _halfWidth >= _inputCount) break; // wait for more input

            double frac = _nextOutputPosition - center;
            double acc = 0;
            long first = center - _halfWidth + 1;
            long last = center + _halfWidth;
            for (long k = first; k <= last; k++)
            {
                if (k < 0) continue;
                double distance = Math.Abs(k - _nextOutputPosition);
                acc += Sample(k) * KernelAt(distance);
            }
            output.Add((float)acc);
            _nextOutputPosition += _step;
        }

        Trim();
        return output.ToArray();
    }

    /// <summary>Discards all buffered state (used when capture restarts or a session is cleared).</summary>
    public void Reset()
    {
        _bufferCount = 0;
        _bufferStart = 0;
        _inputCount = 0;
        _nextOutputPosition = 0;
    }

    private float KernelAt(double distance)
    {
        double pos = distance * TableOversampling;
        int i = (int)pos;
        if (i >= _kernel.Length - 1) return 0f;
        double t = pos - i;
        return (float)(_kernel[i] + (_kernel[i + 1] - _kernel[i]) * t);
    }

    private float Sample(long absoluteIndex)
    {
        long rel = absoluteIndex - _bufferStart;
        return rel >= 0 && rel < _bufferCount ? _buffer[rel] : 0f;
    }

    private void Append(ReadOnlySpan<float> input)
    {
        if (_bufferCount + input.Length > _buffer.Length)
        {
            Array.Resize(ref _buffer, Math.Max(_buffer.Length * 2, _bufferCount + input.Length));
        }
        input.CopyTo(_buffer.AsSpan(_bufferCount));
        _bufferCount += input.Length;
        _inputCount += input.Length;
    }

    private void Trim()
    {
        // Keep everything that a future output sample could still reference.
        long keepFrom = (long)Math.Floor(_nextOutputPosition) - _halfWidth;
        long drop = keepFrom - _bufferStart;
        if (drop <= 0) return;
        drop = Math.Min(drop, _bufferCount);
        Array.Copy(_buffer, drop, _buffer, 0, _bufferCount - drop);
        _bufferCount -= (int)drop;
        _bufferStart += drop;
    }
}
