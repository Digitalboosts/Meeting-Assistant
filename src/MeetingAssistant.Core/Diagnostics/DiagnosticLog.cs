using MeetingAssistant.Core.Security;

namespace MeetingAssistant.Core.Diagnostics;

/// <summary>
/// Operational log. Callers must pass only metadata (event names, error kinds, durations, counts) —
/// never transcripts, answers, background text, audio or keys. Every line is additionally redacted.
/// </summary>
public interface IDiagnosticLog
{
    void Info(string message);
    void Warn(string message);
    void Error(string message, Exception? ex = null);
}

public sealed class NullDiagnosticLog : IDiagnosticLog
{
    public static readonly NullDiagnosticLog Instance = new();
    public void Info(string message) { }
    public void Warn(string message) { }
    public void Error(string message, Exception? ex = null) { }
}

/// <summary>Writes redacted metadata lines to a daily file, keeping only the most recent files.</summary>
public sealed class FileDiagnosticLog : IDiagnosticLog
{
    private readonly string _directory;
    private readonly object _gate = new();
    private readonly int _keepFiles;

    public FileDiagnosticLog(string directory, int keepFiles = 5)
    {
        _directory = directory;
        _keepFiles = keepFiles;
        try
        {
            Directory.CreateDirectory(directory);
            Prune();
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public string LogDirectory => _directory;

    public void Info(string message) => Write("INFO", message, null);
    public void Warn(string message) => Write("WARN", message, null);
    public void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

    private void Write(string level, string message, Exception? ex)
    {
        // Exception messages from Gemini are already sanitized; only the exception type and HResult are logged
        // for other exceptions to avoid echoing request content that some libraries put in messages.
        string exPart = ex switch
        {
            null => "",
            Gemini.GeminiException ge => $" | {ge.LogSummary}",
            _ => $" | {ex.GetType().Name} hr=0x{ex.HResult:X8}",
        };
        string line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} [{level}] {Redactor.Redact(message)}{exPart}{Environment.NewLine}";
        lock (_gate)
        {
            try
            {
                File.AppendAllText(Path.Combine(_directory, $"meeting-assistant-{DateTime.Now:yyyyMMdd}.log"), line);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private void Prune()
    {
        var files = new DirectoryInfo(_directory).GetFiles("meeting-assistant-*.log")
            .OrderByDescending(f => f.Name).Skip(_keepFiles);
        foreach (var f in files)
        {
            try { f.Delete(); } catch (IOException) { }
        }
    }
}
