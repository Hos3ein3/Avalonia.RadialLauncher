using Avalonia.Controls;
using Avalonia.Media;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.App.Views.PS5;

namespace RadialLauncher.App.Views;

/// <summary>
/// What the quick Settings of the console themes show and change, without any drawing: the categories (Controllers, Devices, Network, Sound,
/// Screen and Video, Accessibility, Theme, Notifications, Store and Games, Users and Accounts, System), their rows (switches, sliders, choices,
/// texts, actions), the pages behind the controllers (one controller, mouse, button mapping, profile per game), and everything they do to the settings.
/// A theme's page (PlayStation 5, Xbox Series X|S) draws the rows its own way and answers the few things only a window can do: ask for a text,
/// open a sub page, make the live controller view.
/// </summary>
public sealed class QuickSettingsModel
{
    private readonly AppSettings _s;
    private readonly Ps5SettingsHost _host;

    public QuickSettingsModel(AppSettings settings, Ps5SettingsHost host)
    {
        _s = settings;
        _host = host;
    }

    public AppSettings Settings => _s;

    /// <summary>The theme picked in the Theme dropdown and not yet applied (null: none). While it is set, the page offers "Apply and restart".</summary>
    public MenuStyleMode? PendingMenuStyle { get; private set; }
    public event Action? PendingChanged;

    /// <summary>"Apply and restart": the launcher asks once more (a dialog of the theme), then switches and restarts.</summary>
    public void ApplyPendingStyle()
    {
        if (PendingMenuStyle is { } mode)
            _host.ChangeMenuStyle?.Invoke(mode);
    }
    public bool Changed { get; set; }
    public List<Category> Categories { get; set; } = new();

    /// <summary>The rows of a category were replaced (it should be drawn again when it is the one on screen).</summary>
    public event Action<string>? RowsChanged;
    /// <summary>The theme's colours were edited (the page should wear them).</summary>
    public event Action? ThemeChanged;
    /// <summary>Lines about the displays ("Display 1 · 2560×1440 · main"): only a window can read the screens.</summary>
    public Func<IReadOnlyList<string>> DisplayLines { get; set; } = () => Array.Empty<string>();
    /// <summary>Asks for a short text: title, current text, what to do with the answer, longest length.</summary>
    public Action<string, string, Action<string>, int>? PromptText { get; set; }
    /// <summary>Makes the live view of a controller (the reader, the device name).</summary>
    public Func<IGamepadInputService?, string?, Control>? LiveFactory { get; set; }
    /// <summary>Opens another page (title, its categories built from a fresh model, what to do when it closes with "something changed").</summary>
    public Action<string, Func<QuickSettingsModel, List<Category>>, Action<bool>>? PageRequested { get; set; }

    public abstract record Row(string Label);
    public sealed record Toggle(string Label, Func<bool> Get, Action<bool> Set) : Row(Label);
    public sealed record Slider(string Label, int Min, int Max, int Step, Func<int> Get, Action<int> Set, string Unit = "%", Func<int, string>? Format = null) : Row(Label);
    public sealed record TextRow(string Label, Func<string> Get, Action<string> Set, int Max = 32) : Row(Label);
    /// <summary>A block of the page that is not a setting (the live controller), as tall as it needs.</summary>
    public sealed record LiveRow(string Label, Func<Control> Build) : Row(Label);
    public sealed record Choice(string Label, IReadOnlyList<string> Options, Func<int> Get, Action<int> Set) : Row(Label);
    public sealed record ActionRow(string Label, Action? Run) : Row(Label);
    public sealed record Info(string Label) : Row(Label);
    public sealed class Category(string icon, string name, IEnumerable<Row> rows)
    {
        public string Icon { get; } = icon;
        public string Name { get; } = name;
        public List<Row> Rows { get; set; } = rows.ToList();
    }


    private string _netStatus = "Not tested yet";
    private IReadOnlyList<WifiNetwork>? _wifi;
    private bool _netBusy;
    private bool? _wifiOn;
    private string _scanStatus = "Looks for installed games in Steam, Epic, GOG and the other libraries of this computer.";

    private static readonly string[] ModeNames = { "Follow the system", "Light", "Dark" };

    private static readonly string[] ColorAccents = { "None", "Blue", "Orange", "Vermilion" };

    private void EditTheme(Action<ConsoleStyleSettings> edit)
    {
        var cs = _s.ConsoleStyleFor(Ps5Tokens.Style);
        edit(cs);
        _s.ConsoleStyles ??= new();
        _s.ConsoleStyles[ConsoleStyles.Key(Ps5Tokens.Style)] = cs;
        ThemeChanged?.Invoke();
    }

    private void EditMedia(Action<ThemeMediaSettings> edit)
    {
        _s.ThemeMedia ??= new();
        var key = ConsoleStyles.Key(Ps5Tokens.Style);
        var media = _s.ThemeMedia.TryGetValue(key, out var existing) && existing is not null ? existing : new ThemeMediaSettings();
        edit(media);
        _s.ThemeMedia[key] = media;
    }

    private List<Row> ThemeRows()
    {
        var presets = ConsoleStyles.Presets(Ps5Tokens.Style);
        var names = presets.Select(x => x.Name).Append("Custom").ToList();
        int Current()
        {
            var cs = _s.ConsoleStyleFor(Ps5Tokens.Style);
            for (var i = 0; i < presets.Count; i++)
                if (string.Equals(presets[i].BackgroundTop, cs.BackgroundTop, StringComparison.OrdinalIgnoreCase) && string.Equals(presets[i].BackgroundBottom, cs.BackgroundBottom, StringComparison.OrdinalIgnoreCase))
                    return i;
            return presets.Count;
        }

        var styles = Enum.GetValues<MenuStyleMode>();
        var styleNames = styles.Select(m => m == MenuStyleMode.Auto ? "Automatic" : RadialLauncher.App.Controls.ThemeMediaPanel.PrettyName(m)).ToList();
        var themeRows = new List<Row>
        {
            // the theme itself (the same list as Settings → Themes): choosing another one asks "apply and restart?" first
            // picking only marks the wish: "Apply and restart" then appears in the hint bar, and only that asks the question
            new Choice("Theme", styleNames, () => Math.Max(0, Array.IndexOf(styles, PendingMenuStyle ?? _s.MenuStyle)), i =>
            {
                PendingMenuStyle = styles[i] == _s.MenuStyle ? null : styles[i];
                PendingChanged?.Invoke();
            }),
            // light or dark windows (the same switch as Settings → Themes)
            new Choice("Dark / Light", ModeNames, () => (int)_s.Theme, i => { _s.Theme = (ThemePreference)i; ThemeChanged?.Invoke(); }),
            new Choice("Background", names, Current, i =>
            {
                if (i < presets.Count)
                    EditTheme(cs =>
                    {
                        cs.BackgroundTop = presets[i].BackgroundTop;
                        cs.BackgroundBottom = presets[i].BackgroundBottom;
                        cs.Accent = presets[i].Accent;
                        var d = ConsoleStyles.Default(Ps5Tokens.Style);
                        cs.Card = string.Equals(d.BackgroundTop, presets[i].BackgroundTop, StringComparison.OrdinalIgnoreCase) ? d.Card : ConsoleStyles.CardFor(presets[i].BackgroundTop);   // the tiles follow the background
                    });
            }),
            new Slider("Size of the tiles", 110, 260, 10, () => _s.ConsoleStyleFor(Ps5Tokens.Style).TileSizePx, v => EditTheme(cs => cs.TileSizePx = v), " px")
        };
        themeRows.AddRange(ThemeMediaRows());          // startup animation, loading animation, sounds and music of this theme
        themeRows.Add(new ActionRow($"Back to the {ConsoleStyles.DisplayName(Ps5Tokens.Style)} default", () =>
            {
                var d = ConsoleStyles.Default(Ps5Tokens.Style);
                EditTheme(cs => { cs.BackgroundTop = d.BackgroundTop; cs.BackgroundBottom = d.BackgroundBottom; cs.Accent = d.Accent; cs.TileSizePx = d.TileSizePx; });
                Changed = true;
                SetRows("Theme", ThemeRows());
            }));                  // the reset button is the last row
        return themeRows;
    }

    private static readonly IReadOnlyList<string> LoadingAnimationNames =
        new[] { "Off", "Default (Features & System)" }.Concat(RadialLauncher.Core.Models.SplashAnimations.LoadingChoices.Select(a => a.Name)).ToList();

    private static readonly IReadOnlyList<string> MusicModes = new[] { "Off", "System general", "Theme related", "Random" };

    private List<Row> SoundRows()
    {
        var sounds = _host.Sounds();
        var music = new List<string> { "None chosen (set it in Settings → Themes)" };
        music.AddRange(sounds.Select(x => x.Name));
        var navProfiles = NavigationSounds.All.Where(x => !string.Equals(x.Id, NavigationSounds.Off, StringComparison.OrdinalIgnoreCase)).ToList();
        var nav = new List<string> { "Off", "Default for this theme" };
        nav.AddRange(navProfiles.Select(x => x.Name));
        var key = ConsoleStyles.Key(Ps5Tokens.Style);
        ThemeMediaSettings Media() => _s.ThemeMedia is not null && _s.ThemeMedia.TryGetValue(key, out var m) && m is not null ? m : new ThemeMediaSettings();

        return new List<Row>
        {
            new Slider("Sound volume", 0, 100, 5, () => _s.SoundVolumePercent, v => _s.SoundVolumePercent = v)
        };
    }

    /// <summary>Startup, loading and sound of the theme: what plays when RadialLauncher starts, while an app loads and while the menu is open (Settings → Themes has the same).</summary>
    private List<Row> ThemeMediaRows()
    {
        var sounds = _host.Sounds();
        var music = new List<string> { "None chosen (set it in Settings → Themes)" };
        music.AddRange(sounds.Select(x => x.Name));
        var navProfiles = NavigationSounds.All.Where(x => !string.Equals(x.Id, NavigationSounds.Off, StringComparison.OrdinalIgnoreCase)).ToList();
        var nav = new List<string> { "Off", "Default for this theme" };
        nav.AddRange(navProfiles.Select(x => x.Name));
        var key = ConsoleStyles.Key(Ps5Tokens.Style);
        ThemeMediaSettings Media() => _s.ThemeMedia is not null && _s.ThemeMedia.TryGetValue(key, out var m) && m is not null ? m : new ThemeMediaSettings();

        return new List<Row>
        {
            new Choice("Startup animation", StartupAnimationNames, () => StartupAnimationIndex(_s), i => SetStartupAnimation(_s, i)),
            // the loading screen is one choice: Off, or which animation (Default = Settings → Features & System, Theme, Random, any of them)
            new Choice("Loading animation", LoadingAnimationNames, () =>
            {
                if (!ThemeMediaResolver.Resolve(_s, Ps5Tokens.Style).LoadingEnabled)
                    return 0;
                var id = Media().LoadingAnimationId;
                var i = SplashAnimations.LoadingChoices.ToList().FindIndex(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));
                return string.IsNullOrEmpty(id) || i < 0 ? 1 : i + 2;
            }, i => EditMedia(m =>
            {
                if (i == 0) { m.Loading = ThemeToggle.Off; return; }                 // no loading screen for this theme
                m.Loading = i == 1 ? ThemeToggle.UseGeneral : ThemeToggle.On;           // Default follows Features & System; any animation shows it
                m.LoadingAnimationId = i == 1 ? string.Empty : SplashAnimations.LoadingChoices[i - 2].Id;
            })),
            new Choice("Move and select sound", nav, () =>
            {
                var id = Media().NavigationSound;
                if (!_s.EnableSoundFeedback || string.Equals(id, NavigationSounds.Off, StringComparison.OrdinalIgnoreCase))
                    return 0;                                                                   // Off
                var i = navProfiles.FindIndex(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
                return i < 0 ? 1 : i + 2;                                                       // 1 = the default of this theme
            }, i =>
            {
                if (i == 0) { EditMedia(m => m.NavigationSound = NavigationSounds.Off); return; }
                _s.EnableSoundFeedback = true;                                                  // picking a sound also turns the sound on
                EditMedia(m => m.NavigationSound = i == 1 ? string.Empty : navProfiles[i - 2].Id);
                SoundPreviewHost.Current?.Preview(i == 1 ? NavigationSounds.DefaultFor(Ps5Tokens.Style) : navProfiles[i - 2].Id);        // hear the choice straight away
            }),
            // the same three choices as Settings → Themes → (this theme) → sounds: Off, the general (system) one, or the theme's own file
            new Choice("Background music while the menu is open", MusicModes, () =>
            {
                var m = Media();
                return m.BackgroundSound switch
                {
                    ThemeSoundKind.None => 0,
                    ThemeSoundKind.General => 1,
                    ThemeSoundKind.File => 2,
                    ThemeSoundKind.Random => 3,
                    _ => _s.EnableMenuBackgroundSound && !string.IsNullOrWhiteSpace(_s.MenuBackgroundSoundPath) ? 1 : 0       // the default follows the general setting
                };
            }, i => EditMedia(m => m.BackgroundSound = i switch { 0 => ThemeSoundKind.None, 1 => ThemeSoundKind.General, 2 => ThemeSoundKind.File, _ => ThemeSoundKind.Random })),
            new Choice("Theme music for the menu (a file)", music, () =>
            {
                var path = Media().BackgroundSoundPath;
                var i = sounds.ToList().FindIndex(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase));
                return i < 0 ? 0 : i + 1;
            }, i => EditMedia(m =>
            {
                m.BackgroundSoundPath = i == 0 ? string.Empty : sounds[i - 1].Path;
                if (i > 0)
                    m.BackgroundSound = ThemeSoundKind.File;                      // choosing a file makes it the theme's music
            })),
            new Choice("Play music on startup", MusicModes, () =>
            {
                var m = Media();
                return m.StartupSound switch
                {
                    ThemeSoundKind.None => 0,
                    ThemeSoundKind.General => 1,
                    ThemeSoundKind.File => 2,
                    ThemeSoundKind.Random => 3,
                    _ => _s.EnableSplashSound ? 1 : 0                                  // the default follows the general setting
                };
            }, i => EditMedia(m => m.StartupSound = i switch { 0 => ThemeSoundKind.None, 1 => ThemeSoundKind.General, 2 => ThemeSoundKind.File, _ => ThemeSoundKind.Random })),
            new Choice("Theme music for the startup (a file)", music, () =>
            {
                var path = Media().StartupSoundPath;
                var i = sounds.ToList().FindIndex(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase));
                return i < 0 ? 0 : i + 1;
            }, i => EditMedia(m =>
            {
                m.StartupSoundPath = i == 0 ? string.Empty : sounds[i - 1].Path;
                if (i > 0)
                    m.StartupSound = ThemeSoundKind.File;
            })),
            new Info(sounds.Count == 0 ? "No sound files found: add some under Settings → Features & System." : $"{sounds.Count} sound file(s) to choose from")
        };
    }

    private List<Row> DeviceRows()
    {
        var rows = new List<Row>();
        var lines = _host.Devices();
        foreach (var line in lines)
            rows.Add(new Info(line));
        foreach (var line in DisplayLines())
            rows.Add(new Info(line));

        if (rows.Count == 0)
            rows.Add(new Info("No device reported anything"));
        rows.Add(new ActionRow("Refresh the list", () => SetRows("Devices", DeviceRows())));
        return rows;
    }

    private void Say(string title, string message) => _host.Notify?.Invoke(title, message);

    private List<Row> NetworkRows()
    {
        var rows = new List<Row> { new Info("Internet · " + _netStatus) };
        var net = _host.Network;
        if (net is null)
        {
            rows.Add(new Info("The network is not available here"));
            return rows;
        }

        rows.Add(new ActionRow(_netBusy ? "Working…" : "Test the connection", async () => await RunNetwork(async () => _netStatus = await net.TestAsync())));
        rows.Add(new ActionRow("Look for Wi-Fi networks", async () => await RunNetwork(async () => _wifi = await net.ScanWifiAsync())));
        if (_wifi is not null)
        {
            if (_wifi.Count == 0)
                rows.Add(new Info("No Wi-Fi network found"));
            foreach (var w in _wifi.Take(12))
            {
                var wifi = w;
                rows.Add(new ActionRow(
                    $"{(wifi.Connected ? "● " : string.Empty)}{wifi.Name}{(wifi.SignalPercent is { } sig ? $" · {sig}%" : string.Empty)}{(string.IsNullOrWhiteSpace(wifi.Security) ? string.Empty : " · " + wifi.Security)}",
                    async () => await RunNetwork(async () =>
                    {
                        var message = await net.ConnectWifiAsync(wifi.Name);
                        Say("Wi-Fi", message);
                        _wifi = await net.ScanWifiAsync();
                    })));
            }
        }

        foreach (var a in net.Adapters())
            rows.Add(new Info(NetworkService.Describe(a)));

        // one button for the radio: it offers the opposite of what it is now (Windows cannot switch it from here: no button)
        if (_wifiOn is { } on)
            rows.Add(new ActionRow(on ? "Turn Wi-Fi off" : "Turn Wi-Fi on", async () => await RunNetwork(async () =>
            {
                Say("Wi-Fi", await net.SetWifiPowerAsync(!on));
                _wifiOn = await net.GetWifiPowerAsync() ?? !on;
                if (_wifiOn == false)
                    _wifi = null;
            })));

        rows.Add(new ActionRow("Network settings of the system", net.OpenSystemSettings));
        return rows;
    }

    public async Task LoadWifiStateAsync()
    {
        if (_host.Network is not { } net)
            return;
        bool? on;
        try { on = await Task.Run(() => net.GetWifiPowerAsync()); }
        catch { on = null; }
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (_wifiOn == on)
                return;
            _wifiOn = on;
            SetRows("Network", NetworkRows());
        });
    }

    /// <summary>Runs a network job without freezing the page, then draws the network rows again (the focus stays where it was).</summary>
    private async Task RunNetwork(Func<Task> job)
    {
        if (_netBusy)
            return;
        _netBusy = true;
        SetRows("Network", NetworkRows());
        try { await Task.Run(job); }
        catch (Exception ex) { _netStatus = ex.Message; }
        finally { _netBusy = false; }
        Avalonia.Threading.Dispatcher.UIThread.Post(() => SetRows("Network", NetworkRows()));
    }

    /// <summary>Replaces the rows of a category (a list that arrived later); the page that shows it redraws it when it is the one on screen.</summary>
    public void SetRows(string category, IEnumerable<Row> rows)
    {
        var cat = Categories.FirstOrDefault(c => c.Name == category);
        if (cat is null)
            return;
        cat.Rows = rows.ToList();
        RowsChanged?.Invoke(category);
    }

    /// <summary>"Off", then "Theme" (the animation of the menu theme in use) and every animation.</summary>
    private static readonly IReadOnlyList<string> StartupAnimationNames =
        new[] { "Off" }.Concat(RadialLauncher.Core.Models.SplashAnimations.LoadingChoices.Select(a => a.Name)).ToList();

    private static int StartupAnimationIndex(AppSettings s)
    {
        if (!s.EnableSplashAnimation)
            return 0;
        var choices = RadialLauncher.Core.Models.SplashAnimations.LoadingChoices;
        var id = RadialLauncher.Core.Models.SplashAnimations.FindLoading(s.SplashAnimationId).Id;
        return 1 + Math.Max(0, choices.ToList().FindIndex(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Off, or an animation: choosing one also turns the splash image and video off, so that the animation is what plays.</summary>
    private static void SetStartupAnimation(AppSettings s, int index)
    {
        s.EnableSplashImage = false;
        s.EnableSplashVideo = false;
        if (index <= 0)
        {
            s.EnableSplashAnimation = false;
            return;
        }

        s.EnableSplashAnimation = true;
        s.SplashAnimationId = RadialLauncher.Core.Models.SplashAnimations.LoadingChoices[Math.Clamp(index - 1, 0, RadialLauncher.Core.Models.SplashAnimations.LoadingChoices.Count - 1)].Id;
    }

    public List<Category> BuildCategories()
    {
        var s = _s;
        var clock = ClockFormats.All;
        var pads = _host.Controllers();
        var notifications = new List<Row>
        {
            new Slider("How long a notification stays", 2, 15, 1, () => s.ToastDurationSeconds, v => s.ToastDurationSeconds = v, " s"),
            new Toggle("Tell me when a game starts", () => s.ShowLaunchToast, v => s.ShowLaunchToast = v)
        };
        if (_host.SupportsNativeNotifications)
            notifications.Add(new Toggle("Use the system's notifications", () => s.UseNativeNotifications, v => s.UseNativeNotifications = v));
        notifications.Add(new ActionRow("Open Notification Center", _host.OpenNotifications));
        if (_host.SendTestNotification is { } sendTest)
            notifications.Add(new ActionRow("Send a test notification (--dev)", sendTest));

        return new List<Category>
        {
            new("builtin:games", "Controllers", ControllerRows()),
            new("builtin:headphones", "Devices", DeviceRows()),
            new("builtin:wifi", "Network", NetworkRows()),
            new("builtin:speaker", "Sound", SoundRows()),
            new("builtin:tv", "Screen and Video", new Row[]
            {
                new Slider("Size of everything", 50, 200, 10, () => s.UiScalePercent, v => s.UiScalePercent = v),
                new Slider("Window opacity", 30, 100, 5, () => s.OpacityPercent, v => s.OpacityPercent = v),
                new Toggle("Cover the taskbar while the menu is open", () => s.HideTaskbarWhileMenuOpen, v => s.HideTaskbarWhileMenuOpen = v),
                new Toggle("Show the clock", () => s.ShowDateAndTime, v => s.ShowDateAndTime = v),
                new Choice("Clock format", clock.Select(c => c.Label).ToList(), () => Math.Max(0, clock.ToList().FindIndex(c => c.Value == s.ClockFormat)), i => s.ClockFormat = clock[i].Value),
                new Slider("Clock size", 50, 250, 10, () => s.ClockScalePercent, v => s.ClockScalePercent = v),
                new Toggle("Show the menu whenever RadialLauncher starts", () => s.ShowMenuOnStartup, v => s.ShowMenuOnStartup = v)
            }),
            new("builtin:contrast", "Accessibility", new Row[]
            {
                new Toggle("High contrast", () => s.HighContrastTheme, v => s.HighContrastTheme = v),
                new Slider("Text size", 80, 200, 10, () => s.FontScalePercent, v => s.FontScalePercent = v),
                new Slider("Size of everything", 50, 200, 10, () => s.UiScalePercent, v => s.UiScalePercent = v),
                new Choice("Colours for colour blindness", ColorAccents, () => (int)s.ColorBlindAccent, i => s.ColorBlindAccent = (ColorBlindAccentPreset)i),
                new Toggle("Reduce motion", () => s.ReduceAnimation, v => s.ReduceAnimation = v),
                new Toggle("Read the screen aloud", () => s.EnableNarration, v => s.EnableNarration = v)
            }),
            new("builtin:brush", "Theme", ThemeRows()),
            new("builtin:bell", "Notifications", notifications),
            new("builtin:store", "Store and Games", StoreRows()),
            new("builtin:users", "Users and Accounts", new Row[]
            {
                new Toggle("Ask who is using RadialLauncher every time it starts (Profile at startup)", () => s.AskForProfileAtStartup, v => s.AskForProfileAtStartup = v),
                new ActionRow("Switch user", _host.SwitchUser),
                new ActionRow("Add an account", _host.AddAccount)
            }),
            new("builtin:settings", "System", new Row[]
            {
                new Toggle("Keep running in the background", () => s.RunInBackground, v => s.RunInBackground = v),
                new Toggle("Open the menu when the launcher starts", () => s.ShowMenuOnStartup, v => s.ShowMenuOnStartup = v),
                new Toggle("Remember the last folder", () => s.RememberLastFolder, v => s.RememberLastFolder = v),
                new Info("Version " + (_host.CurrentVersion?.Invoke() ?? "unknown")),
                new ActionRow("Check for updates", _host.CheckForUpdates),
                new ActionRow("All settings…", _host.OpenAllSettings)
            })
        };
    }



    private static readonly (string Key, string Name)[] ControllerModels =
        new[] { ("Xbox", "Xbox (default)") }.Concat(ControllerProfileDefaults.CustomControllerOptions).ToArray();

    private static readonly string[] ChordPresets = { "Back+Start", "LB+RB", "L3+R3", "Guide", "Back+FaceTop", "Start+FaceTop", "LB+Start", string.Empty };

    private static readonly (string Name, string Hex)[] Colours =
        ControllerRoster.Palette.Zip(new[] { "White", "Black", "Blue", "Red", "Green", "Orange", "Purple", "Pink" }, (hex, name) => (name, hex)).ToArray();

    private static readonly (string Name, string Hex)[] LightbarColours = new[] { ("PlayStation blue", "#2D7DFF") }.Concat(Colours).ToArray();

    private static string PrettyButtonOf(string key) => string.IsNullOrWhiteSpace(key) ? "None" : Ps5Tokens.Current.ButtonName(key);

    private static string PrettyChord(string chord) =>
        string.IsNullOrWhiteSpace(chord) ? "None" : string.Join(" + ", chord.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => Ps5Tokens.Current.ButtonName(x)));

    private static string PrettyButton(string key) => key switch
    {
        "LStickUp" => "Left stick up", "LStickDown" => "Left stick down", "LStickLeft" => "Left stick left", "LStickRight" => "Left stick right",
        "RStickUp" => "Right stick up", "RStickDown" => "Right stick down", "RStickLeft" => "Right stick left", "RStickRight" => "Right stick right",
        "Touchpad" => "Touchpad press",
        _ => Ps5Tokens.Current.ButtonName(key)
    };

    // ── Store and Games: rescan the game libraries ──────────────────────────

    private bool _scanBusy;

    private static readonly string[] BrowserModes =
    {
        "The built-in browser", "An app window of an installed browser", "The system's default browser", "Inside the menu (never leaves the menu)"
    };

    private List<Row> StoreRows() => new()
    {
        new Choice("Open web pages in", BrowserModes, () => Math.Clamp((int)_s.BrowserMode, 0, BrowserModes.Length - 1), i => _s.BrowserMode = (BrowserMode)i),
        new Toggle("Show the Store", () => _s.ShowStore, v => _s.ShowStore = v),
        new Toggle("Show game information", () => _s.ShowGameInfo, v => _s.ShowGameInfo = v),
        new Toggle("Show ProtonDB ratings", () => _s.ShowProtonDbBadges, v => _s.ShowProtonDbBadges = v),
        new ActionRow("Refresh the Store now", _host.RefreshStore),
        new ActionRow(_scanBusy ? "Scanning the game libraries…" : "Rescan game libraries", () => _ = RescanLibrariesAsync()),
        new Info(_scanStatus)
    };

    private async Task RescanLibrariesAsync()
    {
        if (_scanBusy || _host.RescanLibraries is null)
        {
            if (_host.RescanLibraries is null)
            {
                _scanStatus = "Scanning is not available here.";
                SetRows("Store and Games", StoreRows());
            }

            return;
        }

        _scanBusy = true;
        _scanStatus = "Scanning…";
        SetRows("Store and Games", StoreRows());
        try { _scanStatus = await _host.RescanLibraries(); }
        catch (Exception ex) { _scanStatus = "The scan failed: " + ex.Message; }
        _scanBusy = false;
        Changed = true;
        SetRows("Store and Games", StoreRows());
    }

    // ── Controllers: the hub ─────────────────────────────────────────────────

    private ControllerIdentity? Identity(string id) => _s.Controllers.FirstOrDefault(c => c.Id == id);

    private void EditIdentity(string id, Action<ControllerIdentity> edit)
    {
        if (Identity(id) is { } identity)
            edit(identity);
    }

    private static string StatusLine(ControllerStatus s) =>
        !s.Connected ? "not connected"
        : s.BatteryPercent is { } p ? $"battery {p}%{(s.IsCharging ? " · charging" : string.Empty)}" : (s.IsCharging ? "charging / wired" : "connected");

    private List<Row> ControllerRows()
    {
        var s = _s;
        var pads = _host.Controllers();
        s.Controllers = ControllerRoster.Merge(s.Controllers, pads);          // a controller seen for the first time gets its entry (name, colour) now

        var rows = new List<Row>
        {
            new Toggle("Use a controller", () => s.EnableGamepad, v => s.EnableGamepad = v),
            new Toggle("Open the menu with the controller", () => s.OpenMenuWithController, v => s.OpenMenuWithController = v),
            new Toggle("Vibration", () => s.EnableGamepadRumble, v => s.EnableGamepadRumble = v),
            new Toggle("Show names and battery in the menus", () => s.ShowControllerStatusInMenus, v => s.ShowControllerStatusInMenus = v),
            new Choice("Controller type", ControllerModels.Select(m => m.Name).ToList(),
                () => Math.Max(0, Array.FindIndex(ControllerModels, m => string.Equals(m.Key, s.ActiveControllerProfileKey, StringComparison.OrdinalIgnoreCase))),
                i => s.ActiveControllerProfileKey = ControllerModels[i].Key),
            // these two are set in the main Settings; here they are only shown
            new Info("Open the menu with · " + PrettyChord(s.MenuChordFor(s.ActiveControllerProfileKey) ?? string.Empty)),
            new Info("Open the keyboard with · " + PrettyChord(s.OskChordFor(s.ActiveControllerProfileKey) ?? string.Empty)),
            // Alt+Tab with the controller: hold the first button, press the second for every step (the buttons are set in the main Settings)
            new Toggle("Switch windows with the controller (like Alt+Tab)", () => s.EnableWindowSwitch, v => s.EnableWindowSwitch = v),
            new Info("Switch windows with · hold " + PrettyButtonOf(ControllerButtonLabels.SplitChord(s.SwitchChordFor(s.ActiveControllerProfileKey)).First) + ", press " + PrettyButtonOf(ControllerButtonLabels.SplitChord(s.SwitchChordFor(s.ActiveControllerProfileKey)).Second))
        };

        var status = ControllerRoster.Status(s.Controllers, pads);
        if (status.Count == 0)
            rows.Add(new Info("No controller seen yet. Connect one and it appears here."));
        foreach (var st in status)
        {
            var id = st.Id;
            var model = ControllerRoster.PlayStationModel(Identity(id)?.DeviceName);
            rows.Add(new ActionRow($"{(st.Connected ? "●" : "○")} {st.Name}{(model is null ? string.Empty : " · " + model)} · {StatusLine(st)}", () => OpenController(id)));
        }

        rows.Add(new ActionRow("Gamepad mouse and touchpad…", OpenMousePage));
        rows.Add(new ActionRow("Button mapping and games…", OpenMappingPage));
        rows.Add(new ActionRow("Controller profile per game…", OpenGameProfilesPage));
        rows.Add(new ActionRow("Controller shortcuts (double press, hold)…", OpenShortcutsPage));
        return rows;
    }

    private void OpenPage(string title, Func<QuickSettingsModel, List<Category>> build, Action? afterClose = null) =>
        PageRequested?.Invoke(title, build, changed =>
        {
            if (changed)
                Changed = true;
            afterClose?.Invoke();
            SetRows("Controllers", ControllerRows());
        });

    // ── one controller: live view, test, name, colour, light bar ─────────────

    private void OpenController(string id)
    {
        var name = Identity(id) is { } i ? ControllerRoster.DisplayName(i) : "Controller";
        OpenPage(name, m => m.ControllerCategories(id));
    }

    private List<Category> ControllerCategories(string id)
    {
        bool Connected() => _host.Controllers().Any(c => (string.IsNullOrWhiteSpace(c.Id) ? "slot:" + c.Name + ":1" : c.Id) == id);
        var deviceId = _host.Controllers().FirstOrDefault(c => (string.IsNullOrWhiteSpace(c.Id) ? "slot:" + c.Name + ":1" : c.Id) == id)?.Id ?? id;
        var model = ControllerRoster.PlayStationModel(Identity(id)?.DeviceName);

        Color ColourOf() => Color.TryParse(Identity(id)?.ColorHex, out var c) ? c : Colors.White;

        var test = new List<Row>
        {
            new LiveRow("Live", () => LiveFactory?.Invoke(_host.Gamepad, Identity(id)?.DeviceName) ?? new TextBlock { Text = "Live view not available" }),
            new ActionRow("Vibrate this controller", () =>
            {
                var ok = _host.Gamepad?.RumbleController(deviceId) == true;
                if (!ok)
                    _host.Gamepad?.Rumble(0.7f, 400);                       // the pad cannot be addressed alone here: buzz whichever is connected
                Say("Controller", ok ? "Vibrating." : "Vibration was sent to the connected controller.");
            }),
            new ActionRow("Light up and buzz (to find which one it is)", () =>
            {
                var c = ColourOf();
                var ok = _host.Gamepad?.IdentifyController(deviceId, c.R, c.G, c.B) == true;
                Say("Controller", ok ? "Look for the lit controller." : "This controller cannot be lit up or buzzed here (SDL2 is needed).");
            })
        };

        var look = new List<Row>
        {
            new TextRow("Name", () => Identity(id) is { } i ? ControllerRoster.DisplayName(i) : string.Empty, v => EditIdentity(id, i => i.Name = v)),
            new Choice("Colour", Colours.Select(c => c.Name).Append("Custom").ToList(),
                () => Math.Max(0, Array.FindIndex(Colours, c => string.Equals(c.Hex, Identity(id)?.ColorHex, StringComparison.OrdinalIgnoreCase)) is var k && k < 0 ? Colours.Length : k),
                k => { if (k < Colours.Length) EditIdentity(id, i => i.ColorHex = Colours[k].Hex); }),
            new Toggle("Show in the menus", () => Identity(id)?.ShowInMenus ?? true, v => EditIdentity(id, i => i.ShowInMenus = v)),
            new Info(Connected() ? "Connected" : "Not connected")
        };

        var categories = new List<Category>
        {
            new("builtin:games", "Live test", test),
            new("builtin:edit", "Name and colour", look)
        };

        if (model is not null)
        {
            var lightbar = new List<Row>
            {
                new Info(model == "PS5" ? "DualSense: the light bar can be changed" : "DualShock 4: the light bar can be changed"),
                new Choice("Light bar", Enum.GetValues<LightbarMode>().Select(m => m switch { LightbarMode.Default => "Do not change", LightbarMode.Static => "One colour", LightbarMode.Rainbow => "Rainbow", LightbarMode.Battery => "Shows the battery", _ => "Off" }).ToList(),
                    () => (int)(Identity(id)?.LightbarMode ?? LightbarMode.Default),
                    k => { EditIdentity(id, i => i.LightbarMode = (LightbarMode)k); _host.ApplyLightbar?.Invoke(id); }),
                new Choice("Light bar colour", LightbarColours.Select(c => c.Name).Append("Custom").ToList(),
                    () => Array.FindIndex(LightbarColours, c => string.Equals(c.Hex, Identity(id)?.LightbarColorHex, StringComparison.OrdinalIgnoreCase)) is var k && k < 0 ? LightbarColours.Length : k,
                    k =>
                    {
                        if (k >= LightbarColours.Length)
                            return;
                        EditIdentity(id, i => { i.LightbarColorHex = LightbarColours[k].Hex; if (i.LightbarMode is LightbarMode.Default or LightbarMode.Off) i.LightbarMode = LightbarMode.Static; });
                        _host.ApplyLightbar?.Invoke(id);
                    }),
                new Info(_s.ControllerRemap.Enabled ? "The button mapper is on: its profile decides the light bar." : "Changes apply at once while the controller is connected.")
            };
            categories.Add(new("builtin:brush", "Light bar", lightbar));
        }

        categories.Add(new("builtin:settings", "Mapping", new Row[]
        {
            new ActionRow("Button mapping and games…", OpenMappingPage),
            new ActionRow("Gamepad mouse and touchpad…", OpenMousePage)
        }));
        return categories;
    }

    // ── gamepad mouse and touchpad ──────────────────────────────────────────

    private void OpenShortcutsPage() => OpenPage("Controller shortcuts", m => m.ShortcutCategories());

    private List<Category> ShortcutCategories() => new() { new Category("builtin:games", "Shortcuts", ShortcutRows()) };

    /// <summary>The same list as Settings → Controller: a button, a double press or a hold, and what it does; shortcuts can be added and removed.</summary>
    private List<Row> ShortcutRows()
    {
        var s = _s;
        s.ControllerShortcuts ??= new();
        var family = ControllerButtonLabels.FamilyOf(s.ActiveControllerProfileKey);
        var buttons = ControllerButtonLabels.ChordButtonKeys.ToList();
        var buttonNames = buttons.Select(k => ControllerButtonLabels.LabelFor(k, family)).ToList();
        var gestures = ControllerShortcuts.Gestures.ToList();
        var actions = ControllerShortcuts.Actions.ToList();
        var rows = new List<Row> { new Toggle("Controller shortcuts", () => s.EnableControllerShortcuts, v => s.EnableControllerShortcuts = v) };
        var n = 0;
        foreach (var sc in s.ControllerShortcuts.ToList())
        {
            var shortcut = sc;
            n++;
            rows.Add(new Choice($"Shortcut {n} · button", buttonNames, () => Math.Max(0, buttons.IndexOf(shortcut.Button)), i => shortcut.Button = buttons[i]));
            rows.Add(new Choice($"Shortcut {n} · use", gestures.Select(ControllerShortcuts.Name).ToList(), () => gestures.IndexOf(shortcut.Gesture), i => shortcut.Gesture = gestures[i]));
            rows.Add(new Choice($"Shortcut {n} · does", actions.Select(ControllerShortcuts.Name).ToList(), () => Math.Max(0, actions.IndexOf(shortcut.Action)), i => shortcut.Action = actions[i]));
            rows.Add(new ActionRow($"Remove shortcut {n}", () =>
            {
                s.ControllerShortcuts.Remove(shortcut);
                Changed = true;
                SetRows("Shortcuts", ShortcutRows());
            }));
        }

        rows.Add(new ActionRow("Add a shortcut", () =>
        {
            s.ControllerShortcuts.Add(new ControllerShortcut { Button = "Start", Gesture = ShortcutGesture.DoublePress, Action = ShortcutAction.ShowDesktop });
            Changed = true;
            SetRows("Shortcuts", ShortcutRows());
        }));
        return rows;
    }

    private void OpenMousePage() => OpenPage("Mouse and touchpad", m => m.MouseCategories());

    private List<Category> MouseCategories()
    {
        var s = _s;
        var sticks = Enum.GetNames<GamepadStickChoice>();
        var mouse = new List<Row>
        {
            new Toggle("Move the cursor with the controller", () => s.EnableGamepadMouse, v => s.EnableGamepadMouse = v),
            new Toggle("Always on (no chord needed, while no menu is open)", () => s.GamepadMouseAlwaysOn, v => s.GamepadMouseAlwaysOn = v),
            new Choice("Stick", sticks, () => (int)s.GamepadMouseStick, i => s.GamepadMouseStick = (GamepadStickChoice)i),
            new Slider("Speed", 2, 30, 1, () => (int)Math.Round(s.GamepadMouseSensitivity), v => s.GamepadMouseSensitivity = v, ""),
            new Slider("Dead zone", 5, 50, 5, () => (int)Math.Round(s.GamepadMouseDeadZone * 100), v => s.GamepadMouseDeadZone = v / 100.0),
            new Slider("Acceleration", 10, 30, 1, () => (int)Math.Round(s.GamepadMouseAcceleration * 10), v => s.GamepadMouseAcceleration = v / 10.0, "", v => $"{v / 10.0:0.0}×"),
            new Slider("Scroll speed", 1, 10, 1, () => s.GamepadMouseScrollSpeed, v => s.GamepadMouseScrollSpeed = v, ""),
            new Toggle("Invert up and down", () => s.GamepadMouseInvertY, v => s.GamepadMouseInvertY = v),
            new Toggle("D-pad presses the arrow keys", () => s.GamepadMouseDpadArrows, v => s.GamepadMouseDpadArrows = v),
            new TextRow("Programs where it stays off", () => s.GamepadMouseExceptPrograms ?? string.Empty, v => s.GamepadMouseExceptPrograms = v, 80),
            new Choice("Switch with", ChordPresets.Select(PrettyChord).Append("Custom").ToList(),
                () => Array.FindIndex(ChordPresets, c => string.Equals(c, s.GamepadMouseToggleChord, StringComparison.OrdinalIgnoreCase)) is var k && k < 0 ? ChordPresets.Length : k,
                i => { if (i < ChordPresets.Length && ChordPresets[i].Length > 0) s.GamepadMouseToggleChord = ChordPresets[i]; })
        };

        var touchpad = new List<Row>
        {
            new Toggle("Move the cursor with the touchpad (DualSense, DualShock 4)", () => s.EnableTouchpadMouse, v => s.EnableTouchpadMouse = v),
            new Slider("Speed", 2, 40, 1, () => (int)Math.Round(s.TouchpadMouseSensitivity * 10), v => s.TouchpadMouseSensitivity = v / 10.0, "", v => $"{v / 10.0:0.0}×"),
            new Toggle("A short tap is a left click", () => s.TouchpadTapToClick, v => s.TouchpadTapToClick = v),
            new Toggle("Two fingers tap is a right click", () => s.TouchpadTwoFingerRightClick, v => s.TouchpadTwoFingerRightClick = v),
            new Toggle("Press the pad: left half left click, right half right click", () => s.TouchpadPressRightSide, v => s.TouchpadPressRightSide = v)
        };

        return new List<Category>
        {
            new("builtin:games", "Gamepad mouse", mouse),
            new("builtin:screen_share", "Touchpad", touchpad)
        };
    }

    // ── button mapping (the mapper's profiles) and the games that switch them ──

    private int _mapIndex;
    private int _pickedGame;

    private ControllerRemapSettings Remap
    {
        get
        {
            _s.ControllerRemap ??= new ControllerRemapSettings();
            _s.ControllerRemap.EnsureDefaults();
            return _s.ControllerRemap;
        }
    }

    private ControllerRemapProfile Profile => Remap.Profiles[Math.Clamp(_mapIndex, 0, Remap.Profiles.Count - 1)];

    private void OpenMappingPage() => OpenPage("Button mapping", m => m.MappingCategories(), () => _host.ApplyLightbar?.Invoke(string.Empty));

    private static readonly string[] OutputNames = { "Normal", "Nothing", "Keyboard key", "Left click", "Right click", "Middle click", "Wheel up", "Wheel down", "Next profile", "Previous profile" };
    private static readonly string[] StickModes = { "Normal", "Off", "Mouse", "W A S D", "Arrow keys", "Scroll" };
    private static readonly string[] Curves = { "Linear", "Precision", "Quadratic", "Cubic", "Ease out" };

    private List<Category> MappingCategories() => new()
    {
        new("builtin:settings", "Mapper", MapperRows()),
        new("builtin:edit", "Profile", ProfileRows()),
        new("builtin:gamepad_alt", "Buttons", ButtonRows()),
        new("builtin:analog_stick", "Sticks and triggers", StickRows()),
        new("builtin:games", "Games", GameRows()),
        new("builtin:brush", "Light bar", LightbarRows())
    };

    /// <summary>Draws the pages of the mapping again after the profile or its buttons changed.</summary>
    private void RefreshMapping()
    {
        SetRows("Mapper", MapperRows());
        SetRows("Profile", ProfileRows());
        SetRows("Buttons", ButtonRows());
        SetRows("Sticks and triggers", StickRows());
        SetRows("Games", GameRows());
        SetRows("Light bar", LightbarRows());
    }

    private List<Row> MapperRows()
    {
        var remap = Remap;
        var names = remap.Profiles.Select(p => p.Name).ToList();
        return new List<Row>
        {
            new Toggle("Button mapping", () => remap.Enabled, v => remap.Enabled = v),
            new Toggle("Switch profile by the game in front", () => remap.AutoSwitch, v => remap.AutoSwitch = v),
            new Toggle("Pause while a menu of the launcher is open", () => remap.PauseWhileMenuOpen, v => remap.PauseWhileMenuOpen = v),
            new Choice("Profile used when no game matches", names, () => Math.Max(0, remap.Profiles.FindIndex(p => p.Id == remap.DefaultProfileId)), i => remap.DefaultProfileId = remap.Profiles[i].Id),
            new Choice("Profile being edited", names, () => Math.Clamp(_mapIndex, 0, names.Count - 1), i => { _mapIndex = i; RefreshMapping(); }),
            new ActionRow("New profile", () =>
            {
                remap.Profiles.Add(new ControllerRemapProfile { Name = $"Profile {remap.Profiles.Count + 1}" });
                _mapIndex = remap.Profiles.Count - 1;
                Changed = true;
                RefreshMapping();
            }),
            new ActionRow("Copy this profile", () =>
            {
                var copy = Profile.Clone();
                copy.Id = Guid.NewGuid();
                copy.Name += " copy";
                copy.IsBuiltIn = false;
                remap.Profiles.Add(copy);
                _mapIndex = remap.Profiles.Count - 1;
                Changed = true;
                RefreshMapping();
            }),
            new ActionRow("Delete this profile", () =>
            {
                if (Profile.IsBuiltIn || remap.Profiles.Count <= 1)
                {
                    Say("Button mapping", "This profile cannot be deleted.");
                    return;
                }

                remap.Profiles.Remove(Profile);
                _mapIndex = 0;
                remap.EnsureDefaults();
                Changed = true;
                RefreshMapping();
            })
        };
    }

    private List<Row> ProfileRows() => new()
    {
        new TextRow("Name", () => Profile.Name, v => { if (!string.IsNullOrWhiteSpace(v)) Profile.Name = v; }),
        new Slider("How far a trigger is pulled to count as pressed", 5, 95, 5, () => Profile.TriggerThresholdPercent, v => Profile.TriggerThresholdPercent = v),
        new Slider("Mouse speed", 100, 3000, 100, () => Profile.MouseSpeedPixelsPerSecond, v => Profile.MouseSpeedPixelsPerSecond = v, " px/s")
    };

    private List<Row> ButtonRows()
    {
        var rows = new List<Row>();
        foreach (var key in ControllerRemapDefaults.AllButtons)
        {
            var button = key;
            RemapBinding Binding()
            {
                if (!Profile.Buttons.TryGetValue(button, out var b) || b is null)
                    Profile.Buttons[button] = b = new RemapBinding();
                return b;
            }

            rows.Add(new Choice(PrettyButton(button), OutputNames, () => (int)Binding().Output, i =>
            {
                Binding().Output = (RemapOutput)i;
                if (i == (int)RemapOutput.Key && string.IsNullOrWhiteSpace(Binding().Key))
                    Binding().Key = "Space";
                Avalonia.Threading.Dispatcher.UIThread.Post(() => SetRows("Buttons", ButtonRows()));
            }));
            if (Profile.Buttons.TryGetValue(button, out var current) && current is { Output: RemapOutput.Key })
                rows.Add(new TextRow("    key for " + PrettyButton(button), () => Binding().Key, v => Binding().Key = v, 24));
        }

        return rows;
    }

    private List<Row> StickRows()
    {
        var rows = new List<Row>();
        void Stick(string name, StickRemap st)
        {
            rows.Add(new Choice(name + " stick does", StickModes, () => (int)st.Mode, i => st.Mode = (StickMode)i));
            rows.Add(new Slider(name + " dead zone", 0, 90, 5, () => st.DeadZonePercent, v => st.DeadZonePercent = v));
            rows.Add(new Slider(name + " sensitivity", 10, 500, 10, () => st.SensitivityPercent, v => st.SensitivityPercent = v));
            rows.Add(new Choice(name + " response", Curves, () => (int)st.Curve, i => st.Curve = (ResponseCurve)i));
            rows.Add(new Toggle(name + " invert up and down", () => st.InvertY, v => st.InvertY = v));
            rows.Add(new Toggle(name + " invert left and right", () => st.InvertX, v => st.InvertX = v));
        }

        Stick("Left", Profile.LeftStick);
        Stick("Right", Profile.RightStick);
        return rows;
    }

    private List<Row> GameRows()
    {
        var profile = Profile;
        var rows = new List<Row>
        {
            new Info(profile.Programs.Count == 0 ? $"No game uses “{profile.Name}” yet. Add the games it is for." : $"“{profile.Name}” is used while one of these is in front:")
        };
        foreach (var program in profile.Programs.ToList())
        {
            var p = program;
            rows.Add(new ActionRow("✕  " + p, () =>
            {
                profile.Programs.Remove(p);
                Changed = true;
                SetRows("Games", GameRows());
            }));
        }

        var library = _host.Library();
        if (library.Count > 0)
        {
            rows.Add(new Choice("Game from my library", library.Select(g => g.Name).ToList(), () => Math.Clamp(_pickedGame, 0, library.Count - 1), i => _pickedGame = i));
            rows.Add(new ActionRow("Add the chosen game", () =>
            {
                var game = library[Math.Clamp(_pickedGame, 0, library.Count - 1)];
                AddProgram(profile, game.Program);
            }));
        }

        rows.Add(new ActionRow("Add a program by name…", () => PromptText?.Invoke("Program name (for example eldenring)", string.Empty, text => AddProgram(profile, text), 40)));
        return rows;
    }

    private void AddProgram(ControllerRemapProfile profile, string program)
    {
        var name = ControllerRemapSettings.NormalizeProgram(program);
        if (string.IsNullOrWhiteSpace(name))
            return;
        if (!profile.Programs.Any(x => string.Equals(ControllerRemapSettings.NormalizeProgram(x), name, StringComparison.OrdinalIgnoreCase)))
            profile.Programs.Add(name);
        Changed = true;
        SetRows("Games", GameRows());
    }

    private List<Row> LightbarRows() => new()
    {
        new Choice("Light bar in this profile", new[] { "Do not change", "One colour", "Rainbow", "Shows the battery", "Off" },
            () => (int)Profile.Lightbar.Mode, i => Profile.Lightbar.Mode = (LightbarMode)i),
        new Choice("Colour", LightbarColours.Select(c => c.Name).Append("Custom").ToList(),
            () => Array.FindIndex(LightbarColours, c => string.Equals(c.Hex, Profile.Lightbar.Color, StringComparison.OrdinalIgnoreCase)) is var k && k < 0 ? LightbarColours.Length : k,
            i => { if (i < LightbarColours.Length) Profile.Lightbar.Color = LightbarColours[i].Hex; }),
        new Info("Only while Button mapping is on. Without it, set each controller's light bar on its own page.")
    };

    // ── a controller profile per game ───────────────────────────────────────

    private int _gameProfile;

    private void OpenGameProfilesPage() => OpenPage("Profile per game", m => m.GameProfileCategories());

    private List<GameControllerProfile> GameProfiles
    {
        get
        {
            _s.GameControllerProfiles ??= new();
            return _s.GameControllerProfiles;
        }
    }

    private GameControllerProfile? CurrentGameProfile => GameProfiles.Count == 0 ? null : GameProfiles[Math.Clamp(_gameProfile, 0, GameProfiles.Count - 1)];

    private static readonly string[] GameButtons = { "DpadUp", "DpadDown", "DpadLeft", "DpadRight", "FaceBottom", "FaceRight", "FaceLeft", "FaceTop", "LB", "RB", "LT", "RT", "Start", "Back", "L3", "R3" };

    private List<Category> GameProfileCategories() => new()
    {
        new("builtin:games", "Games", GameProfileRows()),
        new("builtin:gamepad_alt", "Buttons", GameButtonRows())
    };

    private void RefreshGameProfiles()
    {
        SetRows("Games", GameProfileRows());
        SetRows("Buttons", GameButtonRows());
    }

    private List<Row> GameProfileRows()
    {
        var rows = new List<Row>();
        var profiles = GameProfiles;
        if (profiles.Count == 0)
            rows.Add(new Info("No game has its own controller profile yet."));
        else
            rows.Add(new Choice("Game", profiles.Select(p => p.Name).ToList(), () => Math.Clamp(_gameProfile, 0, profiles.Count - 1), i => { _gameProfile = i; RefreshGameProfiles(); }));

        if (CurrentGameProfile is { } profile)
        {
            rows.Add(new Toggle("Use this profile", () => profile.Enabled, v => profile.Enabled = v));
            rows.Add(new TextRow("Name", () => profile.Name, v => { if (!string.IsNullOrWhiteSpace(v)) profile.Name = v; }));
            rows.Add(new TextRow("Programs of the game", () => profile.ProcessNames, v => profile.ProcessNames = v, 80));
            rows.Add(new Toggle("The launcher ignores every button while the game runs", () => profile.IgnoreAllButtons, v => profile.IgnoreAllButtons = v));
        }

        var library = _host.Library();
        if (library.Count > 0)
        {
            rows.Add(new Choice("Game from my library", library.Select(g => g.Name).ToList(), () => Math.Clamp(_pickedGame, 0, library.Count - 1), i => _pickedGame = i));
            rows.Add(new ActionRow("New profile for the chosen game", () =>
            {
                var game = library[Math.Clamp(_pickedGame, 0, library.Count - 1)];
                profiles.Add(new GameControllerProfile { Name = game.Name, ProcessNames = game.Program });
                _gameProfile = profiles.Count - 1;
                Changed = true;
                RefreshGameProfiles();
            }));
        }

        rows.Add(new ActionRow("New empty profile", () =>
        {
            profiles.Add(new GameControllerProfile { Name = $"Game {profiles.Count + 1}" });
            _gameProfile = profiles.Count - 1;
            Changed = true;
            RefreshGameProfiles();
        }));
        if (CurrentGameProfile is { } toDelete)
            rows.Add(new ActionRow("Delete this profile", () =>
            {
                profiles.Remove(toDelete);
                _gameProfile = 0;
                Changed = true;
                RefreshGameProfiles();
            }));
        return rows;
    }

    private List<Row> GameButtonRows()
    {
        var rows = new List<Row>();
        if (CurrentGameProfile is not { } profile)
        {
            rows.Add(new Info("Make a profile first."));
            return rows;
        }

        var actions = new[] { "Normal" }.Concat(Enum.GetNames<ControllerAction>().Select(n => n switch { "None" => "Ignore it", _ => System.Text.RegularExpressions.Regex.Replace(n, "([a-z])([A-Z])", "$1 $2") })).ToList();
        foreach (var key in GameButtons)
        {
            var button = key;
            rows.Add(new Choice(PrettyButton(button), actions,
                () => profile.Overrides.TryGetValue(button, out var a) ? (int)a + 1 : 0,
                i =>
                {
                    if (i == 0) profile.Overrides.Remove(button);
                    else profile.Overrides[button] = (ControllerAction)(i - 1);
                }));
        }

        return rows;
    }
}
