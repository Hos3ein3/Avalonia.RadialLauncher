using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views;

public sealed record AddProfileResult(string Name, bool OnlyLook, string? PictureFile, Uri? DefaultPicture);

/// <summary>
/// The "add a profile" page, in the look of the menu style in use (its colours and corner shape): a name, how the profile should work,
/// and a picture - one of the built-in pictures or your own. Keyboard, mouse and controller (A on the name opens the virtual keyboard).
/// </summary>
public sealed class AddProfileWindow : Window
{
    private readonly ProfilePalette _p;
    private readonly Action<AddProfileResult> _create;
    private readonly Action? _cancelled;
    private readonly TextBox _name = new() { MinHeight = 54, FontSize = 20, Watermark = "Name (press A to type with the keyboard)" };
    private readonly TextBlock _status = new() { FontSize = 13, IsVisible = false, TextWrapping = TextWrapping.Wrap };
    private readonly Border _preview = new();
    private readonly ToggleButton _own = new() { MinHeight = 56, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(16, 8) };
    private readonly ToggleButton _look = new() { MinHeight = 56, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(16, 8) };
    private readonly WrapPanel _grid = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Dictionary<Button, (Uri Uri, Bitmap? Bitmap)> _defaults = new();
    private readonly IPlatformService? _platform;
    private string? _pictureFile;
    private Uri? _defaultPicture;
    private bool _created;

    public AddProfileWindow(AppSettings settings, MenuStyleMode style, IPlatformService? platform, Action<AddProfileResult> create, Action? cancelled)
    {
        _p = ProfilePalette.For(settings, style);
        _create = create;
        _cancelled = cancelled;
        _platform = platform;

        Title = "RadialLauncher — add profile";
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        Topmost = true;
        ShowInTaskbar = false;
        Background = new SolidColorBrush(_p.Bottom);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Focusable = true;
        // controls (text boxes, buttons) follow the palette: dark pages get the dark control theme, light ones the light theme
        RequestedThemeVariant = ProfilePalette.InkOn(_p.Card) == Colors.White ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
        WindowFocusHelper.PositionFullScreen(this, settings);
        WindowFocusHelper.ApplyFullScreenPage(this);

        _own.Content = new StackPanel { Children = { Strong("Its own setup"), Soft("A copy of my menu and settings that it can then change on its own.") } };
        _look.Content = new StackPanel { Children = { Strong("Same menu, its own look"), Soft("Shares my menu and settings; only the menu style and colours are its own.") } };
        _own.IsChecked = true;
        _own.Click += (_, _) => { _own.IsChecked = true; _look.IsChecked = false; };
        _look.Click += (_, _) => { _look.IsChecked = true; _own.IsChecked = false; };

        var upload = new Button { Content = "Upload a picture…", MinHeight = 46, HorizontalAlignment = HorizontalAlignment.Stretch };
        upload.Click += async (_, _) => await UploadAsync();
        foreach (var (name, uri) in ProfilePictureStore.DefaultAvatars())
        {
            var bmp = ProfilePictureStore.LoadAsset(uri, 128);
            var b = new Button
            {
                Width = 78, Height = 78, Margin = new Thickness(4), Padding = new Thickness(3), CornerRadius = new CornerRadius(Math.Min(_p.Radius, 39)),
                Content = new Border { CornerRadius = new CornerRadius(Math.Min(_p.Radius, 36)), ClipToBounds = true, Child = new Image { Source = bmp, Stretch = Stretch.UniformToFill } },
                BorderThickness = new Thickness(3), BorderBrush = Brushes.Transparent, Background = Brushes.Transparent
            };
            ToolTip.SetTip(b, name);
            b.Click += (_, _) => PickDefault(b);
            _defaults[b] = (uri, bmp);
            _grid.Children.Add(b);
        }

        var createButton = new Button { Content = "Create profile", MinHeight = 54, MinWidth = 200, Tag = "default-focus", FontWeight = FontWeight.SemiBold, Background = new SolidColorBrush(_p.Accent), Foreground = new SolidColorBrush(ProfilePalette.InkOn(_p.Accent)) };
        var cancel = new Button { Content = "Cancel", MinHeight = 54, MinWidth = 140 };
        createButton.Click += (_, _) => Create();
        cancel.Click += (_, _) => Close();

        var hints = new PageHintsBar { Ink = new SolidColorBrush(_p.Text) };
        hints.Set(new PageHintsBar.Hint("Move", "Tab / ↑ ↓", "Dpad"), new PageHintsBar.Hint("Select / type", "Enter", "FaceBottom"), new PageHintsBar.Hint("Back", "Esc / Backspace", "FaceRight"));

        _preview.Width = _preview.Height = 230;
        _preview.CornerRadius = new CornerRadius(Math.Min(_p.Radius, 115));
        _preview.ClipToBounds = true;
        ShowPreview();

        var left = new StackPanel { Spacing = 14, Width = 250, Children = { _preview, upload } };
        var right = new StackPanel
        {
            Spacing = 14,
            Width = 640,
            Children =
            {
                new TextBlock { Text = "Name", FontSize = 14, Opacity = 0.8, Foreground = new SolidColorBrush(_p.Text) },
                _name,
                new TextBlock { Text = "How should it work?", FontSize = 14, Opacity = 0.8, Foreground = new SolidColorBrush(_p.Text), Margin = new Thickness(0, 6, 0, 0) },
                _own, _look,
                new TextBlock { Text = "Picture", FontSize = 14, Opacity = 0.8, Foreground = new SolidColorBrush(_p.Text), Margin = new Thickness(0, 6, 0, 0) },
                new ScrollViewer { Content = _grid, MaxHeight = 262, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled },
                _status,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, createButton } }
            }
        };

        var card = new Border
        {
            Padding = new Thickness(34), CornerRadius = new CornerRadius(Math.Min(_p.Radius, 26)), Background = new SolidColorBrush(Color.FromArgb(235, _p.Card.R, _p.Card.G, _p.Card.B)),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 36, Children = { left, right } }
        };
        // text on the card follows the palette
        Resources["ThemeTextBrush"] = new SolidColorBrush(_p.Text);

        Content = new Border
        {
            Background = new LinearGradientBrush { StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative), GradientStops = { new GradientStop(_p.Top, 0), new GradientStop(_p.Bottom, 1) } },
            Child = new Grid
            {
                Children =
                {
                    new TextBlock { Text = "Add a profile", FontSize = 38, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(_p.Text), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 48, 0, 0) },
                    card,
                    new Border { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 26), Child = hints }
                }
            }
        };

        KeyDown += (_, e) =>
        {
            if ((e.Key == Key.Escape || e.Key == Key.Back) && !_name.IsFocused)
            {
                Close();
                e.Handled = true;
            }
        };
        DialogOverlay.Register(this, always: true);          // D-pad / stick move the focus, A presses, B cancels
        DialogOverlay.AttachKeyboard(this);                  // the keyboard does the same: arrows, Enter, Esc
        Opened += (_, _) => { Activate(); _name.Focus(); };
        Closed += (_, _) => { if (!_created) _cancelled?.Invoke(); };
    }

    private TextBlock Strong(string t) => new() { Text = t, FontSize = 17, FontWeight = FontWeight.SemiBold };
    private TextBlock Soft(string t) => new() { Text = t, FontSize = 12.5, Opacity = 0.75, TextWrapping = TextWrapping.Wrap };

    private void ShowPreview()
    {
        _preview.Background = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255));
        Control face;
        var bmp = _defaultPicture is { } d ? _defaults.Values.FirstOrDefault(v => v.Uri == d).Bitmap : ProfilePictureStore.Load(_pictureFile, 256);
        if (bmp is not null)
            face = new Image { Source = bmp, Stretch = Stretch.UniformToFill };
        else
            face = new TextBlock { Text = string.IsNullOrWhiteSpace(_name.Text) ? "?" : _name.Text.Trim()[..1].ToUpperInvariant(), FontSize = 96, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(_p.Text), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _preview.Child = face;
    }

    private void PickDefault(Button button)
    {
        _defaultPicture = _defaults[button].Uri;
        _pictureFile = null;
        foreach (var b in _defaults.Keys)
            b.BorderBrush = b == button ? new SolidColorBrush(_p.Accent) : Brushes.Transparent;
        ShowPreview();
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
        foreach (var b in _defaults.Keys)
            b.BorderBrush = Brushes.Transparent;
        ShowPreview();
    }

    private void Create()
    {
        var text = _name.Text?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            _status.Text = "Type a name first (press A on the name box to open the keyboard).";
            _status.Foreground = new SolidColorBrush(Color.Parse("#F87171"));
            _status.IsVisible = true;
            _name.Focus();
            return;
        }

        _created = true;
        Close();
        _create(new AddProfileResult(text, _look.IsChecked == true, _pictureFile, _defaultPicture));
    }

    // exposed for tests
    public TextBox NameBox => _name;
    public ToggleButton OwnOption => _own;
    public ToggleButton LookOption => _look;
    public IReadOnlyCollection<Button> DefaultPictureButtons => _defaults.Keys;
    public void ChooseDefault(Button b) => PickDefault(b);
    public void Submit() => Create();
}
