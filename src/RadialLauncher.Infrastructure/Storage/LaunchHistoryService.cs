using System.Text.Json;
using System.Text.Json.Serialization;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Storage;

public sealed class LaunchHistoryService : ILaunchHistoryService
{
    private const int MaxRecentItems = 8;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _historyPath;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public LaunchHistoryService(IPlatformService platform, string? historyPathOverride = null)
    {
        _historyPath = historyPathOverride ?? Path.Combine(platform.GetAppDataDirectory(), "recent.json");
    }

    public async Task<IReadOnlyList<MenuNode>> GetRecentAsync(CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await LoadInternalAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task RecordLaunchAsync(MenuNode node, CancellationToken cancellationToken = default)
    {
        if (node.Type != MenuNodeType.App || node.AppDetails is null)
            return;

        if (node.AppDetails.LaunchType is LaunchType.MediaAction or LaunchType.RunningApp)
            return;

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var list = await LoadInternalAsync(cancellationToken).ConfigureAwait(false);
            list.RemoveAll(x =>
                string.Equals(x.Name, node.Name, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(x.AppDetails?.Command, node.AppDetails.Command, StringComparison.OrdinalIgnoreCase));

            var copy = node.Clone();
            copy.Id = Guid.NewGuid();
            list.Insert(0, copy);

            if (list.Count > MaxRecentItems)
                list.RemoveRange(MaxRecentItems, list.Count - MaxRecentItems);

            var dir = Path.GetDirectoryName(_historyPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var tmp = $"{_historyPath}.{Guid.NewGuid():N}.tmp";
            await using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await JsonSerializer.SerializeAsync(fs, list, JsonOptions, cancellationToken).ConfigureAwait(false);
                await fs.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
            File.Move(tmp, _historyPath, overwrite: true);
        }
        catch
        {
            // History tracking should never block app launches.
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<List<MenuNode>> LoadInternalAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_historyPath))
            return new List<MenuNode>();

        try
        {
            await using var fs = new FileStream(_historyPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
            return await JsonSerializer.DeserializeAsync<List<MenuNode>>(fs, JsonOptions, cancellationToken).ConfigureAwait(false)
                   ?? new List<MenuNode>();
        }
        catch
        {
            return new List<MenuNode>();
        }
    }
}
