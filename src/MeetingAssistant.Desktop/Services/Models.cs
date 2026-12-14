using System.Text.Json.Serialization;

namespace MeetingAssistant.Desktop.Services;

// Mirrors the config the dashboard stores and the backend returns.
public sealed class MeetingConfig
{
    [JsonPropertyName("transcribeModel")] public string TranscribeModel { get; set; } = "gemini-3.5-flash-lite";
    [JsonPropertyName("answerModel")] public string AnswerModel { get; set; } = "gemini-3.5-flash-lite";
    [JsonPropertyName("spokenLangHint")] public string SpokenLangHint { get; set; } = "auto";
    [JsonPropertyName("answerLanguage")] public string AnswerLanguage { get; set; } = "en";
    [JsonPropertyName("answerLength")] public string AnswerLength { get; set; } = "short";
    [JsonPropertyName("autoAnswer")] public bool AutoAnswer { get; set; }
}

public sealed class DeviceLoginResponse
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("token")] public string? Token { get; set; }
    [JsonPropertyName("plan")] public string Plan { get; set; } = "FREE";
    [JsonPropertyName("config")] public MeetingConfig Config { get; set; } = new();
    [JsonPropertyName("user")] public UserInfo? User { get; set; }
    [JsonPropertyName("error")] public string? Error { get; set; }
}

public sealed class UserInfo
{
    [JsonPropertyName("email")] public string Email { get; set; } = "";
    [JsonPropertyName("name")] public string? Name { get; set; }
}

public sealed class ConfigResponse
{
    [JsonPropertyName("plan")] public string Plan { get; set; } = "FREE";
    [JsonPropertyName("config")] public MeetingConfig Config { get; set; } = new();
    [JsonPropertyName("error")] public string? Error { get; set; }
}

public sealed class TranscribeResponse
{
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("error")] public string? Error { get; set; }
}
