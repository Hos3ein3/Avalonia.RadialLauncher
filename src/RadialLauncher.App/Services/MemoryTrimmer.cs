using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RadialLauncher.App.Services;

/// <summary>
/// Gives memory back to the OS while the launcher sits idle in the tray. A UI app that has just shown full-screen windows holds
/// on to a lot of freed-but-not-returned memory (garbage, graphics buffers); this collects it and trims the working set, which is
/// the number Task Manager shows.
/// </summary>
internal static class MemoryTrimmer
{
    public static void Trim()
    {
        try
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);

            if (OperatingSystem.IsWindows())
            {
                using var self = Process.GetCurrentProcess();
                EmptyWorkingSet(self.Handle);
            }
            else if (OperatingSystem.IsLinux())
            {
                malloc_trim(0);
            }
        }
        catch
        {
            // Trimming is a courtesy; never let it affect the app.
        }
    }

    [DllImport("psapi.dll")]
    private static extern bool EmptyWorkingSet(IntPtr hProcess);

    [DllImport("libc", EntryPoint = "malloc_trim")]
    private static extern int malloc_trim(nuint pad);
}
