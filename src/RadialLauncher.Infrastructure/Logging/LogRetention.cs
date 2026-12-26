namespace RadialLauncher.Infrastructure.Logging;

/// <summary>Keeps the log folder small: old files are deleted, crash reports are limited, and the whole folder has a size cap.</summary>
public static class LogRetention
{
    public const int DefaultDays = 10;
    public const long DefaultMaxFolderBytes = 25L * 1024 * 1024;
    public const long MaxDailyLogBytes = 5L * 1024 * 1024;
    public const int MaxCrashReports = 10;

    /// <returns>How many files were deleted.</returns>
    public static int Prune(string directory, int days = DefaultDays, long maxBytes = DefaultMaxFolderBytes, DateTime? now = null)
    {
        if (!Directory.Exists(directory))
            return 0;
        var deleted = 0;
        var cutoff = (now ?? DateTime.Now).AddDays(-Math.Max(1, days));
        try
        {
            var files = Directory.EnumerateFiles(directory)
                .Where(f => Path.GetExtension(f).Equals(".log", StringComparison.OrdinalIgnoreCase) || Path.GetExtension(f).Equals(".zip", StringComparison.OrdinalIgnoreCase))
                .Select(f => new FileInfo(f))
                .ToList();

            foreach (var f in files.Where(f => f.LastWriteTime < cutoff).ToList())
                if (TryDelete(f)) { deleted++; files.Remove(f); }

            // only the newest crash reports are kept
            foreach (var f in files.Where(f => f.Name.StartsWith("crash-", StringComparison.OrdinalIgnoreCase)).OrderByDescending(f => f.LastWriteTime).Skip(MaxCrashReports).ToList())
                if (TryDelete(f)) { deleted++; files.Remove(f); }

            // still too big: remove the oldest first (the newest file is always kept)
            var total = files.Sum(f => f.Length);
            foreach (var f in files.OrderBy(f => f.LastWriteTime).SkipLast(1))
            {
                if (total <= maxBytes)
                    break;
                var size = f.Length;
                if (TryDelete(f)) { deleted++; total -= size; }
            }
        }
        catch { }
        return deleted;
    }

    private static bool TryDelete(FileInfo f)
    {
        try { f.Delete(); return true; }
        catch { return false; }
    }
}
