using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views.PS5;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.Xbox360;

/// <summary>
/// The Xbox 360 look of every dialog (confirmations, item options, rename, update, quit ...): the page behind is dimmed (black 60 %), the panel is
/// dark grey (#2B2B2B) with square corners (radius 4), it opens with a fade and a 0.96 → 1 scale (150 ms), the buttons are flat rectangles and the
/// focused one has a white frame (the safe button first, as every dialog starts). <see cref="DialogOverlay.Create"/> applies it while the Xbox 360
/// Series X|S theme is in use; what a dialog says and how the controller drives it are untouched.
/// </summary>
public static class Xbox360DialogSkin
{
    public static bool IsActive => HeaderActions.CurrentStyle?.Invoke() == MenuStyleMode.Xbox360;

    public static void Apply(Window window, Control card, AppSettings settings)
    {
        if (window.Background is not SolidColorBrush { Color.A: >= 128 })
            window.Background = new SolidColorBrush(Color.FromArgb(128, 0, 0, 0));

        if (card is Border border)
        {
            border.CornerRadius = new CornerRadius(16);
            border.Background = new SolidColorBrush(Color.Parse("#E4E6E8"));                    // a light grey panel
            border.BorderBrush = Xbox360Ui.Glossy("#A9DA5E", "#8DC63F", "#3C8E1E", "#58AA2A");  // with a thick glossy green strip on top
            border.BorderThickness = new Thickness(0, 18, 0, 0);
            border.BoxShadow = new BoxShadows(new BoxShadow { Blur = 36, OffsetY = 10, Color = Color.FromArgb(150, 0, 0, 0) });
            border.ClipToBounds = true;
            if (!double.IsNaN(border.Width))
                border.Width = Math.Max(border.Width * 1.15, 470);
        }

        Avalonia.Controls.Documents.TextElement.SetForeground(card, new SolidColorBrush(Color.Parse("#2B2F33")));
        window.FontFamily = new FontFamily(Xbox360Tokens.FontFamilyName);

        // glossy rounded bars; the focused one is green with the white frame
        var flat = new Style(x => x.OfType<Button>());
        flat.Setters.Add(new Setter(TemplatedControl.BackgroundProperty, Xbox360Ui.Glossy("#9EA3A8", "#8A8F94", "#555B61", "#6A7177")));
        flat.Setters.Add(new Setter(TemplatedControl.ForegroundProperty, Brushes.White));
        flat.Setters.Add(new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(26)));
        flat.Setters.Add(new Setter(TemplatedControl.PaddingProperty, new Thickness(28, 8)));
        flat.Setters.Add(new Setter(TemplatedControl.FontSizeProperty, Xbox360Tokens.BodySize - 2));
        flat.Setters.Add(new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(3)));
        flat.Setters.Add(new Setter(TemplatedControl.BorderBrushProperty, Brushes.Transparent));
        flat.Setters.Add(new Setter(Layoutable.MinHeightProperty, 52.0));
        flat.Setters.Add(new Setter(Layoutable.MinWidthProperty, 140.0));
        flat.Setters.Add(new Setter(Control.FocusAdornerProperty, null));
        window.Styles.Add(flat);
        var focused = new Style(x => x.OfType<Button>().Class("ctrl-focus"));
        focused.Setters.Add(new Setter(TemplatedControl.BorderBrushProperty, Brushes.White));
        focused.Setters.Add(new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(Xbox360Tokens.FocusOutline)));
        focused.Setters.Add(new Setter(TemplatedControl.BackgroundProperty, Xbox360Ui.Glossy("#A9DA5E", "#8DC63F", "#3C8E1E", "#58AA2A")));
        focused.Setters.Add(new Setter(Visual.RenderTransformProperty, null));
        window.Styles.Add(focused);

        void Dress()
        {
            foreach (var button in Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(card).OfType<Button>())
                button.FocusAdorner = null;
            foreach (var text in Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(card).OfType<TextBlock>()
                         .Where(t => Avalonia.LogicalTree.LogicalExtensions.FindLogicalAncestorOfType<Button>(t) is null))
            {
                var title = text.FontSize >= 17;
                text.FontSize = title ? Math.Max(text.FontSize, Xbox360Tokens.TitleSize - 6) : Math.Max(text.FontSize, Xbox360Tokens.SmallSize);
                text.Foreground = new SolidColorBrush(Color.Parse("#2B2F33"));
                if (title)
                {
                    text.FontWeight = FontWeight.SemiBold;
                    text.MinHeight = text.FontSize * 1.4;
                    text.Margin = new Thickness(text.Margin.Left, text.Margin.Top, text.Margin.Right, Math.Max(text.Margin.Bottom, 16));
                }
            }
        }

        Dress();

        var motion = !settings.ReduceAnimation;
        card.RenderTransformOrigin = RelativePoint.Center;
        if (motion)
        {
            card.Opacity = 0;
            card.RenderTransform = Xbox360Ui.Scale(0.9);
        }

        window.Opened += (_, _) =>
        {
            if (!motion)
                return;
            Dispatcher.UIThread.Post(() =>
            {
                card.Transitions = new Transitions
                {
                    new DoubleTransition { Property = Visual.OpacityProperty, Duration = Xbox360Tokens.DialogIn, Easing = new CubicEaseOut() },
                    new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = Xbox360Tokens.DialogIn, Easing = new CubicEaseOut() }
                };
                card.Opacity = 1;
                card.RenderTransform = Xbox360Ui.Scale(1);
            }, DispatcherPriority.Render);
        };
    }
}
