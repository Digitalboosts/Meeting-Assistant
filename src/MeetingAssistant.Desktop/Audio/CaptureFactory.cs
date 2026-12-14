namespace MeetingAssistant.Desktop.Audio;

public static class CaptureFactory
{
    public static bool LiveListeningSupported =>
        OperatingSystem.IsMacOS()
#if WINDOWS
        || OperatingSystem.IsWindows()
#endif
        ;

    public static IAudioCapture Create()
    {
        if (OperatingSystem.IsMacOS()) return new MacAudioCapture();
#if WINDOWS
        if (OperatingSystem.IsWindows()) return new WindowsLoopbackCapture();
#endif
        return new UnsupportedCapture();
    }
}
