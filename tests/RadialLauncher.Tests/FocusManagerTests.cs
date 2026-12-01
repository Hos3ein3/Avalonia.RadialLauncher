using RadialLauncher.App.Services;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Infrastructure.Platform;
using Xunit;

namespace RadialLauncher.Tests;

public sealed class FocusManagerTests
{
    private sealed class FakeNativeFocusBackend : INativeFocusBackend
    {
        public nint TargetToCapture { get; set; } = 0x1234;
        public bool TargetValid { get; set; } = true;
        public bool TargetElevated { get; set; }
        public int FailActivateCount { get; set; }
        public int ActivateCalls { get; private set; }
        public nint ActiveTarget { get; set; } = 0x1234;

        public nint CaptureTarget() => TargetToCapture;
        public bool IsTargetValid(nint handle) => handle != 0 && TargetValid;
        public bool IsTargetElevated(nint handle) => TargetElevated;
        public nint GetCurrentActiveTarget() => ActiveTarget;
        public string? GetTargetProcessName(nint handle) => "FakeGame.exe";
        public bool IsCursorConfined() => false;

        public bool TryActivateTarget(nint handle, out bool usedFallback)
        {
            usedFallback = false;
            ActivateCalls++;
            if (ActivateCalls <= FailActivateCount)
                return false;
            ActiveTarget = handle;
            return true;
        }
    }

    private sealed class FakeFileSystem : IFileSystem
    {
        public Dictionary<string, string> Files { get; } = new(StringComparer.Ordinal);
        public HashSet<string> Dirs { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string?> Env { get; } = new(StringComparer.Ordinal);
        public string Home { get; set; } = "/home/bazzite";

        public bool FileExists(string path) => Files.ContainsKey(path);
        public bool DirectoryExists(string path) => Dirs.Contains(path);
        public void CreateDirectory(string path) => Dirs.Add(path);
        public string ReadAllText(string path) => Files[path];
        public void WriteAllText(string path, string content) => Files[path] = content;
        public void CopyFile(string src, string dst, bool overwrite = true) => Files[dst] = Files[src];
        public void DeleteFile(string path) => Files.Remove(path);
        public string? GetEnvironmentVariable(string name) => Env.TryGetValue(name, out var v) ? v : null;
        public string GetUserHomeDirectory() => Home;
    }

    private sealed class FakeProcessRunner : IProcessRunner
    {
        public HashSet<string> Commands { get; } = new() { "kwriteconfig6", "qdbus6" };
        public List<(string Cmd, IReadOnlyList<string> Args)> Calls { get; } = new();
        public bool CommandExists(string commandName) => Commands.Contains(commandName);
        public Task<ProcessRunResult> RunAsync(string fileName, IReadOnlyList<string> arguments, CancellationToken ct = default)
        {
            Calls.Add((fileName, arguments.ToList()));
            return Task.FromResult(new ProcessRunResult(0, string.Empty, string.Empty, true));
        }
    }

    [Fact]
    public void WindowsFocusManager_CaptureAndRestore_Succeeds()
    {
        var backend = new FakeNativeFocusBackend { TargetToCapture = 0xCAFE };
        var fm = new WindowsFocusManager(backend);

        fm.CapturePreviousFocus();
        Assert.Equal((nint)0xCAFE, fm.CapturedHandle);

        fm.RestorePreviousFocus();
        Assert.NotNull(fm.LastRestoreResult);
        Assert.True(fm.LastRestoreResult!.Success);
        Assert.False(fm.LastRestoreResult.Retried);
        Assert.Equal(1, backend.ActivateCalls);
    }

    [Fact]
    public void WindowsFocusManager_RestoreFailure_RetriesOnceAndSucceeds()
    {
        var backend = new FakeNativeFocusBackend { TargetToCapture = 0xBEEF, FailActivateCount = 1 };
        var fm = new WindowsFocusManager(backend);

        fm.CapturePreviousFocus();
        fm.RestorePreviousFocus();

        Assert.NotNull(fm.LastRestoreResult);
        Assert.True(fm.LastRestoreResult!.Success);
        Assert.True(fm.LastRestoreResult.Retried);
        Assert.Equal(2, backend.ActivateCalls);
    }

    [Fact]
    public void WindowsFocusManager_ClosedWindow_SkipsRestoreCleanly()
    {
        var backend = new FakeNativeFocusBackend { TargetToCapture = 0x1111, TargetValid = false };
        var fm = new WindowsFocusManager(backend);

        fm.CapturePreviousFocus();
        fm.RestorePreviousFocus();

        Assert.NotNull(fm.LastRestoreResult);
        Assert.False(fm.LastRestoreResult!.Success);
        Assert.True(fm.LastRestoreResult.TargetClosed);
        Assert.Equal(0, backend.ActivateCalls);
    }

    [Fact]
    public void WindowsFocusManager_ElevatedTarget_ReportsElevatedAndSkips()
    {
        var backend = new FakeNativeFocusBackend { TargetToCapture = 0x2222, TargetElevated = true };
        var fm = new WindowsFocusManager(backend);

        fm.CapturePreviousFocus();
        fm.RestorePreviousFocus();

        Assert.NotNull(fm.LastRestoreResult);
        Assert.False(fm.LastRestoreResult!.Success);
        Assert.True(fm.LastRestoreResult.TargetElevated);
        Assert.Equal(0, backend.ActivateCalls);
    }

    [Fact]
    public void WindowsFocusManager_NoPreviousFocus_DoesNothing()
    {
        var backend = new FakeNativeFocusBackend { TargetToCapture = 0 };
        var fm = new WindowsFocusManager(backend);

        fm.CapturePreviousFocus();
        fm.RestorePreviousFocus();

        Assert.NotNull(fm.LastRestoreResult);
        Assert.True(fm.LastRestoreResult!.SkippedNoTarget);
        Assert.Equal(0, backend.ActivateCalls);
    }

    [Fact]
    public void MenuLifecycleController_SecondShowTogglesClosed_AndLaunchSkipsRestore()
    {
        var backend = new FakeNativeFocusBackend { TargetToCapture = 0x4444 };
        var fm = new WindowsFocusManager(backend);
        var lifecycle = new MenuLifecycleController(fm);
        var open = false;

        Assert.True(lifecycle.ToggleShowOrHide(() => open = true, () => open = false));
        Assert.True(open);
        Assert.Equal(MenuLifecycleState.Open, lifecycle.State);

        // Second --show while Open closes and restores focus
        Assert.False(lifecycle.ToggleShowOrHide(() => open = true, () => open = false));
        Assert.False(open);
        Assert.Equal(MenuLifecycleState.Closed, lifecycle.State);
        Assert.Equal(1, backend.ActivateCalls);

        // Launch item closes WITHOUT restoring focus to previous app
        lifecycle.ToggleShowOrHide(() => open = true, () => open = false);
        lifecycle.CloseWithoutRestore(() => open = false);
        Assert.False(open);
        Assert.Equal(1, backend.ActivateCalls);
    }

    [Fact]
    public void LinuxFocusManager_DetectsStrategies_AndX11RestoresFocus()
    {
        var kdeFs = new FakeFileSystem();
        kdeFs.Env["XDG_CURRENT_DESKTOP"] = "KDE";
        kdeFs.Env["XDG_SESSION_TYPE"] = "wayland";
        Assert.Equal(LinuxFocusManager.LinuxFocusStrategy.KdeWayland, LinuxFocusManager.DetectStrategy(kdeFs));

        var gnomeFs = new FakeFileSystem();
        gnomeFs.Env["XDG_CURRENT_DESKTOP"] = "GNOME";
        gnomeFs.Env["WAYLAND_DISPLAY"] = "wayland-0";
        Assert.Equal(LinuxFocusManager.LinuxFocusStrategy.OtherWayland, LinuxFocusManager.DetectStrategy(gnomeFs));

        var x11Fs = new FakeFileSystem();
        x11Fs.Env["XDG_SESSION_TYPE"] = "x11";
        var x11Backend = new FakeNativeFocusBackend { TargetToCapture = 0x7777 };
        var fm = new LinuxFocusManager(x11Fs, x11Backend);
        fm.CapturePreviousFocus();
        fm.RestorePreviousFocus();
        Assert.Equal(1, x11Backend.ActivateCalls);
    }

    [Fact]
    public void MacFocusManager_FakeBackend_CaptureRestoreAndQuitApp()
    {
        var backend = new FakeNativeFocusBackend { TargetToCapture = 0x9999, TargetValid = true };
        var fm = new MacFocusManager(backend);
        fm.CapturePreviousFocus();
        fm.RestorePreviousFocus();
        Assert.True(fm.LastRestoreResult!.Success);
        Assert.True(fm.LastRestoreResult.NeedsVerification);

        backend.TargetValid = false;
        fm.CapturePreviousFocus();
        fm.RestorePreviousFocus();
        Assert.True(fm.LastRestoreResult!.TargetClosed);
    }

    [Fact]
    public async Task KWinFocusHelperService_InstallAndUninstall_WorksWithConsent()
    {
        var fs = new FakeFileSystem();
        fs.Env["XDG_CONFIG_HOME"] = "/home/bazzite/.config";
        fs.Files["/home/bazzite/.config/kwinrc"] = "[Plugins]\n";
        var runner = new FakeProcessRunner();
        var helper = new KWinFocusHelperService(runner, fs, "/home/bazzite/.local/share/RadialLauncher");

        var consent = helper.GetInstallConsentPreview();
        Assert.False(consent.RequiresAdmin);
        Assert.Contains("workspace.activeWindow", consent.ScriptPreview);

        var install = await helper.InstallAsync();
        Assert.True(install.Success);
        Assert.True(helper.IsInstalled());
        Assert.NotNull(install.BackupPath);

        var uninstall = await helper.UninstallAsync();
        Assert.True(uninstall.Success);
        Assert.False(helper.IsInstalled());
    }

    [Fact]
    public void AppSettings_DefaultsIncludeEaJavelinGameSafeMode_AndNonGuideChord()
    {
        var settings = new AppSettings();
        Assert.Equal(MenuFocusBehavior.Auto, settings.MenuFocusBehavior);
        Assert.Equal("Back+Start", settings.ControllerMenuChord);
        Assert.Contains("FC25.exe", settings.GameSafeExecutables);
        Assert.Contains("EAAntiCheat.GameServiceLauncher.exe", settings.GameSafeExecutables);
    }
}
