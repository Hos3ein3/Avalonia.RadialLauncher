using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.PS5;

/// <summary>
/// The PlayStation 5 look of every dialog (confirmations, item options, rename, update, quit ...): the page behind is dimmed (black 60 %),
/// the card is a rounded glass panel (radius 20) that appears with a scale 0.94 → 1 and a fade (200 ms), the buttons are pills and the
/// focused one is white with black text. <see cref="DialogOverlay.Create"/> applies it while the PlayStation 5 theme is in use; what a dialog
/// says, which button it starts on (the safe one) and how the controller drives it are untouched.
/// </summary>
public static class Ps5DialogSkin
{
    public static readonly CornerRadius CardRadius = new(20);
    private static readonly TimeSpan Appear = TimeSpan.FromMilliseconds(200);

    /// <summary>True while the PlayStation 5 theme is the one on screen.</summary>
    public static bool IsActive => HeaderActions.CurrentStyle?.Invoke() == MenuStyleMode.PlayStation5;

    public static void Apply(Window window, Control card, AppSettings settings)
    {
        // dimmed page: black 60 % at least
        if (window.Background is not SolidColorBrush { Color.A: >= 153 })
            window.Background = new SolidColorBrush(Color.FromArgb(153, 0, 0, 0));

        if (card is Border border)
        {
            border.CornerRadius = CardRadius;
            border.Background = new SolidColorBrush(Color.FromArgb(244, 22, 27, 44));
            border.BorderBrush = new SolidColorBrush(Color.FromArgb(36, 255, 255, 255));
            border.BorderThickness = new Thickness(1);
            border.BoxShadow = new BoxShadows(new BoxShadow { Blur = 40, OffsetY = 12, Color = Color.FromArgb(150, 0, 0, 0) });
            border.ClipToBounds = true;
            if (!double.IsNaN(border.Width))
                border.Width = Math.Max(border.Width * 1.15, 470);            // larger text needs a little more room
        }

        Avalonia.Controls.Documents.TextElement.SetForeground(card, Brushes.White);
        window.FontFamily = new FontFamily(Ps5Tokens.FontFamilyName);

        // every button is a glass pill; the focused one (the controller focus class the dialogs already use) is white with black text.
        // Styles, not local values, so the focused look can win.
        var pill = new Style(x => x.OfType<Button>());
        pill.Setters.Add(new Setter(TemplatedControl.BackgroundProperty, new SolidColorBrush(Color.FromArgb(34, 255, 255, 255))));
        pill.Setters.Add(new Setter(TemplatedControl.ForegroundProperty, Brushes.White));
        pill.Setters.Add(new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(30)));
        pill.Setters.Add(new Setter(TemplatedControl.PaddingProperty, new Thickness(36, 8)));
        pill.Setters.Add(new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(0)));
        pill.Setters.Add(new Setter(Control.FocusAdornerProperty, null));                                  // the default square focus frame
        pill.Setters.Add(new Setter(TemplatedControl.FontSizeProperty, Ps5Tokens.BodySize - 2));
        pill.Setters.Add(new Setter(Layoutable.MinHeightProperty, 56.0));
        pill.Setters.Add(new Setter(Layoutable.MinWidthProperty, 150.0));
        pill.Setters.Add(new Setter(ContentControl.HorizontalContentAlignmentProperty, Avalonia.Layout.HorizontalAlignment.Center));
        window.Styles.Add(pill);
        var focused = new Style(x => x.OfType<Button>().Class("ctrl-focus"));
        focused.Setters.Add(new Setter(TemplatedControl.BackgroundProperty, Brushes.White));
        focused.Setters.Add(new Setter(TemplatedControl.ForegroundProperty, Brushes.Black));
        focused.Setters.Add(new Setter(TemplatedControl.BorderBrushProperty, Brushes.Transparent));
        focused.Setters.Add(new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(0)));      // no square frame around the pill
        focused.Setters.Add(new Setter(Visual.RenderTransformProperty, null));
        window.Styles.Add(focused);

        var motion = !settings.ReduceAnimation;
        // Done on the logical tree before the dialog is first laid out (not after it is shown), so the title is measured with its final size
        // and cannot be cut off by the first button.
        void Dress()
        {
            foreach (var button in Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(card).OfType<Button>())
                button.FocusAdorner = null;

            foreach (var text in Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(card).OfType<TextBlock>()
                         .Where(t => Avalonia.LogicalTree.LogicalExtensions.FindLogicalAncestorOfType<Button>(t) is null))
            {
                // readable from the couch: titles 30, everything else at least 22 (at the 1080p design size)
                var title = text.FontSize >= 17;
                text.FontSize = title ? Math.Max(text.FontSize, 30) : Math.Max(text.FontSize, 22);
                text.Foreground = Brushes.White;
                if (title)
                {
                    text.MinHeight = text.FontSize * 1.4;
                    text.Margin = new Thickness(text.Margin.Left, text.Margin.Top, text.Margin.Right, Math.Max(text.Margin.Bottom, 16));      // air between the title and the first button
                }
            }
        }

        Dress();
        card.RenderTransformOrigin = RelativePoint.Center;
        if (motion)
        {
            card.Opacity = 0;
            card.RenderTransform = Ps5Ui.Scale(0.94);
        }

        window.Opened += (_, _) =>
        {
            if (!motion)
                return;
            Dispatcher.UIThread.Post(() =>
            {
                card.Transitions = new Transitions
                {
                    new DoubleTransition { Property = Visual.OpacityProperty, Duration = Appear, Easing = new CubicEaseOut() },
                    new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = Appear, Easing = new CubicEaseOut() }
                };
                card.Opacity = 1;
                card.RenderTransform = Ps5Ui.Scale(1);
            }, DispatcherPriority.Render);
        };
    }
}
