using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace MeetingAssistant.Desktop.Services;

/// <summary>Talks to the hosted backend. The Gemini key never reaches this client.</summary>
public sealed class BackendClient
{
    private readonly HttpClient _http;

    public BackendClient(string baseUrl)
    {
        _http = new HttpClient { BaseAddress = new Uri(baseUrl), Timeout = TimeSpan.FromSeconds(60) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("MeetingAssistant-Desktop/1.0");
    }

    public async Task<DeviceLoginResponse> LoginAsync(string email, string password, string label, CancellationToken ct = default)
    {
        var res = await _http.PostAsJsonAsync("/api/device/login", new { email, password, label }, ct);
        var body = await res.Content.ReadFromJsonAsync<DeviceLoginResponse>(cancellationToken: ct)
                   ?? new DeviceLoginResponse { Error = "Empty response." };
        if (!res.IsSuccessStatusCode && body.Error is null) body.Error = $"Sign-in failed ({(int)res.StatusCode}).";
        return body;
    }

    public async Task<ConfigResponse?> GetConfigAsync(string token, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "/api/v1/config");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var res = await _http.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode) return null;
        return await res.Content.ReadFromJsonAsync<ConfigResponse>(cancellationToken: ct);
    }

    /// <summary>Transcribe one WAV clip. Returns (text, errorMessage).</summary>
    public async Task<(string? text, string? error)> TranscribeAsync(
        string token, byte[] wav, double seconds, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/transcribe");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Content = JsonContent.Create(new { wavBase64 = Convert.ToBase64String(wav), seconds });
        var res = await _http.SendAsync(req, ct);
        var body = await res.Content.ReadFromJsonAsync<TranscribeResponse>(cancellationToken: ct);
        if (!res.IsSuccessStatusCode) return (null, body?.Error ?? $"Transcription failed ({(int)res.StatusCode}).");
        return (body?.Text ?? "", null);
    }

    /// <summary>Stream an answer. Calls onDelta for each chunk. Returns error message or null.</summary>
    public async Task<string?> AnswerAsync(
        string token, string question, Action<string> onDelta, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/answer");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Content = new StringContent(JsonSerializer.Serialize(new { question }), Encoding.UTF8, "application/json");

        using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!res.IsSuccessStatusCode)
        {
            try
            {
                var err = await res.Content.ReadFromJsonAsync<TranscribeResponse>(cancellationToken: ct);
                return err?.Error ?? $"Answer failed ({(int)res.StatusCode}).";
            }
            catch { return $"Answer failed ({(int)res.StatusCode})."; }
        }

        await using var stream = await res.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        string? line;
        while ((line = await reader.ReadLineAsync(ct)) is not null)
        {
            line = line.Trim();
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
            var json = line[5..].Trim();
            if (json.Length == 0) continue;
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (root.TryGetProperty("delta", out var d) && d.ValueKind == JsonValueKind.String)
                    onDelta(d.GetString() ?? "");
                if (root.TryGetProperty("done", out var done) && done.ValueKind == JsonValueKind.True)
                    break;
            }
            catch { /* ignore keep-alive / partial lines */ }
        }
        return null;
    }
}
