namespace MeetingAssistant.Desktop.Audio;

/// <summary>
/// Placeholder for platforms where system-audio loopback isn't wired up yet (macOS/Linux).
///
/// macOS has no built-in loopback: route system output to a virtual device such as
/// BlackHole (or use ScreenCaptureKit audio on macOS 13+) and capture that as an input.
/// Until that's implemented, live listening is unavailable here — but typed "Ask anything"
/// questions in the popup still work, because those don't need capture.
/// </summary>
public sealed class UnsupportedCapture : IAudioCapture
{
    public int SampleRate => 48000;

    // Never raised here (no capture on this platform yet); required by the interface.
#pragma warning disable CS0067
    public event Action<float[]>? Samples;
#pragma warning restore CS0067
    public event Action<Exception>? Error;

    public void Start() =>
        Error?.Invoke(new PlatformNotSupportedException(
            "Live listening isn't available on this platform yet. Install BlackHole, set it as your " +
            "output + the meeting's speaker, or use the 'Ask anything' box to type questions."));

    public void Stop() { }
    public void Dispose() { }
}
