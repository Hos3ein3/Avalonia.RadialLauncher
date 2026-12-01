using System.Runtime.InteropServices;

namespace RadialLauncher.Infrastructure.Platform;

public sealed record NativeLibraryCheckResult(
    IReadOnlyList<string> CheckedLibraries,
    IReadOnlyList<string> MissingLibraries,
    string Summary);

public static class NativeLibraryCheckService
{
    public static NativeLibraryCheckResult CheckStartupLibraries()
    {
        var checkedLibs = new List<string>();
        var missingLibs = new List<string>();

        if (OperatingSystem.IsLinux())
        {
            var candidates = new[] { "libX11.so.6", "libSDL2-2.0.so.0" };
            foreach (var lib in candidates)
            {
                checkedLibs.Add(lib);
                if (!CanLoadLibrary(lib))
                    missingLibs.Add(lib);
            }
        }
        else if (OperatingSystem.IsWindows())
        {
            var candidates = new[] { "user32.dll", "dwmapi.dll" };
            foreach (var lib in candidates)
            {
                checkedLibs.Add(lib);
                if (!CanLoadLibrary(lib))
                    missingLibs.Add(lib);
            }
        }
        else if (OperatingSystem.IsMacOS())
        {
            var candidates = new[] { "/usr/lib/libobjc.A.dylib" };
            foreach (var lib in candidates)
            {
                checkedLibs.Add(lib);
                if (!CanLoadLibrary(lib))
                    missingLibs.Add(lib);
            }
        }

        var summary = missingLibs.Count == 0
            ? $"All {checkedLibs.Count} native libraries loaded."
            : $"Missing native libraries: {string.Join(", ", missingLibs)}";

        return new NativeLibraryCheckResult(checkedLibs, missingLibs, summary);
    }

    private static bool CanLoadLibrary(string name)
    {
        try
        {
            if (NativeLibrary.TryLoad(name, out var handle))
            {
                NativeLibrary.Free(handle);
                return true;
            }
            return false;
        }
        catch
        {
            return false;
        }
    }
}
