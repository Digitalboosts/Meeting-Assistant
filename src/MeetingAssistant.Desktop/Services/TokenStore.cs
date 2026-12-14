using System.Text.Json;

namespace MeetingAssistant.Desktop.Services;

/// <summary>Persists the device token between runs so the user signs in once.</summary>
public sealed class TokenStore
{
    private readonly string _path;

    public TokenStore()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "MeetingAssistant");
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "session.json");
    }

    public sealed record Saved(string Token, string Email);

    public Saved? Load()
    {
        try
        {
            if (!File.Exists(_path)) return null;
            return JsonSerializer.Deserialize<Saved>(File.ReadAllText(_path));
        }
        catch { return null; }
    }

    public void Save(string token, string email)
    {
        try { File.WriteAllText(_path, JsonSerializer.Serialize(new Saved(token, email))); }
        catch { /* best effort */ }
    }

    public void Clear()
    {
        try { if (File.Exists(_path)) File.Delete(_path); }
        catch { /* best effort */ }
    }
}
