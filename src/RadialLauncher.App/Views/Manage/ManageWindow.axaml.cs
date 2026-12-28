using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Resources;
using RadialLauncher.App.Services;
using RadialLauncher.App.ViewModels;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.App.Views;

public partial class ManageWindow : Window
{
    private const string DragDataFormat = "RadialLauncher.MenuNodeId";

    private ManageViewModel? _vm;
    private bool _allowCloseWithoutPrompt;
    private Point? _dragStartPoint;
    private MenuNodeViewModel? _dragSourceNode;
    private Button? _activeNavCaptureButton;
    private string? _activeNavCaptureTarget;

    public ManageWindow()
    {
        InitializeComponent();
        Closing += OnWindowClosing;
        AddHandler(KeyDownEvent, OnManageWindowKeyDown, RoutingStrategies.Tunnel);
    }

    public ManageWindow(ManageViewModel viewModel, int initialTabIndex = 0) : this()
    {
        RadialLauncher.App.Services.DialogOverlay.Register(this);
        AddControllerHintBar();
        _vm = viewModel;
        DataContext = viewModel;
        var previewClock = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        previewClock.Tick += (_, _) => viewModel.RefreshPreviewClock();
        Opened += (_, _) => previewClock.Start();
        Closed += (_, _) => previewClock.Stop();
        viewModel.RequestClose += () => Close();
        var screenNames = Screens.All
            .Select((s, i) => string.IsNullOrWhiteSpace(s.DisplayName) ? $"Screen {i + 1}" : s.DisplayName!)
            .ToList();
        viewModel.SetAvailableScreens(screenNames);
        viewModel.SetDisplays(Screens.All.Select((s, i) => new DeviceInfo(
            DeviceKind.Display,
            screenNames[i],
            screenNames[i],
            $"{s.Bounds.Width}×{s.Bounds.Height} px • scaling {s.Scaling:0.##}×{(s.IsPrimary ? " • primary" : string.Empty)}",
            s.IsPrimary)));
        PreviewRadialControl.SliceReordered += (ring, from, to) => viewModel.ReorderPreviewSlice(ring, from, to);

        // Diagnostics: the blur check needs a real screenshot of the primary screen.
        viewModel.ScreenCaptureProbe = () => Avalonia.Threading.Dispatcher.UIThread.Invoke(() =>
        {
            var screen = Screens.Primary ?? Screens.All.FirstOrDefault();
            if (screen is null)
                return (false, "no screen found");
            using var bmp = RadialLauncher.App.Services.ScreenCapture.TryCapture(screen);
            return bmp is null
                ? (false, RadialLauncher.App.Services.ScreenCapture.LastError ?? "capture returned nothing")
                : (true, $"captured {bmp.PixelSize.Width}x{bmp.PixelSize.Height}.");
        });
        var diagnosticsRan = false;
        DiagnosticsTab.PropertyChanged += (_, e) =>
        {
            if (e.Property == TabItem.IsSelectedProperty && DiagnosticsTab.IsSelected && !diagnosticsRan)
            {
                diagnosticsRan = true;
                if (viewModel.RunDiagnosticsCommand.CanExecute(null))
                    viewModel.RunDiagnosticsCommand.Execute(null);
            }
        };
        viewModel.PropertyChanged += OnViewModelPreviewPropertyChanged;
        viewModel.PreviewViewModel.PropertyChanged += OnPreviewViewModelPropertyChanged;
        InitializeControllerMappers();
        InitializeRemapPanel();
        if (_vm?.CredentialService is { } cs)
            CredentialsPanelView.Load(cs.Vault, cs);
        if (_vm is not null)
            GalleryPanelView.Load(_vm.PlatformService, null);
            MediaFoldersPanelView.Load(_vm.PlatformService);
            MediaFoldersPanelView.Changed += () => { _vm.NotifySplashAssetsModified(); };
            void LoadControllers() => RemapPanel.MyControllers.Load(_vm.Controllers, _vm.ShowControllerStatusInMenus, _vm.GamepadService);
            RemapPanel.MyControllers.Changed += _vm.MarkControllersChanged;
            RemapPanel.MyControllers.ShowInMenusChanged += on => { _vm.ShowControllerStatusInMenus = on; _vm.MarkControllersChanged(); };
            _vm.ControllerRemapReloaded += LoadControllers;
            LoadControllers();
            void LoadChords() => ControllerChordsPanelView.Load(_vm.ControllerChords, _vm.BuildCurrentConfig().Settings, _vm.ActiveControllerProfileKey);
            ControllerChordsPanelView.Changed += _vm.MarkControllerChordsChanged;
            _vm.ControllerRemapReloaded += LoadChords;
            LoadChords();
            void LoadShortcuts() => ControllerShortcutsPanelView.Load(_vm.ControllerShortcutList, _vm.ActiveControllerProfileKey);
            ControllerShortcutsPanelView.Changed += _vm.MarkControllerShortcutsChanged;
            _vm.ControllerRemapReloaded += LoadShortcuts;
            LoadShortcuts();
            var themePanels = new[] { ThemeMediaRadial, ThemeMediaClassic, ThemeMediaTiles, ThemeMediaSpotlight, ThemeMediaDock, ThemeMediaCarousel, ThemeMediaConsoles, ThemeMediaLaunchers };
            void LoadThemeMedia() { foreach (var tp in themePanels) tp.Load(_vm.ThemeMedia, _vm.PlatformService, () => _vm.BuildCurrentConfig().Settings, _vm.MenuStyle); }
            foreach (var tp in themePanels) tp.Changed += _vm.MarkThemeMediaChanged;
            _vm.ControllerRemapReloaded += LoadThemeMedia;
            LoadThemeMedia();
            void LoadSaver() => ScreenSaverPanelView.Load(_vm.ScreenSaver, ScreenSaverHost.Current);
            ScreenSaverPanelView.Changed += _vm.MarkScreenSaverChanged;
            ScreenSaverPanelView.FolderProvider = () => SplashAssetsService.MediaFolders.ScreenSaver(_vm.PlatformService);
            _vm.ControllerRemapReloaded += LoadSaver;
            LoadSaver();
        if (_vm is not null)
            HtpcGuidePanelView.Load(_vm.DataDirectory, () => { if (_vm.InstallSdl2Command.CanExecute(null)) _vm.InstallSdl2Command.Execute(null); });
        InitializeManageControllerNavigation();
        RebuildStylePreview();
        SelectTab(initialTabIndex);
    }

    public void SelectTab(int tabIndex)
    {
        if (MainTabControl is not null && tabIndex >= 0 && tabIndex < MainTabControl.ItemCount)
            MainTabControl.SelectedIndex = tabIndex;
    }

    private async void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_allowCloseWithoutPrompt || _vm is null || !_vm.HasRealUnsavedChanges())
            return;

        e.Cancel = true;

        var choice = await ShowUnsavedChangesDialogAsync();
        if (choice == UnsavedChoice.Save)
        {
            await _vm.SaveCommand.ExecuteAsync(null);
            if (!_vm.IsStatusError)         // saved: leave, whatever the dirty flag says
            {
                _allowCloseWithoutPrompt = true;
                Close();
            }
        }
        else if (choice == UnsavedChoice.Discard)
        {
            _allowCloseWithoutPrompt = true;
            Close();
        }
    }

    private enum UnsavedChoice { Cancel, Discard, Save }

    private async Task<UnsavedChoice> ShowUnsavedChangesDialogAsync()
    {
        var tcs = new TaskCompletionSource<UnsavedChoice>();
        var app = Application.Current;
        var theme = app?.ActualThemeVariant ?? ThemeVariant.Dark;
        var isDark = theme == ThemeVariant.Dark;

        IBrush GetBrush(string key, Color fallback)
        {
            if (app is not null && app.TryGetResource(key, theme, out var val) && val is IBrush b)
                return b;
            return new SolidColorBrush(fallback);
        }

        var accentBrush = GetBrush("ThemeAccentBrush", isDark ? Color.Parse("#F59E0B") : Color.Parse("#B45309"));
        IBrush surfaceBrush;
        var cardBrush = GetBrush("ThemeCardBrush", isDark ? Color.Parse("#2F343C") : Color.Parse("#E4E0D8"));
        var borderBrush = GetBrush("ThemeBorderBrush", isDark ? Color.Parse("#4E5561") : Color.Parse("#B9B3A7"));
        var textBrush = GetBrush("ThemeTextBrush", isDark ? Color.Parse("#E8EAED") : Color.Parse("#26292E"));
        var mutedBrush = GetBrush("ThemeMutedTextBrush", isDark ? Color.Parse("#A8B0BC") : Color.Parse("#525760"));
        IBrush saveTextBrush = isDark ? new SolidColorBrush(Color.Parse("#1E2126")) : Brushes.White;

        Window dialog = null!;
        var dlgSettings = _vm?.BuildCurrentConfig().Settings ?? new AppSettings();
        surfaceBrush = DialogOverlay.CardSurfaceBrush(dlgSettings);

        var iconBadge = new Border
        {
            Width = 44,
            Height = 44,
            CornerRadius = new CornerRadius(22),
            Background = cardBrush,
            BorderBrush = accentBrush,
            BorderThickness = new Thickness(1.5),
            Child = new PathIcon
            {
                Data = BuiltInIcons.GetGeometry("builtin:settings"),
                Width = 20,
                Height = 20,
                Foreground = accentBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };

        var headerStack = new StackPanel
        {
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock
                {
                    Text = "Unsaved Changes",
                    FontSize = 17,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = textBrush
                },
                new TextBlock
                {
                    Text = "Save your changes before closing?",
                    FontSize = 12,
                    Foreground = mutedBrush
                }
            }
        };

        var headerGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            ColumnSpacing = 14,
            Children = { iconBadge, headerStack }
        };
        Grid.SetColumn(headerStack, 1);

        Button MakeSecondaryButton(string text) => new()
        {
            Content = text,
            MinHeight = 48,
            MinWidth = 150,
            Padding = new Thickness(14, 8),
            CornerRadius = new CornerRadius(10),
            Background = cardBrush,
            Foreground = textBrush,
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(1),
            FontWeight = FontWeight.Medium,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };

        var cancelBtn = MakeSecondaryButton("Cancel");
        var discardBtn = MakeSecondaryButton("Discard");
        var saveBtn = new Button
        {
            Content = "Save",
            MinHeight = 48,
            MinWidth = 150,
            Padding = new Thickness(14, 8),
            CornerRadius = new CornerRadius(10),
            Background = accentBrush,
            Foreground = saveTextBrush,
            FontWeight = FontWeight.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };

        var buttonsGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*,*"),         // three equal buttons, each wide enough for its word at every dialog scale
            ColumnSpacing = 12,
            Children = { cancelBtn, discardBtn, saveBtn }
        };
        Grid.SetColumn(discardBtn, 1);
        Grid.SetColumn(saveBtn, 2);

        saveBtn.Click += (_, _) => { tcs.TrySetResult(UnsavedChoice.Save); dialog.Close(); };
        discardBtn.Click += (_, _) => { tcs.TrySetResult(UnsavedChoice.Discard); dialog.Close(); };
        cancelBtn.Click += (_, _) => { tcs.TrySetResult(UnsavedChoice.Cancel); dialog.Close(); };
        var card = new Border
        {
            Width = 620,                                   // wide enough for the three buttons and the text after the dialog scale is applied
            Padding = new Thickness(26),
            CornerRadius = new CornerRadius(16),
            Background = surfaceBrush,
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(1.5),
            Child = new StackPanel
            {
                Spacing = 18,
                Children =
                {
                    headerGrid,
                    new Border
                    {
                        Padding = new Thickness(14, 12),
                        CornerRadius = new CornerRadius(10),
                        Background = cardBrush,
                        Child = new TextBlock
                        {
                            Text = "You have unsaved edits to your menu or settings. Choose whether to save or discard them.",
                            FontSize = 14,
                            Foreground = textBrush,
                            TextWrapping = TextWrapping.Wrap
                        }
                    },
                    buttonsGrid
                }
            }
        };


        dialog = DialogOverlay.Create("Unsaved Changes", card, dlgSettings, _vm?.Capabilities, this);
        dialog.Closed += (_, _) => tcs.TrySetResult(UnsavedChoice.Cancel);
        MenuNavigationKeyHelper.AttachButtonRowNavigation(
            dialog,
            _vm?.BuildCurrentConfig().Settings,
            initialIndex: 2,
            onCancel: () => { tcs.TrySetResult(UnsavedChoice.Cancel); dialog.Close(); },
            cancelBtn,
            discardBtn,
            saveBtn);

        await dialog.ShowDialog(this);
        return await tcs.Task;
    }

    /// <summary>"Select app…" next to the exception list: pick a running program instead of typing its name.</summary>
    private async void OnPickExceptProgramClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null || await ProgramPickerWindow.PickAsync(this) is not { Length: > 0 } picked)
            return;
        var name = RadialLauncher.Core.Models.ControllerRemapSettings.NormalizeProgram(picked);
        var current = _vm.GamepadMouseExceptPrograms ?? string.Empty;
        var already = current.Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(x => string.Equals(RadialLauncher.Core.Models.ControllerRemapSettings.NormalizeProgram(x), name, StringComparison.OrdinalIgnoreCase));
        if (!already)
            _vm.GamepadMouseExceptPrograms = string.IsNullOrWhiteSpace(current) ? name : current.TrimEnd().TrimEnd(',') + ", " + name;
    }

    private async void OnCopyShowCommandClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null || Clipboard is null)
            return;

        await Clipboard.SetTextAsync(_vm.ShowCommandPreview);
        _vm.IsStatusError = false;
        _vm.StatusMessage = "Copied --show command to clipboard.";
    }

    private async void OnCopyDiagnosticsReportClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null || Clipboard is null)
            return;
        await Clipboard.SetTextAsync(_vm.BuildDiagnosticsReport());
    }

    /// <summary>Features &amp; System → Browser → Open the browser now (uses the choice as it is on screen, even before Save).</summary>
    private void OnOpenBrowserNowClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null)
            return;
        _vm.StatusMessage = "Opening the browser (with the choice that was last saved; press Save after changing it).";
        OpenBrowserRequested?.Invoke(_vm.BrowserHomeUrl);
    }

    /// <summary>The window asked to open a page in the browser (the coordinator opens it).</summary>
    public event Action<string>? OpenBrowserRequested;

    private bool _scanning;

    /// <summary>Features &amp; System → Scan this computer: find programs and games, show them by category, add the chosen ones.</summary>
    private async void OnScanComputerClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null || _scanning)
            return;
        _scanning = true;
        void Say(string text) { ScanStatusText.Text = text; ScanStatusText.IsVisible = true; }
        try
        {
            Say("Scanning… this can take a little while.");
            var outcome = await _vm.ScanThisComputerAsync();
            ScanStatusText.IsVisible = false;
            var chosen = await ScanSuggestionsWindow.ShowAsync(this, _vm.BuildCurrentConfig().Settings, outcome.Suggestions, outcome.AlreadyInMenu);
            if (chosen is null)
            {
                Say("Cancelled. Nothing was added.");
                return;
            }

            var added = _vm.AddScanSuggestions(chosen);
            Say(added == 0 ? "Nothing was added." : $"Added {added} to your menu in {chosen.Select(c => c.Category).Distinct().Count()} folder(s). Review them in the Menu Editor, then press Save.");
        }
        catch (Exception ex)
        {
            Say("The scan failed: " + ex.Message);
        }
        finally
        {
            _scanning = false;
        }
    }

    private async void OnAddInstalledAppsClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null)
            return;

        var picked = await ShowInstalledAppPickerAsync("Add from Installed Apps", "Add Selected");
        if (picked is not null)
            _vm.AddInstalledApp(picked);
    }

    private async void OnPickInstalledAppForSelectedNodeClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm?.SelectedNode is null || !_vm.SelectedNode.IsRegularApp)
            return;

        var picked = await ShowInstalledAppPickerAsync("Select Application", "Select App");
        if (picked is null)
            return;

        if (string.IsNullOrWhiteSpace(_vm.SelectedNode.Name) ||
            _vm.SelectedNode.Name.StartsWith("New App", StringComparison.OrdinalIgnoreCase))
        {
            _vm.SelectedNode.Name = picked.Name;
        }
        _vm.SelectedNode.LaunchType = picked.LaunchType;
        _vm.SelectedNode.Command = picked.Command;
        _vm.SelectedNode.Arguments = picked.Arguments;
        if (!string.IsNullOrWhiteSpace(picked.IconPath))
            _vm.SelectedNode.IconPath = picked.IconPath;
    }

    private async void OnPickAppForProfileClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { DataContext: ProfileSlot slot })
            return;

        var picked = await ShowInstalledAppPickerAsync("Select App Trigger", "Select App");
        if (picked is null)
            return;

        var procName = Path.GetFileNameWithoutExtension(picked.Command.Trim());
        slot.TriggerValue = string.IsNullOrWhiteSpace(procName) ? picked.Name : procName;
    }

    private async Task<InstalledAppEntry?> ShowInstalledAppPickerAsync(string title, string actionLabel)
    {
        if (_vm is null)
            return null;

        var allApps = await _vm.LoadInstalledAppsAsync();
        if (allApps.Count == 0)
        {
            _vm.StatusMessage = "No installed apps were discovered automatically on this system.";
            return null;
        }

        var searchBox = new TextBox
        {
            Watermark = "Search installed apps...",
            MinHeight = 40
        };

        var iconCache = new Dictionary<string, Bitmap?>(StringComparer.Ordinal);
        Bitmap? GetCachedIcon(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;
            if (iconCache.TryGetValue(path, out var existing))
                return existing;
            Bitmap? loaded = null;
            try
            {
                if (File.Exists(path))
                    loaded = new Bitmap(path);
            }
            catch
            {
                loaded = null;
            }
            iconCache[path] = loaded;
            return loaded;
        }

        var listBox = new ListBox
        {
            ItemsSource = allApps,
            Height = 360,
            ItemTemplate = new FuncDataTemplate<InstalledAppEntry>((entry, _) =>
            {
                if (entry is null)
                    return new Border();

                var bmp = GetCachedIcon(entry.IconPath);
                Control iconControl;

                if (bmp is not null)
                {
                    iconControl = new Image
                    {
                        Source = bmp,
                        Width = 32,
                        Height = 32,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                }
                else
                {
                    iconControl = new Border
                    {
                        Width = 32,
                        Height = 32,
                        CornerRadius = new CornerRadius(6),
                        Child = new PathIcon
                        {
                            Data = BuiltInIcons.GetGeometry("ui:app"),
                            Width = 16,
                            Height = 16,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    };
                }

                var textStack = new StackPanel
                {
                    Spacing = 2,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = entry.Name, FontWeight = FontWeight.SemiBold, FontSize = 14 },
                        new TextBlock
                        {
                            Text = string.IsNullOrWhiteSpace(entry.SourceDescription)
                                ? entry.Command
                                : $"{entry.SourceDescription} • {entry.Command}",
                            FontSize = 11,
                            Opacity = 0.7
                        }
                    }
                };

                var rowGrid = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("Auto,*"),
                    ColumnSpacing = 12,
                    Margin = new Thickness(4, 4),
                    Children = { iconControl, textStack }
                };
                Grid.SetColumn(textStack, 1);
                return rowGrid;
            })
        };

        searchBox.TextChanged += (_, _) =>
        {
            var q = searchBox.Text?.Trim() ?? string.Empty;
            listBox.ItemsSource = string.IsNullOrEmpty(q)
                ? allApps
                : allApps.Where(a => a.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        };

        var dialog = new Window
        {
            Title = title,
            Width = 560,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };

        InstalledAppEntry? selectedResult = null;
        var addBtn = new Button { Content = actionLabel, MinWidth = 120, MinHeight = 48 };
        var cancelBtn = new Button { Content = "Cancel", MinWidth = 96, MinHeight = 48 };

        void CommitSelection()
        {
            if (listBox.SelectedItem is InstalledAppEntry entry)
                selectedResult = entry;
            dialog.Close();
        }

        addBtn.Click += (_, _) => CommitSelection();
        listBox.DoubleTapped += (_, _) => CommitSelection();
        cancelBtn.Click += (_, _) => dialog.Close();
        dialog.Closed += (_, _) =>
        {
            foreach (var bmp in iconCache.Values)
                bmp?.Dispose();
            iconCache.Clear();
        };

        dialog.Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = "Select an application from your system:" },
                searchBox,
                listBox,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { cancelBtn, addBtn }
                }
            }
        };

        RadialLauncher.App.Services.DialogOverlay.Register(dialog, always: true);
        await dialog.ShowDialog(this);
        return selectedResult;
    }

    private async void OnImportClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null)
            return;

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import Menu JSON",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("JSON Files") { Patterns = new[] { "*.json" } }
            }
        });

        if (files.Count == 0)
            return;

        try
        {
            var imported = await _vm.PreviewImportAsync(files[0].Path.LocalPath);
            if (MenuConfigMigrator.ContainsExecutableCommands(imported))
            {
                var confirmed = await ShowConfirmAsync(
                    "Security Warning",
                    "This imported menu contains executable commands. Only import files from sources you trust. Continue?");
                if (!confirmed)
                    return;
            }

            _vm.ApplyImportedConfig(imported);
        }
        catch (Exception ex)
        {
            _vm.IsStatusError = true;
            _vm.StatusMessage = $"Import failed: {ex.Message}";
        }
    }

    private async void OnExportClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null)
            return;

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export Menu JSON",
            SuggestedFileName = "radiallauncher-menu.json",
            FileTypeChoices = new[]
            {
                new FilePickerFileType("JSON Files") { Patterns = new[] { "*.json" } }
            }
        });

        if (file is null)
            return;

        try
        {
            await _vm.ExportAsync(file.Path.LocalPath);
        }
        catch (Exception ex)
        {
            _vm.IsStatusError = true;
            _vm.StatusMessage = $"Export failed: {ex.Message}";
        }
    }

    private async Task<bool> ShowConfirmAsync(string title, string message)
    {
        var settings = _vm?.BuildCurrentConfig().Settings ?? new AppSettings();
        var isDark = (Application.Current?.ActualThemeVariant ?? Avalonia.Styling.ThemeVariant.Dark) == Avalonia.Styling.ThemeVariant.Dark;

        var tcs = new TaskCompletionSource<bool>();
        Window dialog = null!;

        var yesBtn = new Button { Content = "Continue", MinWidth = 100, MinHeight = 48 };
        var noBtn = new Button { Content = "Cancel", MinWidth = 96, MinHeight = 48 };

        yesBtn.Click += (_, _) => { tcs.TrySetResult(true); dialog.Close(); };
        noBtn.Click += (_, _) => { tcs.TrySetResult(false); dialog.Close(); };

        var card = new Border
        {
            Width = 440,
            Padding = new Thickness(20),
            CornerRadius = new CornerRadius(14),
            Background = DialogOverlay.CardSurfaceBrush(settings),
            BorderBrush = new Avalonia.Media.SolidColorBrush(isDark ? Avalonia.Media.Color.Parse("#4E5561") : Avalonia.Media.Color.Parse("#B9B3A7")),
            BorderThickness = new Thickness(1.5),
            Child = new StackPanel
            {
                Spacing = 16,
                Children =
                {
                    new TextBlock { Text = title, FontSize = 16, FontWeight = Avalonia.Media.FontWeight.SemiBold },
                    new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        Children = { noBtn, yesBtn }
                    }
                }
            }
        };

        dialog = DialogOverlay.Create(title, card, settings, _vm?.Capabilities, this);
        dialog.Closed += (_, _) => tcs.TrySetResult(false);
        MenuNavigationKeyHelper.AttachButtonRowNavigation(
            dialog,
            settings,
            initialIndex: 1,
            onCancel: () => { tcs.TrySetResult(false); dialog.Close(); },
            noBtn,
            yesBtn);

        await dialog.ShowDialog(this);
        return await tcs.Task;
    }

    private async void OnPickIconClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm?.SelectedNode is null)
            return;

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select Icon Image",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Images") { Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.ico", "*.bmp", "*.webp" } }
            }
        });

        if (files.Count > 0)
            _vm.SelectedNode.IconPath = files[0].Path.LocalPath;
    }

    /// <summary>Change picture for a user: a built-in picture, an uploaded one, or none.</summary>
    private async void OnChooseUserPictureClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null || (sender as Control)?.DataContext is not ViewModels.UserProfileItemViewModel user)
            return;
        var choice = await AvatarPickerWindow.ShowAsync(this, _vm.BuildCurrentConfig().Settings, canRemove: user.HasPicture);
        if (choice is null)
            return;
        if (choice.Remove)
        {
            if (_vm.ClearUserPictureCommand.CanExecute(user))
                _vm.ClearUserPictureCommand.Execute(user);
            return;
        }

        var file = choice.File ?? (choice.Default is { } uri ? ProfilePictureStore.ExtractDefault(_vm.PlatformService, uri) : null);
        if (file is not null)
            await _vm.SetUserPictureAsync(user, file);
    }

    /// <summary>Change picture for a context-aware profile.</summary>
    private async void OnChooseProfilePictureClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null || (sender as Control)?.DataContext is not ViewModels.ProfileSlot slot)
            return;
        var choice = await AvatarPickerWindow.ShowAsync(this, _vm.BuildCurrentConfig().Settings, canRemove: slot.HasPicture);
        if (choice is null)
            return;
        if (choice.Remove)
        {
            ProfilePictureStore.Delete(_vm.PlatformService, slot.ImagePath);
            slot.ImagePath = null;
            return;
        }

        var path = choice.File is { } f ? ProfilePictureStore.Import(_vm.PlatformService, slot.Id, f)
            : choice.Default is { } uri ? ProfilePictureStore.ExtractDefault(_vm.PlatformService, uri) : null;
        if (path is not null)
        {
            if (!string.Equals(slot.ImagePath, path, StringComparison.Ordinal))
                ProfilePictureStore.Delete(_vm.PlatformService, slot.ImagePath);
            slot.ImagePath = path;
        }
    }

    private void OnClearProfilePictureClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null || (sender as Control)?.DataContext is not ViewModels.ProfileSlot slot)
            return;
        ProfilePictureStore.Delete(_vm.PlatformService, slot.ImagePath);
        slot.ImagePath = null;
    }

    private async void OnUserNameLostFocus(object? sender, RoutedEventArgs e)
    {
        if (_vm is not null && (sender as Control)?.DataContext is ViewModels.UserProfileItemViewModel user)
            await _vm.CommitUserNameAsync(user);
    }

    private async void OnPickGameSafeProgramClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null)
            return;

        var name = await ProgramPickerWindow.PickAsync(this);
        if (string.IsNullOrWhiteSpace(name))
            return;

        // The list holds executable names; running programs are reported without the extension on Windows.
        _vm.AddGameSafeExecutable(OperatingSystem.IsWindows() && !name.Contains('.') ? name + ".exe" : name);
    }

    private async void OnSelectProgramForProfileClicked(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not ViewModels.GameProfileViewModel profile)
            return;

        var name = await ProgramPickerWindow.PickAsync(this);
        if (!string.IsNullOrWhiteSpace(name))
            profile.AddProcess(name);
    }

    private async void OnPickGameArtworkClicked(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not ViewModels.GameEntryViewModel game)
            return;

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select cover picture",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("Images") { Patterns = new[] { "*.png", "*.jpg", "*.jpeg" } } }
        });

        if (files.Count > 0)
            game.ArtworkPath = files[0].Path.LocalPath;
    }

    private void OnClearIconClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm?.SelectedNode is not null)
            _vm.SelectedNode.IconPath = null;
    }

    private async void OnBrowseExecutableClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm?.SelectedNode is null)
            return;

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select Executable or Application",
            AllowMultiple = false
        });

        if (files.Count > 0)
        {
            _vm.SelectedNode.Command = files[0].Path.LocalPath;
            if (string.IsNullOrWhiteSpace(_vm.SelectedNode.IconPath))
                await _vm.DetectIconCommand.ExecuteAsync(null);
        }
    }

    private async void OnBrowseWorkingDirClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm?.SelectedNode is null)
            return;

        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select Working Directory",
            AllowMultiple = false
        });

        if (folders.Count > 0)
            _vm.SelectedNode.WorkingDirectory = folders[0].Path.LocalPath;
    }

    private async void OnTreeItemPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control control || control.DataContext is not MenuNodeViewModel node)
            return;

        if (!e.GetCurrentPoint(control).Properties.IsLeftButtonPressed)
            return;

        _dragStartPoint = e.GetPosition(MenuTreeView);
        _dragSourceNode = node;

        var data = new DataObject();
        data.Set(DragDataFormat, node.Id.ToString());

        void OnMove(object? _, PointerEventArgs moveArgs)
        {
            if (_dragStartPoint is null || _dragSourceNode is null)
                return;

            var current = moveArgs.GetPosition(MenuTreeView);
            var delta = current - _dragStartPoint.Value;
            if (Math.Abs(delta.X) > 8 || Math.Abs(delta.Y) > 8)
            {
                control.PointerMoved -= OnMove;
                control.PointerReleased -= OnRelease;
                _dragStartPoint = null;
                _ = DragDrop.DoDragDrop(moveArgs, data, DragDropEffects.Move);
            }
        }

        void OnRelease(object? _, PointerReleasedEventArgs __)
        {
            control.PointerMoved -= OnMove;
            control.PointerReleased -= OnRelease;
            _dragStartPoint = null;
            _dragSourceNode = null;
        }

        control.PointerMoved += OnMove;
        control.PointerReleased += OnRelease;
        await Task.CompletedTask;
    }

    private void OnTreeItemDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.Data.Contains(DragDataFormat) ? DragDropEffects.Move : DragDropEffects.None;
    }

    private void OnTreeItemDrop(object? sender, DragEventArgs e)
    {
        if (_vm is null || sender is not Control control || control.DataContext is not MenuNodeViewModel targetNode)
            return;

        if (e.Data.Get(DragDataFormat) is string idStr && Guid.TryParse(idStr, out var sourceId))
        {
            var dropInside = targetNode.IsCategory && e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            _vm.MoveNodeByDrag(sourceId, targetNode.Id, dropInside);
        }
    }

    // ── Shortcut capture state ──────────────────────────────────────────────
    private bool _shortcutCapturing;

    /// <summary>
    /// Toggles capture mode for the keyboard-shortcut TextBox.
    /// While active the button reads "Press key…" and the TextBox receives focus.
    /// </summary>
    private void OnCaptureShortcutClicked(object? sender, RoutedEventArgs e)
    {
        _shortcutCapturing = !_shortcutCapturing;

        if (ShortcutCaptureBtn is not null)
            ShortcutCaptureBtn.Content = _shortcutCapturing ? "Press key…" : "Capture";

        if (ShortcutCaptureHint is not null)
            ShortcutCaptureHint.Text = _shortcutCapturing
                ? "Now press the key combination you want to capture. Press Escape to cancel. (OS-reserved combos can't be captured; type them, e.g. Cmd+Ctrl+Shift+4.)"
                : "Press Capture, then press the key combination you want this item to send, or type it directly.";

        if (_shortcutCapturing)
            ShortcutCaptureBox?.Focus();
    }

    /// <summary>Resets the Capture button when the TextBox loses focus.</summary>
    private void OnShortcutCaptureBoxLostFocus(object? sender, RoutedEventArgs e)
    {
        if (!_shortcutCapturing) return;
        _shortcutCapturing = false;
        if (ShortcutCaptureBtn is not null) ShortcutCaptureBtn.Content = "Capture";
        if (ShortcutCaptureHint is not null)
            ShortcutCaptureHint.Text = "Press Capture, then press the key combination you want this item to send.";
    }

    private void OnShortcutCaptureKeyDown(object? sender, KeyEventArgs e)
    {
        // Outside capture mode the box is a normal text field, so OS-reserved combos
        // (e.g. macOS screenshot keys, which the OS swallows) can be typed by hand.
        if (_vm?.SelectedNode is null || !_vm.SelectedNode.IsShortcut || !_shortcutCapturing)
            return;

        // Escape cancels capture without saving
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && _shortcutCapturing)
        {
            _shortcutCapturing = false;
            if (ShortcutCaptureBtn is not null) ShortcutCaptureBtn.Content = "Capture";
            if (ShortcutCaptureHint is not null)
                ShortcutCaptureHint.Text = "Press Capture, then press the key combination you want this item to send.";
            e.Handled = true;
            return;
        }

        if (IsModifierOnlyKey(e.Key))
        {
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.None)
            return;

        var parts = new List<string>();
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) parts.Add("Ctrl");
        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
        if (e.KeyModifiers.HasFlag(KeyModifiers.Meta))
            parts.Add(OperatingSystem.IsMacOS() ? "Cmd" : (OperatingSystem.IsWindows() ? "Win" : "Super"));

        parts.Add(FormatCapturedKeyName(e.Key));
        _vm.SelectedNode.Command = string.Join("+", parts);
        e.Handled = true;

        // Auto-exit capture mode after a successful capture
        _shortcutCapturing = false;
        if (ShortcutCaptureBtn is not null) ShortcutCaptureBtn.Content = "Capture";
        if (ShortcutCaptureHint is not null)
            ShortcutCaptureHint.Text = "Press Capture, then press the key combination you want this item to send.";
    }

    private void OnClearCapturedShortcutClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm?.SelectedNode is not null && _vm.SelectedNode.IsShortcut)
            _vm.SelectedNode.Command = string.Empty;
    }

    private async void OnAddScriptClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select Script File",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Scripts") { Patterns = new[] { "*.sh", "*.bash", "*.zsh", "*.command", "*.bat", "*.cmd", "*.ps1", "*.py", "*.rb", "*.js" } },
                FilePickerFileTypes.All
            }
        });

        if (files.Count == 0)
            return;

        var path = files[0].Path.LocalPath;
        var title = Path.GetFileNameWithoutExtension(path);
        var dir = Path.GetDirectoryName(path);
        _vm.AddScript(title, path, dir);
        _vm.StatusMessage = $"Added script \"{title}\". Customize its title, icon, or confirmation below.";
    }

    private async void OnAddSplashImageClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Add Media Image (Assets/myMedia)",
            AllowMultiple = true,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Images") { Patterns = SplashAssetsService.ImageFilePatterns },
                FilePickerFileTypes.All
            }
        });

        foreach (var file in files)
            SplashAssetsService.AddUserAsset(file.Path.LocalPath, isImage: true, _vm.PlatformService);

        if (files.Count > 0)
        {
            _vm.RefreshProfileAssetOptions();
            _vm.StatusMessage = $"Added {files.Count} image(s) to media assets.";
        }
    }

    private async void OnAddSplashSoundClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Add Media Sound (Assets/myMedia)",
            AllowMultiple = true,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Audio Files") { Patterns = SplashAssetsService.AudioFilePatterns },
                FilePickerFileTypes.All
            }
        });

        foreach (var file in files)
            SplashAssetsService.AddUserAsset(file.Path.LocalPath, isImage: false, _vm.PlatformService);

        if (files.Count > 0)
        {
            _vm.RefreshProfileAssetOptions();
            _vm.StatusMessage = $"Added {files.Count} sound(s) to media assets.";
        }
    }

    private static async Task<string?> PickAndImportVideoAsync(ManageWindow w, ManageViewModel vm)
    {
        var files = await w.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a video (copied to Assets/myMedia)",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Videos") { Patterns = SplashAssetsService.VideoFilePatterns },
                FilePickerFileTypes.All
            }
        });
        if (files.Count == 0)
            return null;
        var path = SplashAssetsService.AddUserAsset(files[0].Path.LocalPath, isImage: false, vm.PlatformService);
        vm.RefreshSplashVideos();
        return path;
    }

    private async void OnUploadCoverArtClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm?.SelectedNode is not { } node) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose cover art (copied to the app's cover-art folder)",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Images") { Patterns = SplashAssetsService.ImageFilePatterns },
                FilePickerFileTypes.All
            }
        });
        if (files.Count == 0) return;
        try
        {
            var dir = Path.Combine(_vm.DataDirectory ?? Path.GetTempPath(), "cover-art");
            Directory.CreateDirectory(dir);
            var dest = Path.Combine(dir, $"{node.Id:N}-{Path.GetFileName(files[0].Path.LocalPath)}");
            File.Copy(files[0].Path.LocalPath, dest, overwrite: true);
            node.CoverArtPath = dest;
            _vm.StatusMessage = "Cover art set. Save to apply.";
        }
        catch (Exception ex)
        {
            _vm.StatusMessage = "Could not copy the image: " + ex.Message;
        }
    }

    private void OnClearCoverArtClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm?.SelectedNode is { } node)
            node.CoverArtPath = null;
    }

    private async Task<string?> PickAndImportSoundAsync()
    {
        if (_vm is null) return null;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a sound (copied to Assets/myMedia/menu-sound)",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Audio Files") { Patterns = SplashAssetsService.AudioFilePatterns },
                FilePickerFileTypes.All
            }
        });
        if (files.Count == 0) return null;
        var path = SplashAssetsService.AddUserAsset(files[0].Path.LocalPath, isImage: false, _vm.PlatformService, SplashAssetsService.MediaFolders.MenuSoundName);
        _vm.RefreshSplashVideos();
        return path;
    }

    private async void OnUploadMenuSoundClicked(object? sender, RoutedEventArgs e)
    {
        if (await PickAndImportSoundAsync() is { } path && _vm is not null)
            _vm.MenuBackgroundSoundPath = path;
    }

    private async void OnChooseThemeSoundClicked(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ConsoleStyleViewModel style && await PickAndImportSoundAsync() is { } path)
            style.BackgroundSoundPath = path;
    }

    private void OnPreviewMenuSoundClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null || (sender as Control)?.Tag is not string tag) return;
        var path = tag == "global" ? _vm.MenuBackgroundSoundPath : (sender as Control)?.DataContext is ConsoleStyleViewModel s ? s.BackgroundSoundPath : null;
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            _ = Task.Run(() => { _previewSound.Start(path); Thread.Sleep(4000); _previewSound.Stop(); });
    }

    private readonly BackgroundSoundService _previewSound = new();

    private async void OnAddSplashVideoClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        var path = await PickAndImportVideoAsync(this, _vm);
        if (path is not null)
        {
            _vm.SplashVideoPath = path;
            _vm.StatusMessage = "Video added to media assets.";
        }
    }

    private async void OnAddMediaVideoClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        if (await PickAndImportVideoAsync(this, _vm) is not null)
            _vm.StatusMessage = "Video added to media assets.";
    }

    private async void OnChooseThemeVideoClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null || (sender as Control)?.DataContext is not ConsoleStyleViewModel style) return;
        var path = await PickAndImportVideoAsync(this, _vm);
        if (path is not null)
            style.StartupVideoPath = path;
    }

    private void OnPreviewSplashVideoClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        if (!SplashVideoWindow.TryPlay(_vm.SplashVideoPath))
            _vm.StatusMessage = SplashVideoWindow.LastError ?? "Could not play the video.";
    }

    private void OnPreviewThemeVideoClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null || (sender as Control)?.DataContext is not ConsoleStyleViewModel style) return;
        if (!SplashVideoWindow.TryPlay(style.StartupVideoPath))
            _vm.StatusMessage = SplashVideoWindow.LastError ?? "Could not play the video.";
    }

    private void OnPreviewSplashAnimationClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        SplashAnimationWindow.Play(null, ThemeMediaResolver.ConcreteAnimation(_vm.SelectedSplashAnimation?.Id, _vm.MenuStyle));
    }

    private async void OnManageSplashAssetsClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        var win = new SplashAssetsWindow(_vm.PlatformService, _vm.RemovedSplashAssets, _vm.NotifySplashAssetsModified);
        UiScale.Apply(win, _vm.BuildCurrentConfig().Settings, baseWidth: 780, baseHeight: 620);
        await win.ShowDialog(this);
    }

    private void OnOpenMyMediaFolderClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        var dir = SplashAssetsService.GetUserAssetsDirectory(_vm.PlatformService, isImage: true);
        Directory.CreateDirectory(dir);
        try
        {
            if (OperatingSystem.IsMacOS())
                System.Diagnostics.Process.Start("open", $"\"{dir}\"");
            else if (OperatingSystem.IsWindows())
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
            else
                System.Diagnostics.Process.Start("xdg-open", $"\"{dir}\"");
        }
        catch
        {
            _vm.StatusMessage = $"Media folder: {dir}";
        }
    }

    private void OnCaptureNavKeyClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string target)
            return;

        if (_activeNavCaptureButton is not null)
            _activeNavCaptureButton.Content = "Capture";

        if (_activeNavCaptureButton == btn)
        {
            _activeNavCaptureButton = null;
            _activeNavCaptureTarget = null;
            return;
        }

        _activeNavCaptureButton = btn;
        _activeNavCaptureTarget = target;
        btn.Content = "Press key...";
        Focus();
    }

    // ── Generic "press a key" capture for text fields (open-menu hotkey, item shortcut key) ──
    private Button? _textCaptureBtn;
    private Action<string>? _textCaptureApply;
    private bool _textCaptureCombo;

    private void BeginTextCapture(object? sender, Action<string> apply, bool combo)
    {
        if (sender is not Button btn)
            return;

        var wasSame = ReferenceEquals(_textCaptureBtn, btn);
        EndTextCapture();
        if (wasSame)
            return;

        _textCaptureBtn = btn;
        _textCaptureApply = apply;
        _textCaptureCombo = combo;
        btn.Content = "Press key…";
        Focus();
    }

    private void EndTextCapture()
    {
        if (_textCaptureBtn is not null)
            _textCaptureBtn.Content = "Capture";
        _textCaptureBtn = null;
        _textCaptureApply = null;
    }

    private async void OnCopySystemInfoClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null || Clipboard is null)
            return;

        await Clipboard.SetTextAsync(_vm.BuildSystemInfoText());
        _vm.DeviceStatus = "System information copied to the clipboard.";
    }

    private async void OnCopyPredefinedShortcutClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string keys } || Clipboard is null || _vm is null)
            return;

        await Clipboard.SetTextAsync(keys);
        _vm.IsStatusError = false;
        _vm.StatusMessage = $"Copied {keys}";
    }

    private void OnCaptureOpenMenuShortcutClicked(object? sender, RoutedEventArgs e) =>
        BeginTextCapture(sender, v => { if (_vm is not null) _vm.OpenMenuShortcut = v; }, combo: true);

    private void OnCaptureItemShortcutKeyClicked(object? sender, RoutedEventArgs e) =>
        BeginTextCapture(sender, v => { if (_vm?.SelectedNode is not null) _vm.SelectedNode.ShortcutKey = v; }, combo: false);

    private bool HandleTextCaptureKey(KeyEventArgs e)
    {
        if (_textCaptureApply is null)
            return false;

        e.Handled = true;
        if (IsModifierOnlyKey(e.Key))
            return true;

        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            EndTextCapture();
            return true;
        }

        var parts = new List<string>();
        if (_textCaptureCombo)
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) parts.Add("Ctrl");
            if (e.KeyModifiers.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
            if (e.KeyModifiers.HasFlag(KeyModifiers.Meta))
                parts.Add(OperatingSystem.IsMacOS() ? "Cmd" : (OperatingSystem.IsWindows() ? "Win" : "Super"));
        }
        parts.Add(FormatCapturedKeyName(e.Key));

        var apply = _textCaptureApply;
        EndTextCapture();
        apply(string.Join("+", parts));
        return true;
    }

    private async void OnManageWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (HandleTextCaptureKey(e))
            return;

        if (_activeNavCaptureButton is null || string.IsNullOrEmpty(_activeNavCaptureTarget) || _vm is null)
        {
            if (_vm is not null && MainTabControl is { ItemCount: > 0 } && FocusManager?.GetFocusedElement() is not TextBox)
            {
                var pressed = MenuNavigationKeyHelper.FormatKeyGesture(e.Key, e.KeyModifiers);
                var isCustomTab = !string.Equals(_vm.NavTabKey, "Tab", StringComparison.OrdinalIgnoreCase) &&
                                  string.Equals(pressed, _vm.NavTabKey, StringComparison.OrdinalIgnoreCase);
                if (isCustomTab || (e.Key == Key.Tab && e.KeyModifiers.HasFlag(KeyModifiers.Control)))
                {
                    MainTabControl.SelectedIndex = (MainTabControl.SelectedIndex + 1) % MainTabControl.ItemCount;
                    e.Handled = true;
                }
            }
            return;
        }

        if (MenuNavigationKeyHelper.IsModifierOnlyKey(e.Key))
        {
            e.Handled = true;
            return;
        }

        e.Handled = true;
        var btn = _activeNavCaptureButton;
        var target = _activeNavCaptureTarget;
        _activeNavCaptureButton = null;
        _activeNavCaptureTarget = null;
        btn.Content = "Capture";

        if (target != "Close" && e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
            return;

        var gesture = MenuNavigationKeyHelper.FormatKeyGesture(e.Key, e.KeyModifiers);
        switch (target)
        {
            case "Up": _vm.NavUpKey = gesture; break;
            case "Down": _vm.NavDownKey = gesture; break;
            case "Left": _vm.NavLeftKey = gesture; break;
            case "Right": _vm.NavRightKey = gesture; break;
            case "Confirm": _vm.NavConfirmKey = gesture; break;
            case "Back": _vm.NavBackKey = gesture; break;
            case "Close": _vm.NavCloseKey = gesture; break;
            case "Tab": _vm.NavTabKey = gesture; break;
        }

        await _vm.SaveCommand.ExecuteAsync(null);
        _vm.StatusMessage = $"Saved {target} key: {gesture}";
    }

    /// <summary>A small "how to use the controller here" strip at the bottom of Settings; only shown while a controller is the device in use.</summary>
    private void AddControllerHintBar()
    {
        if (Content is not Control original)
            return;
        var hint = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 10),
            Padding = new Thickness(14, 6),
            CornerRadius = new CornerRadius(14),
            IsHitTestVisible = false,
            IsVisible = false,
            Opacity = 0.92,
            Child = new TextBlock
            {
                FontSize = 12,
                Text = "D-pad: move   A: press / open   B: close   LB RB: tabs   LT RT: sections   Right stick: scroll   A on a text box: keyboard"
            }
        };
        hint.Bind(Border.BackgroundProperty, hint.GetResourceObservable("ThemeSurfaceBrush"));
        hint.Bind(Border.BorderBrushProperty, hint.GetResourceObservable("ThemeAccentBrush"));
        hint.BorderThickness = new Thickness(1);
        void Sync() => hint.IsVisible = RadialLauncher.App.Services.InputDeviceTracker.CurrentDevice != RadialLauncher.App.Services.InputDeviceKind.KeyboardMouse;
        RadialLauncher.App.Services.InputDeviceTracker.DeviceChanged += _ => Avalonia.Threading.Dispatcher.UIThread.Post(Sync);
        Content = null;
        Content = new Grid { Children = { original, hint } };
        Sync();
    }

    private void InitializeRemapPanel()
    {
        if (_vm is null)
            return;
        void Reload() => RemapPanel.Load(_vm.ControllerRemap, _vm.GamepadService, _vm.RemapService);
        RemapPanel.Changed += _vm.MarkControllerRemapChanged;
        _vm.ControllerRemapReloaded += Reload;
        Reload();
    }

    private void InitializeControllerMappers()
    {
        if (_vm is null)
            return;

        WireMapper(XboxControllerMapper, "Xbox");
        WireMapper(Ps5ControllerMapper, "PS5");
        WireMapper(CustomControllerMapper, "PS4");

        if (CustomControllerComboBox is not null && _vm.CustomControllerOptions.Count > 0)
        {
            var match = _vm.CustomControllerOptions.FirstOrDefault(o =>
                string.Equals(o.Key, _vm.ActiveControllerProfileKey, StringComparison.OrdinalIgnoreCase));
            CustomControllerComboBox.SelectedItem = match ?? _vm.CustomControllerOptions[0];
        }
    }

    private void WireMapper(ControllerMapperControl? mapper, string initialKey)
    {
        if (mapper is null || _vm is null)
            return;

        mapper.LoadController(initialKey, _vm.GetControllerMappings(initialKey));
        mapper.MappingsChanged += (key, map) => _vm.UpdateControllerMappings(key, map, markDirty: true);
        mapper.ProfileSaveRequested += async (key, map) =>
        {
            _vm.UpdateControllerMappings(key, map, markDirty: true);
            await _vm.SaveCommand.ExecuteAsync(null);
            _vm.StatusMessage = $"Saved controller profile for {key}.";
        };
    }

    private void OnCustomControllerSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_vm is null || CustomControllerComboBox?.SelectedItem is not ManageViewModel.CustomControllerOption option)
            return;

        CustomControllerMapper?.LoadController(option.Key, _vm.GetControllerMappings(option.Key));
    }

    private static bool IsModifierOnlyKey(Key key) => key is
        Key.LeftCtrl or Key.RightCtrl or
        Key.LeftAlt or Key.RightAlt or
        Key.LeftShift or Key.RightShift or
        Key.LWin or Key.RWin or
        Key.System;

    private static string FormatCapturedKeyName(Key key)
    {
        if (key >= Key.D0 && key <= Key.D9)
            return ((char)('0' + (key - Key.D0))).ToString();
        if (key >= Key.NumPad0 && key <= Key.NumPad9)
            return ((char)('0' + (key - Key.NumPad0))).ToString();

        return key switch
        {
            Key.Return => "Enter",
            Key.Back => "Backspace",
            Key.Prior => "PageUp",
            Key.Next => "PageDown",
            Key.Snapshot => "PrintScreen",
            Key.OemComma => "Comma",
            _ => key.ToString()
        };
    }

    private void OnViewModelPreviewPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ManageViewModel.EffectivePreviewStyle)
            or nameof(ManageViewModel.MenuStyle)
            or nameof(ManageViewModel.OpacityPercent)
            or nameof(ManageViewModel.BlurStrengthPercent)
            or nameof(ManageViewModel.Theme)
            or nameof(ManageViewModel.AccentColorHex)
            or nameof(ManageViewModel.EnableCustomLayoutSizing))
        {
            RebuildStylePreview();
        }
    }

    private void OnPreviewViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(RadialMenuViewModel.VersionTick) or nameof(RadialMenuViewModel.CenterTitle))
            RebuildStylePreview();
    }

    private void RebuildStylePreview()
    {
        if (_vm is null || PreviewBackdropBorder is null || PreviewStyleHost is null)
            return;

        var isDark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
        var surfaceColor = Application.Current?.Resources.TryGetResource("ThemeSurfaceBrush", Application.Current.ActualThemeVariant, out var res) == true &&
                           res is ISolidColorBrush solid
            ? solid.Color
            : (isDark ? Color.Parse("#23262B") : Color.Parse("#F5F3EE"));

        if (_vm.BlurStrengthPercent > 0 && _vm.IsBlurSupported)
        {
            var blurAlpha = (byte)Math.Clamp(Math.Round(8 + (_vm.BlurStrengthPercent / 100.0) * 192), 8, 200);
            if (PreviewWallpaperGrid is not null)
                PreviewWallpaperGrid.Effect = new BlurEffect { Radius = (_vm.BlurStrengthPercent / 100.0) * 28.0 };
            if (PreviewBlurTintOverlay is not null)
                PreviewBlurTintOverlay.Background = new SolidColorBrush(Color.FromArgb(blurAlpha, surfaceColor.R, surfaceColor.G, surfaceColor.B));
        }
        else
        {
            if (PreviewWallpaperGrid is not null)
                PreviewWallpaperGrid.Effect = null;
            if (PreviewBlurTintOverlay is not null)
                PreviewBlurTintOverlay.Background = Brushes.Transparent;
        }
        PreviewBackdropBorder.Background = Brushes.Transparent;

        var style = _vm.EffectivePreviewStyle;
        if (style == MenuStyleMode.Radial)
        {
            PreviewStyleHost.Content = null;
            return;
        }

        var previewVm = _vm.PreviewViewModel;
        var opacity = Math.Clamp(_vm.OpacityPercent / 100.0, 0.30, 1.0);
        var items = previewVm.CurrentItems;

        PreviewStyleHost.Content = style switch
        {
            MenuStyleMode.Windows8Tiles => BuildTilePreview(previewVm, items, opacity, _vm.EnableCustomLayoutSizing),
            MenuStyleMode.Spotlight => BuildSpotlightPreview(previewVm, items, opacity, surfaceColor),
            MenuStyleMode.DockBar => BuildDockPreview(previewVm, items, opacity, surfaceColor),
            _ => BuildClassicPreview(previewVm, items, opacity, surfaceColor)
        };
    }

    private Control BuildPreviewHeader(RadialMenuViewModel previewVm, string title)
    {
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 0, 0, 8) };
        if (previewVm.CanGoBack)
        {
            var back = new Button
            {
                Content = new PathIcon { Data = Geometry.Parse(BuiltInIcons.ArrowLeftIcon), Width = 12, Height = 12 },
                Padding = new Thickness(8, 4),
                MinHeight = 28
            };
            back.Click += (_, _) => previewVm.GoBack();
            header.Children.Add(back);
        }

        header.Children.Add(new TextBlock
        {
            Text = title,
            FontWeight = FontWeight.SemiBold,
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center
        });
        return header;
    }

    private Control BuildPreviewNodeIcon(MenuNode node, double size, IBrush? iconBrush = null)
    {
        if (!string.IsNullOrWhiteSpace(node.IconPath) &&
            !node.IconPath.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) &&
            File.Exists(node.IconPath))
        {
            try
            {
                return new Image
                {
                    Source = new Bitmap(node.IconPath),
                    Width = size,
                    Height = size,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
            }
            catch
            {
                // Fall back to built-in icon.
            }
        }

        var iconKey = node.Type == MenuNodeType.Category
            ? (node.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true ? node.IconPath : "builtin:folder")
            : (node.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true ? node.IconPath : "ui:app");

        return new PathIcon
        {
            Data = BuiltInIcons.GetGeometry(iconKey),
            Width = size,
            Height = size,
            Foreground = iconBrush ?? Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private Control BuildTilePreview(RadialMenuViewModel previewVm, IReadOnlyList<MenuNode> items, double opacity, bool customSizing)
    {
        Color[] metroPalette =
        [
            Color.Parse("#0078D7"),
            Color.Parse("#008272"),
            Color.Parse("#5C2D91"),
            Color.Parse("#D83B01"),
            Color.Parse("#107C10"),
            Color.Parse("#008299")
        ];

        var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
        for (var i = 0; i < items.Count; i++)
        {
            var node = items[i];
            var (w, h) = customSizing
                ? node.TileSize switch
                {
                    TileSize.Small => (62.0, 62.0),
                    TileSize.Wide => (142.0, 68.0),
                    _ => (86.0, 68.0)
                }
                : (node.Type == MenuNodeType.Category ? (130.0, 68.0) : (86.0, 68.0));

            var bg = metroPalette[i % metroPalette.Length];
            var grid = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
            grid.Children.Add(BuildPreviewNodeIcon(node, w < 70 ? 20 : 24, Brushes.White));
            var label = new TextBlock
            {
                Text = node.Name,
                Foreground = Brushes.White,
                FontSize = 11,
                FontWeight = FontWeight.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetRow(label, 1);
            grid.Children.Add(label);

            var tile = new Button
            {
                Width = w,
                Height = h,
                Margin = new Thickness(4),
                Padding = new Thickness(8),
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(bg),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch,
                Content = grid
            };
            if (node.Type == MenuNodeType.Category)
                tile.Click += (_, _) => previewVm.OpenCategory(node);

            wrap.Children.Add(tile);
        }

        var container = new DockPanel { Opacity = opacity, Margin = new Thickness(4) };
        var header = BuildPreviewHeader(previewVm, previewVm.CenterTitle);
        DockPanel.SetDock(header, Dock.Top);
        container.Children.Add(header);
        container.Children.Add(new ScrollViewer { Content = wrap });
        return container;
    }

    private Control BuildSpotlightPreview(RadialMenuViewModel previewVm, IReadOnlyList<MenuNode> items, double opacity, Color surfaceColor)
    {
        var list = new StackPanel { Spacing = 4 };
        foreach (var node in items.Take(8))
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 8 };
            row.Children.Add(BuildPreviewNodeIcon(node, 18, Application.Current?.ActualThemeVariant == ThemeVariant.Dark ? Brushes.White : Brushes.Black));
            var name = new TextBlock { Text = node.Name, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(name, 1);
            row.Children.Add(name);
            var tag = new TextBlock
            {
                Text = node.Type == MenuNodeType.Category ? $"{node.Children.Count} items" : "App",
                FontSize = 11,
                Opacity = 0.6,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(tag, 2);
            row.Children.Add(tag);

            var btn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(10, 6),
                MinHeight = 34,
                CornerRadius = new CornerRadius(8),
                Content = row
            };
            if (node.Type == MenuNodeType.Category)
                btn.Click += (_, _) => previewVm.OpenCategory(node);

            list.Children.Add(btn);
        }

        var card = new Border
        {
            Opacity = opacity,
            Background = new SolidColorBrush(surfaceColor),
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1.2),
            BorderBrush = Application.Current?.Resources.TryGetResource("ThemeAccentBrush", Application.Current.ActualThemeVariant, out var acc) == true && acc is IBrush accBrush
                ? accBrush
                : Brushes.Gray,
            Padding = new Thickness(12),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    BuildPreviewHeader(previewVm, $"Spotlight — {previewVm.CenterTitle}"),
                    new ScrollViewer { MaxHeight = 320, Content = list }
                }
            }
        };
        return card;
    }

    private Control BuildDockPreview(RadialMenuViewModel previewVm, IReadOnlyList<MenuNode> items, double opacity, Color surfaceColor)
    {
        var row = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        if (previewVm.CanGoBack)
        {
            var back = new Button
            {
                Width = 42,
                Height = 42,
                Margin = new Thickness(3),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(6),
                Content = new PathIcon { Data = Geometry.Parse(BuiltInIcons.ArrowLeftIcon), Width = 14, Height = 14 }
            };
            back.Click += (_, _) => previewVm.GoBack();
            row.Children.Add(back);
        }

        foreach (var node in items.Take(8))
        {
            var btn = new Button
            {
                Width = 44,
                Height = 44,
                Margin = new Thickness(3),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(6),
                Content = BuildPreviewNodeIcon(node, 22, Application.Current?.ActualThemeVariant == ThemeVariant.Dark ? Brushes.White : Brushes.Black)
            };
            ToolTip.SetTip(btn, node.Name);
            if (node.Type == MenuNodeType.Category)
                btn.Click += (_, _) => previewVm.OpenCategory(node);
            row.Children.Add(btn);
        }

        return new Border
        {
            Opacity = opacity,
            Background = new SolidColorBrush(surfaceColor),
            CornerRadius = new CornerRadius(18),
            BorderThickness = new Thickness(1.2),
            BorderBrush = Brushes.Gray,
            Padding = new Thickness(10, 8),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 12),
            Child = row
        };
    }

    private Control BuildClassicPreview(RadialMenuViewModel previewVm, IReadOnlyList<MenuNode> items, double opacity, Color surfaceColor)
    {
        var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var node in items)
        {
            var stack = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center };
            stack.Children.Add(BuildPreviewNodeIcon(node, 22, Application.Current?.ActualThemeVariant == ThemeVariant.Dark ? Brushes.White : Brushes.Black));
            stack.Children.Add(new TextBlock
            {
                Text = node.Name,
                FontSize = 11,
                TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center
            });

            var btn = new Button
            {
                Width = 96,
                Height = 72,
                Margin = new Thickness(4),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(6),
                Content = stack
            };
            if (node.Type == MenuNodeType.Category)
                btn.Click += (_, _) => previewVm.OpenCategory(node);
            wrap.Children.Add(btn);
        }

        var windowCard = new Border
        {
            Opacity = opacity,
            Background = new SolidColorBrush(surfaceColor),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            BorderBrush = Brushes.Gray,
            Padding = new Thickness(12),
            Child = new DockPanel
            {
                Children =
                {
                    BuildPreviewHeader(previewVm, previewVm.CenterTitle),
                    new ScrollViewer { Content = wrap }
                }
            }
        };
        if (windowCard.Child is DockPanel dp && dp.Children.Count > 0)
            DockPanel.SetDock(dp.Children[0], Dock.Top);
        return windowCard;
    }

    private async void OnOpenTriggerWizardClicked(object? sender, RoutedEventArgs e)
    {
        var wizard = new TriggerWizardWindow();
        if (_vm is not null)
            UiScale.Apply(wizard, _vm.BuildCurrentConfig().Settings, baseWidth: 740, baseHeight: 640);
        await wizard.ShowDialog(this);
    }

    private async void OnTestShowMenuIn5SecondsClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn)
        {
            btn.IsEnabled = false;
            for (int i = 5; i >= 1; i--)
            {
                btn.Content = $"Showing menu in {i}s...";
                await Task.Delay(1000);
            }
            btn.Content = "Test show menu in 5 seconds";
            btn.IsEnabled = true;
        }

        try
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exe))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = "--show",
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
            }
        }
        catch { }
    }

    private async void OnCopyPermissionRuleClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string snippet } && !string.IsNullOrWhiteSpace(snippet) && Clipboard is not null)
        {
            await Clipboard.SetTextAsync(snippet);
        }
    }

    private void OnOpenPermissionSettingsClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string target })
            _vm?.OpenPermissionSettings(target);
    }

    private async void OnAddToOverlayClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        var preview = await _vm.GetOverlayApplyConsentAsync();
        if (preview is null) return;

        var confirmed = await ShowOverlayConsentDialogAsync(preview);
        if (confirmed)
            await _vm.ApplyOverlayWithSelfTestAsync();
    }

    private async void OnViewOverlayScriptClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        var text = await _vm.ReadOverlayScriptAsync();
        await ShowTextViewerDialogAsync(AppStrings.OverlayViewScriptButton, text);
    }

    private async void OnViewOverlayLogClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        var text = await _vm.ReadOverlayLogAsync();
        await ShowTextViewerDialogAsync(AppStrings.OverlayViewLogButton, text);
    }

    private async void OnCheckGameExeClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose game .exe",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Windows Executable") { Patterns = new[] { "*.exe" } },
                FilePickerFileTypes.All
            }
        });
        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(path))
            await _vm.CheckGameExeAsync(path);
    }

    private async void OnRemoveGameCompatFlagsClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null || string.IsNullOrWhiteSpace(_vm.OverlayCheckedGameExePath))
            return;

        var preview = new OverlayConsentPreview(
            "Remove Game Compatibility Flag",
            $"Remove DISABLEDXMAXIMIZEDWINDOWED from HKCU AppCompatFlags for {Path.GetFileName(_vm.OverlayCheckedGameExePath)}?",
            new[]
            {
                "Back up the existing AppCompatFlags\\Layers registry value.",
                "Remove DISABLEDXMAXIMIZEDWINDOWED so Windows Fullscreen Optimizations can work.",
                "Clicking 'Remove' in the Overlay card restores the original value."
            },
            new[] { $@"HKCU\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers\{_vm.OverlayCheckedGameExePath}" },
            RequiresAdmin: false,
            ScriptPreview: null);

        if (await ShowOverlayConsentDialogAsync(preview))
            await _vm.RemoveCheckedGameCompatFlagsAsync();
    }

    private async void OnInstallKwinFocusHelperClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        var preview = _vm.GetKwinFocusHelperConsent();
        if (preview is null) return;
        if (await ShowOverlayConsentDialogAsync(preview))
            await _vm.InstallKwinFocusHelperAsync();
    }

    private async void OnPickGameSafeFileClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose Game Executable",
            AllowMultiple = true,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Executables / Games") { Patterns = new[] { "*.exe", "*.app", "*.sh", "*" } },
                FilePickerFileTypes.All
            }
        });
        foreach (var file in files)
        {
            var path = file.TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(path))
                _vm.AddGameSafeExecutable(path);
        }
    }

    private async void OnPickGameSafeInstalledAppClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        var picked = await ShowInstalledAppPickerAsync("Choose Installed Game", "Add Game");
        if (picked is null) return;
        _vm.AddGameSafeExecutable(string.IsNullOrWhiteSpace(picked.Command) ? picked.Name : picked.Command);
    }

    private void OnRemoveGameSafeExeClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string name })
            _vm?.RemoveGameSafeExecutable(name);
    }

    private void OnOpenMenuClicked(object? sender, RoutedEventArgs e)
    {
        _vm?.RequestOpenMenu();
    }

    private async void OnApplyAndRestartClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        var saved = await _vm.SaveChangesAsync();
        if (!saved) return;

        try
        {
            var exePath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exePath))
            {
                var psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = exePath,
                    UseShellExecute = false
                };
                if (Program.IsDevLaunch)
                    psi.ArgumentList.Add("--dev");
                psi.ArgumentList.Add("--manage");
                System.Diagnostics.Process.Start(psi);
            }
        }
        catch (Exception ex)
        {
            _vm.IsStatusError = true;
            _vm.StatusMessage = $"Restart failed: {ex.Message}";
            return;
        }

        _allowCloseWithoutPrompt = true;
        if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
        else
            Close();
    }

    // ── Controller / Gamepad Navigation across Tabs, Inputs, Sliders & Buttons ──
    private DateTime _lastManageStickNavUtc = DateTime.MinValue;

    private void InitializeManageControllerNavigation()
    {
        // DialogOverlay (registered for this window) now owns controller navigation here. This older handler listened to the
        // same buttons too, so every press was handled twice: tabs jumped two pages and the focus skipped. Kept switched off.
        return;
#pragma warning disable CS0162
        var gp = _vm?.GamepadService;
        if (gp is null) return;

        gp.ButtonPressed += OnManageGamepadButtonPressed;
        gp.StickMoved += OnManageGamepadStickMoved;
        Closed += (_, _) =>
        {
            gp.ButtonPressed -= OnManageGamepadButtonPressed;
            gp.StickMoved -= OnManageGamepadStickMoved;
        };
#pragma warning restore CS0162
    }

    private void OnManageGamepadStickMoved(double x, double y)
    {
        var now = DateTime.UtcNow;
        if ((now - _lastManageStickNavUtc).TotalMilliseconds < 180)
            return;

        if (Math.Abs(y) >= 0.65 && Math.Abs(y) >= Math.Abs(x))
        {
            _lastManageStickNavUtc = now;
            Avalonia.Threading.Dispatcher.UIThread.Post(() => MoveControllerFocus(y < 0 ? -1 : 1));
        }
        else if (Math.Abs(x) >= 0.65)
        {
            _lastManageStickNavUtc = now;
            Avalonia.Threading.Dispatcher.UIThread.Post(() => HandleControllerHorizontal(x > 0 ? 1 : -1));
        }
    }

    private void OnManageGamepadButtonPressed(string button)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (!IsActive) return;

            var action = _vm?.ResolveControllerAction(button) ?? ControllerAction.None;
            switch (action)
            {
                case ControllerAction.NavigateUp:
                    MoveControllerFocus(-1);
                    return;
                case ControllerAction.NavigateDown:
                    MoveControllerFocus(1);
                    return;
                case ControllerAction.NavigateLeft:
                    HandleControllerHorizontal(-1);
                    return;
                case ControllerAction.NavigateRight:
                    HandleControllerHorizontal(1);
                    return;
                case ControllerAction.Confirm:
                    ActivateFocusedControllerElement();
                    return;
                case ControllerAction.Back:
                case ControllerAction.CloseMenu:
                    if (FocusManager?.GetFocusedElement() is ComboBox { IsDropDownOpen: true } openCombo)
                        openCombo.IsDropDownOpen = false;
                    else
                        Close();
                    return;
                case ControllerAction.PreviousPage:
                    CycleTabControl(MainTabControl, -1);
                    return;
                case ControllerAction.NextPage:
                    CycleTabControl(MainTabControl, 1);
                    return;
            }

            switch (button)
            {
                case "LeftShoulder":
                    CycleTabControl(MainTabControl, -1);
                    break;
                case "RightShoulder":
                    CycleTabControl(MainTabControl, 1);
                    break;
                case "LeftTrigger":
                    CycleFocusedOrActiveSubTab(-1);
                    break;
                case "RightTrigger":
                    CycleFocusedOrActiveSubTab(1);
                    break;
                case "DPadUp":
                    MoveControllerFocus(-1);
                    break;
                case "DPadDown":
                    MoveControllerFocus(1);
                    break;
                case "DPadLeft":
                    HandleControllerHorizontal(-1);
                    break;
                case "DPadRight":
                    HandleControllerHorizontal(1);
                    break;
                case "South":
                    ActivateFocusedControllerElement();
                    break;
                case "East":
                    if (FocusManager?.GetFocusedElement() is ComboBox { IsDropDownOpen: true } cb)
                        cb.IsDropDownOpen = false;
                    else
                        Close();
                    break;
            }
        });
    }

    private static void CycleTabControl(TabControl? tc, int delta)
    {
        if (tc is null || tc.ItemCount <= 0) return;
        tc.SelectedIndex = (tc.SelectedIndex + delta + tc.ItemCount) % tc.ItemCount;
    }

    private void CycleFocusedOrActiveSubTab(int delta)
    {
        var focused = FocusManager?.GetFocusedElement() as Visual;
        var subTc = FindAncestor<TabControl>(focused);
        if (subTc is null || ReferenceEquals(subTc, MainTabControl))
        {
            subTc = FindActiveDescendantTabControl(MainTabControl);
        }
        CycleTabControl(subTc, delta);
    }

    private static TabControl? FindActiveDescendantTabControl(Visual? root)
    {
        if (root is null) return null;
        foreach (var child in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root))
        {
            if (child is TabControl tc && tc.IsEffectivelyVisible && tc.ItemCount > 0)
                return tc;
        }
        return null;
    }

    private static T? FindAncestor<T>(Visual? v) where T : Visual
    {
        while (v is not null)
        {
            if (v is T match) return match;
            v = Avalonia.VisualTree.VisualExtensions.GetVisualParent(v);
        }
        return null;
    }

    private void MoveControllerFocus(int direction)
    {
        var focusables = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(this)
            .OfType<Control>()
            .Where(c => c.Focusable && c.IsEffectivelyVisible && c.IsEffectivelyEnabled &&
                        c is Button or CheckBox or ComboBox or Slider or TextBox or NumericUpDown or TabItem)
            .ToList();

        if (focusables.Count == 0) return;

        var current = FocusManager?.GetFocusedElement() as Control;
        var idx = current is not null ? focusables.IndexOf(current) : -1;
        var nextIdx = idx < 0
            ? (direction > 0 ? 0 : focusables.Count - 1)
            : (idx + direction + focusables.Count) % focusables.Count;

        var next = focusables[nextIdx];
        next.Focus(NavigationMethod.Directional);
        next.BringIntoView();
    }

    private void HandleControllerHorizontal(int dir)
    {
        var focused = FocusManager?.GetFocusedElement();
        if (focused is Slider slider)
        {
            var step = slider.TickFrequency > 0 ? slider.TickFrequency : (slider.Maximum - slider.Minimum) / 20.0;
            slider.Value = Math.Clamp(slider.Value + (dir * step), slider.Minimum, slider.Maximum);
            return;
        }
        if (focused is NumericUpDown nud)
        {
            var cur = nud.Value ?? 0m;
            var step = nud.Increment > 0 ? nud.Increment : 1m;
            nud.Value = Math.Clamp(cur + (dir * step), nud.Minimum, nud.Maximum);
            return;
        }
        if (focused is TabItem ti && FindAncestor<TabControl>(ti) is { } tc)
        {
            CycleTabControl(tc, dir);
            return;
        }
        MoveControllerFocus(dir);
    }

    private void ActivateFocusedControllerElement()
    {
        var focused = FocusManager?.GetFocusedElement();
        switch (focused)
        {
            case CheckBox cb:
                cb.IsChecked = !(cb.IsChecked ?? false);
                break;
            case ComboBox combo:
                if (combo.ItemCount > 0)
                    combo.SelectedIndex = (combo.SelectedIndex + 1) % combo.ItemCount;
                break;
            case TabItem tab when FindAncestor<TabControl>(tab) is { } tc:
                tc.SelectedItem = tab;
                break;
            case Button btn:
                btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (btn.Command?.CanExecute(btn.CommandParameter) == true)
                    btn.Command.Execute(btn.CommandParameter);
                break;
        }
    }

    private async Task<bool> ShowOverlayConsentDialogAsync(OverlayConsentPreview preview)
    {
        var tcs = new TaskCompletionSource<bool>();
        var dlg = new Window
        {
            Title = preview.Title,
            Width = 560,
            Height = 460,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = true
        };

        var changesText = string.Join("\n", preview.Changes.Select(c => $"• {c}"));
        var filesText = preview.FilesOrKeysTouched.Count == 0
            ? "None (read-only)"
            : string.Join("\n", preview.FilesOrKeysTouched.Select(f => $"• {f}"));

        var applyBtn = new Button
        {
            Content = AppStrings.OverlayApplyButton,
            MinWidth = 100,
            MinHeight = 38
        };
        applyBtn.Classes.Add("accent");
        applyBtn.Click += (_, _) => { tcs.TrySetResult(true); dlg.Close(); };

        var cancelBtn = new Button
        {
            Content = AppStrings.Cancel,
            MinWidth = 100,
            MinHeight = 38
        };
        cancelBtn.Click += (_, _) => { tcs.TrySetResult(false); dlg.Close(); };

        dlg.Closed += (_, _) => tcs.TrySetResult(false);

        dlg.Content = new DockPanel
        {
            Margin = new Thickness(18),
            LastChildFill = true,
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 10,
                    Margin = new Thickness(0, 14, 0, 0),
                    [DockPanel.DockProperty] = Dock.Bottom,
                    Children = { cancelBtn, applyBtn }
                },
                new ScrollViewer
                {
                    Content = new StackPanel
                    {
                        Spacing = 10,
                        Children =
                        {
                            new TextBlock { Text = preview.Summary, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold },
                            new TextBlock { Text = preview.RequiresAdmin ? "Admin rights needed: Yes" : "Admin rights needed: No", FontSize = 12, Opacity = 0.8 },
                            new TextBlock { Text = "What will change:", FontWeight = FontWeight.SemiBold },
                            new TextBlock { Text = changesText, TextWrapping = TextWrapping.Wrap, FontSize = 12 },
                            new TextBlock { Text = "Files / Registry keys touched:", FontWeight = FontWeight.SemiBold },
                            new TextBlock { Text = filesText, TextWrapping = TextWrapping.Wrap, FontSize = 12 }
                        }
                    }
                }
            }
        };

        RadialLauncher.App.Services.DialogOverlay.Register(dlg, always: true);
        await dlg.ShowDialog(this);
        return await tcs.Task;
    }

    private async Task ShowTextViewerDialogAsync(string title, string text)
    {
        var dlg = new Window
        {
            Title = title,
            Width = 620,
            Height = 460,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = true
        };

        var closeBtn = new Button { Content = AppStrings.Close, MinWidth = 100, MinHeight = 38, HorizontalAlignment = HorizontalAlignment.Right };
        closeBtn.Click += (_, _) => dlg.Close();

        dlg.Content = new DockPanel
        {
            Margin = new Thickness(16),
            LastChildFill = true,
            Children =
            {
                new StackPanel
                {
                    Margin = new Thickness(0, 12, 0, 0),
                    [DockPanel.DockProperty] = Dock.Bottom,
                    Children = { closeBtn }
                },
                new TextBox
                {
                    Text = text,
                    IsReadOnly = true,
                    AcceptsReturn = true,
                    TextWrapping = TextWrapping.Wrap,
                    FontFamily = FontFamily.Parse("Consolas,Menlo,monospace")
                }
            }
        };

        RadialLauncher.App.Services.DialogOverlay.Register(dlg, always: true);
        await dlg.ShowDialog(this);
    }

    private void OnOpenUpdateLinkClicked(object? sender, RoutedEventArgs e)
    {
        var url = _vm?.UpdateReleaseUrl;
        if (string.IsNullOrWhiteSpace(url)) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch { }
    }

    private void OnOpenDataFolderClicked(object? sender, RoutedEventArgs e)
    {
        var dir = _vm?.DataDirectory;
        if (string.IsNullOrWhiteSpace(dir)) return;
        try
        {
            Directory.CreateDirectory(dir);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = dir, UseShellExecute = true });
        }
        catch { }
    }

    private void OnOpenConfigFileClicked(object? sender, RoutedEventArgs e)
    {
        var path = _vm?.ConfigFilePath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch { }
    }

    private void OnOpenLogFolderClicked(object? sender, RoutedEventArgs e)
    {
        var dir = _vm?.LogDirectory;
        if (string.IsNullOrWhiteSpace(dir)) return;
        try
        {
            Directory.CreateDirectory(dir);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = dir,
                UseShellExecute = true
            });
        }
        catch { }
    }

    private void OnSendDiagnosticsClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm?.CrashLogService is { } log)
            ErrorReportWindow.ShowManual(log, _vm.BuildCurrentConfig().Settings, _vm.PlatformService);
    }

    /// <summary>Developer mode: raises a real exception (with a real stack trace) and shows the error screen, whose Send button opens a pre-filled GitHub issue.</summary>
    private void OnTestErrorScreenClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm?.CrashLogService is not { } log)
            return;
        try
        {
            TestFailure.Throw();
        }
        catch (Exception ex)
        {
            log.Log(RadialLauncher.Core.Models.DiagnosticLogLevel.Error, "Developer test of the error screen", ex);
            ErrorReportWindow.ShowException("Developer test (Settings → Diagnostics)", ex, log, _vm.BuildCurrentConfig().Settings, _vm.PlatformService, force: true);
        }
    }

    /// <summary>Developer mode: raises a test exception and reports it straight to the GitHub page (a pre-filled issue opens in the browser).</summary>
    private async void OnReportTestExceptionClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm?.CrashLogService is not { } log)
            return;
        Exception? caught = null;
        try { TestFailure.Throw(); }
        catch (Exception ex) { caught = ex; }
        log.Log(RadialLauncher.Core.Models.DiagnosticLogLevel.Error, "Developer test report sent to GitHub", caught);
        _vm.StatusMessage = await ErrorReportWindow.SendDirectAsync("Developer test (Settings → Diagnostics)", caught, log.ReadLogTail(60), "Test report from the --dev button.", log, this);
    }

    private static class TestFailure
    {
        public static void Throw() => Step(3);
        private static void Step(int n) { if (n > 0) Step(n - 1); else throw new InvalidOperationException("Test exception from the --dev error screen button (nothing is wrong)."); }
    }

    private void OnPruneLogsClicked(object? sender, RoutedEventArgs e)
    {
        var n = _vm?.CrashLogService?.PruneOldLogs() ?? 0;
        if (_vm is not null)
            _vm.StatusMessage = n == 0 ? "No old logs to delete." : $"Deleted {n} old log file(s).";
    }

    private async void OnClearStorageClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null || (sender as Control)?.Tag is not string key)
            return;
        var title = _vm.StorageTitleOf(key) ?? key;
        var warning = _vm.StorageWarningOf(key);
        var text = $"Delete all saved “{title}”?" + (string.IsNullOrEmpty(warning) ? "" : "\n" + warning);
        if (await ShowConfirmAsync("Clear saved files", text))
            _vm.ClearStorage(key);
    }

    private async void OnExportDiagnosticsClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        var file = await StorageProvider.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
        {
            Title = "Export Diagnostics Zip",
            SuggestedFileName = $"RadialLauncher-Diagnostics-{DateTime.Now:yyyyMMdd-HHmm}.zip",
            DefaultExtension = "zip"
        });
        if (file is null) return;
        _vm.ExportDiagnostics(file.Path.LocalPath);
    }

    private async void OnBrowsePublishOutputClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        var folders = await StorageProvider.OpenFolderPickerAsync(new Avalonia.Platform.Storage.FolderPickerOpenOptions
        {
            Title = "Select Publish Output Folder",
            AllowMultiple = false
        });
        if (folders.Count > 0)
            _vm.PublishOutputFolder = folders[0].Path.LocalPath;
    }

    private static string? FindAppCsprojPath()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            if (string.IsNullOrWhiteSpace(start))
                continue;

            var dir = new DirectoryInfo(start);
            for (var depth = 0; depth < 8 && dir is not null; depth++, dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "src", "RadialLauncher.App", "RadialLauncher.App.csproj");
                if (File.Exists(candidate))
                    return candidate;

                var direct = Path.Combine(dir.FullName, "RadialLauncher.App.csproj");
                if (File.Exists(direct))
                    return direct;
            }
        }

        return null;
    }

    private void OnPublishAndCloseClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        var csproj = FindAppCsprojPath();
        if (csproj is null)
        {
            _vm.IsStatusError = true;
            _vm.StatusMessage = "Could not locate RadialLauncher.App.csproj from current workspace.";
            return;
        }

        var rid = $"{_vm.PublishOs}-{_vm.PublishCpu}";
        var outDir = string.IsNullOrWhiteSpace(_vm.PublishOutputFolder)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"RadialLauncher-{rid}")
            : _vm.PublishOutputFolder;
        var selfContained = _vm.PublishSelfContained ? "true" : "false";
        var cmdArgs = $"publish \"{csproj}\" -c Release -r {rid} -o \"{outDir}\" --self-contained {selfContained}";

        // The updater downloads a .zip whose name contains win / linux / osx, so the publish also produces
        // RadialLauncher-<os>-<cpu>.zip next to the output folder, ready to attach to a GitHub release.
        var parent = Path.GetDirectoryName(outDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? outDir;
        var zipPath = Path.Combine(parent, $"RadialLauncher-{rid}.zip");
        var winZip = $"powershell -NoProfile -Command \"Compress-Archive -Path '{outDir}\\*' -DestinationPath '{zipPath}' -Force\" && echo. && echo Release file: {zipPath}";
        var unixZip = $"(rm -f \"{zipPath}\"; cd \"{outDir}\" && zip -qr \"{zipPath}\" .) && echo && echo \"Release file: {zipPath}\"";

        try
        {
            if (OperatingSystem.IsWindows())
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/k dotnet {cmdArgs} && {winZip}",
                    UseShellExecute = true
                });
            }
            else if (OperatingSystem.IsMacOS())
            {
                var script = $"dotnet {cmdArgs} && {unixZip}";
                var psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "osascript",
                    UseShellExecute = false
                };
                psi.ArgumentList.Add("-e");
                psi.ArgumentList.Add($"tell application \"Terminal\" to activate");
                psi.ArgumentList.Add("-e");
                psi.ArgumentList.Add($"tell application \"Terminal\" to do script \"{script.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"");
                System.Diagnostics.Process.Start(psi);
            }
            else
            {
                var bashCmd = $"dotnet {cmdArgs} && {unixZip}; echo; read -p 'Press Enter to close...'";
                var launched = false;
                foreach (var (term, flag) in new[]
                         {
                             ("konsole", "-e"),
                             ("gnome-terminal", "--"),
                             ("x-terminal-emulator", "-e"),
                             ("xterm", "-e")
                         })
                {
                    try
                    {
                        var psi = new System.Diagnostics.ProcessStartInfo { FileName = term, UseShellExecute = false };
                        psi.ArgumentList.Add(flag);
                        psi.ArgumentList.Add("bash");
                        psi.ArgumentList.Add("-lc");
                        psi.ArgumentList.Add(bashCmd);
                        System.Diagnostics.Process.Start(psi);
                        launched = true;
                        break;
                    }
                    catch { }
                }

                if (!launched)
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = "dotnet",
                        Arguments = cmdArgs,
                        UseShellExecute = false
                    });
                }
            }

            _vm.IsStatusError = false;
            _vm.StatusMessage = $"Publishing {rid} to {outDir} in Terminal, then zipping to {zipPath} for the updater...";
        }
        catch (Exception ex)
        {
            _vm.IsStatusError = true;
            _vm.StatusMessage = $"Failed to launch publish in Terminal: {ex.Message}";
        }
    }
}
