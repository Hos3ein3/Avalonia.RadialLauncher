using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Infrastructure.Platform;
using Xunit;

namespace RadialLauncher.Tests;

public sealed class OverlaySetupServiceTests
{
    private sealed class FakeFileSystem : IFileSystem
    {
        public Dictionary<string, string> Files { get; } = new(StringComparer.Ordinal);
        public HashSet<string> Directories { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string?> Env { get; } = new(StringComparer.Ordinal);
        public string HomeDir { get; set; } = "/home/tester";

        public bool FileExists(string path) => Files.ContainsKey(path);
        public bool DirectoryExists(string path) => Directories.Contains(path);
        public void CreateDirectory(string path) => Directories.Add(path);
        public string ReadAllText(string path) => Files[path];
        public void WriteAllText(string path, string content) => Files[path] = content;
        public void CopyFile(string sourcePath, string destinationPath, bool overwrite = true) => Files[destinationPath] = Files[sourcePath];
        public void DeleteFile(string path) => Files.Remove(path);
        public string? GetEnvironmentVariable(string name) => Env.TryGetValue(name, out var v) ? v : null;
        public string GetUserHomeDirectory() => HomeDir;
    }

    private sealed class FakeProcessRunner : IProcessRunner
    {
        public HashSet<string> AvailableCommands { get; } = new(StringComparer.Ordinal);
        public List<(string FileName, IReadOnlyList<string> Args)> Calls { get; } = new();
        public Func<string, IReadOnlyList<string>, ProcessRunResult>? Handler { get; set; }

        public bool CommandExists(string commandName) => AvailableCommands.Contains(commandName);

        public Task<ProcessRunResult> RunAsync(string fileName, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            Calls.Add((fileName, arguments.ToList()));
            if (Handler is not null)
                return Task.FromResult(Handler(fileName, arguments));
            return Task.FromResult(new ProcessRunResult(0, string.Empty, string.Empty, true));
        }
    }

    private sealed class FakeRegistryAccessor : IRegistryAccessor
    {
        public Dictionary<string, string> Store { get; } = new(StringComparer.OrdinalIgnoreCase);
        public bool ElevatedProcess { get; set; }
        public bool ElevatedForeground { get; set; }

        public string? GetHkcuValue(string subKey, string valueName) =>
            Store.TryGetValue($"{subKey}\\{valueName}", out var v) ? v : null;

        public void SetHkcuValue(string subKey, string valueName, string value) =>
            Store[$"{subKey}\\{valueName}"] = value;

        public void DeleteHkcuValue(string subKey, string valueName) =>
            Store.Remove($"{subKey}\\{valueName}");

        public bool IsCurrentProcessElevated() => ElevatedProcess;
        public bool IsForegroundAppElevated() => ElevatedForeground;
    }

    private sealed class FakePermissionService : IPermissionService
    {
        public IReadOnlyList<PermissionItem> Items { get; set; } = Array.Empty<PermissionItem>();
        public IReadOnlyList<PermissionItem> CheckAll() => Items;
        public void OpenSystemSettings(string? target) { }
    }

    private sealed class FakeSelfTestHost : IOverlaySelfTestHost
    {
        public OverlayHostWindowSnapshot Snapshot { get; set; } = new(
            TestWindowShown: true,
            OverlayWindowShown: true,
            OverlayVisibleNative: true,
            OverlayAboveTestWindowInZOrder: true,
            OverlayActivated: false,
            DwmCloaked: false,
            X11StateAboveConfirmed: true,
            MacWindowLevel: 25,
            MacCollectionBehavior: 257UL,
            DiagnosticNote: "Fake probe passed");

        public Task<OverlayHostWindowSnapshot> RunFullscreenWindowProbeAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Snapshot);
    }

    private static FakeProcessRunner CreateKwriteApplyingRunner(FakeFileSystem fs)
    {
        var runner = new FakeProcessRunner();
        runner.AvailableCommands.Add("kwriteconfig6");
        runner.AvailableCommands.Add("qdbus6");

        runner.Handler = (cmd, args) =>
        {
            if (cmd == "kwriteconfig6" && args.Count == 7)
            {
                var file = args[1];
                var group = args[3];
                var key = args[5];
                var val = args[6];
                UpdateFakeIni(fs, file, group, key, val);
            }
            return new ProcessRunResult(0, string.Empty, string.Empty, true);
        };
        return runner;
    }

    private static void UpdateFakeIni(FakeFileSystem fs, string file, string group, string key, string value)
    {
        var lines = fs.FileExists(file)
            ? fs.ReadAllText(file).Split('\n').Select(l => l.TrimEnd('\r')).ToList()
            : new List<string>();

        var header = $"[{group}]";
        var groupIdx = lines.FindIndex(l => l.Trim() == header);
        if (groupIdx < 0)
        {
            if (lines.Count > 0 && !string.IsNullOrEmpty(lines[^1]))
                lines.Add(string.Empty);
            lines.Add(header);
            lines.Add($"{key}={value}");
        }
        else
        {
            var nextGroup = lines.FindIndex(groupIdx + 1, l => l.Trim().StartsWith('['));
            if (nextGroup < 0) nextGroup = lines.Count;
            var keyIdx = -1;
            for (var i = groupIdx + 1; i < nextGroup; i++)
            {
                if (lines[i].StartsWith($"{key}=", StringComparison.Ordinal))
                {
                    keyIdx = i;
                    break;
                }
            }
            if (keyIdx >= 0)
                lines[keyIdx] = $"{key}={value}";
            else
                lines.Insert(nextGroup, $"{key}={value}");
        }

        fs.WriteAllText(file, string.Join("\n", lines));
    }

    [Fact]
    public async Task KdeWayland_ApplyTwice_IsIdempotent_NoDuplicateRules()
    {
        var fs = new FakeFileSystem();
        fs.Env["XDG_CURRENT_DESKTOP"] = "KDE";
        fs.Env["XDG_SESSION_TYPE"] = "wayland";
        fs.Directories.Add("/home/tester/.config");
        var kwinPath = "/home/tester/.config/kwinrulesrc";
        fs.WriteAllText(kwinPath, "[General]\ncount=1\nrules=1\n\n[1]\nDescription=Some other rule\n");

        var runner = CreateKwriteApplyingRunner(fs);
        var svc = new LinuxOverlaySetupService(runner, fs, "/home/tester/.local/share/RadialLauncher", "RadialLauncher.App");

        var res1 = await svc.ApplyAsync();
        var res2 = await svc.ApplyAsync();

        Assert.True(res1.Success);
        Assert.True(res2.Success);

        var kwinContent = fs.ReadAllText(kwinPath);
        var occurrences = kwinContent.Split("Description=RadialLauncher overlay").Length - 1;
        Assert.Equal(1, occurrences);
        Assert.Contains("rules=1,2", kwinContent);
    }

    [Fact]
    public async Task KdeWayland_BackupAndRemove_RestoresOriginalKwinRules()
    {
        var fs = new FakeFileSystem();
        fs.Env["XDG_CURRENT_DESKTOP"] = "KDE";
        fs.Env["XDG_SESSION_TYPE"] = "wayland";
        fs.Directories.Add("/home/tester/.config");
        var kwinPath = "/home/tester/.config/kwinrulesrc";
        const string original = "[General]\ncount=1\nrules=1\n\n[1]\nDescription=User rule\n";
        fs.WriteAllText(kwinPath, original);

        var runner = CreateKwriteApplyingRunner(fs);
        var svc = new LinuxOverlaySetupService(runner, fs, "/home/tester/.local/share/RadialLauncher", "RadialLauncher.App");

        var applyRes = await svc.ApplyAsync();
        Assert.True(applyRes.Success);
        Assert.NotNull(applyRes.BackupPath);
        Assert.True(fs.FileExists(applyRes.BackupPath!));
        Assert.Contains("Description=RadialLauncher overlay", fs.ReadAllText(kwinPath));

        var removeRes = await svc.RemoveAsync();
        Assert.True(removeRes.Success);
        Assert.Equal(original, fs.ReadAllText(kwinPath));
        Assert.Contains(runner.Calls, c => c.FileName == "qdbus6" && c.Args.Contains("reconfigure"));
    }

    [Fact]
    public async Task ConsentPreview_ListsFilesAndDoesNotRequireAdmin()
    {
        var fs = new FakeFileSystem();
        fs.Env["XDG_CURRENT_DESKTOP"] = "KDE";
        fs.Env["XDG_SESSION_TYPE"] = "wayland";
        var runner = new FakeProcessRunner();
        runner.AvailableCommands.Add("kwriteconfig6");
        runner.AvailableCommands.Add("qdbus6");

        var svc = new LinuxOverlaySetupService(runner, fs, "/home/tester/.local/share/RadialLauncher", "RadialLauncher.App");
        var preview = await svc.GetApplyConsentPreviewAsync();

        Assert.False(preview.RequiresAdmin);
        Assert.Contains(preview.FilesOrKeysTouched, p => p.EndsWith("kwinrulesrc", StringComparison.Ordinal));
        Assert.NotEmpty(preview.Changes);
        Assert.Contains("kwriteconfig6", preview.ScriptPreview);
    }

    [Theory]
    [InlineData("GNOME", "wayland")]
    [InlineData("Hyprland", "wayland")]
    [InlineData("sway", "wayland")]
    public async Task UnsupportedDesktop_MakesZeroChanges_AndReturnsNeedsManualStep(string desktop, string session)
    {
        var fs = new FakeFileSystem();
        fs.Env["XDG_CURRENT_DESKTOP"] = desktop;
        fs.Env["XDG_SESSION_TYPE"] = session;
        var runner = new FakeProcessRunner();

        var svc = new LinuxOverlaySetupService(runner, fs, "/home/tester/.local/share/RadialLauncher");
        var status = await svc.GetStatusAsync();
        var apply = await svc.ApplyAsync();

        Assert.Equal(OverlayStatusState.NeedsManualStep, status.State);
        Assert.Equal("Needs manual step", status.StateLabel);
        Assert.False(apply.Success);
        Assert.Equal(OverlayStatusState.NeedsManualStep, apply.NewState);
        Assert.Empty(runner.Calls);
        Assert.False(fs.FileExists("/home/tester/.config/kwinrulesrc"));
    }

    [Fact]
    public async Task KdeWayland_MissingTools_ReturnsConcreteErrorAndNextStep()
    {
        var fs = new FakeFileSystem();
        fs.Env["XDG_CURRENT_DESKTOP"] = "KDE";
        fs.Env["XDG_SESSION_TYPE"] = "wayland";
        fs.Directories.Add("/home/tester/.config");
        var runner = new FakeProcessRunner(); // neither kwriteconfig6 nor qdbus6

        var svc = new LinuxOverlaySetupService(runner, fs, "/home/tester/.local/share/RadialLauncher");
        var res = await svc.ApplyAsync();

        Assert.False(res.Success);
        Assert.Equal(OverlayStatusState.NeedsAttention, res.NewState);
        Assert.False(string.IsNullOrWhiteSpace(res.ErrorCause));
        Assert.False(string.IsNullOrWhiteSpace(res.NextStep));
    }

    [Fact]
    public async Task KdeWayland_FlatpakWithoutAccess_ReportsExactOverrideCommand()
    {
        var fs = new FakeFileSystem();
        fs.Env["XDG_CURRENT_DESKTOP"] = "KDE";
        fs.Env["XDG_SESSION_TYPE"] = "wayland";
        fs.Env["FLATPAK_ID"] = "io.github.radiallauncher";
        // Notice /home/tester/.config is NOT in fs.Directories -> Flatpak sandbox blocks it

        var runner = new FakeProcessRunner();
        var svc = new LinuxOverlaySetupService(runner, fs, "/home/tester/.var/app/io.github.radiallauncher/data");

        var status = await svc.GetStatusAsync();
        var apply = await svc.ApplyAsync();

        Assert.True(status.IsFlatpak);
        Assert.Equal(OverlayStatusState.NeedsAttention, status.State);
        Assert.Contains("flatpak override --user --filesystem=xdg-config/kwinrulesrc:rw io.github.radiallauncher", status.FlatpakOverrideCommand);
        Assert.False(apply.Success);
        Assert.Contains("flatpak override", apply.NextStep);
    }

    [Fact]
    public async Task Windows_GameExeCheck_AndConsentRemovalWithUndo()
    {
        var fs = new FakeFileSystem();
        var reg = new FakeRegistryAccessor();
        const string gameExe = @"C:\Games\MyGame.exe";
        const string compatKey = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";
        reg.SetHkcuValue(compatKey, gameExe, "~ DISABLEDXMAXIMIZEDWINDOWED HIGHDPIAWARE");

        var svc = new WindowsOverlaySetupService(fs, reg, @"C:\Users\Test\AppData\Local\RadialLauncher", @"C:\App\RadialLauncher.App.exe");

        var check = await svc.CheckGameExeAsync(gameExe);
        Assert.NotNull(check);
        Assert.True(check!.HasCompatibilityFlags);
        Assert.True(check.CanRemoveWithConsent);

        var remFlag = await svc.RemoveGameCompatFlagsAsync(gameExe);
        Assert.True(remFlag.Success);
        Assert.DoesNotContain("DISABLEDXMAXIMIZEDWINDOWED", reg.GetHkcuValue(compatKey, gameExe) ?? string.Empty);

        // Undo via RemoveAsync restores original compat flag
        var undo = await svc.RemoveAsync();
        Assert.True(undo.Success);
        Assert.Equal("~ DISABLEDXMAXIMIZEDWINDOWED HIGHDPIAWARE", reg.GetHkcuValue(compatKey, gameExe));
    }

    [Fact]
    public async Task SelfTest_WithFakeHost_SavesJsonAndTextReports()
    {
        var fs = new FakeFileSystem();
        var reg = new FakeRegistryAccessor();
        var appData = "/home/tester/.local/share/RadialLauncher";
        var svc = new WindowsOverlaySetupService(fs, reg, appData, "RadialLauncher.App.exe");

        await svc.ApplyAsync();
        var report = await svc.SelfTestAsync(new FakeSelfTestHost());

        Assert.True(report.OverallPassed);
        Assert.True(fs.FileExists(Path.Combine(appData, "overlay", "selftest-report.json")));
        Assert.True(fs.FileExists(Path.Combine(appData, "overlay", "selftest-report.txt")));
        Assert.True(await svc.ShouldRunStartupSelfTestAsync());
    }

    [Fact]
    public async Task MacOverlay_BackupAndRemoveLaunchAgent_AndMarksNeedsVerification()
    {
        var fs = new FakeFileSystem { HomeDir = "/Users/tester" };
        var perms = new FakePermissionService();
        var appData = "/Users/tester/Library/Application Support/RadialLauncher";
        var svc = new MacOverlaySetupService(fs, perms, appData, "/Applications/RadialLauncher.app/Contents/MacOS/RadialLauncher.App");

        var apply = await svc.ApplyAsync();
        Assert.True(apply.Success);
        Assert.True(fs.FileExists("/Users/tester/Library/LaunchAgents/com.radiallauncher.app.plist"));

        var report = await svc.SelfTestAsync(new FakeSelfTestHost());
        Assert.True(report.OverallPassed);
        Assert.Contains(report.NeedsVerificationItems, s => s.Contains("needs verification on a real Mac"));

        var remove = await svc.RemoveAsync();
        Assert.True(remove.Success);
        Assert.False(fs.FileExists("/Users/tester/Library/LaunchAgents/com.radiallauncher.app.plist"));
    }
}
