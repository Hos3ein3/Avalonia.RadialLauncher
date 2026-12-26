using System.Security.Cryptography;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;
using RadialLauncher.Infrastructure.Security;
using Xunit;

namespace RadialLauncher.Tests;

public class CredentialVaultTests
{
    private static string TempDir() => Path.Combine(Path.GetTempPath(), "vault-test-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void PasswordIsEncryptedOnDiskAndComesBack()
    {
        var dir = TempDir();
        var key = RandomNumberGenerator.GetBytes(32);
        var vault = new CredentialVault(dir, () => key);
        var entry = new CredentialEntry { Name = "Steam", Programs = "steam", Username = "player1" };
        vault.Upsert(entry);
        vault.SetPassword(entry.Id, "S3cret!pässword");

        var onDisk = File.ReadAllText(Path.Combine(dir, "credentials.json"));
        Assert.DoesNotContain("S3cret", onDisk);
        Assert.Contains("player1", onDisk);

        // a fresh vault object with the same key reads it back
        var again = new CredentialVault(dir, () => key);
        Assert.True(again.HasPassword(entry.Id));
        Assert.Equal("S3cret!pässword", again.GetPassword(entry.Id));
        Assert.Equal("player1", again.Entries().Single().Username);
        Directory.Delete(dir, true);
    }

    [Fact]
    public void WrongKeyCannotReadAndDamagedDataIsTreatedAsMissing()
    {
        var dir = TempDir();
        var vault = new CredentialVault(dir, () => RandomNumberGenerator.GetBytes(32));
        var e = new CredentialEntry { Name = "X" };
        vault.Upsert(e);
        vault.SetPassword(e.Id, "pw");
        var other = new CredentialVault(dir, () => RandomNumberGenerator.GetBytes(32));
        Assert.Null(other.GetPassword(e.Id));
        Directory.Delete(dir, true);
    }

    [Fact]
    public void RemoveAndClearPasswordWork()
    {
        var dir = TempDir();
        var vault = new CredentialVault(dir, () => new byte[32]);
        var e = new CredentialEntry { Name = "X" };
        vault.Upsert(e);
        vault.SetPassword(e.Id, "pw");
        vault.SetPassword(e.Id, "");
        Assert.False(vault.HasPassword(e.Id));
        vault.Remove(e.Id);
        Assert.Empty(vault.Entries());
        Directory.Delete(dir, true);
    }

    [Fact]
    public void RoundTripNeedsTheRightKey()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var blob = CredentialVault.Encrypt("hello", key);
        Assert.Equal("hello", CredentialVault.Decrypt(blob, key));
        Assert.ThrowsAny<CryptographicException>(() => CredentialVault.Decrypt(blob, RandomNumberGenerator.GetBytes(32)));
    }

    private sealed class Rec : ISyntheticInputService
    {
        public List<string> Log = new();
        public void MoveMouseRelative(int dx, int dy) { }
        public void MouseButton(bool isRightButton, bool isDown) { }
        public void MouseWheel(int delta) { }
        public void SendKeyTap(string keyName) => Log.Add("key:" + keyName);
        public void SendText(string text) => Log.Add("text:" + text);
        public void KeyEvent(string keyName, bool isDown) { }
        public void MouseButtonEx(int button, bool isDown) { }
    }

    [Fact]
    public async Task AutoTypeFollowsTheSequence()
    {
        var o = new Rec();
        var delays = new List<int>();
        await AutoType.RunAsync(o, "me@x.com", "pw1", "{USER}{TAB}{PASS}{DELAY 500}{ENTER}", ms => { delays.Add(ms); return Task.CompletedTask; });
        Assert.Equal(new[] { "text:me@x.com", "key:Tab", "text:pw1", "key:Enter" }, o.Log);
        Assert.Contains(500, delays);
    }

    [Fact]
    public void SequenceParserKeepsLiteralTextAndUnknownBraces()
    {
        var steps = AutoType.Parse("pre-{USER}{NOPE}-{SHIFT+TAB}");
        Assert.IsType<AutoType.Text>(steps[0]);
        Assert.IsType<AutoType.User>(steps[1]);
        Assert.Equal("{NOPE}-", ((AutoType.Text)steps[2]).Value);
        Assert.Equal("Shift+Tab", ((AutoType.Key)steps[3]).Name);
    }

    [Fact]
    public void EntryMatchesProgramsAndSignInTitles()
    {
        var e = CredentialPresets.All.First(p => p.Name == "Steam").Clone();
        Assert.True(e.MatchesProgram("steam"));
        Assert.True(e.MatchesProgram("C:\\Program Files\\Steam\\steamwebhelper.exe"));
        Assert.False(e.MatchesProgram("chrome"));
        Assert.True(e.TitleLooksLikeSignIn("Sign in to Steam"));
        Assert.False(e.TitleLooksLikeSignIn("Library"));
        Assert.False(e.TitleLooksLikeSignIn(null));
    }
}

public class CredentialsPanelTests
{
    [Avalonia.Headless.XUnit.AvaloniaFact]
    public void PanelListsEntriesAndSavesWithoutExposingThePassword()
    {
        var dir = Path.Combine(Path.GetTempPath(), "cred-panel-" + Guid.NewGuid().ToString("N"));
        var vault = new CredentialVault(dir, () => new byte[32]);
        var entry = CredentialPresets.All.First(p => p.Name == "Steam").Clone();
        entry.Username = "player1";
        vault.Upsert(entry);
        vault.SetPassword(entry.Id, "pw-123");

        var panel = new RadialLauncher.App.Controls.CredentialsPanel();
        panel.Load(vault, null);
        var window = new Avalonia.Controls.Window { Width = 1000, Height = 1100, Content = panel };
        window.Show();
        for (var i = 0; i < 3; i++) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }

        var dirShots = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        if (!string.IsNullOrEmpty(dirShots))
            Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(window)?.Save(Path.Combine(dirShots, "credentials-panel.png"));

        // the password never appears in any text on screen
        var texts = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<Avalonia.Controls.TextBlock>().Select(t => t.Text ?? "");
        Assert.DoesNotContain(texts, t => t.Contains("pw-123"));
        Assert.Single(vault.Entries());
        window.Close();
        Directory.Delete(dir, true);
    }
}
