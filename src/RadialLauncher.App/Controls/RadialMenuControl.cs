using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using RadialLauncher.App.Resources;
using RadialLauncher.App.Services;
using RadialLauncher.App.ViewModels;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.App.Controls;

public sealed class RadialMenuControl : Control
{
    public static readonly StyledProperty<RadialMenuViewModel?> ViewModelProperty =
        AvaloniaProperty.Register<RadialMenuControl, RadialMenuViewModel?>(nameof(ViewModel));

    public static readonly StyledProperty<bool> IsPreviewModeProperty =
        AvaloniaProperty.Register<RadialMenuControl, bool>(nameof(IsPreviewMode));

    private const double RingGap = 5.0;
    private const double DeadZoneRadius = 12.0;

    private readonly Dictionary<string, Bitmap?> _bitmapCache = new(StringComparer.Ordinal);
    private readonly DispatcherTimer _animTimer;
    private readonly DispatcherTimer _hoverExpandTimer;
    private readonly DispatcherTimer _tooltipTimer;

    private DateTime _animStartUtc;
    private double _animProgress = 1.0;
    private double _outerRingAnimProgress = 1.0;
    private bool _animatingOuterRingOnly;
    private int _lastRingCount = 1;

    private RadialHitRegion _hoveredRegion = RadialHitRegion.Outside;
    private int _hoveredRingIndex = -1;
    private int _hoveredSliceIndex = -1;
    private int _hoveredPageButton; // -1 = prev, 1 = next, 0 = none
    private int _hoveredHubButton; // 1 = add (+), 2 = settings (gear), 0 = none
    private int _dragReorderRingIndex = -1;
    private int _dragReorderSliceIndex = -1;
    private Point _dragReorderStartPos;
    private Point? _flickStartPoint;
    private bool _flickArmed;
    private double _scrubDelta;
    private Point _lastPointerPos;

    private double EffectiveRingGap =>
        ViewModel?.Settings.EnableCustomRingGeometry == true
            ? ViewModel.Settings.RingGapPx
            : RingGap;
    private bool _showTooltip;
    private MenuNode? _pendingHoverNode;
    private int _pendingHoverRingIndex = -1;

    public event Action<MenuNode>? AppActivated;
    public event Action? OutsideClicked;
    public event Action? HideRequested;
    public event Action? ManageRequested;
    public event Action? SettingsRequested;
    public event Action<int, int, int>? SliceReordered;
    public event Action? PointerActivity;
    public event Action? SliceCrossed;

    public ISoundFeedbackService? SoundFeedback { get; set; }

    public RadialMenuViewModel? ViewModel
    {
        get => GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public bool IsPreviewMode
    {
        get => GetValue(IsPreviewModeProperty);
        set => SetValue(IsPreviewModeProperty, value);
    }

    public RadialMenuControl()
    {
        ClipToBounds = false;
        _animTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, OnAnimTick);
        _hoverExpandTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(180), DispatcherPriority.Input, OnHoverExpandTick);
        _tooltipTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(320), DispatcherPriority.Render, OnTooltipTick);
    }

    static RadialMenuControl()
    {
        AffectsRender<RadialMenuControl>(ViewModelProperty, IsPreviewModeProperty);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ViewModelProperty)
        {
            if (change.OldValue is RadialMenuViewModel oldVm)
                oldVm.PropertyChanged -= OnViewModelPropertyChanged;

            if (change.NewValue is RadialMenuViewModel newVm)
            {
                newVm.PropertyChanged += OnViewModelPropertyChanged;
                TriggerAnimation();
            }
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RadialMenuViewModel.CenterSubtitle))
        {
            InvalidateVisual();
            return;
        }

        if (e.PropertyName == nameof(RadialMenuViewModel.VersionTick))
        {
            _hoveredSliceIndex = -1;
            _hoveredRingIndex = -1;
            _hoveredRegion = RadialHitRegion.Outside;
            _showTooltip = false;
            _hoverExpandTimer.Stop();
            _tooltipTimer.Stop();

            var newRingCount = ViewModel?.OpenRingCategories.Count ?? 1;
            if (newRingCount > _lastRingCount && newRingCount > 1)
            {
                _lastRingCount = newRingCount;
                TriggerOuterRingAnimation();
            }
            else
            {
                _lastRingCount = newRingCount;
                _outerRingAnimProgress = 1.0;
                InvalidateVisual();
            }
        }
    }

    public void TriggerAnimation()
    {
        _lastRingCount = ViewModel?.OpenRingCategories.Count ?? 1;
        _animatingOuterRingOnly = false;
        _outerRingAnimProgress = 1.0;

        if (ViewModel?.ReduceAnimation == true || IsPreviewMode)
        {
            _animTimer.Stop();
            _animProgress = 1.0;
            InvalidateVisual();
            return;
        }

        _animStartUtc = DateTime.UtcNow;
        _animProgress = 0.0;
        _animTimer.Start();
        InvalidateVisual();
    }

    private void TriggerOuterRingAnimation()
    {
        _animatingOuterRingOnly = true;
        _animProgress = 1.0;

        if (ViewModel?.ReduceAnimation == true)
        {
            _animTimer.Stop();
            _outerRingAnimProgress = 1.0;
            InvalidateVisual();
            return;
        }

        _animStartUtc = DateTime.UtcNow;
        _outerRingAnimProgress = 0.0;
        _animTimer.Start();
        InvalidateVisual();
    }

    private (Point Center, RingMetrics Metrics, IReadOnlyList<int> RingSliceCounts) GetLayoutState()
    {
        var vm = ViewModel;
        var ringCount = vm?.OpenRingCategories.Count ?? 1;
        var uiScale = (vm?.Settings.EffectiveUiScalePercent ?? 100) / 100.0;
        var minHub = Math.Max(48.0, (vm?.Settings.HitTargetSizePx ?? 52) * 0.95 * uiScale);
        var shrink = vm?.Settings.ShrinkDeepRings == true;
        var boundsMin = Math.Min(Bounds.Width, Bounds.Height);
        // Default: rings keep their size and the layout may grow to the whole window; the old behaviour capped it at 580*scale.
        var effectiveSize = shrink ? Math.Min(boundsMin, 580.0 * uiScale) : boundsMin;
        var metrics = RadialLayoutCalculator.CalculateConcentricMetrics(effectiveSize, effectiveSize, ringCount, minHub, uiScale, shrinkToFit: shrink);

        var thicknessFactor = vm?.Settings.EnableCustomRingGeometry == true
            ? vm.Settings.RingThicknessScalePercent / 100.0
            : 1.0;

        var scale = 0.88 + (0.12 * _animProgress);
        var hubFactor = Math.Clamp((vm?.Settings.RadialHubSizePercent ?? 100) / 100.0, 0.7, 1.4);
        var hubRadius = metrics.HubRadius * scale * hubFactor;
        var scaledMetrics = new RingMetrics(
            hubRadius,
            metrics.RingThickness * thicknessFactor * scale,
            (metrics.TotalOuterRadius * scale) + (hubRadius - (metrics.HubRadius * scale)),
            metrics.ScaleFactor);

        var counts = new List<int>(ringCount);
        if (vm is not null)
        {
            for (var r = 0; r < ringCount; r++)
            {
                var cat = vm.OpenRingCategories[r];
                var pageIdx = r == ringCount - 1 ? vm.CurrentPageIndex : 0;
                counts.Add(RadialLayoutCalculator.GetPageItems(cat.Children, pageIdx, vm.GetEffectiveRingCapacity(cat)).Count);
            }
        }

        var center = new Point(Bounds.Width / 2.0, Bounds.Height / 2.0);
        return (center, scaledMetrics, counts);
    }

    private (Rect PrevRect, Rect NextRect) GetPaginationRects()
    {
        var btnSize = Math.Max(48.0, ViewModel?.Settings.HitTargetSizePx ?? 48);
        var y = Bounds.Height - btnSize - 6;
        var cx = Bounds.Width / 2.0;
        return (
            new Rect(cx - btnSize - 56, y, btnSize + 8, btnSize),
            new Rect(cx + 48, y, btnSize + 8, btnSize)
        );
    }

    private static (Rect AddRect, Rect SettingsRect) GetHubActionRects(Point center, double hubRadius)
    {
        const double size = 26.0;
        var y = center.Y + (hubRadius * 0.14) - (size / 2.0);
        var offsetX = hubRadius * 0.54;
        return (
            new Rect(center.X - offsetX - (size / 2.0), y, size, size),
            new Rect(center.X + offsetX - (size / 2.0), y, size, size)
        );
    }

    private void OnAnimTick(object? sender, EventArgs e)
    {
        const double durationMs = 160.0;
        var elapsed = (DateTime.UtcNow - _animStartUtc).TotalMilliseconds;
        var t = Math.Clamp(elapsed / durationMs, 0.0, 1.0);
        var eased = 1.0 - Math.Pow(1.0 - t, 3);

        if (_animatingOuterRingOnly)
            _outerRingAnimProgress = eased;
        else
            _animProgress = eased;

        if (t >= 1.0)
            _animTimer.Stop();

        InvalidateVisual();
    }

    private void OnHoverExpandTick(object? sender, EventArgs e)
    {
        _hoverExpandTimer.Stop();
        var vm = ViewModel;
        if (vm is null || _pendingHoverNode is null)
            return;

        if (!vm.IsNodeAvailable(_pendingHoverNode))
            return;

        if (_pendingHoverNode.Type == MenuNodeType.Category)
        {
            vm.OpenCategoryInRing(_pendingHoverNode, _pendingHoverRingIndex);
        }
        else if (vm.Settings.DwellToClick && !IsPreviewMode)
        {
            AppActivated?.Invoke(_pendingHoverNode);
        }
    }

    private void OnTooltipTick(object? sender, EventArgs e)
    {
        _tooltipTimer.Stop();
        if (_hoveredRegion == RadialHitRegion.Slice && _hoveredSliceIndex >= 0)
        {
            _showTooltip = true;
            InvalidateVisual();
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        PointerActivity?.Invoke();

        var vm = ViewModel;
        if (vm is null)
            return;

        var pos = e.GetPosition(this);
        if (!IsPreviewMode && vm.Settings.EnableFlickToLaunch)
        {
            _flickStartPoint = pos;
            _flickArmed = false;
        }
        _lastPointerPos = pos;

        if (vm.PageCount > 1)
        {
            var (prevRect, nextRect) = GetPaginationRects();
            var newPageHover = prevRect.Contains(pos) ? -1 : nextRect.Contains(pos) ? 1 : 0;
            if (newPageHover != 0)
            {
                _hoveredPageButton = newPageHover;
                _hoveredRegion = RadialHitRegion.Outside;
                _hoveredSliceIndex = -1;
                _hoveredRingIndex = -1;
                _showTooltip = false;
                _hoverExpandTimer.Stop();
                _tooltipTimer.Stop();
                InvalidateVisual();
                return;
            }
        }

        _hoveredPageButton = 0;
        var (center, metrics, counts) = GetLayoutState();

        if (!IsPreviewMode)
        {
            var (addRect, settingsRect) = GetHubActionRects(center, metrics.HubRadius);
            var newHubBtn = addRect.Contains(pos) ? 1 : settingsRect.Contains(pos) ? 2 : 0;
            if (newHubBtn != 0)
            {
                if (_hoveredHubButton != newHubBtn || _hoveredRegion != RadialHitRegion.Center)
                {
                    _hoveredHubButton = newHubBtn;
                    _hoveredRegion = RadialHitRegion.Center;
                    _hoveredSliceIndex = -1;
                    _hoveredRingIndex = -1;
                    _showTooltip = false;
                    _hoverExpandTimer.Stop();
                    _tooltipTimer.Stop();
                    InvalidateVisual();
                }
                return;
            }
        }

        _hoveredHubButton = 0;
        var hit = RadialLayoutCalculator.HitTestConcentric(
            pos.X - center.X,
            pos.Y - center.Y,
            metrics.HubRadius,
            metrics.RingThickness,
            EffectiveRingGap,
            counts,
            DeadZoneRadius);

        if (!IsPreviewMode && vm.Settings.EnableFlickToLaunch && _flickStartPoint is { } flickStart)
        {
            var dx = pos.X - flickStart.X;
            var dy = pos.Y - flickStart.Y;
            if (Math.Sqrt((dx * dx) + (dy * dy)) >= 22.0)
            {
                _flickArmed = true;
                if (hit.Region != RadialHitRegion.Slice)
                {
                    HighlightByDirection(dx, dy);
                    return;
                }
            }
        }

        if (IsPreviewMode && _dragReorderSliceIndex >= 0 &&
            Math.Sqrt(Math.Pow(pos.X - _dragReorderStartPos.X, 2) + Math.Pow(pos.Y - _dragReorderStartPos.Y, 2)) > 10.0)
        {
            if (hit.Region == RadialHitRegion.Slice &&
                hit.RingIndex == _dragReorderRingIndex &&
                hit.SliceIndex != _dragReorderSliceIndex)
            {
                var fromIdx = _dragReorderSliceIndex;
                _dragReorderSliceIndex = hit.SliceIndex;
                SliceReordered?.Invoke(_dragReorderRingIndex, fromIdx, hit.SliceIndex);
            }
            return;
        }

        if (hit.Region != _hoveredRegion || hit.SliceIndex != _hoveredSliceIndex || hit.RingIndex != _hoveredRingIndex)
        {
            _hoveredRegion = hit.Region;
            _hoveredSliceIndex = hit.SliceIndex;
            _hoveredRingIndex = hit.RingIndex;
            _showTooltip = false;
            _tooltipTimer.Stop();
            _hoverExpandTimer.Stop();

            if (hit.Region == RadialHitRegion.Slice && vm.Settings.EnableSoundFeedback)
                SoundFeedback?.PlayHover();

            if (hit.Region == RadialHitRegion.Outside && vm.OpenRingCategories.Count > 1)
            {
                // Hovering completely outside all rings closes expanded outer rings.
                vm.CollapseOuterRingsAfter(0);
            }
            else if (hit.Region == RadialHitRegion.Slice &&
                hit.RingIndex >= 0 &&
                hit.RingIndex < vm.OpenRingCategories.Count)
            {
                var cat = vm.OpenRingCategories[hit.RingIndex];
                var pageIdx = hit.RingIndex == vm.OpenRingCategories.Count - 1 ? vm.CurrentPageIndex : 0;
                var slices = RadialLayoutCalculator.CalculateSlices(cat.Children, pageIdx);
                if (hit.SliceIndex >= 0 && hit.SliceIndex < slices.Count)
                {
                    var hoveredNode = slices[hit.SliceIndex].Node;

                    // If hovering a different sibling in an inner ring, collapse outer rings that belonged to another branch.
                    if (hit.RingIndex + 1 < vm.OpenRingCategories.Count &&
                        vm.OpenRingCategories[hit.RingIndex + 1].Id != hoveredNode.Id)
                    {
                        vm.CollapseOuterRingsAfter(hit.RingIndex);
                    }

                    _tooltipTimer.Start();

                    var isAlreadyExpanded = hit.RingIndex + 1 < vm.OpenRingCategories.Count &&
                                            vm.OpenRingCategories[hit.RingIndex + 1].Id == hoveredNode.Id;

                    if (vm.Settings.HoverDelayMs > 0 &&
                        ((hoveredNode.Type == MenuNodeType.Category && !isAlreadyExpanded) ||
                         (hoveredNode.Type == MenuNodeType.App && vm.Settings.DwellToClick)))
                    {
                        _pendingHoverNode = hoveredNode;
                        _pendingHoverRingIndex = hit.RingIndex;
                        _hoverExpandTimer.Interval = TimeSpan.FromMilliseconds(vm.Settings.HoverDelayMs);
                        _hoverExpandTimer.Start();
                    }
                }
            }

            InvalidateVisual();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hoveredRegion = RadialHitRegion.Outside;
        _hoveredSliceIndex = -1;
        _hoveredRingIndex = -1;
        _hoveredPageButton = 0;
        _hoveredHubButton = 0;
        _dragReorderRingIndex = -1;
        _dragReorderSliceIndex = -1;
        _showTooltip = false;
        _hoverExpandTimer.Stop();
        _tooltipTimer.Stop();
        InvalidateVisual();
    }

    public void HighlightByDirection(double dx, double dy)
    {
        var vm = ViewModel;
        if (vm is null || vm.OpenRingCategories.Count == 0)
            return;

        var ringIdx = vm.OpenRingCategories.Count - 1;
        var cat = vm.OpenRingCategories[ringIdx];
        var pageIdx = vm.CurrentPageIndex;
        var slices = RadialLayoutCalculator.CalculateSlices(cat.Children, pageIdx);
        if (slices.Count == 0)
            return;

        var (_, metrics, counts) = GetLayoutState();
        var rMid = metrics.HubRadius + (ringIdx * (metrics.RingThickness + EffectiveRingGap)) + (metrics.RingThickness * 0.5);
        var len = Math.Sqrt((dx * dx) + (dy * dy));
        if (len < 0.01)
            return;

        var hit = RadialLayoutCalculator.HitTestConcentric(
            (dx / len) * rMid,
            (dy / len) * rMid,
            metrics.HubRadius,
            metrics.RingThickness,
            EffectiveRingGap,
            counts,
            DeadZoneRadius);

        if (hit.Region == RadialHitRegion.Slice &&
            (hit.SliceIndex != _hoveredSliceIndex || hit.RingIndex != _hoveredRingIndex))
        {
            _hoveredRegion = RadialHitRegion.Slice;
            _hoveredRingIndex = hit.RingIndex;
            _hoveredSliceIndex = hit.SliceIndex;
            if (vm.Settings.EnableSoundFeedback)
                SoundFeedback?.PlayHover();
            InvalidateVisual();
        }
    }

    public void ActivateHoveredOrExpand()
    {
        var vm = ViewModel;
        if (vm is null || _hoveredRegion != RadialHitRegion.Slice)
            return;

        if (_hoveredRingIndex < 0 || _hoveredRingIndex >= vm.OpenRingCategories.Count)
            return;

        var cat = vm.OpenRingCategories[_hoveredRingIndex];
        var pageIdx = _hoveredRingIndex == vm.OpenRingCategories.Count - 1 ? vm.CurrentPageIndex : 0;
        var slices = RadialLayoutCalculator.CalculateSlices(cat.Children, pageIdx);
        if (_hoveredSliceIndex < 0 || _hoveredSliceIndex >= slices.Count)
            return;

        var node = slices[_hoveredSliceIndex].Node;
        if (!vm.IsNodeAvailable(node))
            return;

        if (vm.Settings.EnableSoundFeedback)
            SoundFeedback?.PlayClick();

        if (node.Type == MenuNodeType.Category)
        {
            vm.OpenCategoryInRing(node, _hoveredRingIndex);
            SelectSliceIndex(vm.OpenRingCategories.Count - 1, 0);
        }
        else if (!IsPreviewMode)
        {
            AppActivated?.Invoke(node);
        }
    }

    public bool HandleKeyDown(Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        var vm = ViewModel;
        if (vm is null || vm.OpenRingCategories.Count == 0)
            return false;

        var activeRing = vm.OpenRingCategories.Count - 1;
        var cat = vm.OpenRingCategories[activeRing];
        var slices = RadialLayoutCalculator.CalculateSlices(cat.Children, vm.CurrentPageIndex, vm.GetEffectiveRingCapacity(cat));

        var navAction = MenuNavigationKeyHelper.ResolveAction(key, modifiers, vm.Settings, allowSpaceAsDefaultConfirm: true);
        switch (navAction)
        {
            case MenuNavAction.Right:
            case MenuNavAction.Down:
                if (slices.Count == 0)
                    return false;
                var nextIdx = (_hoveredRegion == RadialHitRegion.Slice && _hoveredRingIndex == activeRing)
                    ? (_hoveredSliceIndex + 1) % slices.Count
                    : 0;
                SelectSliceIndex(activeRing, nextIdx);
                return true;

            case MenuNavAction.Left:
            case MenuNavAction.Up:
                if (slices.Count == 0)
                    return false;
                var prevIdx = (_hoveredRegion == RadialHitRegion.Slice && _hoveredRingIndex == activeRing)
                    ? (_hoveredSliceIndex - 1 + slices.Count) % slices.Count
                    : slices.Count - 1;
                SelectSliceIndex(activeRing, prevIdx);
                return true;

            case MenuNavAction.Confirm:
                ActivateHoveredOrExpand();
                return true;

            case MenuNavAction.Back:
                if (vm.CanGoBack)
                {
                    if (vm.Settings.EnableSoundFeedback)
                        SoundFeedback?.PlayClick();
                    vm.GoBack();
                    SelectSliceIndex(vm.OpenRingCategories.Count - 1, 0);
                    return true;
                }
                HideRequested?.Invoke();
                return true;

            case MenuNavAction.Close:
                HideRequested?.Invoke();
                return true;
        }

        switch (key)
        {

            case Key.PageDown:
                if (vm.PageCount > 1)
                {
                    vm.NextPage();
                    SelectSliceIndex(vm.OpenRingCategories.Count - 1, 0);
                    return true;
                }
                return false;

            case Key.PageUp:
                if (vm.PageCount > 1)
                {
                    vm.PreviousPage();
                    SelectSliceIndex(vm.OpenRingCategories.Count - 1, 0);
                    return true;
                }
                return false;

            default:
                var shortcut = KeyToShortcutString(key);
                if (!string.IsNullOrEmpty(shortcut))
                {
                    // Search from outermost ring inward so pressing an already-expanded category's shortcut closes it.
                    for (var r = vm.OpenRingCategories.Count - 1; r >= 0; r--)
                    {
                        var ringCat = vm.OpenRingCategories[r];
                        var rPage = r == vm.OpenRingCategories.Count - 1 ? vm.CurrentPageIndex : 0;
                        var rSlices = RadialLayoutCalculator.CalculateSlices(ringCat.Children, rPage);
                        for (var i = 0; i < rSlices.Count; i++)
                        {
                            var node = rSlices[i].Node;
                            if (!string.Equals(node.ShortcutKey, shortcut, StringComparison.OrdinalIgnoreCase) ||
                                !vm.IsNodeAvailable(node))
                                continue;

                            if (node.Type == MenuNodeType.Category &&
                                r + 1 < vm.OpenRingCategories.Count &&
                                vm.OpenRingCategories[r + 1].Id == node.Id)
                            {
                                vm.CollapseOuterRingsAfter(r);
                                SelectSliceIndex(r, i);
                                if (vm.Settings.EnableSoundFeedback)
                                    SoundFeedback?.PlayClick();
                                return true;
                            }

                            if (r == activeRing)
                            {
                                SelectSliceIndex(r, i);
                                ActivateHoveredOrExpand();
                                return true;
                            }
                        }
                    }
                }
                return false;
        }
    }

    private static string? KeyToShortcutString(Key key)
    {
        if (key >= Key.A && key <= Key.Z)
            return key.ToString();
        if (key >= Key.D0 && key <= Key.D9)
            return ((char)('0' + (key - Key.D0))).ToString();
        if (key >= Key.NumPad0 && key <= Key.NumPad9)
            return ((char)('0' + (key - Key.NumPad0))).ToString();
        if (key >= Key.F1 && key <= Key.F12)
            return key.ToString();
        return null;
    }

    private void SelectSliceIndex(int ringIndex, int sliceIndex)
    {
        var vm = ViewModel;
        if (vm is null || ringIndex < 0 || ringIndex >= vm.OpenRingCategories.Count)
            return;

        var cat = vm.OpenRingCategories[ringIndex];
        var pageIdx = ringIndex == vm.OpenRingCategories.Count - 1 ? vm.CurrentPageIndex : 0;
        var slices = RadialLayoutCalculator.CalculateSlices(cat.Children, pageIdx);
        if (slices.Count == 0)
            return;

        _hoveredRegion = RadialHitRegion.Slice;
        _hoveredRingIndex = ringIndex;
        _hoveredSliceIndex = Math.Clamp(sliceIndex, 0, slices.Count - 1);
        _hoveredHubButton = 0;
        _hoveredPageButton = 0;

        if (vm.Settings.EnableSoundFeedback)
            SoundFeedback?.PlayHover();
        SliceCrossed?.Invoke();

        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragReorderRingIndex = -1;
        _dragReorderSliceIndex = -1;

        if (!IsPreviewMode && ViewModel?.Settings.EnableFlickToLaunch == true && _flickArmed)
        {
            _flickStartPoint = null;
            _flickArmed = false;
            if (_hoveredRegion == RadialHitRegion.Slice)
            {
                ActivateHoveredOrExpand();
                e.Handled = true;
            }
            return;
        }

        _flickStartPoint = null;
        _flickArmed = false;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var vm = ViewModel;
        if (vm is null)
            return;

        if (vm.Settings.EnableTrackpadScrubbing && vm.OpenRingCategories.Count > 0)
        {
            var activeRing = vm.OpenRingCategories.Count - 1;
            var cat = vm.OpenRingCategories[activeRing];
            var slices = RadialLayoutCalculator.CalculateSlices(cat.Children, vm.CurrentPageIndex, vm.GetEffectiveRingCapacity(cat));
            if (slices.Count > 0)
            {
                var delta = Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y) ? e.Delta.X : -e.Delta.Y;
                _scrubDelta += delta;
                if (Math.Abs(_scrubDelta) >= 0.45)
                {
                    var step = _scrubDelta > 0 ? 1 : -1;
                    _scrubDelta = 0;
                    var current = _hoveredRegion == RadialHitRegion.Slice && _hoveredRingIndex == activeRing
                        ? _hoveredSliceIndex
                        : 0;
                    var next = (current + step + slices.Count) % slices.Count;
                    SelectSliceIndex(activeRing, next);
                }
                e.Handled = true;
                return;
            }
        }

        if (vm.PageCount <= 1)
            return;

        if (e.Delta.Y < 0)
            vm.NextPage();
        else if (e.Delta.Y > 0)
            vm.PreviousPage();

        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        PointerActivity?.Invoke();
        _hoverExpandTimer.Stop();

        var vm = ViewModel;
        if (vm is null)
            return;

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        var pos = e.GetPosition(this);
        if (!IsPreviewMode && vm.Settings.EnableFlickToLaunch)
        {
            _flickStartPoint = pos;
            _flickArmed = false;
        }

        if (vm.PageCount > 1)
        {
            var (prevRect, nextRect) = GetPaginationRects();
            if (prevRect.Contains(pos))
            {
                vm.PreviousPage();
                e.Handled = true;
                return;
            }

            if (nextRect.Contains(pos))
            {
                vm.NextPage();
                e.Handled = true;
                return;
            }
        }

        var (center, metrics, counts) = GetLayoutState();

        if (!IsPreviewMode)
        {
            var (addRect, settingsRect) = GetHubActionRects(center, metrics.HubRadius);
            if (addRect.Contains(pos))
            {
                ManageRequested?.Invoke();
                e.Handled = true;
                return;
            }

            if (settingsRect.Contains(pos))
            {
                SettingsRequested?.Invoke();
                e.Handled = true;
                return;
            }
        }

        var hit = RadialLayoutCalculator.HitTestConcentric(
            pos.X - center.X,
            pos.Y - center.Y,
            metrics.HubRadius,
            metrics.RingThickness,
            EffectiveRingGap,
            counts,
            DeadZoneRadius);

        if (!IsPreviewMode && vm.Settings.EnableFlickToLaunch && _flickStartPoint is { } flickStart)
        {
            var dx = pos.X - flickStart.X;
            var dy = pos.Y - flickStart.Y;
            if (Math.Sqrt((dx * dx) + (dy * dy)) >= 22.0)
            {
                _flickArmed = true;
                if (hit.Region != RadialHitRegion.Slice)
                {
                    HighlightByDirection(dx, dy);
                    return;
                }
            }
        }

        switch (hit.Region)
        {
            case RadialHitRegion.Center:
                if (vm.CanGoBack)
                    vm.GoBack();
                else if (!IsPreviewMode)
                    HideRequested?.Invoke();
                e.Handled = true;
                break;

            case RadialHitRegion.Slice when hit.RingIndex >= 0 && hit.RingIndex < vm.OpenRingCategories.Count:
                var cat = vm.OpenRingCategories[hit.RingIndex];
                var pageIdx = hit.RingIndex == vm.OpenRingCategories.Count - 1 ? vm.CurrentPageIndex : 0;
                var slices = RadialLayoutCalculator.CalculateSlices(cat.Children, pageIdx);
                if (hit.SliceIndex >= 0 && hit.SliceIndex < slices.Count)
                {
                    var node = slices[hit.SliceIndex].Node;
                    if (!vm.IsNodeAvailable(node))
                    {
                        e.Handled = true;
                        return;
                    }

                    if (IsPreviewMode)
                    {
                        _dragReorderRingIndex = hit.RingIndex;
                        _dragReorderSliceIndex = hit.SliceIndex;
                        _dragReorderStartPos = pos;
                    }

                    if (node.Type == MenuNodeType.Category)
                    {
                        if (vm.Settings.EnableSoundFeedback)
                            SoundFeedback?.PlayClick();
                        vm.OpenCategoryInRing(node, hit.RingIndex);
                    }
                    else if (!IsPreviewMode)
                    {
                        if (vm.Settings.EnableSoundFeedback)
                            SoundFeedback?.PlayClick();
                        AppActivated?.Invoke(node);
                    }
                }
                e.Handled = true;
                break;

            case RadialHitRegion.Outside:
                if (!IsPreviewMode)
                    OutsideClicked?.Invoke();
                break;
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var vm = ViewModel;
        if (vm is null || Bounds.Width < 40 || Bounds.Height < 40)
            return;

        var palette = ResolvePalette();
        var opacity = vm.OpacityFactor;
        var (center, metrics, _) = GetLayoutState();

        using (context.PushOpacity(_animProgress * opacity))
        {
            // Render concentric rings from inner (0) to outer (N-1)
            for (var r = 0; r < vm.OpenRingCategories.Count; r++)
            {
                var ringCat = vm.OpenRingCategories[r];
                var pageIdx = r == vm.OpenRingCategories.Count - 1 ? vm.CurrentPageIndex : 0;
                var slices = RadialLayoutCalculator.CalculateSlices(ringCat.Children, pageIdx, vm.GetEffectiveRingCapacity(ringCat));
                var isNewestOuterRing = r == vm.OpenRingCategories.Count - 1 && r > 0;
                var ringFactor = isNewestOuterRing ? _outerRingAnimProgress : 1.0;

                var rInner = metrics.HubRadius + (r * (metrics.RingThickness + EffectiveRingGap));
                var rOuter = rInner + (metrics.RingThickness * ringFactor);
                var ringOpacity = ringFactor;

                if (rOuter <= rInner + 2)
                    continue;

                if (slices.Count == 0)
                {
                    DrawEmptyRing(context, center, rInner, rOuter, palette, ringOpacity);
                    continue;
                }

                var hoveredToDrawLast = -1;
                for (var i = 0; i < slices.Count; i++)
                {
                    var slice = slices[i];
                    var isEnabled = vm.IsNodeAvailable(slice.Node);
                    var isHovered = isEnabled && _hoveredRegion == RadialHitRegion.Slice && _hoveredRingIndex == r && _hoveredSliceIndex == i;
                    if (isHovered)
                    {
                        hoveredToDrawLast = i;
                        continue;
                    }

                    var isActivePath = r + 1 < vm.OpenRingCategories.Count && vm.OpenRingCategories[r + 1].Id == slice.Node.Id;
                    DrawSlice(
                        context,
                        center,
                        rInner,
                        rOuter,
                        slice,
                        slices.Count,
                        isHovered: false,
                        isActivePath,
                        isEnabled,
                        palette,
                        ringOpacity,
                        metrics.ScaleFactor);
                }

                if (hoveredToDrawLast >= 0)
                {
                    var slice = slices[hoveredToDrawLast];
                    var hasOuterRing = r < vm.OpenRingCategories.Count - 1;
                    var hoveredOuter = hasOuterRing ? rOuter + Math.Max(1.0, EffectiveRingGap - 1.5) : rOuter + 10;
                    var isActivePath = hasOuterRing && vm.OpenRingCategories[r + 1].Id == slice.Node.Id;
                    DrawSlice(
                        context,
                        center,
                        rInner,
                        hoveredOuter,
                        slice,
                        slices.Count,
                        isHovered: true,
                        isActivePath,
                        isEnabled: true,
                        palette,
                        ringOpacity,
                        metrics.ScaleFactor);
                }
            }

            // Center Hub
            var isCenterHovered = _hoveredRegion == RadialHitRegion.Center && _hoveredHubButton == 0 && (vm.CanGoBack || !IsPreviewMode);
            var hubFill = isCenterHovered ? palette.Hover : palette.Hub;
            var hubPen = new Pen(new SolidColorBrush(isCenterHovered ? palette.Accent : palette.Border), (isCenterHovered ? 2.2 : 1.5) * Math.Clamp(vm.Settings.RadialHubBorderWidthPercent / 100.0, 0.0, 3.0));
            var hubAlpha = (byte)Math.Round(hubFill.A * Math.Clamp(vm.Settings.RadialHubOpacityPercent / 100.0, 0.3, 1.0));
            context.DrawEllipse(new SolidColorBrush(Color.FromArgb(hubAlpha, hubFill.R, hubFill.G, hubFill.B)), hubPen, center, metrics.HubRadius, metrics.HubRadius);

            if (vm.Settings.RadialShowCenterTitle || vm.CanGoBack)
            DrawCenterHubText(context, center, metrics.HubRadius, vm.CenterTitle, vm.CenterSubtitle, vm.CanGoBack, !IsPreviewMode, _hoveredHubButton, palette);

            if (vm.PageCount > 1 && vm.Settings.RadialShowPagination)
                DrawPagination(context, vm.CurrentPageIndex, vm.PageCount, palette);

            if (_showTooltip && _hoveredRegion == RadialHitRegion.Slice)
                DrawHoverTooltip(context, vm, palette);
        }
    }

    private void DrawEmptyRing(DrawingContext context, Point center, double rInner, double rOuter, ThemePalette palette, double opacity)
    {
        var geom = CreateAnnulusGeometry(center, rInner, rOuter);
        context.DrawGeometry(
            new SolidColorBrush(WithOpacity(palette.Slice, opacity)),
            new Pen(new SolidColorBrush(palette.Border), 1),
            geom);

        var text = CreateFormattedText(AppStrings.EmptyLayer, 13, palette.MutedText, FontWeight.Medium);
        context.DrawText(text, new Point(center.X - text.Width / 2, center.Y - ((rInner + rOuter) / 2)));
    }

    private void DrawSlice(
        DrawingContext context,
        Point center,
        double innerR,
        double outerR,
        SliceGeometryInfo slice,
        int totalSlices,
        bool isHovered,
        bool isActivePath,
        bool isEnabled,
        ThemePalette palette,
        double opacity,
        double scaleFactor)
    {
        var customGap = ViewModel?.Settings.EnableCustomRingGeometry == true
            ? (isHovered ? Math.Max(0.4, ViewModel.Settings.SliceSpacingDegrees * 0.4) : ViewModel.Settings.SliceSpacingDegrees)
            : (isHovered ? 0.8 : 2.0);
        var gapDeg = totalSlices > 1 ? customGap : 0.0;
        var startDeg = slice.StartAngleDegrees + (gapDeg / 2.0);
        var sweepDeg = Math.Max(1.0, slice.SweepAngleDegrees - gapDeg);

        var effectiveInner = isHovered ? Math.Max(0, innerR - 2.0) : innerR;
        var geometry = totalSlices == 1
            ? CreateAnnulusGeometry(center, effectiveInner, outerR)
            : CreateWedgeGeometry(center, effectiveInner, outerR, startDeg, sweepDeg);

        Color? customCatColor = null;
        if (slice.Node.Type == MenuNodeType.Category &&
            !string.IsNullOrWhiteSpace(slice.Node.CustomColorHex) &&
            Color.TryParse(slice.Node.CustomColorHex.Trim(), out var parsedCat))
        {
            customCatColor = parsedCat;
        }

        var baseColor = !isEnabled
            ? palette.Disabled
            : isHovered
                ? palette.Hover
                : isActivePath
                    ? palette.Hover
                    : slice.Node.Type == MenuNodeType.Category
                        ? (customCatColor is { } c ? BlendOpaque(palette.Category, c, 0.38) : palette.Category)
                        : palette.Slice;

        var borderColor = !isEnabled
            ? palette.Border
            : (isHovered || isActivePath)
                ? palette.Accent
                : (customCatColor ?? palette.Border);

        opacity *= Math.Clamp((ViewModel?.Settings.RadialSliceOpacityPercent ?? 100) / 100.0, 0.3, 1.0);
        IBrush fillBrush;
        if (ViewModel?.Settings.EnableCustomRingGeometry == true && ViewModel.Settings.UseGlassGradientStyle)
        {
            var topColor = BlendOpaque(baseColor, Colors.White, 0.16);
            var bottomColor = BlendOpaque(baseColor, Colors.Black, 0.14);
            fillBrush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(WithOpacity(topColor, opacity), 0.0),
                    new GradientStop(WithOpacity(baseColor, opacity), 0.55),
                    new GradientStop(WithOpacity(bottomColor, opacity), 1.0)
                }
            };
        }
        else
        {
            fillBrush = new SolidColorBrush(WithOpacity(baseColor, opacity));
        }

        context.DrawGeometry(
            fillBrush,
            new Pen(new SolidColorBrush(borderColor), ((isHovered || isActivePath) ? 2.2 : 1.2) * Math.Clamp((ViewModel?.Settings.RadialBorderWidthPercent ?? 100) / 100.0, 0.0, 3.0)),
            geometry);

        var midRad = slice.MidAngleDegrees * (Math.PI / 180.0);
        var midR = (innerR + outerR) * (isHovered ? 0.50 + (0.015 * Math.Clamp((ViewModel?.Settings.RadialHoverEmphasisPercent ?? 100) / 100.0, 0.0, 2.0)) : 0.50);
        var itemCenter = new Point(center.X + midR * Math.Cos(midRad), center.Y + midR * Math.Sin(midRad));

        var radialSettings = ViewModel?.Settings;
        var iconScale = Math.Clamp((radialSettings?.RadialIconScalePercent ?? 100) / 100.0, 0.5, 1.6);
        var labelsHidden = radialSettings?.RadialLabelsOnHoverOnly == true && !isHovered;
        var baseIconSize = Math.Clamp((outerR - innerR) * 0.34 * iconScale, 16, 30 * iconScale);
        var hoverK = Math.Clamp((radialSettings?.RadialHoverEmphasisPercent ?? 100) / 100.0, 0.0, 2.0);
        var iconSize = isHovered ? baseIconSize * (1.0 + (0.12 * hoverK)) : baseIconSize;
        var iconRect = new Rect(itemCenter.X - iconSize / 2, itemCenter.Y - iconSize * (labelsHidden ? 0.5 : 0.78), iconSize, iconSize);

        using (isEnabled ? default : context.PushOpacity(0.45))
        {
            if (RadialLauncher.App.Services.CoverArt.Has(slice.Node) &&
                RadialLauncher.App.Services.CoverArt.Load(slice.Node.CoverArtPath, 640) is { } cover)
            {
                // Cover art replaces the icon: a rounded picture that fades and eases in the first time it is drawn.
                var k = RadialLauncher.App.Services.CoverArt.FadeProgress(slice.Node.Id);
                var big = iconRect.Inflate(iconRect.Width * 0.22);
                using (context.PushOpacity(k))
                using (context.PushClip(new RoundedRect(big, 6)))
                {
                    var src = new Rect(0, 0, cover.PixelSize.Width, cover.PixelSize.Height);
                    var side = Math.Min(src.Width, src.Height);
                    using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
                        context.DrawImage(cover, new Rect((src.Width - side) / 2, (src.Height - side) / 2, side, side), big);
                }

                if (k < 1)
                    Avalonia.Threading.Dispatcher.UIThread.Post(InvalidateVisual, Avalonia.Threading.DispatcherPriority.Render);
            }
            else if (slice.Node.IconPath is { } iconKey && iconKey.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase))
            {
                DrawBuiltInIcon(context, iconRect, iconKey, (isHovered && radialSettings?.RadialIconTintOnHover != false) ? palette.Accent : palette.Text);
            }
            else
            {
                var bitmap = TryLoadBitmap(slice.Node.IconPath);
                if (bitmap is not null)
                    context.DrawImage(bitmap, iconRect);
                else
                    DrawFallbackIcon(context, iconRect, slice.Node.Type, (isHovered && radialSettings?.RadialIconTintOnHover != false) ? palette.Accent : palette.Text);
            }

            if (labelsHidden)
                return;

            var fontSize = Math.Clamp(12.0 * scaleFactor, 9.5, 13.0) * Math.Clamp((radialSettings?.RadialLabelFontScalePercent ?? 100) / 100.0, 0.7, 1.6);
            var hasShortcut = !string.IsNullOrWhiteSpace(slice.Node.ShortcutKey) && radialSettings?.RadialShowShortcutPills != false;
            var labelText = CreateFormattedText(
                TruncateLabel(slice.Node.Name, totalSlices > 8 ? Math.Max(6, (radialSettings?.RadialLabelMaxChars ?? 14) - 4) : (radialSettings?.RadialLabelMaxChars ?? 14)),
                fontSize,
                isEnabled ? palette.Text : palette.MutedText,
                isHovered ? FontWeight.SemiBold : FontWeight.Medium,
                Math.Clamp((outerR - innerR) * 0.95, 52, 102));

            if (hasShortcut)
            {
                var keyText = CreateFormattedText(slice.Node.ShortcutKey!, Math.Max(9.0, fontSize - 2.0), palette.Accent, FontWeight.Bold);
                var keyPillW = Math.Max(15.0, keyText.Width + 7);
                var keyPillH = keyText.Height + 2;
                const double gap = 4.0;
                var totalW = keyPillW + gap + labelText.Width;
                var rowH = Math.Max(keyPillH, labelText.Height);
                var startX = itemCenter.X - (totalW / 2.0);
                var rowTopY = iconRect.Bottom + 3;

                var backingRect = new Rect(startX - 5, rowTopY - 1, totalW + 10, rowH + 2);
                context.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)Math.Round(palette.LabelBacking.A * Math.Clamp((radialSettings?.RadialLabelBackingPercent ?? 100) / 100.0, 0.0, 1.0)), palette.LabelBacking.R, palette.LabelBacking.G, palette.LabelBacking.B)), null, backingRect, 5, 5);

                var pillRect = new Rect(startX, rowTopY + (rowH - keyPillH) / 2.0, keyPillW, keyPillH);
                context.DrawRectangle(
                    new SolidColorBrush(palette.Hub),
                    new Pen(new SolidColorBrush(palette.Accent), 1.0),
                    pillRect,
                    4,
                    4);
                context.DrawText(keyText, new Point(pillRect.Center.X - keyText.Width / 2.0, pillRect.Center.Y - keyText.Height / 2.0));
                context.DrawText(labelText, new Point(startX + keyPillW + gap, rowTopY + (rowH - labelText.Height) / 2.0));
            }
            else
            {
                var textPos = new Point(itemCenter.X - labelText.Width / 2.0, iconRect.Bottom + 3);
                var backingRect = new Rect(textPos.X - 5, textPos.Y - 1, labelText.Width + 10, labelText.Height + 2);
                context.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)Math.Round(palette.LabelBacking.A * Math.Clamp((radialSettings?.RadialLabelBackingPercent ?? 100) / 100.0, 0.0, 1.0)), palette.LabelBacking.R, palette.LabelBacking.G, palette.LabelBacking.B)), null, backingRect, 5, 5);
                context.DrawText(labelText, textPos);
            }
        }
    }

    private static void DrawCenterHubText(
        DrawingContext context,
        Point center,
        double hubRadius,
        string title,
        string subtitle,
        bool canGoBack,
        bool showActions,
        int hoveredHubButton,
        ThemePalette palette)
    {
        var maxW = hubRadius * 1.55;
        var titleText = CreateFormattedText(TruncateLabel(title, 12), 13.0, palette.Text, FontWeight.SemiBold, maxW);
        var subText = CreateFormattedText(subtitle, 10.0, palette.MutedText, FontWeight.Normal, maxW);

        var titleY = center.Y - hubRadius * 0.56;
        context.DrawText(titleText, new Point(center.X - titleText.Width / 2, titleY));
        context.DrawText(subText, new Point(center.X - subText.Width / 2, titleY + titleText.Height + 1));

        if (showActions)
        {
            var (addRect, settingsRect) = GetHubActionRects(center, hubRadius);
            DrawHubIconButton(context, addRect, "ui:add", hoveredHubButton == 1, palette);
            DrawHubIconButton(context, settingsRect, "builtin:settings", hoveredHubButton == 2, palette);
        }

        if (canGoBack)
        {
            var backText = CreateFormattedText(AppStrings.Back, 11.5, palette.Accent, FontWeight.SemiBold, maxW);
            context.DrawText(backText, new Point(center.X - backText.Width / 2, center.Y + hubRadius * 0.44));
        }
        else if (showActions)
        {
            var hideText = CreateFormattedText(AppStrings.Hide, 11.5, palette.Accent, FontWeight.SemiBold, maxW);
            var iconR = new Rect(center.X - hideText.Width / 2 - 13, center.Y + hubRadius * 0.44 + 2, 10, 10);
            BuiltInIcons.DrawIcon(context, "ui:close", iconR, new SolidColorBrush(palette.Accent));
            context.DrawText(hideText, new Point(center.X - hideText.Width / 2 + 4, center.Y + hubRadius * 0.44));
        }
    }

    private static void DrawHubIconButton(
        DrawingContext context,
        Rect rect,
        string iconKey,
        bool isHovered,
        ThemePalette palette)
    {
        if (isHovered)
        {
            context.DrawEllipse(
                new SolidColorBrush(palette.Hover),
                new Pen(new SolidColorBrush(palette.Accent), 1.4),
                rect.Center,
                rect.Width * 0.54,
                rect.Height * 0.54);
        }

        var iconRect = rect.Deflate(5);
        BuiltInIcons.DrawIcon(
            context,
            iconKey,
            iconRect,
            new SolidColorBrush(isHovered ? palette.Accent : palette.MutedText));
    }

    private void DrawHoverTooltip(DrawingContext context, RadialMenuViewModel vm, ThemePalette palette)
    {
        if (_hoveredRingIndex < 0 || _hoveredRingIndex >= vm.OpenRingCategories.Count)
            return;

        var cat = vm.OpenRingCategories[_hoveredRingIndex];
        var pageIdx = _hoveredRingIndex == vm.OpenRingCategories.Count - 1 ? vm.CurrentPageIndex : 0;
        var slices = RadialLayoutCalculator.CalculateSlices(cat.Children, pageIdx);
        if (_hoveredSliceIndex < 0 || _hoveredSliceIndex >= slices.Count)
            return;

        var node = slices[_hoveredSliceIndex].Node;
        var text = CreateFormattedText(node.Name, 12, palette.Text, FontWeight.SemiBold);
        var tx = Math.Clamp(_lastPointerPos.X + 14, 8, Math.Max(8, Bounds.Width - text.Width - 24));
        var ty = Math.Clamp(_lastPointerPos.Y - text.Height - 16, 8, Math.Max(8, Bounds.Height - text.Height - 16));
        var rect = new Rect(tx - 8, ty - 4, text.Width + 16, text.Height + 8);

        context.DrawRectangle(
            new SolidColorBrush(palette.Hub),
            new Pen(new SolidColorBrush(palette.Accent), 1.2),
            rect,
            6,
            6);
        context.DrawText(text, new Point(tx, ty));
    }

    private void DrawPagination(DrawingContext context, int pageIndex, int pageCount, ThemePalette palette)
    {
        var (prevRect, nextRect) = GetPaginationRects();
        DrawPageButton(context, prevRect, "ui:chevron_left", pageIndex > 0, _hoveredPageButton == -1, palette);
        DrawPageButton(context, nextRect, "ui:chevron_right", pageIndex + 1 < pageCount, _hoveredPageButton == 1, palette);

        var pageText = CreateFormattedText($"{pageIndex + 1} / {pageCount}", 12, palette.Text, FontWeight.SemiBold);
        var cx = Bounds.Width / 2.0;
        var cy = prevRect.Center.Y - pageText.Height / 2.0;
        context.DrawText(pageText, new Point(cx - pageText.Width / 2.0, cy));
    }

    private static void DrawPageButton(DrawingContext context, Rect rect, string symbol, bool enabled, bool hovered, ThemePalette palette)
    {
        var bg = hovered && enabled ? palette.Hover : palette.Hub;
        var border = hovered && enabled ? palette.Accent : palette.Border;
        context.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1.5), rect, 10, 10);

        var textColor = enabled ? palette.Text : palette.MutedText;
        var iconSize = Math.Min(rect.Width, rect.Height) * 0.7;
        var iconRect = new Rect(rect.Center.X - iconSize / 2, rect.Center.Y - iconSize / 2, iconSize, iconSize);
        BuiltInIcons.DrawIcon(context, symbol, iconRect, new SolidColorBrush(textColor));
    }

    private static void DrawBuiltInIcon(DrawingContext context, Rect rect, string iconKey, Color tint)
    {
        BuiltInIcons.DrawIcon(context, iconKey, rect, new SolidColorBrush(tint));
    }

    private static void DrawFallbackIcon(DrawingContext context, Rect rect, MenuNodeType type, Color tint)
    {
        var brush = new SolidColorBrush(tint);
        if (type == MenuNodeType.Category)
        {
            var tab = new Rect(rect.X + 2, rect.Y + 4, rect.Width * 0.42, rect.Height * 0.20);
            var body = new Rect(rect.X + 2, rect.Y + rect.Height * 0.22, rect.Width - 4, rect.Height * 0.64);
            context.DrawRectangle(brush, null, tab, 3, 3);
            context.DrawRectangle(brush, null, body, 4, 4);
        }
        else
        {
            var box = new Rect(rect.X + 3, rect.Y + 3, rect.Width - 6, rect.Height - 6);
            context.DrawRectangle(null, new Pen(brush, 2.0), box, 6, 6);
            context.DrawEllipse(brush, null, new Point(rect.Center.X, rect.Center.Y), rect.Width * 0.14, rect.Height * 0.14);
        }
    }

    private Bitmap? TryLoadBitmap(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        if (_bitmapCache.TryGetValue(path, out var cached))
            return cached;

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

        _bitmapCache[path] = loaded;
        return loaded;
    }

    private static FormattedText CreateFormattedText(
        string text,
        double fontSize,
        Color color,
        FontWeight weight,
        double maxWidth = double.PositiveInfinity)
    {
        var ft = new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            new Typeface(RadialLauncher.App.Services.AppFont.Current, FontStyle.Normal, weight),
            fontSize,
            new SolidColorBrush(color));

        if (!double.IsInfinity(maxWidth))
        {
            ft.MaxTextWidth = maxWidth;
            ft.MaxLineCount = 2;
            ft.Trimming = TextTrimming.CharacterEllipsis;
        }

        return ft;
    }

    private static string TruncateLabel(string name, int maxChars) =>
        string.IsNullOrEmpty(name) ? string.Empty : name.Length <= maxChars ? name : name[..(maxChars - 1)] + "…";

    private static Color WithOpacity(Color c, double factor) =>
        Color.FromArgb((byte)Math.Clamp(Math.Round(c.A * factor), 20, 255), c.R, c.G, c.B);

    private static StreamGeometry CreateWedgeGeometry(Point center, double innerRadius, double outerRadius, double startAngleDeg, double sweepAngleDeg)
    {
        var startRad = startAngleDeg * (Math.PI / 180.0);
        var endRad = (startAngleDeg + sweepAngleDeg) * (Math.PI / 180.0);
        var isLargeArc = sweepAngleDeg > 180.0;

        var p1 = new Point(center.X + outerRadius * Math.Cos(startRad), center.Y + outerRadius * Math.Sin(startRad));
        var p2 = new Point(center.X + outerRadius * Math.Cos(endRad), center.Y + outerRadius * Math.Sin(endRad));
        var p3 = new Point(center.X + innerRadius * Math.Cos(endRad), center.Y + innerRadius * Math.Sin(endRad));
        var p4 = new Point(center.X + innerRadius * Math.Cos(startRad), center.Y + innerRadius * Math.Sin(startRad));

        var geometry = new StreamGeometry();
        using var ctx = geometry.Open();
        ctx.BeginFigure(p1, isFilled: true);
        ctx.ArcTo(p2, new Size(outerRadius, outerRadius), 0, isLargeArc, SweepDirection.Clockwise);
        ctx.LineTo(p3);
        ctx.ArcTo(p4, new Size(innerRadius, innerRadius), 0, isLargeArc, SweepDirection.CounterClockwise);
        ctx.EndFigure(isClosed: true);
        return geometry;
    }

    private static Geometry CreateAnnulusGeometry(Point center, double innerRadius, double outerRadius)
    {
        var outer = new EllipseGeometry(new Rect(center.X - outerRadius, center.Y - outerRadius, outerRadius * 2, outerRadius * 2));
        var inner = new EllipseGeometry(new Rect(center.X - innerRadius, center.Y - innerRadius, innerRadius * 2, innerRadius * 2));
        return new CombinedGeometry(GeometryCombineMode.Exclude, outer, inner);
    }

    private ThemePalette ResolvePalette()
    {
        var theme = ActualThemeVariant;
        var app = Application.Current;
        Color GetColor(string key, Color fallback)
        {
            if (app is not null && app.TryGetResource(key, theme, out var val) && val is Color c)
                return c;
            return fallback;
        }

        var isDark = theme == ThemeVariant.Dark;
        var sliceColor = GetColor("ThemeSliceColor", isDark ? Color.Parse("#2F343C") : Color.Parse("#E4E0D8"));
        var accent = GetColor("ThemeAccentColor", isDark ? Color.Parse("#F59E0B") : Color.Parse("#B45309"));
        var hover = GetColor("ThemeHoverColor", isDark ? Color.Parse("#4A4232") : Color.Parse("#F6E6C9"));

        var resolvedAccentHex = RadialLauncher.App.Services.ThemeService.ResolveAccentHex(ViewModel?.Settings);
        if (!string.IsNullOrWhiteSpace(resolvedAccentHex) &&
            Color.TryParse(resolvedAccentHex, out var customAccent))
        {
            accent = customAccent;
            hover = BlendOpaque(sliceColor, customAccent, isDark ? 0.30 : 0.24);
        }

        return new ThemePalette(
            Hub: GetColor("ThemeHubColor", isDark ? Color.Parse("#1E2126") : Color.Parse("#E9E6DF")),
            Slice: sliceColor,
            Category: GetColor("ThemeCategoryColor", isDark ? Color.Parse("#39404A") : Color.Parse("#DAD5CB")),
            Hover: hover,
            Border: GetColor("ThemeBorderColor", isDark ? Color.Parse("#4E5561") : Color.Parse("#B9B3A7")),
            Text: GetColor("ThemeTextColor", isDark ? Color.Parse("#E8EAED") : Color.Parse("#26292E")),
            MutedText: GetColor("ThemeMutedTextColor", isDark ? Color.Parse("#A8B0BC") : Color.Parse("#525760")),
            Disabled: GetColor("ThemeDisabledColor", isDark ? Color.Parse("#2A2D33") : Color.Parse("#DDDAD3")),
            Accent: accent,
            LabelBacking: GetColor("ThemeLabelBackingColor", isDark ? Color.Parse("#CC1B1E23") : Color.Parse("#D9F5F3EE")));
    }

    private static Color BlendOpaque(Color baseColor, Color tint, double amount)
    {
        var r = (byte)Math.Clamp(Math.Round(baseColor.R + ((tint.R - baseColor.R) * amount)), 0, 255);
        var g = (byte)Math.Clamp(Math.Round(baseColor.G + ((tint.G - baseColor.G) * amount)), 0, 255);
        var b = (byte)Math.Clamp(Math.Round(baseColor.B + ((tint.B - baseColor.B) * amount)), 0, 255);
        return Color.FromArgb(255, r, g, b);
    }

    private readonly record struct ThemePalette(
        Color Hub,
        Color Slice,
        Color Category,
        Color Hover,
        Color Border,
        Color Text,
        Color MutedText,
        Color Disabled,
        Color Accent,
        Color LabelBacking);
}
