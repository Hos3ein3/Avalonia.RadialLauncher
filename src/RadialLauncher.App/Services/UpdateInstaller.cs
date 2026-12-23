using System.Diagnostics;
using System.IO.Compression;
using System.Text;

namespace RadialLauncher.App.Services;

/// <summary>
/// Downloads a release .zip, unpacks it next to the app and starts a tiny helper script that waits for this process to exit,
/// copies the new files over the install folder and starts the app again. The caller must quit the app after <see cref="PrepareAsync"/> returns true.
/// </summary>
public static class UpdateInstaller
{
    public static async Task<(bool Ok, string Message)> PrepareAsync(string downloadUrl, IProgress<double>? progress, CancellationToken ct = default)
    {
        try
        {
            var work = Path.Combine(Path.GetTempPath(), "RadialLauncher-update-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(work);
            var zipPath = Path.Combine(work, "update.zip");

            using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(20) })
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd("RadialLauncher-Updater/1.0");
                using var resp = await http.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
                resp.EnsureSuccessStatusCode();
                var total = resp.Content.Headers.ContentLength ?? 0;
                await using var src = await resp.Content.ReadAsStreamAsync(ct);
                await using var dst = File.Create(zipPath);
                var buf = new byte[81920];
                long read = 0;
                int n;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    read += n;
                    if (total > 0)
                        progress?.Report(read / (double)total);
                }
            }

            var extract = Path.Combine(work, "new");
            ZipFile.ExtractToDirectory(zipPath, extract);

            // A zip that wraps everything in one folder is unwrapped.
            var payload = extract;
            var dirs = Directory.GetDirectories(payload);
            if (Directory.GetFiles(payload).Length == 0 && dirs.Length == 1)
                payload = dirs[0];

            var installDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var exe = Environment.ProcessPath ?? Path.Combine(installDir, "RadialLauncher");
            var pid = Environment.ProcessId;

            if (OperatingSystem.IsWindows())
            {
                var bat = Path.Combine(work, "apply-update.bat");
                var sb = new StringBuilder();
                sb.AppendLine("@echo off");
                sb.AppendLine($"set PID={pid}");
                sb.AppendLine(":wait");
                sb.AppendLine("tasklist /FI \"PID eq %PID%\" 2>NUL | find \"%PID%\" >NUL");
                sb.AppendLine("if not errorlevel 1 (timeout /t 1 /nobreak >NUL & goto wait)");
                sb.AppendLine($"xcopy \"{payload}\\*\" \"{installDir}\\\" /E /Y /I /Q >NUL");
                sb.AppendLine($"start \"\" \"{exe}\"");
                File.WriteAllText(bat, sb.ToString());
                Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"{bat}\"") { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
            }
            else
            {
                var sh = Path.Combine(work, "apply-update.sh");
                var sb = new StringBuilder();
                sb.AppendLine("#!/bin/sh");
                sb.AppendLine($"while kill -0 {pid} 2>/dev/null; do sleep 1; done");
                sb.AppendLine($"cp -R \"{payload}/.\" \"{installDir}/\"");
                sb.AppendLine($"chmod +x \"{exe}\" 2>/dev/null");
                sb.AppendLine($"nohup \"{exe}\" >/dev/null 2>&1 &");
                File.WriteAllText(sh, sb.ToString().Replace("\r\n", "\n"));
                Process.Start(new ProcessStartInfo("/bin/sh", $"\"{sh}\"") { UseShellExecute = false, CreateNoWindow = true });
            }

            return (true, "Update downloaded. RadialLauncher will restart.");
        }
        catch (Exception ex)
        {
            return (false, "Update failed: " + ex.Message);
        }
    }
}
