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

    private readonly ScreenCorner _corner;
    private readonly CornerQuarterControl _control;

    public event Action<MenuNode>? NodeActivated;

    public CornerDockWindow(ScreenCorner corner, MenuNode node, AppSettings settings)
    {
        _corner = corner;
        ApplySize(settings);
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

    private AppSettings _settings = new();

    private void ApplySize(AppSettings settings)
    {
        _settings = settings;
        RadialLauncher.App.Services.ScreenScale.ResolveInto(this, settings);
        var size = Math.Clamp(settings.CornerDockSizePx, 80, 280) * Math.Clamp(settings.EffectiveUiScalePercent / 100.0, 0.5, 5.5);
        Width = size;
        Height = size;
    }

    public void UpdateNode(MenuNode node, AppSettings settings)
    {
        ApplySize(settings);
        PositionAtCorner();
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
        var off = (int)Math.Round(Math.Clamp(_settings.CornerDockOffsetPx, 0, 60) * scale);

        var pos = _corner switch
        {
            ScreenCorner.TopLeft => new PixelPoint(area.X + off, area.Y + off),
            ScreenCorner.TopRight => new PixelPoint(area.Right - w - off, area.Y + off),
            ScreenCorner.BottomLeft => new PixelPoint(area.X + off, area.Bottom - h - off),
            _ => new PixelPoint(area.Right - w - off, area.Bottom - h - off)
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
                var artPath = RadialLauncher.App.Services.CoverArt.Has(_node) ? _node.CoverArtPath : _node.IconPath;
                if (!string.IsNullOrWhiteSpace(artPath) &&
                    !artPath.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(artPath))
                {
                    _bitmap = new Bitmap(artPath);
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
            var r = Math.Min(Bounds.Width, Bounds.Height) - (_isHovered ? 4 : 4 + _settings.CornerDockHoverGrowPx);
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

            using var hidePush = _settings.CornerDockHideUntilHover && !_isHovered ? context.PushOpacity(0.18) : default;
            var isDark = ActualThemeVariant == ThemeVariant.Dark;
            var accent = isDark ? Color.Parse("#F59E0B") : Color.Parse("#B45309");
            if (Color.TryParse(RadialLauncher.App.Services.ThemeService.ResolveAccentHex(_settings) ?? string.Empty, out var custom))
            {
                accent = custom;
            }

            var baseFill = isDark ? Color.Parse("#2F343C") : Color.Parse("#E4E0D8");
            if (!string.IsNullOrWhiteSpace(_settings.CornerDockFillColorHex) && Color.TryParse(_settings.CornerDockFillColorHex.Trim(), out var customFill))
                baseFill = customFill;
            var hoverFill = Color.FromArgb(isDark ? (byte)160 : (byte)110, accent.R, accent.G, accent.B);
            var borderColor = _isHovered ? accent : (isDark ? Color.Parse("#4E5561") : Color.Parse("#B9B3A7"));
            var textColor = isDark ? Color.Parse("#E8EAED") : Color.Parse("#26292E");

            var opacity = _settings.CornerDockOpacityPercent / 100.0;
            var fillColor = _isHovered ? hoverFill : baseFill;
            var fillAlpha = (byte)Math.Clamp(Math.Round(fillColor.A * Math.Max(0.3, opacity)), 30, 255);

            var (origin, startDeg) = GetCornerGeometryParams();
            var radius = Math.Min(Bounds.Width, Bounds.Height) - (_isHovered ? 4 : 4 + _settings.CornerDockHoverGrowPx);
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
                new Pen(new SolidColorBrush(borderColor), _settings.CornerDockShowBorder ? (_isHovered ? 2.2 : 1.4) * Math.Clamp(_settings.CornerDockBorderPercent / 100.0, 0.0, 3.0) : 0.0),
                geom);

            var midRad = (startDeg + 45.0) * (Math.PI / 180.0);
            var itemDist = radius * 0.48;
            var itemCenter = new Point(origin.X + itemDist * Math.Cos(midRad), origin.Y + itemDist * Math.Sin(midRad));

            var iconPx = Math.Clamp(_settings.CornerDockIconSizePx, 16, 64);
            var iconRect = new Rect(itemCenter.X - iconPx / 2.0, itemCenter.Y - iconPx * 0.69, iconPx, iconPx);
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

            var maxChars = Math.Clamp(_settings.CornerDockLabelMaxChars, 4, 16);
            var shortName = _node.Name.Length <= maxChars ? _node.Name : _node.Name[..(maxChars - 1)] + "…";
            var ft = new FormattedText(
                shortName,
                CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                new Typeface(RadialLauncher.App.Services.AppFont.Current, FontStyle.Normal, FontWeight.SemiBold),
                Math.Clamp(_settings.CornerDockFontSize, 8, 16),
                new SolidColorBrush(textColor));
            if (_settings.CornerDockShowLabel)
                context.DrawText(ft, new Point(itemCenter.X - ft.Width / 2, iconRect.Bottom + 2));
        }
    }
}
