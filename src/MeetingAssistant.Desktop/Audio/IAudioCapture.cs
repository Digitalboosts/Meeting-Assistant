namespace MeetingAssistant.Desktop.Audio;

/// <summary>Captures the audio the meeting plays on the user's speakers/headphones.</summary>
public interface IAudioCapture : IDisposable
{
    /// <summary>Native capture sample rate. Valid once Start() has been called.</summary>
    int SampleRate { get; }

    /// <summary>Raised with mono float samples (range -1..1) at <see cref="SampleRate"/>.</summary>
    event Action<float[]>? Samples;

    event Action<Exception>? Error;

    void Start();
    void Stop();
}
