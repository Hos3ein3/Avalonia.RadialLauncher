using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;

namespace RadialLauncher.App.Helpers;

/// <summary>
/// Lightweight Markdown-to-Avalonia renderer for setup guides.
/// Supports headings (#/##/###), fenced code blocks (```), bullet/numbered lists,
/// horizontal rules (---), bold (**text**), and inline code (`code`).
/// </summary>
public static partial class MarkdownRenderer
{
    public static Control Render(string markdown)
    {
        var panel = new StackPanel { Spacing = 8 };
        if (string.IsNullOrWhiteSpace(markdown))
            return panel;

        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var inCodeBlock = false;
        var codeLines = new List<string>();

        foreach (var rawLine in lines)
        {
            var line = rawLine.TrimEnd();

            if (line.TrimStart().StartsWith("```"))
            {
                if (!inCodeBlock)
                {
                    inCodeBlock = true;
                    codeLines.Clear();
                }
                else
                {
                    inCodeBlock = false;
                    panel.Children.Add(CreateCodeBlock(string.Join(Environment.NewLine, codeLines)));
                    codeLines.Clear();
                }
                continue;
            }

            if (inCodeBlock)
            {
                codeLines.Add(rawLine);
                continue;
            }

            if (string.IsNullOrWhiteSpace(line))
                continue;

            if (line.Trim() is "---" or "***" or "___")
            {
                panel.Children.Add(new Border
                {
                    Height = 1,
                    Margin = new Thickness(0, 6),
                    Opacity = 0.25,
                    Background = Brushes.Gray
                });
                continue;
            }

            if (line.StartsWith("### "))
            {
                panel.Children.Add(CreateHeading(line[4..].Trim(), 15, FontWeight.SemiBold, new Thickness(0, 8, 0, 2)));
                continue;
            }

            if (line.StartsWith("## "))
            {
                panel.Children.Add(CreateHeading(line[3..].Trim(), 18, FontWeight.Bold, new Thickness(0, 12, 0, 2)));
                continue;
            }

            if (line.StartsWith("# "))
            {
                panel.Children.Add(CreateHeading(line[2..].Trim(), 22, FontWeight.Bold, new Thickness(0, 4, 0, 4)));
                continue;
            }

            if (line.StartsWith("> "))
            {
                var quoteText = CreateFormattedText(line[2..].Trim(), 13.5);
                panel.Children.Add(new Border
                {
                    BorderThickness = new Thickness(3, 0, 0, 0),
                    BorderBrush = new SolidColorBrush(Color.Parse("#38BDF8")),
                    Padding = new Thickness(12, 6),
                    Background = new SolidColorBrush(Color.FromArgb(24, 56, 189, 248)),
                    CornerRadius = new CornerRadius(0, 6, 6, 0),
                    Child = quoteText
                });
                continue;
            }

            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("- ") || trimmed.StartsWith("* "))
            {
                var row = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("Auto,*"),
                    ColumnSpacing = 8,
                    Margin = new Thickness(8, 0, 0, 0)
                };
                var bullet = new TextBlock { Text = "•", FontSize = 14, FontWeight = FontWeight.Bold, Opacity = 0.85 };
                var content = CreateFormattedText(trimmed[2..].Trim(), 13.5);
                Grid.SetColumn(bullet, 0);
                Grid.SetColumn(content, 1);
                row.Children.Add(bullet);
                row.Children.Add(content);
                panel.Children.Add(row);
                continue;
            }

            var numberedMatch = NumberedListRegex().Match(trimmed);
            if (numberedMatch.Success)
            {
                var row = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("Auto,*"),
                    ColumnSpacing = 8,
                    Margin = new Thickness(8, 0, 0, 0)
                };
                var num = new TextBlock
                {
                    Text = numberedMatch.Groups[1].Value + ".",
                    FontSize = 13.5,
                    FontWeight = FontWeight.SemiBold,
                    Opacity = 0.85
                };
                var content = CreateFormattedText(numberedMatch.Groups[2].Value.Trim(), 13.5);
                Grid.SetColumn(num, 0);
                Grid.SetColumn(content, 1);
                row.Children.Add(num);
                row.Children.Add(content);
                panel.Children.Add(row);
                continue;
            }

            panel.Children.Add(CreateFormattedText(line, 13.5));
        }

        if (inCodeBlock && codeLines.Count > 0)
            panel.Children.Add(CreateCodeBlock(string.Join(Environment.NewLine, codeLines)));

        return panel;
    }

    private static Control CreateHeading(string text, double fontSize, FontWeight weight, Thickness margin)
    {
        var tb = CreateFormattedText(text, fontSize);
        tb.FontWeight = weight;
        tb.Margin = margin;
        return tb;
    }

    private static Control CreateCodeBlock(string code)
    {
        return new Border
        {
            Padding = new Thickness(12, 10),
            Margin = new Thickness(0, 2, 0, 4),
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromArgb(40, 0, 0, 0)),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(55, 148, 163, 184)),
            Child = new SelectableTextBlock
            {
                Text = code,
                FontFamily = new FontFamily("Consolas, Menlo, Monaco, monospace"),
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap
            }
        };
    }

    private static SelectableTextBlock CreateFormattedText(string text, double fontSize)
    {
        var tb = new SelectableTextBlock
        {
            FontSize = fontSize,
            LineHeight = fontSize * 1.48,
            TextWrapping = TextWrapping.Wrap
        };
        var inlines = tb.Inlines ??= new InlineCollection();

        var lastIdx = 0;
        foreach (Match m in InlineTokenRegex().Matches(text))
        {
            if (m.Index > lastIdx)
                inlines.Add(new Run(text[lastIdx..m.Index]));

            if (m.Groups[1].Success) // **bold**
            {
                inlines.Add(new Run(m.Groups[1].Value) { FontWeight = FontWeight.Bold });
            }
            else if (m.Groups[2].Success) // `code`
            {
                inlines.Add(new Run(m.Groups[2].Value)
                {
                    FontFamily = new FontFamily("Consolas, Menlo, Monaco, monospace"),
                    FontWeight = FontWeight.Medium
                });
            }

            lastIdx = m.Index + m.Length;
        }

        if (lastIdx < text.Length)
            inlines.Add(new Run(text[lastIdx..]));

        return tb;
    }

    [GeneratedRegex(@"^(\d+)\.\s+(.*)$")]
    private static partial Regex NumberedListRegex();

    [GeneratedRegex(@"\*\*([^*]+)\*\*|`([^`]+)`")]
    private static partial Regex InlineTokenRegex();
}
