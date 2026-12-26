using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Input;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.App.Controls;

/// <summary>
/// The "Read more" page of a game: a sheet that rises from the bottom of a console / launcher menu and scrolls (wheel, Up/Down, the controller's
/// D-pad and sticks). Up/Down read through the text and then step over the links (where to buy, similar games); Enter / A opens the selected link.
/// </summary>
public sealed class ReadMoreSheet : Border
{
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly StackPanel _body = new() { Spacing = 10 };
    private readonly List<(Control Block, string? Url)> _stops = new();
    private int _cur;
    private readonly IBrush _accent;
    private readonly IBrush _text;

    public event Action<string>? LinkChosen;
    public event Action? CloseRequested;

    public int StopCount => _stops.Count;
    public int CurrentStop => _cur;
    public string? CurrentUrl => _cur >= 0 && _cur < _stops.Count ? _stops[_cur].Url : null;
    public double Offset => _scroll.Offset.Y;
    public double MaxOffset => Math.Max(0, _scroll.Extent.Height - _scroll.Viewport.Height);

    public ReadMoreSheet(Color surface, Color text, Color accent)
    {
        // readable on any theme: text that contrasts with the surface (light grey Xbox 360 gets dark text)
        var luminance = (0.2126 * surface.R + 0.7152 * surface.G + 0.0722 * surface.B) / 255.0;
        if (luminance > 0.55 && (0.2126 * text.R + 0.7152 * text.G + 0.0722 * text.B) / 255.0 > 0.55)
            text = Color.Parse("#111111");
        _accent = new SolidColorBrush(accent);
        _text = new SolidColorBrush(text);
        Background = new SolidColorBrush(surface);
        BorderBrush = new SolidColorBrush(Color.FromArgb(90, text.R, text.G, text.B));
        BorderThickness = new Thickness(1, 1, 1, 0);
        CornerRadius = new CornerRadius(20, 20, 0, 0);
        Padding = new Thickness(30, 22, 18, 16);
        VerticalAlignment = VerticalAlignment.Bottom;
        IsVisible = false;
        Avalonia.Controls.Documents.TextElement.SetForeground(this, _text);
        _scroll.Content = _body;
        Child = _scroll;
    }

    private TextBlock Text(string t, double size, FontWeight weight = FontWeight.Normal, double opacity = 1) =>
        new() { Text = t, FontSize = size, FontWeight = weight, Opacity = opacity, TextWrapping = TextWrapping.Wrap, Foreground = _text };

    private void Reset()
    {
        _body.Children.Clear();
        _stops.Clear();
        _cur = 0;
        _scroll.Offset = default;
    }

    /// <summary>What RAWG already told us (kept in gameinfo.json): shown at once, before anything more is fetched.</summary>
    private void AddRawg(GameInfo? info, bool summary)
    {
        if (info is null)
            return;
        if (GameInfoText.Headline(info) is { Length: > 0 } head)
            _body.Children.Add(Text(head, 14, opacity: 0.9));
        if (GameInfoText.Detail(info) is { Length: > 0 } detail)
            _body.Children.Add(Text(detail, 13, opacity: 0.75));
        if (summary && info.Summary is { Length: > 0 } text)
        {
            var block = Text(text, 15, opacity: 0.92);
            block.Margin = new Thickness(0, 6, 0, 6);
            block.MaxWidth = 1100;
            block.HorizontalAlignment = HorizontalAlignment.Left;
            _body.Children.Add(block);
        }
    }

    public void ShowLoading(string name, GameInfo? info = null)
    {
        Reset();
        _body.Children.Add(Text(name, 24, FontWeight.Bold));
        AddRawg(info, summary: true);
        _body.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(0, 8),
            Children = { new DotsSpinner { Brush = _text }, Text("Loading more information…", 15, opacity: 0.85) }
        });
    }

    public void ShowMessage(string name, string message)
    {
        Reset();
        _body.Children.Add(Text(name, 24, FontWeight.Bold));
        _body.Children.Add(Text(message, 15, opacity: 0.85));
    }

    public void ShowDetails(GameDetails d)
    {
        var keep = _scroll.Offset.Y;
        var keepStop = _cur;
        Reset();
        _body.Children.Add(Text(d.Name, 26, FontWeight.Bold));
        var rawg = GameInfoCache.Get(d.Key);
        if (GameDetailsWindow.Facts(d) is { Length: > 0 } facts)
            _body.Children.Add(Text(facts, 14, opacity: 0.9));
        AddRawg(rawg, summary: false);
        var more = new[] { ("Platforms", d.Platforms), ("Themes", d.Themes), ("Modes", d.PlayModes) }.Where(x => !string.IsNullOrWhiteSpace(x.Item2)).Select(x => $"{x.Item1}: {x.Item2}").ToList();
        if (more.Count > 0)
            _body.Children.Add(Text(string.Join("   ", more), 12, opacity: 0.65));

        var description = !string.IsNullOrWhiteSpace(d.Description) ? d.Description : !string.IsNullOrWhiteSpace(d.ShortDescription) ? d.ShortDescription : rawg?.Summary;
        if (!string.IsNullOrWhiteSpace(description))
        {
            var block = Text(description.Replace("\r", "").Trim(), 15, opacity: 0.92);
            block.Margin = new Thickness(0, 6, 0, 6);
            block.MaxWidth = 1100;
            block.HorizontalAlignment = HorizontalAlignment.Left;
            _body.Children.Add(block);
            _stops.Add((block, null));
        }

        if (!string.IsNullOrWhiteSpace(d.Link))
            AddLink(null, "Open the full page", null, d.Link);
        var offers = d.Offers.Where(o => !string.IsNullOrWhiteSpace(o.Url)).ToList();
        if (offers.Count > 0)
        {
            Heading("Where to buy");
            foreach (var o in offers)
                AddLink(null, $"{(o.Store.Length > 0 ? char.ToUpperInvariant(o.Store[0]) + o.Store[1..] : "Shop")}   {o.Price}" + (o.DiscountPercent > 0 ? $"   -{o.DiscountPercent}%" : ""), null, o.Url);
        }

        var similar = d.Similar.Where(s => !string.IsNullOrWhiteSpace(s.Link)).ToList();
        if (similar.Count > 0)
        {
            Heading("Similar games", loader: true);
            foreach (var s in similar)
            {
                var facts2 = GameInfoCache.Get(GameInfoCache.KeyFor(s.Name, null)) is { } info ? GameInfoText.Headline(info) : string.Empty;
                var sub = facts2.Length > 0 ? facts2 : string.Join(" · ", new[] { s.Year?.ToString(), s.Genre }.Where(x => !string.IsNullOrWhiteSpace(x)));
                AddLink(GameDetailsCache.CoverFile(DealCache.ArtFolder, s.Id), s.Name, sub, s.Link);
            }
        }

        _cur = Math.Clamp(keepStop, 0, Math.Max(0, _stops.Count - 1));
        Select();
        if (keep > 0)
            Avalonia.Threading.Dispatcher.UIThread.Post(() => _scroll.Offset = new Vector(0, keep), Avalonia.Threading.DispatcherPriority.Loaded);
    }

    private DotsSpinner? _similarSpinner;

    private void Heading(string t, bool loader = false)
    {
        var h = Text(t, 16, FontWeight.SemiBold);
        if (!loader)
        {
            h.Margin = new Thickness(0, 12, 0, 0);
            _body.Children.Add(h);
            return;
        }

        // a busy ring beside "Similar games" while their pictures and facts are being fetched
        _similarSpinner = new DotsSpinner { Brush = _text, Width = 20, Height = 20, IsVisible = SimilarLoading, VerticalAlignment = VerticalAlignment.Center };
        _body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 12, 0, 0), Children = { h, _similarSpinner } });
    }

    private bool _similarLoading;

    /// <summary>True while the covers (SteamGridDB) and facts (RAWG) of the similar games are being fetched: a ring shows beside the heading.</summary>
    public bool SimilarLoading
    {
        get => _similarLoading;
        set { _similarLoading = value; if (_similarSpinner is not null) _similarSpinner.IsVisible = value; }
    }

    private void AddLink(string? cover, string title, string? sub, string? url)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12 };
        if (cover is not null)
        {
            try { row.Children.Add(new Image { Source = new Bitmap(cover), Width = 40, Height = 54, Stretch = Stretch.UniformToFill }); }
            catch { }
        }

        var texts = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(Text(title, 15, FontWeight.SemiBold));
        if (!string.IsNullOrWhiteSpace(sub))
            texts.Children.Add(Text(sub!, 12, opacity: 0.7));
        Grid.SetColumn(texts, 1);
        row.Children.Add(texts);
        var card = new Border { Child = row, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 420, Padding = new Thickness(12, 8), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Background = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)), Cursor = new Cursor(StandardCursorType.Hand) };
        var u = url;
        card.PointerReleased += (_, e) => { if (u is not null && e.InitialPressMouseButton == Avalonia.Input.MouseButton.Left) LinkChosen?.Invoke(u); };
        _body.Children.Add(card);
        _stops.Add((card, url));
    }

    private void Select()
    {
        for (var i = 0; i < _stops.Count; i++)
            if (_stops[i].Block is Border b)
                b.BorderBrush = i == _cur && _stops[i].Url is not null ? _accent : Brushes.Transparent;
    }

    private double Top(Control c) => c.TranslatePoint(default, _body)?.Y ?? 0;

    private void ScrollTo(double y) => _scroll.Offset = new Vector(0, Math.Clamp(y, 0, MaxOffset));

    /// <summary>Up (-1) / Down (+1): reads on while the current block is longer than the view, then steps to the next link.</summary>
    public void Move(int delta, double step = 110)
    {
        var view = _scroll.Viewport.Height;
        var y = _scroll.Offset.Y;
        if (_stops.Count == 0)
        {
            ScrollTo(y + delta * step);
            return;
        }

        var block = _stops[Math.Clamp(_cur, 0, _stops.Count - 1)].Block;
        var top = Top(block);
        var bottom = top + block.Bounds.Height;
        if (delta > 0)
        {
            if (bottom > y + view + 2)
            {
                ScrollTo(Math.Min(y + step, bottom - view + 16));
                return;
            }

            if (_cur < _stops.Count - 1)
            {
                _cur++;
                Select();
                var n = _stops[_cur].Block;
                var nb = Top(n) + n.Bounds.Height;
                if (nb > y + view)
                    ScrollTo(Math.Min(nb - view + 16, Top(n) - 8));
            }
            else
                ScrollTo(y + step);
        }
        else
        {
            if (top < y - 2)
            {
                ScrollTo(Math.Max(y - step, top - 8));
                return;
            }

            if (_cur > 0)
            {
                _cur--;
                Select();
                var n = _stops[_cur].Block;
                var nt = Top(n);
                if (nt < y)
                    ScrollTo(nt - 8);
                else if (Top(n) + n.Bounds.Height > y + view)
                    ScrollTo(Top(n) + n.Bounds.Height - view + 16);
            }
            else
                ScrollTo(y - step);
        }
    }

    private readonly System.Diagnostics.Stopwatch _stickClock = new();

    /// <summary>A stick held up / down (-1..1) scrolls smoothly: the further it is pushed the faster.</summary>
    public void ScrollByStick(double y)
    {
        var dt = _stickClock.IsRunning ? Math.Min(0.1, _stickClock.Elapsed.TotalSeconds) : 0.016;
        _stickClock.Restart();
        if (Math.Abs(y) < 0.2)
            return;
        ScrollTo(_scroll.Offset.Y + y * 900 * dt);
    }

    public bool Activate()
    {
        if (CurrentUrl is not { } u)
            return false;
        LinkChosen?.Invoke(u);
        return true;
    }

    public void RequestClose() => CloseRequested?.Invoke();
}
