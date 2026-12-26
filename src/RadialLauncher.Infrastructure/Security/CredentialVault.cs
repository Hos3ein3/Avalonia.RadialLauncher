using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Security;

/// <summary>
/// Stores logins for launchers. Passwords are encrypted with AES-GCM; the key is kept by the operating system when possible:
/// Windows data protection (your account), the macOS Keychain, or the Linux Secret Service (secret-tool). Without those, a key file
/// that only your user can read is used. The vault lives in its own file, never in menu.json, so exporting menus never carries passwords.
/// </summary>
public sealed class CredentialVault
{
    private sealed class Stored
    {
        public bool Enabled { get; set; } = true;
        public List<StoredEntry> Entries { get; set; } = new();
    }

    private sealed class StoredEntry
    {
        public CredentialEntry Entry { get; set; } = new();
        public string? PasswordCipher { get; set; }
    }

    private readonly string _file;
    private readonly string _dir;
    private readonly Func<byte[]>? _keyOverride;
    private byte[]? _key;
    private readonly object _gate = new();
    private Stored _data = new();
    private bool _loaded;

    public string StorageDescription { get; private set; } = "Not opened yet";

    public CredentialVault(string dataDirectory, Func<byte[]>? keyProvider = null)
    {
        _dir = dataDirectory;
        _file = Path.Combine(dataDirectory, "credentials.json");
        _keyOverride = keyProvider;
    }

    private void EnsureLoaded()
    {
        if (_loaded)
            return;
        _loaded = true;
        try
        {
            if (File.Exists(_file))
                _data = JsonSerializer.Deserialize<Stored>(File.ReadAllText(_file)) ?? new Stored();
        }
        catch
        {
            _data = new Stored();
        }
    }

    private void Persist()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(_file, JsonSerializer.Serialize(_data, new JsonSerializerOptions { WriteIndented = true }));
        TryRestrictFile(_file);
    }

    private static void TryRestrictFile(string path)
    {
        try
        {
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch { }
    }

    /// <summary>Opens (or creates) the encryption key so <see cref="StorageDescription"/> says where it is kept.</summary>
    public string EnsureStorageReady()
    {
        lock (_gate)
        {
            try { _ = Key(); } catch { }
            return StorageDescription;
        }
    }

    // ── public API ───────────────────────────────────────────────────────────

    public bool Enabled
    {
        get { lock (_gate) { EnsureLoaded(); return _data.Enabled; } }
        set { lock (_gate) { EnsureLoaded(); _data.Enabled = value; Persist(); } }
    }

    public IReadOnlyList<CredentialEntry> Entries()
    {
        lock (_gate)
        {
            EnsureLoaded();
            return _data.Entries.Select(e => e.Entry.Clone()).ToList();
        }
    }

    public bool HasPassword(Guid id)
    {
        lock (_gate)
        {
            EnsureLoaded();
            return _data.Entries.FirstOrDefault(e => e.Entry.Id == id)?.PasswordCipher is { Length: > 0 };
        }
    }

    public void Upsert(CredentialEntry entry)
    {
        lock (_gate)
        {
            EnsureLoaded();
            var existing = _data.Entries.FirstOrDefault(e => e.Entry.Id == entry.Id);
            if (existing is null)
                _data.Entries.Add(new StoredEntry { Entry = entry.Clone() });
            else
                existing.Entry = entry.Clone();
            Persist();
        }
    }

    public void SetPassword(Guid id, string password)
    {
        lock (_gate)
        {
            EnsureLoaded();
            var e = _data.Entries.FirstOrDefault(x => x.Entry.Id == id) ?? throw new InvalidOperationException("Unknown login.");
            e.PasswordCipher = string.IsNullOrEmpty(password) ? null : Encrypt(password);
            Persist();
        }
    }

    public string? GetPassword(Guid id)
    {
        lock (_gate)
        {
            EnsureLoaded();
            var cipher = _data.Entries.FirstOrDefault(e => e.Entry.Id == id)?.PasswordCipher;
            if (string.IsNullOrEmpty(cipher))
                return null;
            try { return Decrypt(cipher); }
            catch { return null; }          // wrong key / damaged: treated as "no password saved"
        }
    }

    public void Remove(Guid id)
    {
        lock (_gate)
        {
            EnsureLoaded();
            _data.Entries.RemoveAll(e => e.Entry.Id == id);
            Persist();
        }
    }

    // ── encryption ───────────────────────────────────────────────────────────

    public static string Encrypt(string plain, byte[] key)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var data = Encoding.UTF8.GetBytes(plain);
        var cipher = new byte[data.Length];
        var tag = new byte[16];
        using var gcm = new AesGcm(key, 16);
        gcm.Encrypt(nonce, data, cipher, tag);
        var blob = new byte[12 + 16 + cipher.Length];
        nonce.CopyTo(blob, 0);
        tag.CopyTo(blob, 12);
        cipher.CopyTo(blob, 28);
        return Convert.ToBase64String(blob);
    }

    public static string Decrypt(string blobBase64, byte[] key)
    {
        var blob = Convert.FromBase64String(blobBase64);
        var nonce = blob[..12];
        var tag = blob[12..28];
        var cipher = blob[28..];
        var plain = new byte[cipher.Length];
        using var gcm = new AesGcm(key, 16);
        gcm.Decrypt(nonce, cipher, tag, plain);
        return Encoding.UTF8.GetString(plain);
    }

    private string Encrypt(string plain) => Encrypt(plain, Key());
    private string Decrypt(string blob) => Decrypt(blob, Key());

    private byte[] Key() => _key ??= _keyOverride?.Invoke() ?? LoadOrCreateKey();

    private byte[] LoadOrCreateKey()
    {
        var created = RandomNumberGenerator.GetBytes(32);
        try
        {
            if (OperatingSystem.IsWindows())
            {
                StorageDescription = "Windows data protection (only your Windows account can open it)";
                var keyFile = Path.Combine(_dir, "vault.key");
                if (File.Exists(keyFile))
                    return ProtectedData.Unprotect(File.ReadAllBytes(keyFile), null, DataProtectionScope.CurrentUser);
                Directory.CreateDirectory(_dir);
                File.WriteAllBytes(keyFile, ProtectedData.Protect(created, null, DataProtectionScope.CurrentUser));
                return created;
            }

            if (OperatingSystem.IsMacOS())
            {
                StorageDescription = "macOS Keychain";
                var existing = Run("security", null, "find-generic-password", "-a", "RadialLauncher", "-s", "RadialLauncher-vault", "-w");
                if (existing is { Length: > 0 } && TryFromB64(existing, out var k))
                    return k;
                Run("security", null, "add-generic-password", "-a", "RadialLauncher", "-s", "RadialLauncher-vault", "-w", Convert.ToBase64String(created), "-U");
                return created;
            }

            if (OperatingSystem.IsLinux() && Which("secret-tool"))
            {
                StorageDescription = "Linux Secret Service (your keyring)";
                var existing = Run("secret-tool", null, "lookup", "service", "RadialLauncher-vault");
                if (existing is { Length: > 0 } && TryFromB64(existing, out var k))
                    return k;
                Run("secret-tool", Convert.ToBase64String(created), "store", "--label=RadialLauncher credential vault", "service", "RadialLauncher-vault");
                return created;
            }
        }
        catch
        {
            // fall through to the key file
        }

        StorageDescription = "Key file readable only by your user (install libsecret-tools / secret-tool for keyring protection)";
        var path = Path.Combine(_dir, "vault.key");
        if (File.Exists(path) && TryFromB64(File.ReadAllText(path).Trim(), out var fileKey))
            return fileKey;
        Directory.CreateDirectory(_dir);
        File.WriteAllText(path, Convert.ToBase64String(created));
        TryRestrictFile(path);
        return created;
    }

    private static bool TryFromB64(string text, out byte[] key)
    {
        try
        {
            key = Convert.FromBase64String(text.Trim());
            return key.Length == 32;
        }
        catch
        {
            key = Array.Empty<byte>();
            return false;
        }
    }

    private static bool Which(string tool)
    {
        try { return Run("which", null, tool) is { Length: > 0 }; }
        catch { return false; }
    }

    private static string? Run(string file, string? stdin, params string[] args)
    {
        var psi = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = stdin is not null, UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi);
        if (p is null) return null;
        if (stdin is not null)
        {
            p.StandardInput.Write(stdin);
            p.StandardInput.Close();
        }

        var text = p.StandardOutput.ReadToEnd();
        p.WaitForExit(4000);
        return p.ExitCode == 0 ? text.Trim() : null;
    }
}
