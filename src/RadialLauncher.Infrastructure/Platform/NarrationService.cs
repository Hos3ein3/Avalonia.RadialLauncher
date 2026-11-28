using System.Diagnostics;
using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class NarrationService : INarrationService
{
    private Process? _currentProc;
    public bool IsAvailable { get; }
    public string AvailabilityReason { get; }

    public NarrationService()
    {
        if (OperatingSystem.IsWindows())
        {
            IsAvailable = true;
            AvailabilityReason = "Windows SAPI / System.Speech available.";
        }
        else if (OperatingSystem.IsMacOS())
        {
            IsAvailable = File.Exists("/usr/bin/say");
            AvailabilityReason = IsAvailable ? "macOS 'say' speech synthesizer available." : "macOS '/usr/bin/say' not found.";
        }
        else if (OperatingSystem.IsLinux())
        {
            var hasSpdSay = CommandExists("spd-say");
            var hasEspeak = CommandExists("espeak-ng") || CommandExists("espeak");
            IsAvailable = hasSpdSay || hasEspeak;
            AvailabilityReason = hasSpdSay
                ? "Linux speech-dispatcher (spd-say) available."
                : (hasEspeak ? "Linux espeak available." : "No TTS engine found (install speech-dispatcher / spd-say or espeak-ng).");
        }
        else
        {
            IsAvailable = false;
            AvailabilityReason = "TTS narration is not supported on this OS.";
        }
    }

    public void Speak(string text, string? languageCode = null)
    {
        if (!IsAvailable || string.IsNullOrWhiteSpace(text))
            return;

        var clean = text.Replace("\"", " ").Replace("'", " ").Trim();
        if (clean.Length == 0)
            return;

        try
        {
            try { _currentProc?.Kill(); } catch { }
            _currentProc?.Dispose();
            _currentProc = null;

            if (OperatingSystem.IsMacOS())
            {
                var voiceArg = languageCode?.StartsWith("fa", StringComparison.OrdinalIgnoreCase) == true ? "" :
                               languageCode?.StartsWith("it", StringComparison.OrdinalIgnoreCase) == true ? "-v Alice " :
                               languageCode?.StartsWith("nl", StringComparison.OrdinalIgnoreCase) == true ? "-v Xander " : "";
                _currentProc = Process.Start(new ProcessStartInfo
                {
                    FileName = "/usr/bin/say",
                    Arguments = $"{voiceArg}\"{clean}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
            }
            else if (OperatingSystem.IsLinux())
            {
                var exe = CommandExists("spd-say") ? "spd-say" : (CommandExists("espeak-ng") ? "espeak-ng" : "espeak");
                _currentProc = Process.Start(new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = $"\"{clean}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
            }
            else if (OperatingSystem.IsWindows())
            {
                var psScript = $"Add-Type -AssemblyName System.Speech; $s = New-Object System.Speech.Synthesis.SpeechSynthesizer; $s.Speak('{clean.Replace("'", "")}')";
                _currentProc = Process.Start(new ProcessStartInfo
                {
                    FileName = "powershell",
                    Arguments = $"-NoProfile -NonInteractive -Command \"{psScript}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
            }
        }
        catch
        {
            // Ignore TTS invocation errors.
        }
    }

    private static bool CommandExists(string name)
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            if (File.Exists(Path.Combine(dir, name)))
                return true;
        }
        return false;
    }
}
