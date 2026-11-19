using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MeetingAssistant.Core.Profile;

/// <summary>Encrypts data for the current Windows user (DPAPI on Windows). Implementations must not log plaintext.</summary>
public interface IDataProtector
{
    byte[] Protect(byte[] plaintext);
    /// <exception cref="CryptographicException">The data cannot be decrypted for this user/machine or was tampered with.</exception>
    byte[] Unprotect(byte[] protectedData);
}

public sealed class ProfileStoreException : Exception
{
    public ProfileStoreException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>
/// Optional "Remember on this Windows account" storage for the applied profile. The file holds only a format marker and the
/// protected (encrypted) blob — never plaintext. Writes are atomic; plaintext buffers are zeroed after use.
/// Derived caches are never persisted; they are rebuilt from the text.
/// </summary>
public sealed class ProfileStore
{
    private static readonly byte[] Magic = "MAPROFILE1\n"u8.ToArray();
    private readonly IDataProtector _protector;

    public ProfileStore(string filePath, IDataProtector protector)
    {
        FilePath = filePath;
        _protector = protector;
    }

    public string FilePath { get; }
    public bool Exists => File.Exists(FilePath);

    public void Save(PersistedProfile profile)
    {
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(profile);
        byte[] protectedBytes;
        try
        {
            protectedBytes = _protector.Protect(plain);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }

        var dir = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = FilePath + ".tmp";
        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            fs.Write(Magic);
            fs.Write(protectedBytes);
        }
        File.Move(tmp, FilePath, overwrite: true);
    }

    /// <summary>Returns null when nothing is saved.</summary>
    public PersistedProfile? Load()
    {
        if (!File.Exists(FilePath)) return null;
        byte[] data = File.ReadAllBytes(FilePath);
        if (data.Length < Magic.Length || !data.AsSpan(0, Magic.Length).SequenceEqual(Magic))
            throw new ProfileStoreException("The saved profile file is not in the expected format.");

        byte[] plain;
        try
        {
            plain = _protector.Unprotect(data[Magic.Length..]);
        }
        catch (CryptographicException ex)
        {
            throw new ProfileStoreException("The saved profile could not be decrypted. It may belong to another Windows account or computer, or it was modified.", ex);
        }

        try
        {
            return JsonSerializer.Deserialize<PersistedProfile>(plain) ?? throw new ProfileStoreException("The saved profile is empty.");
        }
        catch (JsonException ex)
        {
            throw new ProfileStoreException("The saved profile is damaged.", ex);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    /// <summary>Deletes the saved profile (and any leftover temp file). Returns true if something was deleted.</summary>
    public bool Delete()
    {
        bool deleted = false;
        foreach (var path in new[] { FilePath, FilePath + ".tmp" })
        {
            if (!File.Exists(path)) continue;
            // Overwrite before deleting so the encrypted bytes do not linger in the same clusters (best effort).
            try
            {
                long len = new FileInfo(path).Length;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None))
                    fs.Write(new byte[Math.Min(len, 16 * 1024 * 1024)]);
            }
            catch (IOException) { }
            File.Delete(path);
            deleted = true;
        }
        return deleted;
    }
}
