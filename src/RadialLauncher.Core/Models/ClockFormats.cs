using System.Globalization;

namespace RadialLauncher.Core.Models;

/// <summary>How the date and time badge in the menus is written (Menu editor → Built-in categories → Date &amp; time).</summary>
public enum ClockFormat
{
    /// <summary>Saturday, 26 December of 2026  •  14:05:09 (the original look)</summary>
    Full = 0,
    /// <summary>Sat 26 Dec  14:05</summary>
    DateAndTimeShort,
    /// <summary>Sat 26 Dec  2:05 PM</summary>
    DateAndTimeShort12,
    /// <summary>14:05</summary>
    Time24,
    /// <summary>14:05:09</summary>
    Time24Seconds,
    /// <summary>2:05 PM</summary>
    Time12,
    /// <summary>Saturday, 26 December 2026</summary>
    DateOnly,
    /// <summary>2026-12-26  14:05</summary>
    Iso
}

public sealed record ClockFormatItem(ClockFormat Value, string Label);

public static class ClockFormats
{
    public static IReadOnlyList<ClockFormatItem> All { get; } = new List<ClockFormatItem>
    {
        new(ClockFormat.Full, "Full date and time with seconds"),
        new(ClockFormat.DateAndTimeShort, "Short date and time (24 h)"),
        new(ClockFormat.DateAndTimeShort12, "Short date and time (12 h)"),
        new(ClockFormat.Time24, "Time only (24 h)"),
        new(ClockFormat.Time24Seconds, "Time only with seconds (24 h)"),
        new(ClockFormat.Time12, "Time only (12 h)"),
        new(ClockFormat.DateOnly, "Date only"),
        new(ClockFormat.Iso, "Numeric date and time (2026-12-26  14:05)"),
    };

    public static ClockFormatItem Item(ClockFormat f) => All.FirstOrDefault(i => i.Value == f) ?? All[0];

    /// <param name="compact">Small badges use the short form of the original look.</param>
    public static string Format(DateTime now, ClockFormat format, bool compact = false, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        return format switch
        {
            ClockFormat.DateAndTimeShort => now.ToString("ddd d MMM  HH:mm", culture),
            ClockFormat.DateAndTimeShort12 => now.ToString("ddd d MMM  h:mm tt", culture),
            ClockFormat.Time24 => now.ToString("HH:mm", culture),
            ClockFormat.Time24Seconds => now.ToString("HH:mm:ss", culture),
            ClockFormat.Time12 => now.ToString("h:mm tt", culture),
            ClockFormat.DateOnly => now.ToString("dddd, d MMMM yyyy", culture),
            ClockFormat.Iso => now.ToString("yyyy-MM-dd  HH:mm", culture),
            _ => compact ? now.ToString("ddd d MMM  HH:mm", culture) : now.ToString("dddd, d MMMM 'of' yyyy  •  HH:mm:ss", culture)
        };
    }
}
