using System.Collections;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using RadialLauncher.App.Models;
using RadialLauncher.App.ViewModels;
using PathShape = Avalonia.Controls.Shapes.Path;

namespace RadialLauncher.App.Controls;

public partial class ControllerMapView : UserControl
{
    public static readonly StyledProperty<string?> SelectedControllerProperty =
        AvaloniaProperty.Register<ControllerMapView, string?>(
            nameof(SelectedController),
            defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<string?> SelectedButtonProperty =
        AvaloniaProperty.Register<ControllerMapView, string?>(
            nameof(SelectedButton),
            defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<IReadOnlyDictionary<string, string>?> BindingsProperty =
        AvaloniaProperty.Register<ControllerMapView, IReadOnlyDictionary<string, string>?>(
            nameof(Bindings));

    public static readonly StyledProperty<bool> ShowControllerSelectorProperty =
        AvaloniaProperty.Register<ControllerMapView, bool>(
            nameof(ShowControllerSelector),
            defaultValue: true);

    public static readonly StyledProperty<ICommand?> ButtonClickedCommandProperty =
        AvaloniaProperty.Register<ControllerMapView, ICommand?>(
            nameof(ButtonClickedCommand));

    private readonly ControllerMapViewModel _viewModel = new();
    private readonly List<(ControllerMapButton Button, PathShape Shape)> _regionShapes = new();
    private bool _syncingController;

    public event Action<string, string>? ButtonClicked;

    public string? SelectedController
    {
        get => GetValue(SelectedControllerProperty);
        set => SetValue(SelectedControllerProperty, value);
    }

    public string? SelectedButton
    {
        get => GetValue(SelectedButtonProperty);
        set => SetValue(SelectedButtonProperty, value);
    }

    public IReadOnlyDictionary<string, string>? Bindings
    {
        get => GetValue(BindingsProperty);
        set => SetValue(BindingsProperty, value);
    }

    public bool ShowControllerSelector
    {
        get => GetValue(ShowControllerSelectorProperty);
        set => SetValue(ShowControllerSelectorProperty, value);
    }

    public ICommand? ButtonClickedCommand
    {
        get => GetValue(ButtonClickedCommandProperty);
        set => SetValue(ButtonClickedCommandProperty, value);
    }

    public ControllerMapView()
    {
        InitializeComponent();
        LayoutRoot.DataContext = _viewModel;

        _viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ControllerMapViewModel.SelectedControllerItem))
            {
                if (!_syncingController && _viewModel.SelectedControllerItem is { } item)
                {
                    _syncingController = true;
                    SetCurrentValue(SelectedControllerProperty, item.Id);
                    _syncingController = false;
                }
                RebuildHitRegions();
            }
            else if (args.PropertyName == nameof(ControllerMapViewModel.SelectedButton))
            {
                SetCurrentValue(SelectedButtonProperty, _viewModel.SelectedButton);
                RefreshRegionStates();
            }
        };

        _viewModel.ButtonClicked += (controllerId, buttonName) =>
        {
            ButtonClicked?.Invoke(controllerId, buttonName);
            var cmd = ButtonClickedCommand;
            if (cmd is not null && cmd.CanExecute(buttonName))
                cmd.Execute(buttonName);
        };

        RebuildHitRegions();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == SelectedControllerProperty && !_syncingController)
        {
            _syncingController = true;
            _viewModel.SetControllerById(change.GetNewValue<string?>());
            _syncingController = false;
        }
        else if (change.Property == SelectedButtonProperty)
        {
            _viewModel.SelectedButton = change.GetNewValue<string?>();
            RefreshRegionStates();
        }
        else if (change.Property == BindingsProperty)
        {
            RefreshRegionStates();
        }
        else if (change.Property == ShowControllerSelectorProperty)
        {
            SelectorBar.IsVisible = change.GetNewValue<bool>();
        }
    }

    private void RebuildHitRegions()
    {
        HitRegionCanvas.Children.Clear();
        _regionShapes.Clear();

        var controller = _viewModel.SelectedControllerItem;
        if (controller is null)
            return;

        foreach (var btn in controller.Buttons)
        {
            if (string.IsNullOrWhiteSpace(btn.PathData))
                continue;

            Geometry geometry;
            try
            {
                geometry = Geometry.Parse(btn.PathData);
            }
            catch
            {
                continue;
            }

            var path = new PathShape
            {
                Data = geometry
            };
            path.Classes.Add("hotspot");

            var capturedName = btn.Name;
            path.PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(path).Properties.IsLeftButtonPressed)
                {
                    _viewModel.SelectButtonCommand.Execute(capturedName);
                    e.Handled = true;
                }
            };

            HitRegionCanvas.Children.Add(path);
            _regionShapes.Add((btn, path));
        }

        RefreshRegionStates();
    }

    private void RefreshRegionStates()
    {
        var selected = SelectedButton;
        var bindings = Bindings;

        foreach (var (btn, shape) in _regionShapes)
        {
            bool isSelected = !string.IsNullOrEmpty(selected) &&
                              string.Equals(btn.Name, selected, StringComparison.OrdinalIgnoreCase);

            string? boundAction = null;
            bool isBound = bindings is not null &&
                           bindings.TryGetValue(btn.Name, out boundAction) &&
                           !string.IsNullOrWhiteSpace(boundAction);

            shape.Classes.Set("selected", isSelected);
            shape.Classes.Set("bound", isBound && !isSelected);

            var tip = isBound
                ? $"{btn.Label} ({btn.Name}) — {boundAction}"
                : $"{btn.Label} ({btn.Name})";
            ToolTip.SetTip(shape, tip);
        }
    }
}
