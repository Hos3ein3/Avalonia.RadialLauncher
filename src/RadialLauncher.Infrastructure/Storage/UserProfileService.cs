using System.Text.Json;
using Microsoft.Extensions.Logging;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.Infrastructure.Storage;

/// <summary>
/// Keeps several complete configurations ("users"). The active user's setup is always the normal menu.json, so the rest of the
/// app is unaware of users; the other users sit in <c>users/&lt;id&gt;.json</c>. Switching writes the current setup back to its own
/// file and loads the chosen one into menu.json.
/// </summary>
public sealed class UserProfileService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly IPlatformService _platform;
    private readonly IConfigStore _store;
    private readonly ILogger<UserProfileService> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private UserProfileIndex? _index;

    public UserProfileService(IPlatformService platform, IConfigStore store, ILogger<UserProfileService> logger)
    {
        _platform = platform;
        _store = store;
        _logger = logger;
    }

    /// <summary>Raised after the active user (or its name) changed.</summary>
    public event Action? Changed;

    public string ActiveName => _index?.Active?.Name ?? string.Empty;
    public IReadOnlyList<UserProfileInfo> Users => _index?.Users ?? [];
    public Guid ActiveId => _index?.ActiveId ?? Guid.Empty;

    private string UsersDirectory => Path.Combine(_platform.GetAppDataDirectory(), "users");
    private string IndexPath => Path.Combine(UsersDirectory, "users.json");
    private string FileFor(Guid id) => Path.Combine(UsersDirectory, $"{id:N}.json");
    private string AvatarsDirectory => Path.Combine(UsersDirectory, "avatars");

    /// <summary>Copies a picture into the data folder as this user's picture (replacing the old one).</summary>
    public async Task<string?> SetImageAsync(Guid id, string sourceFile)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var index = await LoadCoreAsync().ConfigureAwait(false);
            var user = index.Users.FirstOrDefault(u => u.Id == id);
            if (user is null || !File.Exists(sourceFile))
                return null;
            Directory.CreateDirectory(AvatarsDirectory);
            DeleteAvatar(user);
            var dest = Path.Combine(AvatarsDirectory, $"{id:N}-{DateTime.UtcNow:yyyyMMddHHmmss}{Path.GetExtension(sourceFile)}");
            File.Copy(sourceFile, dest, overwrite: true);
            user.ImagePath = dest;
            await WriteIndexAsync(index).ConfigureAwait(false);
            Changed?.Invoke();
            return dest;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ClearImageAsync(Guid id)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var index = await LoadCoreAsync().ConfigureAwait(false);
            var user = index.Users.FirstOrDefault(u => u.Id == id);
            if (user is null)
                return;
            DeleteAvatar(user);
            user.ImagePath = string.Empty;
            await WriteIndexAsync(index).ConfigureAwait(false);
            Changed?.Invoke();
        }
        finally
        {
            _gate.Release();
        }
    }

    private void DeleteAvatar(UserProfileInfo user)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(user.ImagePath) && File.Exists(user.ImagePath) &&
                Path.GetFullPath(user.ImagePath).StartsWith(Path.GetFullPath(AvatarsDirectory), StringComparison.Ordinal))
                File.Delete(user.ImagePath);          // only ever deletes our own copy
        }
        catch { }
    }

    public async Task<UserProfileIndex> LoadAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            return await LoadCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<UserProfileIndex> LoadCoreAsync()
    {
        if (_index is not null)
            return _index;

        Directory.CreateDirectory(UsersDirectory);
        UserProfileIndex? loaded = null;
        try
        {
            if (File.Exists(IndexPath))
                loaded = JsonSerializer.Deserialize<UserProfileIndex>(await File.ReadAllTextAsync(IndexPath).ConfigureAwait(false), JsonOptions);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "User profile index unreadable; starting with a single default user.");
        }

        if (loaded is null || loaded.Users.Count == 0)
        {
            // First time: the setup that exists today becomes the one and only user.
            var first = new UserProfileInfo { Name = "Default" };
            loaded = new UserProfileIndex { ActiveId = first.Id, Users = { first } };
            await WriteIndexAsync(loaded).ConfigureAwait(false);
        }
        else if (loaded.Active is null)
        {
            loaded.ActiveId = loaded.Users[0].Id;
        }

        _index = loaded;
        return loaded;
    }

    private async Task WriteIndexAsync(UserProfileIndex index)
    {
        Directory.CreateDirectory(UsersDirectory);
        await File.WriteAllTextAsync(IndexPath, JsonSerializer.Serialize(index, JsonOptions)).ConfigureAwait(false);
    }

    /// <summary>Creates a user: a copy of <paramref name="template"/> (current setup) or an empty Classic setup.</summary>
    public async Task<UserProfileInfo> AddAsync(string name, MenuConfig? template)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var index = await LoadCoreAsync().ConfigureAwait(false);
            var info = new UserProfileInfo { Name = UniqueName(index, name) };
            var config = template?.Clone() ?? MenuConfigMigrator.CreateDefaultConfig(_platform);
            await _store.ExportToFileAsync(config, FileFor(info.Id)).ConfigureAwait(false);
            index.Users.Add(info);
            await WriteIndexAsync(index).ConfigureAwait(false);
            Changed?.Invoke();
            return info;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RenameAsync(Guid id, string name)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var index = await LoadCoreAsync().ConfigureAwait(false);
            var user = index.Users.FirstOrDefault(u => u.Id == id);
            if (user is null || string.IsNullOrWhiteSpace(name) || user.Name == name.Trim())
                return;

            user.Name = UniqueName(index, name, except: id);
            await WriteIndexAsync(index).ConfigureAwait(false);
            Changed?.Invoke();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Copies another user's saved setup under a new name (the active user is copied from <paramref name="current"/>).</summary>
    public async Task<UserProfileInfo?> DuplicateAsync(Guid id, MenuConfig current)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var index = await LoadCoreAsync().ConfigureAwait(false);
            var source = index.Users.FirstOrDefault(u => u.Id == id);
            if (source is null)
                return null;

            var config = id == index.ActiveId || !File.Exists(FileFor(id))
                ? current.Clone()
                : await _store.ImportFromFileAsync(FileFor(id)).ConfigureAwait(false);

            var info = new UserProfileInfo { Name = UniqueName(index, source.Name + " copy") };
            await _store.ExportToFileAsync(config, FileFor(info.Id)).ConfigureAwait(false);
            index.Users.Add(info);
            await WriteIndexAsync(index).ConfigureAwait(false);
            Changed?.Invoke();
            return info;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> DeleteAsync(Guid id)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var index = await LoadCoreAsync().ConfigureAwait(false);
            if (id == index.ActiveId || index.Users.Count <= 1)
                return false; // the user in use (or the only one) cannot be deleted

            var removed = index.Users.RemoveAll(u => u.Id == id) > 0;
            if (removed)
            {
                try { File.Delete(FileFor(id)); } catch { /* leftover file is harmless */ }
                await WriteIndexAsync(index).ConfigureAwait(false);
                Changed?.Invoke();
            }

            return removed;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Makes <paramref name="targetId"/> the active user. The current setup is stored under the old user first, then the target's
    /// setup is written to menu.json and returned so the caller can apply it.
    /// </summary>
    public async Task<MenuConfig?> SwitchAsync(Guid targetId, MenuConfig current)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var index = await LoadCoreAsync().ConfigureAwait(false);
            if (targetId == index.ActiveId)
                return null;
            var target = index.Users.FirstOrDefault(u => u.Id == targetId);
            if (target is null)
                return null;

            await SaveDepartingAsync(index, index.Users.First(u => u.Id == index.ActiveId), current).ConfigureAwait(false);

            var config = await BuildConfigForAsync(index, target).ConfigureAwait(false);

            await _store.SaveAsync(config).ConfigureAwait(false);
            index.ActiveId = targetId;
            await WriteIndexAsync(index).ConfigureAwait(false);
            Changed?.Invoke();
            return config;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Writes the setup of the user being left. A user with a whole setup of their own gets everything; a user who shares keeps
    /// only their own parts, and the shared parts go back to the user they share with.
    /// </summary>
    private async Task SaveDepartingAsync(UserProfileIndex index, UserProfileInfo departing, MenuConfig current)
    {
        var own = departing.Own;
        if (own == SettingParts.All || departing.BaseUserId is not { } baseId || index.Users.All(u => u.Id != baseId))
        {
            await _store.ExportToFileAsync(current, FileFor(departing.Id)).ConfigureAwait(false);
            return;
        }

        var ownFile = await ReadFileOrDefaultAsync(departing.Id).ConfigureAwait(false);
        await _store.ExportToFileAsync(ConfigParts.Overlay(ownFile, current, own), FileFor(departing.Id)).ConfigureAwait(false);

        var baseFile = await ReadFileOrDefaultAsync(baseId).ConfigureAwait(false);
        await _store.ExportToFileAsync(ConfigParts.Overlay(baseFile, current, ~own & SettingParts.All), FileFor(baseId)).ConfigureAwait(false);
    }

    /// <summary>The setup to use for a user: their own file, or the shared user's setup with this user's own parts laid over it.</summary>
    private async Task<MenuConfig> BuildConfigForAsync(UserProfileIndex index, UserProfileInfo user)
    {
        var own = await ReadFileOrDefaultAsync(user.Id).ConfigureAwait(false);
        if (user.Own == SettingParts.All || user.BaseUserId is not { } baseId || index.Users.All(u => u.Id != baseId))
            return own;
        var baseConfig = await ReadFileOrDefaultAsync(baseId).ConfigureAwait(false);
        return ConfigParts.Overlay(baseConfig, own, user.Own);
    }

    private async Task<MenuConfig> ReadFileOrDefaultAsync(Guid id) =>
        File.Exists(FileFor(id))
            ? await _store.ImportFromFileAsync(FileFor(id)).ConfigureAwait(false)
            : MenuConfigMigrator.CreateDefaultConfig(_platform);

    /// <summary>Chooses what changes when switching to this user, and whose setup supplies the rest.</summary>
    public async Task SetScopeAsync(Guid id, UserSwitchScope scope, SettingParts ownParts, Guid? baseUserId)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var index = await LoadCoreAsync().ConfigureAwait(false);
            var user = index.Users.FirstOrDefault(u => u.Id == id);
            if (user is null)
                return;
            user.Scope = scope;
            user.OwnParts = ownParts;
            // the shared setup must come from somebody else who has a whole setup of their own
            var candidates = index.Users.Where(u => u.Id != id && u.Scope == UserSwitchScope.Everything).ToList();
            user.BaseUserId = baseUserId is { } b && candidates.Any(u => u.Id == b) ? b : candidates.FirstOrDefault()?.Id;
            if (scope != UserSwitchScope.Everything && user.BaseUserId is null)
                user.Scope = UserSwitchScope.Everything;            // nobody to share with: keep a whole setup of their own
            await WriteIndexAsync(index).ConfigureAwait(false);
            Changed?.Invoke();
        }
        finally
        {
            _gate.Release();
        }
    }

    private static string UniqueName(UserProfileIndex index, string name, Guid? except = null)
    {
        var baseName = string.IsNullOrWhiteSpace(name) ? "User" : name.Trim();
        var candidate = baseName;
        var n = 2;
        while (index.Users.Any(u => u.Id != except && string.Equals(u.Name, candidate, StringComparison.OrdinalIgnoreCase)))
            candidate = $"{baseName} {n++}";
        return candidate;
    }
}
