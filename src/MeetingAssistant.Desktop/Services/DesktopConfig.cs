namespace MeetingAssistant.Desktop.Services;

/// <summary>App-wide constants. Point BackendUrl at your deployed web app.</summary>
public static class DesktopConfig
{
    public static string BackendUrl =>
        Environment.GetEnvironmentVariable("MEETING_ASSISTANT_BACKEND")?.TrimEnd('/')
        ?? "http://localhost:3000";
}
