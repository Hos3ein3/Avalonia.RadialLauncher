using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class Sdl2InstallService : ISdl2InstallService
{
    private const string WindowsVersion = "2.30.9";

    private readonly IPlatformService _platform;
    private readonly ICommandAvailabilityChecker _commands;

    private readonly IHttpClientFactory? _httpFactory;

    public Sdl2InstallService(IPlatformService platform, ICommandAvailabilityChecker commands, IHttpClientFactory? httpFactory = null)
    {
        _httpFactory = httpFactory;
        _platform = platform;
        _commands = commands;
    }

    public string InstallLabel =>
        _platform.IsMacOS ? "Install SDL2 with Homebrew"
        : _platform.IsWindows ? "Download SDL2.dll"
        : "Install SDL2 with the system package manager";

    public bool IsInstalled()
    {
        string[] candidates = _platform.IsMacOS
            ? ["libSDL2-2.0.dylib", "libSDL2.dylib", "/opt/homebrew/lib/libSDL2-2.0.dylib", "/usr/local/lib/libSDL2-2.0.dylib"]
            : _platform.IsLinux
                ? ["libSDL2-2.0.so.0", "libSDL2.so"]
                : ["SDL2.dll", Path.Combine(_platform.GetAppDataDirectory(), "SDL2.dll")];

        foreach (var lib in candidates)
        {
            if (NativeLibrary.TryLoad(lib, out var handle))
            {
                NativeLibrary.Free(handle);
                return true;
            }
        }

        return false;
    }

    public async Task<LaunchResult> InstallAsync(IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        try
        {
            if (IsInstalled())
                return LaunchResult.Ok();

            var result = _platform.IsMacOS ? await InstallMacAsync(progress, cancellationToken).ConfigureAwait(false)
                : _platform.IsWindows ? await InstallWindowsAsync(progress, cancellationToken).ConfigureAwait(false)
                : await InstallLinuxAsync(progress, cancellationToken).ConfigureAwait(false);

            if (!result.Success)
                return result;

            return IsInstalled()
                ? LaunchResult.Ok()
                : LaunchResult.Fail("The installer finished but SDL2 still cannot be loaded. Restart RadialLauncher and check again.");
        }
        catch (Exception ex)
        {
            return LaunchResult.Fail($"SDL2 installation failed: {ex.Message}");
        }
    }

    // ── macOS: Homebrew ──
    private async Task<LaunchResult> InstallMacAsync(IProgress<string>? progress, CancellationToken ct)
    {
        var brew = new[] { "/opt/homebrew/bin/brew", "/usr/local/bin/brew" }.FirstOrDefault(File.Exists)
                   ?? (_commands.IsCommandAvailable("brew") ? "brew" : null);
        if (brew is null)
        {
            Process.Start(new ProcessStartInfo { FileName = "https://brew.sh", UseShellExecute = true });
            return LaunchResult.Fail("Homebrew is not installed. I opened brew.sh; install it, then press the button again.");
        }

        progress?.Report("Running: brew install sdl2");
        return await RunStreamedAsync(brew, ["install", "sdl2"], progress, ct).ConfigureAwait(false);
    }

    // ── Windows: download SDL2.dll next to the app ──
    private async Task<LaunchResult> InstallWindowsAsync(IProgress<string>? progress, CancellationToken ct)
    {
        var arch = RuntimeInformation.OSArchitecture switch
        {
            Architecture.X64 => "x64",
            Architecture.X86 => "x86",
            _ => null
        };
        if (arch is null)
            return LaunchResult.Fail("No official SDL2 build for this CPU architecture; XInput is used for controllers instead.");

        var url = $"https://github.com/libsdl-org/SDL/releases/download/release-{WindowsVersion}/SDL2-{WindowsVersion}-win32-{arch}.zip";
        progress?.Report($"Downloading {url}");

        using var http = RadialLauncher.Infrastructure.Http.HttpFactory.Create(_httpFactory, TimeSpan.FromMinutes(3));
        await using var zipStream = await http.GetStreamAsync(url, ct).ConfigureAwait(false);
        using var archive = new ZipArchive(zipStream, ZipArchiveMode.Read);
        var entry = archive.GetEntry("SDL2.dll");
        if (entry is null)
            return LaunchResult.Fail("The downloaded archive did not contain SDL2.dll.");

        // Next to the executable when writable, otherwise in the app data folder (the gamepad service checks both).
        foreach (var folder in new[] { AppContext.BaseDirectory, _platform.GetAppDataDirectory() })
        {
            try
            {
                Directory.CreateDirectory(folder);
                var target = Path.Combine(folder, "SDL2.dll");
                await using var input = entry.Open();
                await using var output = File.Create(target);
                await input.CopyToAsync(output, ct).ConfigureAwait(false);
                progress?.Report($"Saved {target}");
                return LaunchResult.Ok();
            }
            catch (UnauthorizedAccessException)
            {
                progress?.Report($"{folder} is not writable, trying the next location…");
            }
        }

        return LaunchResult.Fail("Could not write SDL2.dll to any folder.");
    }

    // ── Linux: package manager through pkexec ──
    private async Task<LaunchResult> InstallLinuxAsync(IProgress<string>? progress, CancellationToken ct)
    {
        (string Tool, string[] Args)? plan = null;
        if (File.Exists("/run/ostree-booted") && _commands.IsCommandAvailable("rpm-ostree"))
            plan = ("rpm-ostree", ["install", "-y", "--idempotent", "SDL2"]);
        else if (_commands.IsCommandAvailable("apt-get"))
            plan = ("apt-get", ["install", "-y", "libsdl2-2.0-0"]);
        else if (_commands.IsCommandAvailable("dnf"))
            plan = ("dnf", ["install", "-y", "SDL2"]);
        else if (_commands.IsCommandAvailable("pacman"))
            plan = ("pacman", ["-S", "--noconfirm", "sdl2"]);
        else if (_commands.IsCommandAvailable("zypper"))
            plan = ("zypper", ["--non-interactive", "install", "libSDL2-2_0-0"]);

        if (plan is null)
            return LaunchResult.Fail("No supported package manager found. Install the SDL2 package (libsdl2 / SDL2) with your distribution.");

        if (!_commands.IsCommandAvailable("pkexec"))
            return LaunchResult.Fail($"Run this in a terminal: sudo {plan.Value.Tool} {string.Join(' ', plan.Value.Args)}");

        progress?.Report($"Running: pkexec {plan.Value.Tool} {string.Join(' ', plan.Value.Args)}");
        var result = await RunStreamedAsync("pkexec", [plan.Value.Tool, .. plan.Value.Args], progress, ct).ConfigureAwait(false);
        if (result.Success && plan.Value.Tool == "rpm-ostree")
            return LaunchResult.Fail("SDL2 was layered into the next boot image. Reboot to finish, then check again.");
        return result;
    }

    private static async Task<LaunchResult> RunStreamedAsync(string file, string[] args, IProgress<string>? progress, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = file,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var a in args)
            psi.ArgumentList.Add(a);

        using var proc = Process.Start(psi);
        if (proc is null)
            return LaunchResult.Fail($"Could not start {file}.");

        string? lastLine = null;
        void OnLine(object? _, DataReceivedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(e.Data))
                return;
            lastLine = e.Data;
            progress?.Report(e.Data);
        }

        proc.OutputDataReceived += OnLine;
        proc.ErrorDataReceived += OnLine;
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();
        await proc.WaitForExitAsync(ct).ConfigureAwait(false);

        return proc.ExitCode == 0
            ? LaunchResult.Ok()
            : LaunchResult.Fail($"{Path.GetFileName(file)} exited with code {proc.ExitCode}. {lastLine}".Trim());
    }
}
