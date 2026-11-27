using System.Text;

namespace RadialLauncher.Infrastructure.Launching;

public static class ArgumentQuoter
{
    /// <summary>
    /// Splits a command-line argument string into individual argument tokens
    /// without invoking a shell. Supports single/double quotes and backslash-escaped quotes.
    /// </summary>
    public static IReadOnlyList<string> SplitArguments(string? rawArguments)
    {
        if (string.IsNullOrWhiteSpace(rawArguments))
            return Array.Empty<string>();

        var results = new List<string>();
        var current = new StringBuilder();
        var inDoubleQuotes = false;
        var inSingleQuotes = false;
        var hasToken = false;

        for (var i = 0; i < rawArguments.Length; i++)
        {
            var c = rawArguments[i];

            if (c == '\\' && i + 1 < rawArguments.Length && (rawArguments[i + 1] == '"' || rawArguments[i + 1] == '\\') && !inSingleQuotes)
            {
                current.Append(rawArguments[i + 1]);
                i++;
                hasToken = true;
                continue;
            }

            if (c == '"' && !inSingleQuotes)
            {
                inDoubleQuotes = !inDoubleQuotes;
                hasToken = true;
                continue;
            }

            if (c == '\'' && !inDoubleQuotes)
            {
                inSingleQuotes = !inSingleQuotes;
                hasToken = true;
                continue;
            }

            if (char.IsWhiteSpace(c) && !inDoubleQuotes && !inSingleQuotes)
            {
                if (hasToken)
                {
                    results.Add(current.ToString());
                    current.Clear();
                    hasToken = false;
                }
                continue;
            }

            current.Append(c);
            hasToken = true;
        }

        if (hasToken)
        {
            results.Add(current.ToString());
        }

        return results;
    }

    /// <summary>
    /// Quotes a single argument for Windows CreateProcess / ShellExecute argument strings.
    /// </summary>
    public static string QuoteWindowsArgument(string arg)
    {
        if (string.IsNullOrEmpty(arg))
            return "\"\"";

        if (!arg.Any(c => char.IsWhiteSpace(c) || c == '"'))
            return arg;

        var sb = new StringBuilder();
        sb.Append('"');
        var backslashes = 0;
        foreach (var c in arg)
        {
            if (c == '\\')
            {
                backslashes++;
            }
            else if (c == '"')
            {
                sb.Append('\\', (backslashes * 2) + 1);
                sb.Append('"');
                backslashes = 0;
            }
            else
            {
                if (backslashes > 0)
                {
                    sb.Append('\\', backslashes);
                    backslashes = 0;
                }
                sb.Append(c);
            }
        }

        if (backslashes > 0)
            sb.Append('\\', backslashes * 2);

        sb.Append('"');
        return sb.ToString();
    }
}
