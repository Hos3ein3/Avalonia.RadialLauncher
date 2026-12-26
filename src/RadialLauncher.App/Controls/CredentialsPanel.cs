using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;
using RadialLauncher.Infrastructure.Security;

namespace RadialLauncher.App.Controls;

/// <summary>
/// Settings → Credentials: saved logins for launchers (Steam, Rockstar, Epic, GOG, Ubisoft, EA, Battle.net, Xbox app, any program).
/// Passwords are encrypted in the credential vault; changes are saved at once (they are not part of "Save changes" and never reach menu.json).
/// </summary>
public sealed class CredentialsPanel : UserControl
{
    private CredentialVault? _vault;
    private CredentialAutoFillService? _service;
    private readonly StackPanel _list = new() { Spacing = 12 };
    private readonly TextBlock _storage = new() { FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap };
    private readonly CheckBox _enabled = new() { Content = "Offer to fill my saved logins when a launcher shows its sign-in window", MinHeight = 44, FontWeight = FontWeight.SemiBold };
    private readonly ComboBox _preset = new() { MinWidth = 280, MinHeight = 40 };
    private bool _loading;

    public CredentialsPanel()
    {
        _preset.ItemsSource = CredentialPresets.All.Select(p => p.Name).Append(CredentialPresets.SystemPassword().Name).ToList();
        _preset.SelectedIndex = 0;
        _enabled.IsCheckedChanged += (_, _) => { if (!_loading && _vault is not null) _vault.Enabled = _enabled.IsChecked == true; };

        var add = new Button { Content = "Add login", MinHeight = 40, Margin = new Thickness(8, 0, 0, 0) };
        add.Click += (_, _) => AddPreset();

        var top = Card(
            new TextBlock { Text = "Saved logins", FontSize = 17, FontWeight = FontWeight.SemiBold },
            new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                Opacity = 0.8,
                Text = "Launchers sign you out from time to time. Save your login here and RadialLauncher types it into the sign-in window for you: " +
                       "when the launcher comes to the front showing its sign-in, you are asked (Fill my login) and it types username, Tab, password, Enter. " +
                       "It only types while the launcher's own window is in front, never into other windows."
            },
            _enabled,
            new StackPanel { Orientation = Orientation.Horizontal, Children = { _preset, add } },
            _storage);

        Content = new ScrollViewer
        {
            Content = new StackPanel { Spacing = 14, Margin = new Thickness(0, 10, 0, 0), Children = { top, _list } },
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 0, 14, 40)
        };
    }

    private static Border Card(params Control[] children)
    {
        var sp = new StackPanel { Spacing = 8 };
        foreach (var c in children) sp.Children.Add(c);
        var b = new Border { Child = sp };
        b.Classes.Add("card");
        return b;
    }

    public void Load(CredentialVault vault, CredentialAutoFillService? service)
    {
        _vault = vault;
        _service = service;
        _loading = true;
        _enabled.IsChecked = vault.Enabled;
        _loading = false;
        _storage.Text = "Passwords are encrypted (AES-256). The key is kept by: " + vault.EnsureStorageReady() + ".  Stored separately from your menus: exporting menus never includes passwords.";
        Rebuild();
    }

    private void AddPreset()
    {
        if (_vault is null || _preset.SelectedIndex < 0)
            return;
        CredentialEntry e;
        if (_preset.SelectedIndex >= CredentialPresets.All.Count)
        {
            e = CredentialPresets.SystemPassword();
            if (_vault.Entries().Any(x => x.Id == e.Id))
                return;                  // there is only one
        }
        else
        {
            e = CredentialPresets.All[_preset.SelectedIndex].Clone();
            e.Id = Guid.NewGuid();
        }

        _vault.Upsert(e);
        Rebuild();
    }

    private void Rebuild()
    {
        _list.Children.Clear();
        if (_vault is null)
            return;
        var entries = _vault.Entries();
        if (entries.Count == 0)
            _list.Children.Add(new TextBlock { Text = "No saved logins yet. Pick a launcher above and press Add login.", Opacity = 0.65, Margin = new Thickness(4, 0) });
        foreach (var entry in entries)
            _list.Children.Add(BuildEntry(entry));
    }

    private Control BuildEntry(CredentialEntry entry)
    {
        var vault = _vault!;
        void Save() => vault.Upsert(entry);

        TextBox Field(string watermark, string value, Action<string> set, bool password = false)
        {
            var tb = new TextBox { Text = value, Watermark = watermark, MinHeight = 40, MinWidth = 260 };
            if (password)
                tb.PasswordChar = '•';
            tb.TextChanged += (_, _) =>
            {
                var t = tb.Text ?? string.Empty;
                if (t == value) return;
                value = t;
                set(t);
                Save();
            };
            return tb;
        }

        var name = Field("Name", entry.Name, v => entry.Name = v);
        name.FontWeight = FontWeight.SemiBold;
        var programs = Field("Program names, e.g. steam, steamwebhelper", entry.Programs, v => entry.Programs = v);
        var user = Field("Username or e-mail", entry.Username, v => entry.Username = v);

        var hasPassword = vault.HasPassword(entry.Id);
        var status = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Opacity = 0.8, Margin = new Thickness(10, 0, 0, 0), Text = hasPassword ? "✓ password saved" : "no password saved yet" };
        var pass = new TextBox { MinHeight = 40, MinWidth = 260, PasswordChar = '•', Watermark = hasPassword ? "Type to replace the saved password" : "Password" };
        var savePass = new Button { Content = "Save password", MinHeight = 40 };
        savePass.Click += (_, _) =>
        {
            if (string.IsNullOrEmpty(pass.Text))
                return;
            vault.SetPassword(entry.Id, pass.Text);
            pass.Text = string.Empty;          // the password does not stay in the text box
            status.Text = "✓ password saved";
            pass.Watermark = "Type to replace the saved password";
        };
        var clearPass = new Button { Content = "Forget password", MinHeight = 40 };
        clearPass.Click += (_, _) => { vault.SetPassword(entry.Id, string.Empty); status.Text = "no password saved yet"; pass.Watermark = "Password"; };

        var sequence = Field("{USER}{TAB}{PASS}{ENTER}", entry.Sequence, v => entry.Sequence = v);
        var hints = Field("Window-title words that mean sign-in, e.g. sign in, log in", entry.WindowHints, v => entry.WindowHints = v);

        var offer = new CheckBox { Content = "Offer to fill when its sign-in appears", IsChecked = entry.OfferWhenLoginAppears };
        offer.IsCheckedChanged += (_, _) => { entry.OfferWhenLoginAppears = offer.IsChecked == true; Save(); };
        var silent = new CheckBox { Content = "Fill without asking (only when the window title says it is a sign-in window)", IsChecked = entry.FillWithoutAsking };
        silent.IsCheckedChanged += (_, _) => { entry.FillWithoutAsking = silent.IsChecked == true; Save(); };

        var fillNow = new Button { Content = "Fill now (click its username box first)", MinHeight = 40 };
        fillNow.Click += async (_, _) =>
        {
            if (_service is null) return;
            fillNow.IsEnabled = false;
            await _service.FillAfterCountdownAsync(entry);
            fillNow.IsEnabled = true;
        };
        var remove = new Button { Content = "Remove", MinHeight = 40 };
        var armed = false;
        remove.Click += (_, _) =>
        {
            if (!armed)
            {
                armed = true;
                remove.Content = "Press again to remove";
                return;
            }

            vault.Remove(entry.Id);
            Rebuild();
        };

        Control Row(string label, Control field) => new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("150,*"),
            Children = { new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }, Place(field, 1) }
        };

        if (entry.Id == CredentialPresets.SystemPasswordId)
        {
            // Only a password: "Restart into another OS" (Power menu) uses it for sudo on Linux so it does not ask every time.
            return Card(
                name,
                new TextBlock { Text = "Used by Power → Restart into another OS on Linux (Bazzite and others) so the restart does not ask for your password every time. It is sent to sudo only, never typed anywhere.", FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap },
                Row("Password", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { pass, savePass, clearPass, status } }),
                new WrapPanel { Children = { remove } });
        }

        return Card(
            name,
            Row("Program", programs),
            Row("Username", user),
            Row("Password", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { pass, savePass, clearPass, status } }),
            Row("What is typed", sequence),
            new TextBlock { Text = "{USER} {PASS} {TAB} {ENTER} {SPACE} {ESC} {DELAY 500} - add {DELAY} between steps for launchers that ask for the e-mail first, then the password.", FontSize = 11.5, Opacity = 0.65, TextWrapping = TextWrapping.Wrap },
            Row("Sign-in title", hints),
            offer,
            silent,
            new TextBlock { Text = "“Fill without asking” types the login on its own: use it only for launchers whose sign-in window has a clear title.", FontSize = 11.5, Opacity = 0.65, TextWrapping = TextWrapping.Wrap },
            new WrapPanel { Children = { fillNow, new Border { Width = 8 }, remove } });
    }

    private static Control Place(Control c, int column) { Grid.SetColumn(c, column); return c; }
}
