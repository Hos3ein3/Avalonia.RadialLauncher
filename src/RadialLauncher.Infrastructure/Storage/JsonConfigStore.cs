using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.Infrastructure.Storage;

public sealed class JsonConfigStore : IConfigStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly IPlatformService _platform;
    private readonly ILogger<JsonConfigStore> _logger;
    private readonly string _configPath;
    private readonly SemaphoreSlim _ioLock = new(1, 1);

    public JsonConfigStore(
        IPlatformService platform,
        ILogger<JsonConfigStore> logger,
        string? configPathOverride = null)
    {
        _platform = platform;
        _logger = logger;
        _configPath = configPathOverride ?? platform.GetConfigFilePath();
    }

    public async Task<MenuConfig> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!File.Exists(_configPath))
            {
                _logger.LogInformation("Config file not found at {ConfigPath}; creating default configuration.", _configPath);
                var defaults = MenuConfigMigrator.CreateDefaultConfig(_platform);
                await WriteAtomicInternalAsync(defaults, cancellationToken).ConfigureAwait(false);
                return defaults;
            }

            try
            {
                await using var stream = new FileStream(_configPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
                var loaded = await JsonSerializer.DeserializeAsync<MenuConfig>(stream, SerializerOptions, cancellationToken)
                    .ConfigureAwait(false);

                if (loaded is null)
                    throw new JsonException("Deserialized configuration was null.");

                var migrated = MenuConfigMigrator.Migrate(loaded);
                return migrated;
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException or IOException)
            {
                _logger.LogError(ex, "Configuration file at {ConfigPath} is corrupted or unreadable. Backing up and loading defaults.", _configPath);
                BackupCorruptedFile(_configPath);

                var defaults = MenuConfigMigrator.CreateDefaultConfig(_platform);
                await WriteAtomicInternalAsync(defaults, cancellationToken).ConfigureAwait(false);
                return defaults;
            }
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task SaveAsync(MenuConfig config, CancellationToken cancellationToken = default)
    {
        await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var normalized = MenuConfigMigrator.Migrate(config);
            normalized.IncrementVersion();
            config.Version = normalized.Version;
            await WriteAtomicInternalAsync(normalized, _configPath, cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("Saved configuration (v{Version}) to {ConfigPath}.", normalized.Version, _configPath);
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task<MenuConfig> ImportFromFileAsync(string filePath, CancellationToken cancellationToken = default)
    {
        await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
        var loaded = await JsonSerializer.DeserializeAsync<MenuConfig>(stream, SerializerOptions, cancellationToken)
            .ConfigureAwait(false);

        if (loaded is null)
            throw new JsonException("Imported configuration file was empty or invalid.");

        return MenuConfigMigrator.Migrate(loaded);
    }

    public async Task ExportToFileAsync(MenuConfig config, string filePath, CancellationToken cancellationToken = default)
    {
        var normalized = MenuConfigMigrator.Migrate(config);
        await WriteAtomicInternalAsync(normalized, filePath, cancellationToken).ConfigureAwait(false);
    }

    private Task WriteAtomicInternalAsync(MenuConfig config, CancellationToken cancellationToken) =>
        WriteAtomicInternalAsync(config, _configPath, cancellationToken);

    private async Task WriteAtomicInternalAsync(MenuConfig config, string targetPath, CancellationToken cancellationToken)
    {
        var dir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
            RestrictDirectoryPermissions(dir);
        }

        var tempPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await JsonSerializer.SerializeAsync(stream, config, SerializerOptions, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            RestrictFilePermissions(tempPath);
            File.Move(tempPath, targetPath, overwrite: true);
            RestrictFilePermissions(targetPath);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch
                {
                    // Ignore temp cleanup failure.
                }
            }
        }
    }

    private static void RestrictDirectoryPermissions(string dir)
    {
        if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            try
            {
                File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
            catch
            {
                // Ignore if filesystem does not support POSIX permissions.
            }
        }
    }

    private static void RestrictFilePermissions(string path)
    {
        if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            try
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
            catch
            {
                // Ignore if filesystem does not support POSIX permissions.
            }
        }
    }

    private void BackupCorruptedFile(string configPath)
    {
        try
        {
            if (!File.Exists(configPath))
                return;

            var dir = Path.GetDirectoryName(configPath) ?? ".";
            var timestamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss");
            var backupPath = Path.Combine(dir, $"menu.corrupt.{timestamp}.json");
            File.Move(configPath, backupPath, overwrite: true);
            _logger.LogWarning("Backed up corrupted config to {BackupPath}.", backupPath);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to back up corrupted config file at {ConfigPath}.", configPath);
        }
    }
}
