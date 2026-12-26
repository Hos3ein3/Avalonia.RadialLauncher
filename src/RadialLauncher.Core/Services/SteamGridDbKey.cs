namespace RadialLauncher.Core.Services;

/// <summary>
/// An API key: the one typed in Settings, else the default from a local key file next to the app (or in the app data folder). Those files are
/// git-ignored, so a personal key is never committed or released.
/// </summary>
public static class ApiKeyFile
{
    public static string Resolve(string? configured, string fileName, string? appDataDir = null, string? baseDir = null)
    {
        if (!string.IsNullOrWhiteSpace(configured))
            return configured.Trim();
        foreach (var dir in new[] { baseDir ?? AppContext.BaseDirectory, appDataDir })
        {
            try
            {
                if (string.IsNullOrWhiteSpace(dir))
                    continue;
                var path = Path.Combine(dir, fileName);
                if (File.Exists(path) && File.ReadAllText(path).Trim() is { Length: > 0 } key)
                    return key;
            }
            catch { }
        }

        return string.Empty;
    }
}

public static class SteamGridDbKey
{
    public const string FileName = "steamgriddb.key";
    public static string Resolve(string? configured, string? appDataDir = null, string? baseDir = null) => ApiKeyFile.Resolve(configured, FileName, appDataDir, baseDir);
}

public static class RawgKey
{
    public const string FileName = "rawg.key";
    public static string Resolve(string? configured, string? appDataDir = null, string? baseDir = null) => ApiKeyFile.Resolve(configured, FileName, appDataDir, baseDir);
}

public static class GgDealsKey
{
    public const string FileName = "ggdeals.key";
    public static string Resolve(string? configured, string? appDataDir = null, string? baseDir = null) => ApiKeyFile.Resolve(configured, FileName, appDataDir, baseDir);
}

public static class ApiLeagueKey
{
    public const string FileName = "apileague.key";
    public static string Resolve(string? configured, string? appDataDir = null, string? baseDir = null) => ApiKeyFile.Resolve(configured, FileName, appDataDir, baseDir);
}
