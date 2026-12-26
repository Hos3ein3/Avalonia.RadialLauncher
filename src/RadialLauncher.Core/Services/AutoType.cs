using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.Core.Services;

/// <summary>Turns "{USER}{TAB}{PASS}{ENTER}" into keystrokes. Pure logic apart from the output, so it is unit-tested.</summary>
public static class AutoType
{
    public abstract record Step;
    public sealed record Text(string Value) : Step;
    public sealed record Key(string Name) : Step;
    public sealed record Delay(int Milliseconds) : Step;
    public sealed record User : Step;
    public sealed record Pass : Step;

    private static readonly Dictionary<string, string> Keys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["TAB"] = "Tab", ["ENTER"] = "Enter", ["SPACE"] = "Space", ["ESC"] = "Escape", ["DOWN"] = "Down", ["UP"] = "Up",
        ["LEFT"] = "Left", ["RIGHT"] = "Right", ["BACKSPACE"] = "Backspace", ["SHIFT+TAB"] = "Shift+Tab"
    };

    public static List<Step> Parse(string? sequence)
    {
        var steps = new List<Step>();
        var s = sequence ?? string.Empty;
        var literal = new System.Text.StringBuilder();
        void Flush()
        {
            if (literal.Length > 0) { steps.Add(new Text(literal.ToString())); literal.Clear(); }
        }

        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] == '{')
            {
                var end = s.IndexOf('}', i + 1);
                if (end > i)
                {
                    var token = s[(i + 1)..end].Trim();
                    if (token.Equals("USER", StringComparison.OrdinalIgnoreCase)) { Flush(); steps.Add(new User()); i = end; continue; }
                    if (token.Equals("PASS", StringComparison.OrdinalIgnoreCase)) { Flush(); steps.Add(new Pass()); i = end; continue; }
                    if (Keys.TryGetValue(token, out var key)) { Flush(); steps.Add(new Key(key)); i = end; continue; }
                    if (token.StartsWith("DELAY", StringComparison.OrdinalIgnoreCase) && int.TryParse(token[5..].Trim(), out var ms))
                    {
                        Flush();
                        steps.Add(new Delay(Math.Clamp(ms, 0, 10_000)));
                        i = end;
                        continue;
                    }
                }
            }

            literal.Append(s[i]);
        }

        Flush();
        return steps;
    }

    /// <summary>Types the sequence. The password only ever travels from memory to the keystrokes; nothing is logged.</summary>
    public static async Task RunAsync(ISyntheticInputService output, string username, string password, string? sequence, Func<int, Task>? delay = null, CancellationToken ct = default)
    {
        delay ??= ms => Task.Delay(ms);
        foreach (var step in Parse(sequence))
        {
            ct.ThrowIfCancellationRequested();
            switch (step)
            {
                case Text t: output.SendText(t.Value); break;
                case User: output.SendText(username); break;
                case Pass: output.SendText(password); break;
                case Key k: output.SendKeyTap(k.Name); break;
                case Delay d: await delay(d.Milliseconds); break;
            }

            await delay(70);       // a breath between steps so slow login forms keep up
        }
    }
}
