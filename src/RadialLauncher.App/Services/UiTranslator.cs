using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using RadialLauncher.App.Resources;

namespace RadialLauncher.App.Services;

/// <summary>
/// Translates the English texts written directly in the XAML pages (tab headers, section titles, buttons, labels, tooltips,
/// watermarks) when a window opens, using the <c>UiText</c> resource files (nl / it / fa). Texts without a translation stay English.
/// </summary>
internal static class UiTranslator
{
    private static bool _installed;

    public static void Install()
    {
        if (_installed)
            return;
        _installed = true;
        Control.LoadedEvent.AddClassHandler<Window>((window, _) => Apply(window));
    }

    public static void Apply(Control root)
    {
        if (AppStrings.IsEnglishUi)
            return;

        Translate(root);
        foreach (var child in root.GetLogicalDescendants().OfType<Control>())
            Translate(child);
    }

    private static void Translate(Control c)
    {
        switch (c)
        {
            case TextBlock { Inlines.Count: 0 } tb when !string.IsNullOrEmpty(tb.Text):
                tb.Text = Pick(tb.Text);
                break;
            case TextBox tb when !string.IsNullOrEmpty(tb.Watermark):
                tb.Watermark = Pick(tb.Watermark);
                break;
        }

        if (c is HeaderedContentControl { Header: string header } headered)
            headered.Header = Pick(header);
        else if (c is ContentControl { Content: string content } cc)
            cc.Content = Pick(content);

        if (ToolTip.GetTip(c) is string tip && !string.IsNullOrEmpty(tip))
            ToolTip.SetTip(c, Pick(tip));
    }

    private static string Pick(string text) => AppStrings.Translate(text);
}
