#if WINDOWS
using MeetingAssistant.Core.Audio;
using NAudio.Wave;

namespace MeetingAssistant.Desktop.Audio;

/// <summary>
/// Windows WASAPI loopback capture of the default render device. Works with headphones;
/// never opens the microphone. Converts to mono float for the Core pipeline.
/// </summary>
public sealed class WindowsLoopbackCapture : IAudioCapture
{
    private WasapiLoopbackCapture? _capture;
    private CaptureFormat _format;

    public int SampleRate { get; private set; }
    public event Action<float[]>? Samples;
    public event Action<Exception>? Error;

    public void Start()
    {
        _capture = new WasapiLoopbackCapture(); // default playback device
        var wf = _capture.WaveFormat;
        SampleRate = wf.SampleRate;
        var encoding = wf.Encoding == WaveFormatEncoding.IeeeFloat
            ? SampleEncoding.IeeeFloat
            : SampleEncoding.Pcm;
        _format = new CaptureFormat(wf.SampleRate, wf.Channels, wf.BitsPerSample, encoding);

        _capture.DataAvailable += OnData;
        _capture.RecordingStopped += (_, e) => { if (e.Exception is not null) Error?.Invoke(e.Exception); };
        _capture.StartRecording();
    }

    private void OnData(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded <= 0) return;
        try
        {
            var span = e.Buffer.AsSpan(0, e.BytesRecorded);
            int frames = SampleConverter.FrameCount(e.BytesRecorded, _format);
            if (frames <= 0) return;
            var mono = new float[frames];
            SampleConverter.ToMonoFloat(span, _format, mono);
            Samples?.Invoke(mono);
        }
        catch (Exception ex) { Error?.Invoke(ex); }
    }

    public void Stop()
    {
        try { _capture?.StopRecording(); } catch { /* ignore */ }
    }

    public void Dispose()
    {
        try
        {
            if (_capture is not null)
            {
                _capture.DataAvailable -= OnData;
                _capture.Dispose();
            }
        }
        catch { /* ignore */ }
        _capture = null;
    }
}

#endif
