using Avalonia;
using MeetingAssistant.Desktop.Audio;

namespace MeetingAssistant.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Contains("--selftest-audio"))
        {
            Environment.Exit(AudioSelfTest.Run());
            return;
        }
        if (args.Contains("--selftest-sharing"))
        {
            Environment.Exit(Platform.SharingSelfTest.Run());
            return;
        }
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
}
