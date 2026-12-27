using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using System.Runtime.CompilerServices;
using Avalonia.Animation;
using Avalonia.Controls.Primitives;
using Avalonia.Media.Transformation;
using Avalonia.Styling;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

/// <summary>
/// Builds modal dialogs that behave like the menu windows: a full-screen transparent window carrying the
/// blurred backdrop (Blur setting), with the dialog card centered in it, scaled by the UI scale setting
/// and tinted by the Opacity setting.
/// </summary>
/// <summary>A window with a page of its own on top (the built-in browser): while it says so, the controller is not routed through the dialog helper but reaches that page.</summary>
public interface IControllerPassThrough
{
    bool PassThrough { get; }
}

public static class DialogOverlay
{
    // ── controller navigation (every prompt must be usable without a mouse or keyboard) ──
    private static readonly List<(Window Window, bool Always)> OpenDialogs = new();
    private static DateTime _lastStickUtc;
    private static string? _lastStickDir;

    // The control the controller has selected. Tracked here as well as in Avalonia's focus manager: a prompt that is not the active
    // window (or whose focus the platform has not applied) must still react to A, and the selection must be visibly highlighted.
    private static readonly ConditionalWeakTable<Window, Control> Tracked = new();

    private static Control? Current(Window w)
    {
        var fm = w.FocusManager?.GetFocusedElement() as Control;
        if (fm is not null && fm.IsEffectivelyVisible)
            return fm;
        return Tracked.TryGetValue(w, out var t) && t.IsEffectivelyVisible && t.IsEffectivelyEnabled ? t : null;
    }

    private static void Mark(Window w, Control c)
    {
        if (Tracked.TryGetValue(w, out var old))
            old.Classes.Remove("ctrl-focus");
        Tracked.AddOrUpdate(w, c);
        c.Classes.Add("ctrl-focus");
    }

    private static Style FocusHighlightStyle()
    {
        var accent = Application.Current?.FindResource("ThemeAccentBrush") as IBrush ?? new SolidColorBrush(Color.Parse("#4DA3FF"));
        var style = new Style(x => x.Class("ctrl-focus"));
        style.Setters.Add(new Setter(TemplatedControl.BorderBrushProperty, accent));
        style.Setters.Add(new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(3)));
        style.Setters.Add(new Setter(Visual.RenderTransformProperty, TransformOperations.Parse("scale(1.04)")));
        return style;
    }

    /// <summary>Raised when the controller presses A on a text box: the coordinator opens the virtual keyboard.</summary>
    public static event Action? TextInputRequested;

    /// <summary>
    /// Makes a window controller-navigable: prompts (always) and ordinary windows such as Settings or Help (while they are the active window).
    /// </summary>
    // Windows with their own controller behaviour (the media player, the picture viewer): their handler gets the buttons first.
    private static readonly ConditionalWeakTable<Window, Func<string, bool>> CustomHandlers = new();

    public static void Register(Window window, bool always, Func<string, bool> customHandler)
    {
        CustomHandlers.AddOrUpdate(window, customHandler);
        Register(window, always);
    }

    public static void Register(Window window, bool always = false)
    {
        window.Styles.Add(FocusHighlightStyle());
        window.Opened += (_, _) =>
        {
            lock (OpenDialogs) OpenDialogs.Add((window, always));
            Dispatcher.UIThread.Post(() => FocusFirst(window), DispatcherPriority.Background);
        };
        window.Closed += (_, _) => { lock (OpenDialogs) OpenDialogs.RemoveAll(d => ReferenceEquals(d.Window, window)); };
    }

    /// <summary>The window the controller currently drives (topmost prompt, else the active Settings / Help window), or null.</summary>
    public static Window? Top
    {
        get
        {
            lock (OpenDialogs)
                return OpenDialogs.LastOrDefault(d => d.Window.IsVisible && (d.Always || d.Window.IsActive) && d.Window is not IControllerPassThrough { PassThrough: true }).Window;
        }
    }

    /// <summary>Marks a part of a window (for example Settings' live preview) that the controller never walks into.</summary>
    public static readonly AttachedProperty<bool> SkipNavigationProperty = AvaloniaProperty.RegisterAttached<Control, Control, bool>("SkipNavigation");
    public static void SetSkipNavigation(Control c, bool value) => c.SetValue(SkipNavigationProperty, value);
    public static bool GetSkipNavigation(Control c) => c.GetValue(SkipNavigationProperty);

    private static bool IsSkipped(Control c) => c.GetSelfAndVisualAncestors().OfType<Control>().Any(a => a.GetValue(SkipNavigationProperty));

    // ListBox / TreeView are not focusable themselves (their items are): they count as one stop and the focus goes to the selected item.
    private static bool IsFocusTarget(Control c) =>
        (c.Focusable || c is ListBox or TreeView) && c.IsEffectivelyVisible && c.IsEffectivelyEnabled &&
        (c is Button or ComboBox or NumericUpDown or Slider or TextBox or ListBox or TreeView) && !IsSkipped(c);

    // ── Settings-style windows: a page (the selected tab) plus a header bar. The D-pad stays on the page; Up from its top row reaches the header. ──
    private static readonly ConditionalWeakTable<Window, Control> LastOnPage = new();

    private static TabControl? PageTabs(Window w) =>
        w.GetVisualDescendants().OfType<TabControl>().FirstOrDefault(t => t.Name == "MainTabControl") ?? w.GetVisualDescendants().OfType<TabControl>().FirstOrDefault(t => t.FindAncestorOfType<TabControl>() is null);

    /// <summary>The content of the selected top-level tab: everything the D-pad walks through while a page is open.</summary>
    private static Control? PageRoot(Window w)
    {
        var tc = PageTabs(w);
        if (tc is null)
            return null;
        Control? host = tc.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().FirstOrDefault(p => p.Name == "PART_SelectedContentHost");
        return host ?? tc;
    }

    /// <summary>The nearest control in a direction among <paramref name="candidates"/>; null when there is none (no wrapping).</summary>
    private static Control? BestInDirection(Window w, Control cur, IReadOnlyList<Control> candidates, int dx, int dy)
    {
        var rc = RectOf(w, cur);
        Control? best = null;
        var bestScore = double.MaxValue;
        foreach (var c in candidates.Where(c => !ReferenceEquals(c, cur)))
        {
            var r = RectOf(w, c);
            var along = dy > 0 ? r.Top - rc.Bottom : dy < 0 ? rc.Top - r.Bottom : dx > 0 ? r.Left - rc.Right : rc.Left - r.Right;
            if (along < -2)
                continue;
            double across;
            if (dx == 0)
                across = Math.Max(0, Math.Max(r.Left - rc.Right, rc.Left - r.Right));
            else
                across = Math.Max(0, Math.Max(r.Top - rc.Bottom, rc.Top - r.Bottom));
            if (across > Math.Max(along, 40) * 2.5 && across > 160)
                continue;                      // far off to the side: not "in that direction"
            var score = Math.Max(0, along) + (across * 3);
            if (score < bestScore) { bestScore = score; best = c; }
        }

        return best;
    }

    private static bool MovePaged(Window w, Control root, int dx, int dy)
    {
        var all = Targets(w);
        var page = all.Where(c => root.IsVisualAncestorOf(c)).ToList();
        var header = all.Where(c => !page.Contains(c) && c.FindAncestorOfType<TabControl>() is null).ToList();
        var cur = Current(w);
        if (cur is not null && !all.Contains(cur))
            cur = (Control?)cur.FindAncestorOfType<ListBox>() ?? cur.FindAncestorOfType<TreeView>() ?? cur;
        var inHeader = cur is not null && header.Contains(cur);
        var inPage = cur is not null && page.Contains(cur);

        if (!inHeader && !inPage)
        {
            var first = page.FirstOrDefault() ?? header.FirstOrDefault();
            if (first is not null)
                FocusControl(w, first);
            return true;
        }

        if (inHeader)
        {
            if (dy > 0 && page.Count > 0)
            {
                // back to where you were on the page
                var back = LastOnPage.TryGetValue(w, out var last) && page.Contains(last) ? last : page[0];
                FocusControl(w, back);
                return true;
            }

            if (BestInDirection(w, cur!, header, dx, dy) is { } sideways)
                FocusControl(w, sideways);
            return true;
        }

        LastOnPage.AddOrUpdate(w, cur!);
        if (BestInDirection(w, cur!, page, dx, dy) is { } next)
        {
            FocusControl(w, next);
            return true;
        }

        // Up from the top row of the page: the header buttons (Save, Cancel ...). Everywhere else: stay where you are (no jumping around).
        if (dy < 0 && header.Count > 0)
        {
            var rc = RectOf(w, cur!);
            var nearest = header.OrderBy(h => Math.Abs(Center(w, h).X - (rc.X + (rc.Width / 2)))).First();
            FocusControl(w, nearest);
        }

        return true;
    }       // tab headers are switched with LB/RB, not walked through

    private static List<Control> Targets(Window w) =>
        w.GetVisualDescendants().OfType<Control>().Where(IsFocusTarget).ToList();

    private static bool LooksLikeCancel(Control c) =>
        c is Button { Content: string text } && text is "Cancel" or "Later" or "No" or "Stay" or "Close" or "Back";

    /// <summary>Puts the focus on the safest button (Cancel / Later when there is one), so a stray A press does not confirm.</summary>
    public static void FocusFirst(Window w)
    {
        var all = Targets(w);
        // A prompt can name its own starting point (Tag = "default-focus"); otherwise the safe button wins.
        var pick = all.FirstOrDefault(c => c.Tag as string == "default-focus") ?? all.FirstOrDefault(LooksLikeCancel) ?? all.FirstOrDefault();
        if (pick is not null)
            FocusControl(w, pick);
    }

    private static void FocusControl(Window w, Control c)
    {
        Mark(w, c);
        c.BringIntoView();              // scroll the page so the selection is always on screen
        switch (c)
        {
            case ListBox lb:
            {
                if (lb.SelectedIndex < 0 && lb.ItemCount > 0)
                    lb.SelectedIndex = 0;
                (lb.ContainerFromIndex(Math.Max(0, lb.SelectedIndex)) as Control ?? lb).Focus(NavigationMethod.Directional);
                break;
            }
            case TreeView tv:
            {
                var items = tv.GetVisualDescendants().OfType<TreeViewItem>().Where(i => i.IsEffectivelyVisible).ToList();
                var pick = items.FirstOrDefault(i => i.IsSelected) ?? items.FirstOrDefault();
                if (pick is not null) { pick.IsSelected = true; pick.Focus(NavigationMethod.Directional); }
                break;
            }
            default:
                c.Focus(NavigationMethod.Directional);
                break;
        }
    }

    private static Rect RectOf(Window w, Control c)
    {
        var p = c.TranslatePoint(new Point(0, 0), w) ?? new Point();
        return new Rect(p, c.Bounds.Size);
    }

    private static Point Center(Window w, Control c)
    {
        var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w);
        return p ?? new Point();
    }

    private static void Move(Window w, int dx, int dy)
    {
        if (PageRoot(w) is { } pageRoot)
        {
            MovePaged(w, pageRoot, dx, dy);
            return;
        }

        var all = Targets(w);
        if (all.Count == 0)
            return;
        var cur = Current(w);
        // An item inside a list or tree counts as that list.
        if (cur is not null && !all.Contains(cur))
            cur = (Control?)cur.FindAncestorOfType<ListBox>() ?? cur.FindAncestorOfType<TreeView>() ?? cur;
        if (cur is null || !all.Contains(cur))
        {
            FocusFirst(w);
            return;
        }

        // Distance between the edges (not the centres), so a wide list or slider is "just above" everything below it.
        var rc = RectOf(w, cur);
        Control? best = null;
        var bestScore = double.MaxValue;
        foreach (var c in all.Where(c => !ReferenceEquals(c, cur)))
        {
            var r = RectOf(w, c);
            var along = dy > 0 ? r.Top - rc.Bottom : dy < 0 ? rc.Top - r.Bottom : dx > 0 ? r.Left - rc.Right : rc.Left - r.Right;
            if (along < -2)
                continue;
            double across;
            if (dx == 0)
                across = Math.Max(0, Math.Max(r.Left - rc.Right, rc.Left - r.Right));
            else
                across = Math.Max(0, Math.Max(r.Top - rc.Bottom, rc.Top - r.Bottom));
            if (across > Math.Max(along, 40) * 2.5 && across > 160)
                continue;                      // far off to the side: not "in that direction"
            var score = Math.Max(0, along) + (across * 3);
            if (score < bestScore) { bestScore = score; best = c; }
        }

        // Nothing in that direction: wrap around in reading order, so every control stays reachable.
        best ??= all[((all.IndexOf(cur) + (dx + dy > 0 ? 1 : -1)) + all.Count) % all.Count];
        FocusControl(w, best);
    }

    private static void Raise(Control target, Key key)
    {
        InputDeviceTracker.SyntheticDepth++;
        try
        {
            target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, Source = target });
            target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = key, Source = target });
        }
        finally { InputDeviceTracker.SyntheticDepth--; }
    }

    private static void SwitchTab(Window w, Control? from, int direction, bool outer)
    {
        TabControl? tc;
        if (PageTabs(w) is { } main)
        {
            // outer (LT / RT) = the page list; inner (LB / RB) = the tabs inside the page, the one holding the focus first
            var inner = from?.GetSelfAndVisualAncestors().OfType<TabControl>().FirstOrDefault(t => !ReferenceEquals(t, main))
                        ?? (PageRoot(w) as Control)?.GetVisualDescendants().OfType<TabControl>().FirstOrDefault(t => !ReferenceEquals(t, main));
            // LB / RB walk the tabs inside the page (themes ...) and carry on to the next / previous page at its end, so one bumper
            // is enough to travel the whole window; LT / RT always jump a page.
            var innerRoom = inner is not null && inner.ItemCount > 0 && inner.SelectedIndex + direction >= 0 && inner.SelectedIndex + direction < inner.ItemCount;
            tc = outer || !innerRoom ? main : inner;
        }
        else
        {
            var tabs = (from ?? w).GetSelfAndVisualAncestors().OfType<TabControl>().ToList();
            tc = tabs.Count == 0 ? w.GetVisualDescendants().OfType<TabControl>().FirstOrDefault() : (outer ? tabs.Last() : tabs.First());
        }

        if (tc is null || tc.ItemCount == 0)
            return;
        tc.SelectedIndex = Math.Clamp(tc.SelectedIndex + direction, 0, tc.ItemCount - 1);
        Dispatcher.UIThread.Post(() => FocusFirstInside(w, tc), DispatcherPriority.Background);
    }

    private static void FocusFirstInside(Window w, Control container)
    {
        var first = container.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => IsFocusTarget(c) && c is not TabItem);
        (first ?? container).Focus(NavigationMethod.Directional);
    }

    private static bool AtTreeEdge(TreeView tv, bool up)
    {
        var nodes = tv.GetVisualDescendants().OfType<TreeViewItem>().Where(i => i.IsEffectivelyVisible).ToList();
        var at = nodes.FindIndex(i => i.IsSelected);
        return nodes.Count == 0 || (up ? at <= 0 : at >= nodes.Count - 1);
    }

    /// <summary>Routes a controller button to the window the controller drives. Returns false when there is none.</summary>
    public static bool HandleButton(string button)
    {
        if (Top is not { } w)
            return false;

        if (CustomHandlers.TryGetValue(w, out var custom) && custom(button))
            return true;

        var focused = Current(w);
        // Controls built from parts (a number box has a text box inside, a combo box a button): act on the whole control.
        focused = (Control?)focused?.FindAncestorOfType<NumericUpDown>() ?? (Control?)focused?.FindAncestorOfType<ComboBox>() ?? focused;
        var inList = focused is ListBox or TreeView || focused?.FindAncestorOfType<ListBox>() is not null || focused?.FindAncestorOfType<TreeView>() is not null;
        var listControl = (Control?)(focused as ListBox) ?? (Control?)(focused as TreeView) ?? (Control?)focused?.FindAncestorOfType<ListBox>() ?? focused?.FindAncestorOfType<TreeView>();

        switch (button)
        {
            case "DpadLeft" or "DpadRight" when focused is NumericUpDown n:
                n.Value = (n.Value ?? 0) + ((button == "DpadRight" ? 1 : -1) * n.Increment);       // up / down still move on to the next control
                return true;
            case "DpadLeft" or "DpadRight" when focused is Slider s:
                s.Value = Math.Clamp(s.Value + ((button == "DpadRight" ? 1 : -1) * (s.Maximum - s.Minimum) / 20.0), s.Minimum, s.Maximum);
                return true;
            case "DpadUp" or "DpadDown" when focused is ComboBox { IsDropDownOpen: true } cb:
                cb.SelectedIndex = Math.Clamp(cb.SelectedIndex + (button == "DpadDown" ? 1 : -1), 0, Math.Max(0, cb.ItemCount - 1));
                return true;
            // Lists and trees: Up / Down walk through their items, Right / Left open / close tree nodes. Leave them with Left from a list's edge.
            case "DpadUp" when inList && listControl is ListBox { SelectedIndex: <= 0 }:
            case "DpadDown" when inList && listControl is ListBox lastBox && lastBox.SelectedIndex >= lastBox.ItemCount - 1:
                Move(w, 0, button == "DpadUp" ? -1 : 1);      // at the edge of the list: leave it
                return true;
            case "DpadUp" or "DpadDown" when inList && listControl is ListBox lb:
                lb.SelectedIndex = Math.Clamp((lb.SelectedIndex < 0 ? 0 : lb.SelectedIndex) + (button == "DpadDown" ? 1 : -1), 0, Math.Max(0, lb.ItemCount - 1));
                lb.ScrollIntoView(lb.SelectedIndex);
                lb.Focus(NavigationMethod.Directional);
                return true;
            case "DpadUp" or "DpadDown" when inList && listControl is TreeView edgeTree && AtTreeEdge(edgeTree, button == "DpadUp"):
                Move(w, 0, button == "DpadUp" ? -1 : 1);       // first / last node: leave the tree
                return true;
            case "DpadUp" or "DpadDown" when inList && listControl is TreeView tv:
            {
                // Walk the visible nodes (collapsed branches are skipped).
                var nodes = tv.GetVisualDescendants().OfType<TreeViewItem>().Where(i => i.IsEffectivelyVisible).ToList();
                var at = nodes.FindIndex(i => i.IsSelected);
                var next = Math.Clamp((at < 0 ? 0 : at) + (button == "DpadDown" ? 1 : -1), 0, Math.Max(0, nodes.Count - 1));
                if (nodes.Count > 0)
                {
                    if (at >= 0) nodes[at].IsSelected = false;
                    nodes[next].IsSelected = true;
                    nodes[next].Focus(NavigationMethod.Directional);
                    nodes[next].BringIntoView();
                }
                return true;
            }
            case "DpadRight" or "DpadLeft" when listControl is TreeView tree:
            {
                var sel = tree.GetVisualDescendants().OfType<TreeViewItem>().FirstOrDefault(i => i.IsSelected);
                var hasKids = sel is not null && sel.ItemCount > 0;
                if (button == "DpadRight" && hasKids && !sel!.IsExpanded) { sel.IsExpanded = true; return true; }
                if (button == "DpadLeft" && hasKids && sel!.IsExpanded) { sel.IsExpanded = false; return true; }
                Move(w, button == "DpadRight" ? 1 : -1, 0);   // nothing to open / close here: go to the neighbouring control
                return true;
            }
            case "DpadUp": Move(w, 0, -1); return true;
            case "DpadDown": Move(w, 0, 1); return true;
            case "DpadLeft": Move(w, -1, 0); return true;
            case "DpadRight": Move(w, 1, 0); return true;
            case "LB": SwitchTab(w, focused, -1, outer: false); return true;
            case "RB": SwitchTab(w, focused, 1, outer: false); return true;
            case "LT": SwitchTab(w, focused, -1, outer: true); return true;
            case "RT": SwitchTab(w, focused, 1, outer: true); return true;
            case "FaceBottom":
                switch (focused)
                {
                    case ToggleButton t:
                        t.IsChecked = !(t.IsChecked ?? false);          // check boxes, switches, expanders, radio buttons
                        break;
                    case Button b:
                    {
                        // Exactly what a mouse click does: the Click handlers, then the bound Command.
                        var click = new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent) { Source = b };
                        b.RaiseEvent(click);
                        if (!click.Handled && b.Command is { } command && command.CanExecute(b.CommandParameter))
                            command.Execute(b.CommandParameter);
                        break;
                    }
                    case ComboBox c: c.IsDropDownOpen = !c.IsDropDownOpen; break;
                    case TabItem t: t.IsSelected = true; FocusFirstInside(w, t.FindAncestorOfType<TabControl>() ?? (Control)t); break;
                    case TextBox: TextInputRequested?.Invoke(); break;
                    case null: FocusFirst(w); break;
                    default:
                        if (listControl is not null)
                            Raise(listControl, Key.Enter);
                        break;
                }
                return true;
            case "FaceLeft" when focused is TextBox tb:
                tb.Text = string.Empty;        // X clears a text box (a quick way to start over without the keyboard)
                return true;
            case "FaceRight" or "Back" or "Start":
                // B / Back = cancel / leave: closes the prompt (resolving it as "no"); an open drop-down closes first.
                if (focused is ComboBox { IsDropDownOpen: true } open)
                    open.IsDropDownOpen = false;
                else
                    w.Close();
                return true;
        }

        return true;      // a window is driven by the controller: nothing else may react
    }

    /// <summary>Right stick scrolls the page under the focus.</summary>
    public static bool HandleScroll(double dy)
    {
        if (Top is not { } w)
            return false;
        if (Math.Abs(dy) < 0.3)
            return true;
        var focused = Current(w);
        var sv = focused?.FindAncestorOfType<ScrollViewer>() ?? w.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault(v => v.Extent.Height > v.Viewport.Height);
        if (sv is not null)
            sv.Offset = new Vector(sv.Offset.X, Math.Max(0, sv.Offset.Y + (dy * 70)));
        return true;
    }

    /// <summary>Left stick moves the focus like the D-pad, with a repeat delay.</summary>
    public static bool HandleStick(double dx, double dy)
    {
        if (Top is null)
            return false;
        var dir = MenuControllerInput.DirectionFromStick(dx, dy);
        if (dir is null)
        {
            _lastStickDir = null;
            return true;
        }

        var key = dir.ToString();
        var now = DateTime.UtcNow;
        if ((now - _lastStickUtc).TotalMilliseconds < (key == _lastStickDir ? 220 : 120))
            return true;
        _lastStickUtc = now;
        _lastStickDir = key;
        HandleButton(dir switch { MenuNavAction.Up => "DpadUp", MenuNavAction.Down => "DpadDown", MenuNavAction.Left => "DpadLeft", _ => "DpadRight" });
        return true;
    }

    /// <summary>Card background that follows the Opacity setting (text/buttons stay fully opaque).</summary>
    public static IBrush CardSurfaceBrush(AppSettings settings)
    {
        var c = WindowFocusHelper.ResolveThemeSurfaceColor();
        var opacity = settings.HighContrastTheme ? 1.0 : Math.Clamp(settings.OpacityPercent / 100.0, 0.30, 1.0);
        return new SolidColorBrush(Color.FromArgb((byte)Math.Round(255 * opacity), c.R, c.G, c.B));
    }

    /// <summary>True while a console theme with its own dialog look (PlayStation 5 / 4 / 3, Xbox Series X|S / One / 360) is in use: dialogs then take their buttons and colours from it.</summary>
    public static bool ThemeSkinActive =>
        RadialLauncher.App.Views.PS5.Ps5DialogSkin.IsActive || RadialLauncher.App.Views.PS4.Ps4DialogSkin.IsActive || RadialLauncher.App.Views.Ps3.Ps3DialogSkin.IsActive
        || RadialLauncher.App.Views.XboxX.XboxXDialogSkin.IsActive || RadialLauncher.App.Views.XboxOne.XboxOneDialogSkin.IsActive || RadialLauncher.App.Views.Xbox360.Xbox360DialogSkin.IsActive || RadialLauncher.App.Views.Switch2.Switch2DialogSkin.IsActive || RadialLauncher.App.Views.Switch.SwitchDialogSkin.IsActive;

    public static Window Create(
        string title,
        Control card,
        AppSettings settings,
        ICapabilityService? capabilities,
        Window? owner = null,
        bool topmost = true)
    {
        var window = new Window
        {
            Title = title,
            CanResize = false,
            SystemDecorations = SystemDecorations.None,
            ExtendClientAreaToDecorationsHint = true,
            ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome,
            ExtendClientAreaTitleBarHeightHint = -1,
            TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent },
            Background = Brushes.Transparent,
            Topmost = topmost,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual
        };

        PositionFullScreen(window, settings, owner);
        WindowFocusHelper.ApplyFullScreenPage(window);

        ScreenScale.ResolveInto(window, settings);
        var factor = Math.Clamp(settings.EffectiveUiScalePercent / 100.0, 0.5, 5.5);
        card.HorizontalAlignment = HorizontalAlignment.Center;
        card.VerticalAlignment = VerticalAlignment.Center;
        var hint = new TextBlock
        {
            Text = "D-pad / left stick: choose     A: press     B: cancel",
            FontSize = 14,
            Foreground = Brushes.White,
            Opacity = 0.85,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 34),
            IsHitTestVisible = false
        };
        window.Content = new Grid
        {
            Children =
            {
                hint,
                new LayoutTransformControl
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    LayoutTransform = new ScaleTransform(factor, factor),
                    Child = card
                }
            }
        };

        Register(window, always: true);
        AttachKeyboard(window);

        // Must run after Content is set and the window is positioned on its screen.
        WindowFocusHelper.ConfigureWindowBlur(window, null, settings, capabilities);
        if (settings.BlurStrengthPercent <= 0 || !(capabilities?.IsBlurSupported() ?? false) || settings.HighContrastTheme)
            window.Background = new SolidColorBrush(Color.FromArgb(settings.HighContrastTheme ? (byte)200 : (byte)64, 0, 0, 0));

        if (RadialLauncher.App.Views.Ps3.Ps3DialogSkin.IsActive)
            RadialLauncher.App.Views.Ps3.Ps3DialogSkin.Apply(window, card, settings);              // PlayStation 3 look: translucent black rectangle, thin light border, text buttons
        else if (RadialLauncher.App.Views.Switch.SwitchDialogSkin.IsActive)
            RadialLauncher.App.Views.Switch.SwitchDialogSkin.Apply(window, card, settings);       // Switch look: flat white or black card, cyan focus
        else if (RadialLauncher.App.Views.Switch2.Switch2DialogSkin.IsActive)
            RadialLauncher.App.Views.Switch2.Switch2DialogSkin.Apply(window, card, settings);     // Switch 2 look: rounded card, light or dark, cyan focus
        else if (RadialLauncher.App.Views.Xbox360.Xbox360DialogSkin.IsActive)
            RadialLauncher.App.Views.Xbox360.Xbox360DialogSkin.Apply(window, card, settings);     // Xbox 360 look: dim 50 %, light grey panel with a thick green header strip
        else if (RadialLauncher.App.Views.PS4.Ps4DialogSkin.IsActive)
            RadialLauncher.App.Views.PS4.Ps4DialogSkin.Apply(window, card, settings);             // PlayStation 4 look: dim 50 %, dark blue panel with a thin white top line
        else if (RadialLauncher.App.Views.XboxOne.XboxOneDialogSkin.IsActive)
            RadialLauncher.App.Views.XboxOne.XboxOneDialogSkin.Apply(window, card, settings);     // Xbox One look: flat #2D2D2D rectangle, dim 70 %
        else if (RadialLauncher.App.Views.XboxX.XboxXDialogSkin.IsActive)
            RadialLauncher.App.Views.XboxX.XboxXDialogSkin.Apply(window, card, settings);       // Xbox look: dim, dark grey panel, flat buttons
        else if (RadialLauncher.App.Views.PS5.Ps5DialogSkin.IsActive)
            RadialLauncher.App.Views.PS5.Ps5DialogSkin.Apply(window, card, settings);       // PlayStation 5 look: dim, glass card, pills

        return window;
    }

    /// <summary>
    /// Every prompt works with the keyboard exactly like with the controller: arrows move between the buttons, Enter / Space press the
    /// focused one, Esc cancels. (Typing in a text box keeps the keys for the text.)
    /// </summary>
    public static void AttachKeyboard(Window window)
    {
        window.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (Top != window)
                return;
            var typing = window.FocusManager?.GetFocusedElement() is TextBox;
            if (typing && e.Key == Key.Enter && window.FocusManager?.GetFocusedElement() is TextBox { AcceptsReturn: false })
            {
                // Enter in a one-line box confirms the prompt (its primary button), like on any dialog
                var primary = window.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsEffectivelyVisible && b.IsEnabled && "default-focus".Equals(b.Tag));
                if (primary is not null)
                {
                    primary.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    e.Handled = true;
                }

                return;
            }

            string? button = e.Key switch
            {
                Key.Escape => "FaceRight",
                Key.Back when !typing => "FaceRight",          // Backspace = back, as on a browser
                Key.Left when !typing => "DpadLeft",
                Key.Right when !typing => "DpadRight",
                Key.Up when !typing => "DpadUp",
                Key.Down when !typing => "DpadDown",
                Key.Enter or Key.Space when !typing => "FaceBottom",
                _ => null
            };
            if (button is not null && HandleButton(button))
                e.Handled = true;
        }, RoutingStrategies.Tunnel);

        // a prompt must own the keyboard as soon as it is shown
        window.Opened += (_, _) =>
        {
            window.Activate();
            if (window.FocusManager?.GetFocusedElement() is null)
                FocusFirst(window);
        };
    }

    private static void PositionFullScreen(Window window, AppSettings settings, Window? owner)
    {
        Screen? screen = null;
        if (owner is not null)
        {
            try { screen = owner.Screens.ScreenFromWindow(owner); } catch { }
        }
        else if (settings.ScreenMode == ScreenPreference.SpecificScreen && !string.IsNullOrWhiteSpace(settings.PreferredScreenName))
        {
            screen = window.Screens.All.FirstOrDefault(s =>
                string.Equals(s.DisplayName, settings.PreferredScreenName, StringComparison.OrdinalIgnoreCase));
        }

        screen ??= window.Screens.Primary ?? window.Screens.All.FirstOrDefault();
        if (screen is null)
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            return;
        }

        var scale = WindowFocusHelper.UnitsPerDip(screen.Scaling);
        var bounds = screen.Bounds;
        window.Position = new PixelPoint(bounds.X, bounds.Y);
        window.Width = bounds.Width / scale;
        window.Height = Math.Max(400, (bounds.Height / scale) - 1);
    }
}
