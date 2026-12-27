using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views.PS5;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.Switch2;

/// <summary>
/// PlayStation 5 "Add account": a stepper (Name, Setup, Picture), glass form boxes with a floating label, an on-screen keyboard panel at the bottom
/// of the name step, a blue primary pill and a text-style secondary button. Creates the same <see cref="AddProfileResult"/> as the other themes' page,
/// so the profile logic is shared. Keyboard, mouse and controller all work (D-pad moves, A types / presses, X deletes, Y shifts, B goes back).
/// </summary>
public class Switch2AddAccountWindow : Window
{
    // the theme (light / dark) must be chosen before the fields below are built: they read its colours
    private readonly bool _themed = Switch2Tokens.Prepare();

    private const int StepCount = 3;
    private const int MaxName = 24;
    private const int PictureColumns = 8;
    private const double PictureRowHeight = 110;
    private const double PictureViewport = 330;           // three rows of pictures are in view

    private static readonly string[] StepNames = { "Name", "Setup", "Picture" };

    private readonly Action<AddProfileResult> _create;
    private readonly Action? _cancelled;
    private readonly IPlatformService? _platform;
    private readonly bool _motion;

    private readonly Grid _design = new();
    private readonly Border _stepperHost = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 150, 0, 0) };
    private readonly Border _contentHost = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 235, 0, 0) };
    private readonly Switch2HintsBar _hints = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 90, 30) };
    private readonly Switch2FocusGrid _grid = new();
    private readonly TextBlock _error = Switch2Ui.Text(string.Empty, 24, color: Switch2Tokens.DangerAccent);

    // form state
    private string _name = string.Empty;
    private bool _ownSetup = true;
    private string? _pictureFile;
    private Uri? _defaultPicture;
    private Bitmap? _uploaded;
    private int _step;
    private bool _created;

    // name step pieces
    private Border? _field;
    private TextBlock? _fieldLabel;
    private TextBlock? _fieldValue;
    private Switch2KeyboardPanel? _keyboard;

    // setup / picture step pieces
    private readonly List<(Switch2Focusable Item, Control Badge, Uri Uri)> _avatars = new();
    private Border? _preview;
    private WrapPanel? _pictureWrap;
    private Border? _ownCard;
    private Border? _lookCard;
    private IReadOnlyList<(string Name, Uri Uri)>? _defaults;

    public int Step => _step;
    public string AccountName => _name;
    public bool OwnSetup => _ownSetup;
    public Uri? ChosenDefaultPicture => _defaultPicture;
    public int PictureCount => _defaults?.Count ?? ProfilePictureStore.DefaultAvatars().Count;
    public bool KeyboardShown => _keyboard is not null && _step == 0;

    public Switch2AddAccountWindow(AppSettings settings, IPlatformService? platform, Action<AddProfileResult> create, Action? cancelled)
    {
        Switch2Tokens.Apply(settings);
        _create = create;
        _cancelled = cancelled;
        _platform = platform;
        _motion = !settings.ReduceAnimation;
        var palette = ProfilePalette.For(settings, Ps5Tokens.Style);

        Title = "RadialLauncher — add account";
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        Topmost = true;
        ShowInTaskbar = false;
        Background = new SolidColorBrush(palette.Bottom);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Focusable = true;
        FontFamily = new FontFamily(Switch2Tokens.FontFamilyName);
        WindowFocusHelper.PositionFullScreen(this, settings);
        WindowFocusHelper.ApplyFullScreenPage(this);

        var title = Switch2Ui.Text("Add an account", 52, FontWeight.SemiBold);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        title.VerticalAlignment = VerticalAlignment.Top;
        title.Margin = new Thickness(0, 54, 0, 0);
        _design.Children.Add(title);
        _design.Children.Add(_stepperHost);
        _design.Children.Add(_contentHost);
        _design.Children.Add(_hints);
        Content = Switch2Ui.Shell(_design, palette.Top, palette.Bottom);

        _grid.FocusChanged += _ =>
        {
            UpdateField();
            ScrollPictures();
        };
        ShowStep(0);

        AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        TextInput += (_, e) =>
        {
            if (_step == 0 && !string.IsNullOrEmpty(e.Text) && !char.IsControl(e.Text[0]))
            {
                Type(e.Text);
                e.Handled = true;
            }
        };
        DialogOverlay.Register(this, always: true, HandleButton);
        Opened += (_, _) => Activate();
        Closed += (_, _) =>
        {
            _uploaded?.Dispose();
            if (!_created)
                _cancelled?.Invoke();
        };
    }

    // ── steps ────────────────────────────────────────────────────────────────

    private void ShowStep(int step, int startRow = 0, int startCol = 0)
    {
        _step = Math.Clamp(step, 0, StepCount - 1);
        (_error.Parent as Panel)?.Children.Remove(_error);          // it moves into the new step's panel
        _error.Text = string.Empty;
        _grid.Clear();
        _avatars.Clear();
        _field = null;
        _keyboard = null;
        _preview = null;
        BuildStepper();

        var body = new StackPanel { Spacing = 26, HorizontalAlignment = HorizontalAlignment.Center };
        switch (_step)
        {
            case 0: BuildNameStep(body); break;
            case 1: BuildSetupStep(body); break;
            default: BuildPictureStep(body); break;
        }

        _error.HorizontalAlignment = HorizontalAlignment.Center;
        body.Children.Add(_error);
        AddButtons(body);
        _contentHost.Child = body;
        _pictureWrap = _step == StepCount - 1 ? _pictureWrap : null;
        _grid.Start(startRow, startCol);
        SetHints();
    }

    private void BuildStepper()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 22 };
        for (var i = 0; i < StepCount; i++)
        {
            var done = i < _step;
            var active = i == _step;
            var circle = new Border
            {
                Width = 56,
                Height = 56,
                CornerRadius = new CornerRadius(28),
                Background = active ? new SolidColorBrush(Switch2Tokens.Cyan) : done ? new SolidColorBrush(Switch2Tokens.Accent) : Brushes.Transparent,
                BorderBrush = new SolidColorBrush(Switch2Tokens.Ink(120)),
                BorderThickness = new Thickness(active || done ? 0 : 3),
                Child = new TextBlock
                {
                    Text = done ? "✓" : (i + 1).ToString(),
                    FontSize = 28,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = active ? new SolidColorBrush(Switch2Ui.OnAccent) : new SolidColorBrush(Switch2Tokens.TextPrimary),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            row.Children.Add(circle);
            var label = Switch2Ui.Text(StepNames[i], 30, active ? FontWeight.SemiBold : FontWeight.Normal, opacity: active ? 1 : 0.6);
            label.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(label);
            if (i < StepCount - 1)
                row.Children.Add(new Border { Width = 90, Height = 3, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center, Background = new SolidColorBrush(Color.FromArgb(done ? (byte)255 : (byte)70, 255, 255, 255)) });
        }

        _stepperHost.Child = row;
    }

    private void SetHints()
    {
        _hints.Set(_step == 0
            ? new[] { new Switch2HintsBar.Hint("Move", "Arrows", "Dpad"), new Switch2HintsBar.Hint("Type", "Enter", "FaceBottom"), new Switch2HintsBar.Hint("Delete", "Backspace", "FaceLeft"), new Switch2HintsBar.Hint("Back", "Esc", "FaceRight") }
            : new[] { new Switch2HintsBar.Hint("Move", "Arrows", "Dpad"), new Switch2HintsBar.Hint("Select", "Enter", "FaceBottom"), new Switch2HintsBar.Hint("Back", "Esc", "FaceRight") });
    }

    private void BuildNameStep(StackPanel body)
    {
        _fieldLabel = Switch2Ui.Text("Name", 32, color: Switch2Tokens.TextSecondary);
        _fieldLabel.HorizontalAlignment = HorizontalAlignment.Left;
        _fieldLabel.VerticalAlignment = VerticalAlignment.Center;
        _fieldLabel.Margin = new Thickness(36, 0, 0, 0);
        _fieldLabel.RenderTransformOrigin = new RelativePoint(0, 0.5, RelativeUnit.Relative);
        if (_motion)
            _fieldLabel.Transitions = new Avalonia.Animation.Transitions { new Avalonia.Animation.TransformOperationsTransition { Property = RenderTransformProperty, Duration = Switch2Tokens.Move, Easing = new Avalonia.Animation.Easings.CubicEaseOut() } };
        _fieldValue = Switch2Ui.Text(string.Empty, 38, FontWeight.Normal);
        _fieldValue.VerticalAlignment = VerticalAlignment.Center;
        _fieldValue.Margin = new Thickness(36, 30, 36, 0);

        _field = Switch2Ui.Smooth(Switch2Ui.Glass(new Grid { Children = { _fieldValue, _fieldLabel } }, 22, width: 1000, height: 112, fillAlpha: 0.1), _motion);
        AutomationProperties.SetName(_field, "Name");
        var fieldItem = new Switch2Focusable { Visual = _field, Activate = () => { }, FocusScale = 1.02 };
        _field.PointerPressed += (_, _) => _grid.FocusTo(fieldItem);
        body.Children.Add(_field);
        _grid.AddRow(new[] { fieldItem });

        _keyboard = new Switch2KeyboardPanel(_motion, item => _grid.FocusTo(item));
        _keyboard.Typed += Type;
        _keyboard.Backspace += DeleteChar;
        _keyboard.Done += () => MoveToButtons();
        foreach (var keyRow in _keyboard.KeyRows)
            _grid.AddRow(keyRow);
        body.Children.Add(_keyboard.View);
        UpdateField();
    }

    private void UpdateField()
    {
        if (_field is null || _fieldValue is null || _fieldLabel is null)
            return;
        var focused = ReferenceEquals(_grid.Current?.Visual, _field);
        var floated = _name.Length > 0 || focused;
        _fieldValue.Text = _name + (focused ? "▏" : string.Empty);
        _fieldLabel.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse(floated ? "translate(0px,-34px) scale(0.68)" : "translate(0px,0px) scale(1)");
    }

    private void BuildSetupStep(StackPanel body)
    {
        Border Card(string title, string text, bool own)
        {
            var badge = new Border
            {
                Width = 44,
                Height = 44,
                CornerRadius = new CornerRadius(22),
                Background = new SolidColorBrush(Switch2Tokens.Accent),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock { Text = "✓", FontSize = 26, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                Tag = "badge"
            };
            var inner = new Grid
            {
                Margin = new Thickness(36),
                Children =
                {
                    new StackPanel
                    {
                        Spacing = 16,
                        VerticalAlignment = VerticalAlignment.Center,
                        Children = { Switch2Ui.Text(title, 38, FontWeight.SemiBold), new TextBlock { Text = text, FontSize = 28, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Switch2Tokens.TextSecondary) } }
                    },
                    badge
                }
            };
            var card = Switch2Ui.Smooth(Switch2Ui.Glass(inner, Switch2Tokens.CardRadius + 4, width: 600, height: 320), _motion);
            card.Cursor = new Cursor(StandardCursorType.Hand);
            AutomationProperties.SetName(card, title);
            return card;
        }

        _ownCard = Card("Its own setup", "A copy of my menu and settings that it can then change on its own.", true);
        _lookCard = Card("Same menu, its own look", "Shares my menu and settings; only the menu style and colours are its own.", false);
        var own = new Switch2Focusable { Visual = _ownCard, Activate = () => ChooseSetup(true), FocusScale = 1.04 };
        var look = new Switch2Focusable { Visual = _lookCard, Activate = () => ChooseSetup(false), FocusScale = 1.04 };
        foreach (var (item, isOwn) in new[] { (own, true), (look, false) })
        {
            var captured = isOwn;
            item.Visual.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(item.Visual).Properties.IsLeftButtonPressed)
                    return;
                _grid.FocusTo(item);
                ChooseSetup(captured);
            };
        }

        body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 40, HorizontalAlignment = HorizontalAlignment.Center, Children = { _ownCard, _lookCard } });
        body.Children.Add(new Border { Height = 60 });
        _grid.AddRow(new[] { own, look });
        ChooseSetup(_ownSetup, focus: false);
        _grid.Start(0, _ownSetup ? 0 : 1);
    }

    private void ChooseSetup(bool own, bool focus = true)
    {
        _ownSetup = own;
        void Mark(Border? card, bool selected)
        {
            if (card is null)
                return;
            card.Background = new SolidColorBrush(selected ? Color.FromArgb(70, Switch2Tokens.Accent.R, Switch2Tokens.Accent.G, Switch2Tokens.Accent.B) : Switch2Tokens.Ink(20));
            if (card.Child is Grid g)
                foreach (var c in g.Children.OfType<Border>().Where(b => Equals(b.Tag, "badge")))
                    c.IsVisible = selected;
        }

        Mark(_ownCard, own);
        Mark(_lookCard, !own);
    }

    private void BuildPictureStep(StackPanel body)
    {
        _defaults ??= ProfilePictureStore.DefaultAvatars();
        _preview = new Border { Width = 260, Height = 260, CornerRadius = new CornerRadius(130), ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Center };
        var upload = Switch2Ui.Smooth(Switch2Ui.Pill("Upload a picture…", primary: false, width: 380), _motion);
        var uploadItem = new Switch2Focusable { Visual = upload, Activate = () => _ = UploadAsync(), FocusScale = 1.05 };
        upload.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(upload).Properties.IsLeftButtonPressed)
                return;
            _grid.FocusTo(uploadItem);
            uploadItem.Activate();
        };

        var wrap = new WrapPanel { Width = PictureColumns * 110, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        _pictureWrap = wrap;
        var items = new List<Switch2Focusable>();
        foreach (var (name, uri) in _defaults)
        {
            var bmp = ProfilePictureStore.LoadAsset(uri, 160);
            var badge = new Border
            {
                Width = 30,
                Height = 30,
                CornerRadius = new CornerRadius(15),
                Background = new SolidColorBrush(Switch2Tokens.Accent),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                IsVisible = _defaultPicture == uri,
                Child = new TextBlock { Text = "✓", FontSize = 18, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            var visual = Switch2Ui.Smooth(new Border
            {
                Width = 96,
                Height = 96,
                Margin = new Thickness(7),
                CornerRadius = new CornerRadius(48),
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = new Grid { Children = { Switch2Ui.Avatar(bmp, name, 96), badge } }
            }, _motion);
            ToolTip.SetTip(visual, name);
            AutomationProperties.SetName(visual, name);
            var item = new Switch2Focusable { Visual = visual, Activate = () => PickDefault(uri), FocusScale = 1.12 };
            visual.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(visual).Properties.IsLeftButtonPressed)
                    return;
                _grid.FocusTo(item);
                PickDefault(uri);
            };
            _avatars.Add((item, badge, uri));
            items.Add(item);
            wrap.Children.Add(visual);
        }

        var left = new StackPanel { Spacing = 24, VerticalAlignment = VerticalAlignment.Top, Children = { _preview, upload } };
        // the pictures scroll inside a clipped window that follows the focus
        var viewport = new Border { Width = PictureColumns * 110, Height = PictureViewport, ClipToBounds = true, Child = wrap };
        body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 80, HorizontalAlignment = HorizontalAlignment.Center, Children = { left, viewport } });

        _grid.AddRow(new[] { uploadItem });
        for (var i = 0; i < items.Count; i += PictureColumns)
            _grid.AddRow(items.Skip(i).Take(PictureColumns));
        ShowPreview();
    }

    /// <summary>Keeps the focused row of pictures in view (row 0 of the grid is the upload button).</summary>
    private void ScrollPictures()
    {
        if (_pictureWrap is null || _step != StepCount - 1)
            return;
        var rows = (int)Math.Ceiling(_avatars.Count / (double)PictureColumns);
        var focusRow = Math.Max(0, _grid.Row - 1);
        var max = Math.Max(0, rows * PictureRowHeight - PictureViewport);
        var offset = Math.Clamp((focusRow - 1) * PictureRowHeight, 0, max);
        _pictureWrap.RenderTransform = Switch2Ui.Translate(0, -offset);
    }

    private void ShowPreview()
    {
        if (_preview is null)
            return;
        Bitmap? bmp = _defaultPicture is { } uri ? ProfilePictureStore.LoadAsset(uri, 320) : _uploaded;
        _preview.Child = Switch2Ui.Avatar(bmp, string.IsNullOrWhiteSpace(_name) ? "?" : _name, 260);
        foreach (var (_, badge, uri2) in _avatars)
            badge.IsVisible = _defaultPicture == uri2;
    }

    private void PickDefault(Uri uri)
    {
        _defaultPicture = uri;
        _pictureFile = null;
        ShowPreview();
    }

    /// <summary>Chooses the n-th built-in picture (used by the pad, the mouse and tests alike).</summary>
    public void ChoosePicture(int index)
    {
        _defaults ??= ProfilePictureStore.DefaultAvatars();
        if (index >= 0 && index < _defaults.Count)
            PickDefault(_defaults[index].Uri);
    }

    private async Task UploadAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a picture for the new profile",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("Pictures") { Patterns = SplashAssetsService.ImageFilePatterns }, FilePickerFileTypes.All }
        });
        if (files.Count == 0)
            return;
        _pictureFile = files[0].Path.LocalPath;
        _defaultPicture = null;
        _uploaded?.Dispose();
        _uploaded = ProfilePictureStore.Load(_pictureFile, 320);
        ShowPreview();
    }

    // ── buttons, navigation ──────────────────────────────────────────────────

    private void AddButtons(StackPanel body)
    {
        var last = _step == StepCount - 1;
        var back = Switch2Ui.Smooth(Switch2Ui.Pill(_step == 0 ? "Cancel" : "Back", primary: false), _motion);
        var next = Switch2Ui.Smooth(Switch2Ui.Pill(last ? "Create profile" : "Next", primary: true), _motion);
        var backItem = new Switch2Focusable { Visual = back, Activate = GoBack, FocusScale = 1.06 };
        var nextItem = new Switch2Focusable { Visual = next, Activate = GoNext, FocusScale = 1.06 };
        foreach (var item in new[] { backItem, nextItem })
        {
            var captured = item;
            item.Visual.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(captured.Visual).Properties.IsLeftButtonPressed)
                    return;
                _grid.FocusTo(captured);
                captured.Activate();
            };
        }

        body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, HorizontalAlignment = HorizontalAlignment.Center, Children = { back, next } });
        _grid.AddRow(new[] { backItem, nextItem });
    }

    private void MoveToButtons()
    {
        var last = _grid.Rows.Count - 1;
        _grid.Start(last, 1);
    }

    /// <summary>Next step; the last step creates the profile. The name must not be empty.</summary>
    public void GoNext()
    {
        if (_name.Trim().Length == 0)
        {
            if (_step != 0)
                ShowStep(0);
            _error.Text = "Type a name first.";
            _grid.Start(0, 0);
            return;
        }

        if (_step < StepCount - 1)
        {
            ShowStep(_step + 1);
            return;
        }

        _created = true;
        Close();
        _create(new AddProfileResult(_name.Trim(), !_ownSetup, _pictureFile, _defaultPicture));
    }

    /// <summary>Previous step; from the first step it cancels and closes.</summary>
    public void GoBack()
    {
        if (_step == 0)
        {
            Close();
            return;
        }

        ShowStep(_step - 1);
    }

    private void Type(string text)
    {
        if (_step != 0 || _name.Length >= MaxName)
            return;
        var joined = _name + text;
        _name = joined.Length > MaxName ? joined[..MaxName] : joined;
        _error.Text = string.Empty;
        if (_keyboard is { Shift: true } && text.Any(char.IsLetter))
            _keyboard.Shift = false;                         // shift is for one letter
        UpdateField();
    }

    private void DeleteChar()
    {
        if (_step != 0 || _name.Length == 0)
            return;
        _name = _name[..^1];
        UpdateField();
    }

    /// <summary>Sets the name directly (used by tests and by pasting).</summary>
    public void SetName(string name)
    {
        _name = name.Length > MaxName ? name[..MaxName] : name;
        UpdateField();
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        var handled = true;
        switch (e.Key)
        {
            case Key.Escape: GoBack(); break;
            case Key.Back:
                if (_step == 0 && _name.Length > 0) DeleteChar();
                else GoBack();
                break;
            case Key.Left: _grid.Move(-1, 0); break;
            case Key.Right: _grid.Move(1, 0); break;
            case Key.Up: _grid.Move(0, -1); break;
            case Key.Down: _grid.Move(0, 1); break;
            case Key.Enter:
                if (_step == 0 && ReferenceEquals(_grid.Current?.Visual, _field)) GoNext();
                else _grid.Activate();
                break;
            case Key.Space when _step != 0: _grid.Activate(); break;       // on the name step the space bar types a space (text input)
            default: handled = false; break;
        }

        e.Handled = handled;
    }

    // controller: D-pad moves, A types / presses, X deletes, Y shift, B back, Start next
    private bool HandleButton(string key)
    {
        switch (key)
        {
            case "DpadLeft": _grid.Move(-1, 0); return true;
            case "DpadRight": _grid.Move(1, 0); return true;
            case "DpadUp": _grid.Move(0, -1); return true;
            case "DpadDown": _grid.Move(0, 1); return true;
            case "FaceBottom": _grid.Activate(); return true;
            case "FaceLeft" when _step == 0: DeleteChar(); return true;
            case "FaceTop" when _step == 0 && _keyboard is not null: _keyboard.Shift = !_keyboard.Shift; return true;
            case "FaceRight" or "Back": GoBack(); return true;
            case "Start": GoNext(); return true;
        }

        return false;
    }
}
