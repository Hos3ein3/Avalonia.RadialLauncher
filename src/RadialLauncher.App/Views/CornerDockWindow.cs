using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using RadialLauncher.App.Controls;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views;

public sealed class CornerDockWindow : Window
{
    private const double DockSize = 116.0;

    private readonly ScreenCorner _corner;
    private readonly CornerQuarterControl _control;

    public event Action<MenuNode>? NodeActivated;

    public CornerDockWindow(ScreenCorner corner, MenuNode node, AppSettings settings)
    {
        _corner = corner;
        Width = DockSize;
        Height = DockSize;
        CanResize = false;
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = ExtendClientAreaChromeHints.NoChrome;
        ExtendClientAreaTitleBarHeightHint = -1;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;

        _control = new CornerQuarterControl(corner, node, settings);
        _control.Clicked += () => NodeActivated?.Invoke(node);
        Content = _control;

        Opened += (_, _) => PositionAtCorner();
    }

    public void UpdateNode(MenuNode node, AppSettings settings)
    {
        _control.Update(node, settings);
    }

    private void PositionAtCorner()
    {
        if (OperatingSystem.IsLinux())
            return;

        var screen = Screens.Primary;
        if (screen is null)
            return;

        var scale = screen.Scaling;
        var w = (int)Math.Round(Width * scale);
        var h = (int)Math.Round(Height * scale);
        var area = screen.WorkingArea;

        var pos = _corner switch
        {
            ScreenCorner.TopLeft => new PixelPoint(area.X, area.Y),
            ScreenCorner.TopRight => new PixelPoint(area.Right - w, area.Y),
            ScreenCorner.BottomLeft => new PixelPoint(area.X, area.Bottom - h),
            _ => new PixelPoint(area.Right - w, area.Bottom - h)
        };

        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = pos;
    }

    private sealed class CornerQuarterControl : Control
    {
        private readonly ScreenCorner _corner;
        private MenuNode _node;
        private AppSettings _settings;
        private Bitmap? _bitmap;
        private bool _isHovered;

        public event Action? Clicked;

        public CornerQuarterControl(ScreenCorner corner, MenuNode node, AppSettings settings)
        {
            _corner = corner;
            _node = node;
            _settings = settings;
            LoadBitmap();
        }

        public void Update(MenuNode node, AppSettings settings)
        {
            _node = node;
            _settings = settings;
            _bitmap?.Dispose();
            _bitmap = null;
            LoadBitmap();
            InvalidateVisual();
        }

        private void LoadBitmap()
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(_node.IconPath) &&
                    !_node.IconPath.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(_node.IconPath))
                {
                    _bitmap = new Bitmap(_node.IconPath);
                }
            }
            catch
            {
                _bitmap = null;
            }
        }

        private (Point Origin, double StartDeg) GetCornerGeometryParams()
        {
            var w = Bounds.Width;
            var h = Bounds.Height;
            return _corner switch
            {
                ScreenCorner.TopLeft => (new Point(0, 0), 0.0),
                ScreenCorner.TopRight => (new Point(w, 0), 90.0),
                ScreenCorner.BottomRight => (new Point(w, h), 180.0),
                _ => (new Point(0, h), 270.0)
            };
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            var pos = e.GetPosition(this);
            var (origin, _) = GetCornerGeometryParams();
            var r = Math.Min(Bounds.Width, Bounds.Height) - (_isHovered ? 4 : 10);
            var dist = Math.Sqrt(Math.Pow(pos.X - origin.X, 2) + Math.Pow(pos.Y - origin.Y, 2));
            var nowHovered = dist <= r;
            if (nowHovered != _isHovered)
            {
                _isHovered = nowHovered;
                InvalidateVisual();
            }
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            base.OnPointerExited(e);
            if (_isHovered)
            {
                _isHovered = false;
                InvalidateVisual();
            }
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (_isHovered && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                Clicked?.Invoke();
                e.Handled = true;
            }
        }

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            if (Bounds.Width < 20 || Bounds.Height < 20)
                return;

            var isDark = ActualThemeVariant == ThemeVariant.Dark;
            var accent = isDark ? Color.Parse("#F59E0B") : Color.Parse("#B45309");
            if (!string.IsNullOrWhiteSpace(_settings.AccentColorHex) &&
                Color.TryParse(_settings.AccentColorHex.Trim(), out var custom))
            {
                accent = custom;
            }

            var baseFill = isDark ? Color.Parse("#2F343C") : Color.Parse("#E4E0D8");
            var hoverFill = Color.FromArgb(isDark ? (byte)160 : (byte)110, accent.R, accent.G, accent.B);
            var borderColor = _isHovered ? accent : (isDark ? Color.Parse("#4E5561") : Color.Parse("#B9B3A7"));
            var textColor = isDark ? Color.Parse("#E8EAED") : Color.Parse("#26292E");

            var opacity = _settings.OpacityPercent / 100.0;
            var fillColor = _isHovered ? hoverFill : baseFill;
            var fillAlpha = (byte)Math.Clamp(Math.Round(fillColor.A * Math.Max(0.55, opacity)), 30, 255);

            var (origin, startDeg) = GetCornerGeometryParams();
            var radius = Math.Min(Bounds.Width, Bounds.Height) - (_isHovered ? 4 : 10);
            var startRad = startDeg * (Math.PI / 180.0);
            var endRad = (startDeg + 90.0) * (Math.PI / 180.0);

            var p1 = new Point(origin.X + radius * Math.Cos(startRad), origin.Y + radius * Math.Sin(startRad));
            var p2 = new Point(origin.X + radius * Math.Cos(endRad), origin.Y + radius * Math.Sin(endRad));

            var geom = new StreamGeometry();
            using (var ctx = geom.Open())
            {
                ctx.BeginFigure(origin, isFilled: true);
                ctx.LineTo(p1);
                ctx.ArcTo(p2, new Size(radius, radius), 0, isLargeArc: false, SweepDirection.Clockwise);
                ctx.EndFigure(isClosed: true);
            }

            context.DrawGeometry(
                new SolidColorBrush(Color.FromArgb(fillAlpha, fillColor.R, fillColor.G, fillColor.B)),
                new Pen(new SolidColorBrush(borderColor), _isHovered ? 2.2 : 1.4),
                geom);

            var midRad = (startDeg + 45.0) * (Math.PI / 180.0);
            var itemDist = radius * 0.48;
            var itemCenter = new Point(origin.X + itemDist * Math.Cos(midRad), origin.Y + itemDist * Math.Sin(midRad));

            var iconRect = new Rect(itemCenter.X - 13, itemCenter.Y - 18, 26, 26);
            if (_bitmap is not null)
            {
                context.DrawImage(_bitmap, iconRect);
            }
            else
            {
                var key = _node.Type == MenuNodeType.Category
                    ? (_node.IconPath ?? "builtin:folder")
                    : (_node.IconPath ?? "ui:app");
                BuiltInIcons.DrawIcon(context, key, iconRect, new SolidColorBrush(_isHovered ? accent : textColor));
            }

            var shortName = _node.Name.Length <= 10 ? _node.Name : _node.Name[..9] + "…";
            var ft = new FormattedText(
                shortName,
                CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold),
                10.5,
                new SolidColorBrush(textColor));
            context.DrawText(ft, new Point(itemCenter.X - ft.Width / 2, iconRect.Bottom + 2));
        }
    }
}
