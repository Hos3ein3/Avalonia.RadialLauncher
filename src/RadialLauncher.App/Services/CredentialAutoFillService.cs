using Avalonia.Threading;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;
using RadialLauncher.Infrastructure.Security;

namespace RadialLauncher.App.Services;

/// <summary>
/// Types a saved login into a launcher's sign-in window. It watches which program is in front; when a launcher that has a saved login
/// shows what looks like its sign-in window, it raises <see cref="OfferFill"/> (the user confirms), or fills straight away when that entry
/// is set to fill without asking. Typing only happens while the launcher's own window is in front, never into an unrelated window.
/// </summary>
public sealed class CredentialAutoFillService : IDisposable
{
    private readonly CredentialVault _vault;
    private readonly ISyntheticInputService _input;
    private Timer? _timer;
    private string? _lastProgram;
    private bool _lastSignIn;
    private readonly Dictionary<Guid, DateTime> _lastOffer = new();
    private volatile bool _busy;

    public CredentialVault Vault => _vault;

    /// <summary>UI thread: a launcher shows its sign-in window; ask the user whether to fill.</summary>
    public event Action<CredentialEntry>? OfferFill;
    /// <summary>UI thread: short status text ("Click the username box…", "Filled Steam").</summary>
    public event Action<string>? Notify;

    public CredentialAutoFillService(CredentialVault vault, ISyntheticInputService input)
    {
        _vault = vault;
        _input = input;
    }

    public void Start()
    {
        _timer ??= new Timer(_ => Tick(), null, 2000, 1500);
    }

    private void Tick()
    {
        try
        {
            if (_busy || !_vault.Enabled)
                return;

            var program = ForegroundProcess.CurrentName();
            var title = ForegroundProcess.CurrentTitle();
            if (string.IsNullOrWhiteSpace(program))
            {
                _lastProgram = null;
                return;
            }

            var entry = _vault.Entries().FirstOrDefault(e =>
                e.OfferWhenLoginAppears && !string.IsNullOrWhiteSpace(e.Username) && e.MatchesProgram(program) && _vault.HasPassword(e.Id));
            if (entry is null)
            {
                _lastProgram = program;
                _lastSignIn = false;
                return;
            }

            // Where the title is known it must say "sign in"; where it is unknown the user is always asked.
            var signIn = title is null || entry.TitleLooksLikeSignIn(title);
            var changed = !string.Equals(program, _lastProgram, StringComparison.OrdinalIgnoreCase) || (signIn && !_lastSignIn);
            _lastProgram = program;
            _lastSignIn = signIn;
            if (!signIn || !changed)
                return;

            if (_lastOffer.TryGetValue(entry.Id, out var at) && (DateTime.UtcNow - at).TotalSeconds < 120)
                return;
            _lastOffer[entry.Id] = DateTime.UtcNow;

            var silent = entry.FillWithoutAsking && title is not null;
            Dispatcher.UIThread.Post(() =>
            {
                if (silent)
                    _ = FillAsync(entry, settleMs: 1200);
                else
                    OfferFill?.Invoke(entry);
            });
        }
        catch
        {
            // the watcher must never take the app down
        }
    }

    /// <summary>Types the login into the window in front, if it is the entry's program. Returns false (with a message) when it is not.</summary>
    public async Task<bool> FillAsync(CredentialEntry entry, int settleMs = 900)
    {
        if (_busy)
            return false;
        _busy = true;
        try
        {
            var password = _vault.GetPassword(entry.Id);
            if (string.IsNullOrEmpty(password))
            {
                Notify?.Invoke($"No password saved for {entry.Name}.");
                return false;
            }

            await Task.Delay(settleMs);          // let the launcher's window take the focus back from the prompt
            var program = ForegroundProcess.CurrentName();
            if (!string.IsNullOrWhiteSpace(entry.Programs) && !entry.MatchesProgram(program))
            {
                Notify?.Invoke($"{entry.Name} is not in front, so nothing was typed. Click its sign-in window and try again.");
                return false;
            }

            await AutoType.RunAsync(_input, entry.Username, password, entry.Sequence);
            Notify?.Invoke($"Filled the login for {entry.Name}.");
            return true;
        }
        catch (Exception ex)
        {
            Notify?.Invoke($"Could not fill {entry.Name}: {ex.Message}");
            return false;
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>From Settings: counts down so you can click the username box of the launcher, then types.</summary>
    public async Task FillAfterCountdownAsync(CredentialEntry entry, int seconds = 4)
    {
        for (var i = seconds; i > 0; i--)
        {
            Notify?.Invoke($"Click the username box of {entry.Name}… typing in {i}");
            await Task.Delay(1000);
        }

        await FillAsync(entry, settleMs: 100);
    }

    public void Dispose() => _timer?.Dispose();
}
