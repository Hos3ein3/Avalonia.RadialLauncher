using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

/// <summary>
/// Optional KWin helper script installer/uninstaller for KDE Plasma Wayland.
/// Disabled by default; installed only with user consent via the Permissions page.
/// Marks Plasma-specific KWin scripting APIs as "needs verification on this Plasma version".
/// </summary>
public sealed class KWinFocusHelperService
{
    public const string ScriptPluginId = "radiallauncher-focus";

    private readonly IProcessRunner _processRunner;
    private readonly IFileSystem _fs;
    private readonly string _appDataDir;

    public KWinFocusHelperService(IProcessRunner processRunner, IFileSystem fs, string appDataDir)
    {
        _processRunner = processRunner;
        _fs = fs;
        _appDataDir = appDataDir;
    }

    public string GetScriptDirectory() =>
        Path.Combine(_fs.GetUserHomeDirectory(), ".local", "share", "kwin", "scripts", ScriptPluginId);

    public string GetScriptMainPath() =>
        Path.Combine(GetScriptDirectory(), "contents", "code", "main.js");

    public string GetMetadataPath() =>
        Path.Combine(GetScriptDirectory(), "metadata.json");

    public string GetKwinRcPath()
    {
        var xdg = _fs.GetEnvironmentVariable("XDG_CONFIG_HOME");
        var root = string.IsNullOrWhiteSpace(xdg) ? Path.Combine(_fs.GetUserHomeDirectory(), ".config") : xdg;
        return Path.Combine(root, "kwinrc");
    }

    public bool IsInstalled() =>
        _fs.FileExists(GetScriptMainPath()) && _fs.FileExists(GetMetadataPath());

    public OverlayConsentPreview GetInstallConsentPreview()
    {
        return new OverlayConsentPreview(
            "Install Optional KWin Focus Helper",
            "This optional script helps KWin remember the active window on KDE Plasma Wayland when RadialLauncher opens and restore it on close (needs verification on this Plasma version).",
            new[]
            {
                $"Create KWin script files under {GetScriptDirectory()}",
                $"Enable plugin '{ScriptPluginId}' in {GetKwinRcPath()} (backed up first)",
                "Reload KWin via D-Bus (org.kde.KWin /KWin reconfigure)"
            },
            new[] { GetScriptMainPath(), GetMetadataPath(), GetKwinRcPath() },
            RequiresAdmin: false,
            ScriptPreview: BuildKwinMainJs());
    }

    public async Task<OverlayOperationResult> InstallAsync(CancellationToken cancellationToken = default)
    {
        var dir = GetScriptDirectory();
        var codeDir = Path.Combine(dir, "contents", "code");
        _fs.CreateDirectory(codeDir);

        _fs.WriteAllText(GetMetadataPath(), BuildMetadataJson());
        _fs.WriteAllText(GetScriptMainPath(), BuildKwinMainJs());

        var kwinRc = GetKwinRcPath();
        var backupDir = Path.Combine(_appDataDir, "overlay", "backups");
        _fs.CreateDirectory(backupDir);
        string? backupPath = null;
        if (_fs.FileExists(kwinRc))
        {
            backupPath = Path.Combine(backupDir, $"kwinrc.focus.bak.{DateTimeOffset.UtcNow:yyyyMMddHHmmss}");
            _fs.CopyFile(kwinRc, backupPath, overwrite: true);
        }

        var kwrite = _processRunner.CommandExists("kwriteconfig6") ? "kwriteconfig6"
                   : (_processRunner.CommandExists("kwriteconfig5") ? "kwriteconfig5" : null);
        if (kwrite is null)
        {
            return new OverlayOperationResult(
                false,
                OverlayStatusState.NeedsAttention,
                "kwriteconfig6 / kwriteconfig5 not found.",
                ErrorCause: "Missing KDE kconfig CLI tool.",
                NextStep: "Install kf6-kconfig or kconfig and try again.",
                BackupPath: backupPath);
        }

        var res = await _processRunner.RunAsync(kwrite, new[]
        {
            "--file", kwinRc,
            "--group", "Plugins",
            "--key", $"{ScriptPluginId}Enabled",
            "true"
        }, cancellationToken);

        if (!res.Started || res.ExitCode != 0)
        {
            return new OverlayOperationResult(
                false,
                OverlayStatusState.NeedsAttention,
                "Failed to enable KWin focus helper script.",
                ErrorCause: res.StandardError,
                NextStep: "Check permissions on ~/.config/kwinrc.",
                BackupPath: backupPath);
        }

        await ReloadKwinAsync(cancellationToken);
        return new OverlayOperationResult(
            true,
            OverlayStatusState.Ready,
            "Optional KWin Focus Helper installed and enabled (needs verification on this Plasma version).",
            BackupPath: backupPath,
            ScriptPath: GetScriptMainPath());
    }

    public async Task<OverlayOperationResult> UninstallAsync(CancellationToken cancellationToken = default)
    {
        var kwinRc = GetKwinRcPath();
        var kwrite = _processRunner.CommandExists("kwriteconfig6") ? "kwriteconfig6"
                   : (_processRunner.CommandExists("kwriteconfig5") ? "kwriteconfig5" : null);
        if (kwrite is not null && _fs.FileExists(kwinRc))
        {
            await _processRunner.RunAsync(kwrite, new[]
            {
                "--file", kwinRc,
                "--group", "Plugins",
                "--key", $"{ScriptPluginId}Enabled",
                "false"
            }, cancellationToken);
        }

        _fs.DeleteFile(GetScriptMainPath());
        _fs.DeleteFile(GetMetadataPath());

        await ReloadKwinAsync(cancellationToken);
        return new OverlayOperationResult(
            true,
            OverlayStatusState.NotSetUp,
            "Optional KWin Focus Helper uninstalled and disabled.");
    }

    public async Task NotifyMenuOpenedAsync(CancellationToken cancellationToken = default)
    {
        if (!IsInstalled()) return;
        await CallKwinScriptDbusAsync("capturePrevious", cancellationToken);
    }

    public async Task NotifyMenuClosedAsync(CancellationToken cancellationToken = default)
    {
        if (!IsInstalled()) return;
        await CallKwinScriptDbusAsync("restorePrevious", cancellationToken);
    }

    private async Task CallKwinScriptDbusAsync(string method, CancellationToken cancellationToken)
    {
        // needs verification on this Plasma version: KWin D-Bus shortcut/script invocation
        var tool = _processRunner.CommandExists("qdbus6") ? "qdbus6"
                 : (_processRunner.CommandExists("qdbus") ? "qdbus" : null);
        if (tool is not null)
        {
            await _processRunner.RunAsync(tool, new[]
            {
                "org.kde.KWin", $"/Scripting/Script/{ScriptPluginId}", method
            }, cancellationToken);
        }
    }

    private async Task ReloadKwinAsync(CancellationToken cancellationToken)
    {
        if (_processRunner.CommandExists("qdbus6"))
            await _processRunner.RunAsync("qdbus6", new[] { "org.kde.KWin", "/KWin", "reconfigure" }, cancellationToken);
        else if (_processRunner.CommandExists("qdbus"))
            await _processRunner.RunAsync("qdbus", new[] { "org.kde.KWin", "/KWin", "reconfigure" }, cancellationToken);
        else if (_processRunner.CommandExists("busctl"))
            await _processRunner.RunAsync("busctl", new[] { "--user", "call", "org.kde.KWin", "/KWin", "org.kde.KWin", "reconfigure" }, cancellationToken);
    }

    public static string BuildMetadataJson() =>
        """
        {
          "KPlugin": {
            "Name": "RadialLauncher Focus Helper",
            "Description": "Stores workspace.activeWindow on menu open and restores it on close (needs verification on this Plasma version).",
            "Id": "radiallauncher-focus",
            "Version": "1.0.0",
            "License": "MIT"
          },
          "X-Plasma-API": "javascript",
          "X-Plasma-MainScript": "code/main.js"
        }
        """;

    public static string BuildKwinMainJs() =>
        """
        // Optional RadialLauncher KWin Focus Helper (needs verification on this Plasma version)
        var savedWindow = null;

        function capturePrevious() {
            var w = workspace.activeWindow;
            if (w && w.resourceClass !== "RadialLauncher.App") {
                savedWindow = w;
            }
        }

        function restorePrevious() {
            if (savedWindow) {
                workspace.activeWindow = savedWindow;
                savedWindow = null;
            }
        }

        if (typeof registerShortcut === "function") {
            registerShortcut("RadialLauncherCaptureFocus", "RadialLauncher: Capture Focus", "", capturePrevious);
            registerShortcut("RadialLauncherRestoreFocus", "RadialLauncher: Restore Focus", "", restorePrevious);
        }
        """;
}
