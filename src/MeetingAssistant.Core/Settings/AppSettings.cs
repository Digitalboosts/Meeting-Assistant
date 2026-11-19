using System.Text.Json;
using System.Text.Json.Serialization;
using MeetingAssistant.Core.Audio;
using MeetingAssistant.Core.Gemini;

namespace MeetingAssistant.Core.Settings;

public enum AnswerTriggerMode { Manual, Automatic }
public enum TranscriptionMode { Utterance, Live }
public enum TranscriptionEngine { DedicatedTranscribeModel, GeneralAudioModel }
public enum LanguageHint { AutoDetect, EnglishAndHindi, English, Hindi }
public enum AnswerLanguage { English, Hindi, Hinglish }
public enum AnswerLength { Short, Detailed }

/// <summary>
/// Non-secret user preferences persisted as JSON under %LOCALAPPDATA%. The API key is never stored here.
/// </summary>
public sealed record AppSettings
{
    public int SchemaVersion { get; init; } = 1;

    // Audio
    /// <summary>Stable WASAPI endpoint ID of the playback device. Null means "follow the Windows default playback device".</summary>
    public string? PlaybackDeviceId { get; init; }
    public string? PlaybackDeviceName { get; init; }

    // Modes
    public AnswerTriggerMode TriggerMode { get; init; } = AnswerTriggerMode.Manual;
    public TranscriptionMode TranscriptionMode { get; init; } = TranscriptionMode.Utterance;
    public TranscriptionEngine TranscriptionEngine { get; init; } = TranscriptionEngine.DedicatedTranscribeModel;

    // Models
    public string TranscriptionModel { get; init; } = ModelCatalog.DefaultTranscriptionModel;
    public string GeneralAudioModel { get; init; } = ModelCatalog.DefaultGeneralAudioModel;
    public string LiveTranscriptionModel { get; init; } = ModelCatalog.DefaultLiveModel;
    public string AnswerModel { get; init; } = ModelCatalog.DefaultAnswerModel;
    /// <summary>Empty = model default. Otherwise "minimal", "low", "medium" or "high" (support varies per model).</summary>
    public string AnswerThinkingLevel { get; init; } = "";

    // Transcription
    public LanguageHint LanguageHint { get; init; } = LanguageHint.AutoDetect;
    public bool SmartTranscription { get; init; }

    // Answers
    public AnswerLanguage AnswerLanguage { get; init; } = AnswerLanguage.English;
    public AnswerLength AnswerLength { get; init; } = AnswerLength.Short;
    /// <summary>Legacy (v1.0) plain-text background. Migrated once into the encrypted profile's Additional Background, then cleared.</summary>
    public bool RememberBackground { get; init; } = true;
    /// <summary>Legacy (v1.0) plain-text background. Kept only so it can be migrated; new text is never stored here.</summary>
    public string Background { get; init; } = "";

    /// <summary>"Remember on this Windows account": persist the applied profile encrypted with user-scoped DPAPI.</summary>
    public bool RememberProfile { get; init; }

    // Segmentation
    public double SpeechThresholdDb { get; init; } = -45;
    public int SilenceMs { get; init; } = 800;
    public int PreRollMs { get; init; } = 400;
    public int MinSpeechMs { get; init; } = 350;
    public int MaxSegmentSeconds { get; init; } = 20;
    public int QuestionSettleMs { get; init; } = 1500;
    public int MaxPendingSegments { get; init; } = 4;

    // UI
    public double AnswerFontSize { get; init; } = 16;
    public double TranscriptFontSize { get; init; } = 14;
    public bool AnswerWindowTopmost { get; init; }
    public double? AnswerWindowLeft { get; init; }
    public double? AnswerWindowTop { get; init; }
    public double? AnswerWindowWidth { get; init; }
    public double? AnswerWindowHeight { get; init; }
    public double? PopupLeft { get; init; }
    public double? PopupTop { get; init; }
    public double? PopupWidth { get; init; }
    public double? PopupHeight { get; init; }
    public bool FirstRunAcknowledged { get; init; }

    public SegmenterOptions ToSegmenterOptions(bool emitSpeechAudio = false) => new SegmenterOptions
    {
        SpeechThresholdDb = SpeechThresholdDb,
        SilenceMs = SilenceMs,
        PreRollMs = PreRollMs,
        MinSpeechMs = MinSpeechMs,
        MaxSegmentMs = MaxSegmentSeconds * 1000,
        EmitSpeechAudio = emitSpeechAudio,
    }.Normalized();

    public IReadOnlyList<string> LanguageCodes => LanguageHint switch
    {
        LanguageHint.EnglishAndHindi => new[] { "en-IN", "hi-IN" },
        LanguageHint.English => new[] { "en-US" },
        LanguageHint.Hindi => new[] { "hi-IN" },
        _ => Array.Empty<string>(),
    };

    /// <summary>Returns a copy with out-of-range values corrected (protects against hand-edited files).</summary>
    public AppSettings Sanitized() => this with
    {
        SpeechThresholdDb = Math.Clamp(SpeechThresholdDb, -80, -5),
        SilenceMs = Math.Clamp(SilenceMs, 200, 5000),
        PreRollMs = Math.Clamp(PreRollMs, 0, 2000),
        MinSpeechMs = Math.Clamp(MinSpeechMs, 0, 5000),
        MaxSegmentSeconds = Math.Clamp(MaxSegmentSeconds, 3, 120),
        QuestionSettleMs = Math.Clamp(QuestionSettleMs, 300, 10000),
        MaxPendingSegments = Math.Clamp(MaxPendingSegments, 1, 20),
        AnswerFontSize = Math.Clamp(AnswerFontSize, 10, 40),
        TranscriptFontSize = Math.Clamp(TranscriptFontSize, 10, 32),
        TranscriptionModel = string.IsNullOrWhiteSpace(TranscriptionModel) ? ModelCatalog.DefaultTranscriptionModel : TranscriptionModel.Trim(),
        GeneralAudioModel = string.IsNullOrWhiteSpace(GeneralAudioModel) ? ModelCatalog.DefaultGeneralAudioModel : GeneralAudioModel.Trim(),
        LiveTranscriptionModel = string.IsNullOrWhiteSpace(LiveTranscriptionModel) ? ModelCatalog.DefaultLiveModel : LiveTranscriptionModel.Trim(),
        AnswerModel = string.IsNullOrWhiteSpace(AnswerModel) ? ModelCatalog.DefaultAnswerModel : AnswerModel.Trim(),
        AnswerThinkingLevel = AnswerThinkingLevel is "" or "minimal" or "low" or "medium" or "high" ? AnswerThinkingLevel : "",
        Background = Background ?? "",
    };
}

public interface ISettingsService
{
    AppSettings Current { get; }
    string SettingsFilePath { get; }
    void Save(AppSettings settings);
    /// <summary>Deletes the settings file and returns to defaults.</summary>
    void DeleteAll();
}

/// <summary>Stores <see cref="AppSettings"/> as JSON. Writes are atomic (temp file + move).</summary>
public sealed class SettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly object _gate = new();
    private AppSettings _current;

    public SettingsService(string settingsFilePath)
    {
        SettingsFilePath = settingsFilePath;
        _current = Load(settingsFilePath);
    }

    public string SettingsFilePath { get; }

    public AppSettings Current
    {
        get { lock (_gate) return _current; }
    }

    public void Save(AppSettings settings)
    {
        var clean = settings.Sanitized();
        var toWrite = clean.RememberBackground ? clean : clean with { Background = "" };
        lock (_gate)
        {
            _current = clean;
            var dir = Path.GetDirectoryName(SettingsFilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = SettingsFilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(toWrite, Options));
            File.Move(tmp, SettingsFilePath, overwrite: true);
        }
    }

    public void DeleteAll()
    {
        lock (_gate)
        {
            if (File.Exists(SettingsFilePath)) File.Delete(SettingsFilePath);
            _current = new AppSettings();
        }
    }

    public static AppSettings Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new AppSettings();
            var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options);
            return (loaded ?? new AppSettings()).Sanitized();
        }
        catch (Exception ex) when (ex is JsonException or IOException or NotSupportedException)
        {
            // Keep the unreadable file for inspection and fall back to defaults.
            try { File.Copy(path, path + ".corrupt", overwrite: true); } catch (IOException) { }
            return new AppSettings();
        }
    }
}
