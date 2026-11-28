using System.Text.Json;
using Avalonia.Platform;
using RadialLauncher.App.Models;

namespace RadialLauncher.App.Services;

public static class ControllerMapCatalog
{
    private static readonly Uri CatalogUri = new("avares://RadialLauncher.App/Assets/ControllerMaps/controllers.json");
    private static IReadOnlyList<ControllerMapDefinition>? _cached;

    public static IReadOnlyList<ControllerMapDefinition> GetControllers()
    {
        if (_cached is not null)
            return _cached;

        try
        {
            using var stream = AssetLoader.Open(CatalogUri);
            var data = JsonSerializer.Deserialize<ControllerMapCatalogData>(stream);
            _cached = data?.Controllers ?? (IReadOnlyList<ControllerMapDefinition>)Array.Empty<ControllerMapDefinition>();
        }
        catch
        {
            _cached = Array.Empty<ControllerMapDefinition>();
        }

        return _cached;
    }

    public static ControllerMapDefinition? FindById(string? id)
    {
        var all = GetControllers();
        if (string.IsNullOrWhiteSpace(id))
            return all.FirstOrDefault();

        return all.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase))
               ?? all.FirstOrDefault();
    }
}
