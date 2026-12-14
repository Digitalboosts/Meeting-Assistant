namespace MeetingAssistant.Desktop.Audio;

/// <summary>
/// Headless check that audio capture interop works and the OS is delivering samples.
/// Run: dotnet run --project src/MeetingAssistant.Desktop -f net10.0 -- --selftest-audio
/// </summary>
public static class AudioSelfTest
{
    public static int Run()
    {
        Console.WriteLine($"Live listening supported here: {CaptureFactory.LiveListeningSupported}");
        var capture = CaptureFactory.Create();
        Console.WriteLine($"Capture impl: {capture.GetType().Name}, rate={capture.SampleRate}");

        long frames = 0;
        float peak = 0;
        capture.Samples += s =>
        {
            frames += s.Length;
            foreach (var v in s) { var a = Math.Abs(v); if (a > peak) peak = a; }
        };
        capture.Error += e => Console.WriteLine($"ERROR: {e.Message}");

        Console.WriteLine("Capturing for 1.5s… (play some audio into the selected input)");
        capture.Start();
        Thread.Sleep(1500);
        capture.Stop();
        capture.Dispose();

        Console.WriteLine($"Frames received: {frames}, peak amplitude: {peak:F4}");
        if (frames == 0)
        {
            Console.WriteLine("No samples — check microphone permission and that an input device is selected.");
            return 2;
        }
        Console.WriteLine("OK: capture interop works and samples are flowing.");
        return 0;
    }
}
