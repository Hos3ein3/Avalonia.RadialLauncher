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

namespace RadialLauncher.App.Views.Switch2;

/// <summary>
/// The Switch 2 look of every dialog (confirmations, item options, rename, update, quit ...): the page behind is dimmed (black 60 %), the panel is
/// dark grey (#2B2B2B) with square corners (radius 4), it opens with a fade and a 0.96 → 1 scale (150 ms), the buttons are flat rectangles and the
/// focused one has a white frame (the safe button first, as every dialog starts). <see cref="DialogOverlay.Create"/> applies it while the Switch 2
/// Series X|S theme is in use; what a dialog says and how the controller drives it are untouched.
/// </summary>
public static class Switch2DialogSkin
{
    public static bool IsActive => HeaderActions.CurrentStyle?.Invoke() == MenuStyleMode.NintendoSwitch2;

    public static void Apply(Window window, Control card, AppSettings settings)
    {
        Switch2Tokens.Apply(settings);
        // the page behind is dimmed by 55 %
        if (window.Background is not SolidColorBrush { Color.A: >= 128 })
            window.Background = new SolidColorBrush(Color.FromArgb(140, 0, 0, 0));

        if (card is Border border)
        {
            border.CornerRadius = new CornerRadius(20);
            border.Background = new SolidColorBrush(Switch2Tokens.Light ? Colors.White : Color.Parse("#2A2A32"));       // a rounded card, white or dark
            border.BorderBrush = new SolidColorBrush(Switch2Tokens.Ink(40));
            border.BorderThickness = new Thickness(1);
            border.BoxShadow = new BoxShadows(new BoxShadow { Blur = 40, OffsetY = 10, Color = Color.FromArgb(120, 0, 0, 0) });
            border.ClipToBounds = true;
            if (!double.IsNaN(border.Width))
                border.Width = Math.Max(border.Width * 1.15, 470);
        }

        Avalonia.Controls.Documents.TextElement.SetForeground(card, new SolidColorBrush(Switch2Tokens.TextPrimary));
        window.FontFamily = new FontFamily(Switch2Tokens.FontFamilyName);

        // outlined rounded buttons; the focused one is filled with the accent and ringed in cyan (the safe button first, as every dialog starts)
        var flat = new Style(x => x.OfType<Button>());
        flat.Setters.Add(new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent));
        flat.Setters.Add(new Setter(TemplatedControl.ForegroundProperty, new SolidColorBrush(Switch2Tokens.TextPrimary)));
        flat.Setters.Add(new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(28)));
        flat.Setters.Add(new Setter(TemplatedControl.PaddingProperty, new Thickness(30, 8)));
        flat.Setters.Add(new Setter(TemplatedControl.FontSizeProperty, Switch2Tokens.BodySize - 2));
        flat.Setters.Add(new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(2)));
        flat.Setters.Add(new Setter(TemplatedControl.BorderBrushProperty, new SolidColorBrush(Switch2Tokens.Ink(150))));
        flat.Setters.Add(new Setter(Layoutable.MinHeightProperty, 56.0));
        flat.Setters.Add(new Setter(Layoutable.MinWidthProperty, 140.0));
        flat.Setters.Add(new Setter(Control.FocusAdornerProperty, null));
        window.Styles.Add(flat);
        var focused = new Style(x => x.OfType<Button>().Class("ctrl-focus"));
        focused.Setters.Add(new Setter(TemplatedControl.BorderBrushProperty, new SolidColorBrush(Switch2Tokens.Cyan)));
        focused.Setters.Add(new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(Switch2Tokens.FocusOutline)));
        focused.Setters.Add(new Setter(TemplatedControl.BackgroundProperty, Switch2Ui.AccentFill()));
        focused.Setters.Add(new Setter(TemplatedControl.ForegroundProperty, new SolidColorBrush(Switch2Ui.OnAccent)));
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
                text.FontSize = title ? Math.Max(text.FontSize, Switch2Tokens.TitleSize - 6) : Math.Max(text.FontSize, Switch2Tokens.SmallSize);
                text.Foreground = new SolidColorBrush(Switch2Tokens.TextPrimary);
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
            card.RenderTransform = Switch2Ui.Scale(0.9);
        }

        window.Opened += (_, _) =>
        {
            if (!motion)
                return;
            Dispatcher.UIThread.Post(() =>
            {
                card.Transitions = new Transitions
                {
                    new DoubleTransition { Property = Visual.OpacityProperty, Duration = Switch2Tokens.DialogIn, Easing = new CubicEaseOut() },
                    new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = Switch2Tokens.DialogIn, Easing = new CubicEaseOut() }
                };
                card.Opacity = 1;
                card.RenderTransform = Switch2Ui.Scale(1);
            }, DispatcherPriority.Render);
        };
    }
}
