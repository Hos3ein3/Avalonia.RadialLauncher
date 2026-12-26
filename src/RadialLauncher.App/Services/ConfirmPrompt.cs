using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RadialLauncher.App.Resources;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

/// <summary>
/// A yes / cancel question (End task, shut down, restart …). It always starts on the safe button (Cancel) and works with the keyboard
/// (arrows, Enter, Space, Esc), the mouse and the controller (D-pad, A, B) because it is built on <see cref="DialogOverlay"/>.
/// </summary>
public static class ConfirmPrompt
{
    public static Task<bool> ShowAsync(AppSettings settings, ICapabilityService? capabilities, string title, string text, string yesLabel) =>
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var tcs = new TaskCompletionSource<bool>();
            var window = Build(settings, capabilities, title, text, yesLabel, tcs);
            window.Show();
            WindowFocusHelper.BringToFront(window, FindCancel(window));
            return await tcs.Task;
        });

    /// <summary>Builds the prompt (not shown yet); the result is delivered through <paramref name="result"/>. Exposed for tests.</summary>
    public static Window Build(AppSettings settings, ICapabilityService? capabilities, string title, string text, string yesLabel, TaskCompletionSource<bool> result)
    {
        Window dialog = null!;
        var yes = new Button { Content = yesLabel, MinWidth = 120, MinHeight = 46, Name = "ConfirmYes" };
        var no = new Button { Content = AppStrings.Cancel, MinWidth = 120, MinHeight = 46, Name = "ConfirmNo", Tag = "default-focus" };     // starts on the safe button
        yes.Click += (_, _) => { result.TrySetResult(true); dialog.Close(); };
        no.Click += (_, _) => { result.TrySetResult(false); dialog.Close(); };
        var card = new Border
        {
            Width = 420,
            Padding = new Thickness(24),
            CornerRadius = new CornerRadius(14),
            Background = DialogOverlay.CardSurfaceBrush(settings),
            BorderThickness = new Thickness(1.5),
            Child = new StackPanel
            {
                Spacing = 14,
                Children =
                {
                    new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = 0.85 },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Right, Children = { no, yes } }
                }
            }
        };
        card.Bind(Border.BorderBrushProperty, card.GetResourceObservable("ThemeBorderBrush"));
        dialog = DialogOverlay.Create(title, card, settings, capabilities);
        dialog.Closed += (_, _) => result.TrySetResult(false);
        return dialog;
    }

    private static Button? FindCancel(Window w) =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<Button>().FirstOrDefault(b => b.Name == "ConfirmNo");
}
