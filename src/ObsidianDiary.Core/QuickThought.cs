using System.Text.RegularExpressions;

namespace ObsidianDiary.Core;

public sealed record QuickThoughtEntry(
    string Time,
    string Text,
    string Raw)
{
    public bool IsStructured => Time.Length > 0;
}

public static partial class QuickThoughtMarkdown
{
    public static IReadOnlyList<QuickThoughtEntry> Parse(string body)
    {
        var normalized = (body ?? string.Empty)
            .Replace("\r\n", "\n")
            .Replace('\r', '\n');
        if (normalized.Length == 0)
        {
            return [];
        }

        var lines = normalized.Trim('\n').Split('\n');
        var entries = new List<QuickThoughtEntry>();
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];
            if (line.Length == 0)
            {
                continue;
            }
            var match = StructuredLineRegex().Match(line);
            if (!match.Success)
            {
                entries.Add(new QuickThoughtEntry(string.Empty, line, line));
                continue;
            }

            var continuation = new List<string>();
            while (index + 1 < lines.Length
                   && lines[index + 1].StartsWith("  ", StringComparison.Ordinal)
                   && !StructuredLineRegex().IsMatch(lines[index + 1]))
            {
                index++;
                continuation.Add(lines[index][2..]);
            }

            var text = match.Groups["text"].Value;
            if (continuation.Count > 0)
            {
                text += "\n" + string.Join("\n", continuation);
            }
            entries.Add(new QuickThoughtEntry(
                match.Groups["time"].Value,
                text,
                line));
        }
        return entries;
    }

    public static string Serialize(IEnumerable<QuickThoughtEntry> entries) =>
        string.Join(
            "\n",
            entries
                .Select(entry => entry.IsStructured
                    ? SerializeStructured(entry)
                    : entry.Text)
                .SelectMany(value => value.Split('\n')));

    public static string SerializeStructured(QuickThoughtEntry entry)
    {
        var lines = entry.Text
            .Replace("\r\n", "\n")
            .Replace('\r', '\n')
            .Split('\n');
        var result = new List<string>
        {
            "- " + entry.Time + " " + lines[0]
        };
        result.AddRange(lines.Skip(1).Select(line => "  " + line));
        return string.Join("\n", result);
    }

    [GeneratedRegex(
        @"^\-\s+(?<time>(?:[01]\d|2[0-3]):[0-5]\d)\s+(?<text>.*)$",
        RegexOptions.CultureInvariant)]
    private static partial Regex StructuredLineRegex();
}
