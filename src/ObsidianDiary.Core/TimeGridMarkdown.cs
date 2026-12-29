using System.Globalization;
using System.Text.RegularExpressions;

namespace ObsidianDiary.Core;

public sealed record TimeGridEntry(
    string Marker,
    int StartMinutes,
    string Category,
    string Content,
    string Raw)
{
    public bool IsStructured => StartMinutes >= 0 && Category.Length > 0;
    public string StartLabel => TimeGridMarkdown.FormatTime(StartMinutes);
    public string EndLabel => TimeGridMarkdown.FormatTime(StartMinutes + 30);
    public string TimeRangeLabel => StartLabel + "–" + EndLabel;
}

public static partial class TimeGridMarkdown
{
    public const int FirstSlotStart = 0;
    public const int LastSlotStart = 23 * 60 + 30;

    public static int GetHalfHourStart(DateTime value) =>
        (value.Hour * 60 + value.Minute) / 30 * 30;

    public static int FindNearestAvailableStart(
        DateTime preferredTime,
        IEnumerable<int> occupiedStarts)
    {
        var occupied = occupiedStarts.ToHashSet();
        var start = Math.Min(GetHalfHourStart(preferredTime), LastSlotStart);
        while (start >= FirstSlotStart && occupied.Contains(start))
        {
            start -= 30;
        }
        return start >= FirstSlotStart ? start : -1;
    }

    public static string FormatTime(int minutes) => minutes == 24 * 60
        ? "24:00"
        : $"{minutes / 60:00}:{minutes % 60:00}";

    public static IReadOnlyList<TimeGridEntry> Parse(string body)
    {
        var normalized = (body ?? string.Empty)
            .Replace("\r\n", "\n")
            .Replace('\r', '\n');
        if (normalized.Length == 0)
        {
            return [];
        }

        var entries = new List<TimeGridEntry>();
        foreach (var line in normalized.Trim('\n').Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var match = EntryLineRegex().Match(line);
            if (!match.Success
                || !TryParseMinutes(match.Groups["start"].Value, out var start)
                || !TryParseMinutes(match.Groups["end"].Value, out var end)
                || start is < FirstSlotStart or > LastSlotStart
                || start % 30 != 0
                || end != start + 30
                || !TimeGridPalette.IsMarker(match.Groups["marker"].Value))
            {
                entries.Add(new TimeGridEntry(string.Empty, -1, string.Empty, string.Empty, line));
                continue;
            }

            var rest = match.Groups["rest"].Value.Trim();
            var separator = rest.IndexOf('｜');
            var category = (separator >= 0 ? rest[..separator] : rest).Trim();
            var content = separator >= 0 ? rest[(separator + 1)..].Trim() : string.Empty;
            if (category.Length == 0)
            {
                entries.Add(new TimeGridEntry(string.Empty, -1, string.Empty, string.Empty, line));
                continue;
            }

            entries.Add(new TimeGridEntry(
                match.Groups["marker"].Value,
                start,
                category,
                content,
                line));
        }
        return entries;
    }

    public static string Serialize(IEnumerable<TimeGridEntry> entries)
    {
        var list = entries.ToList();
        var structured = list
            .Where(entry => entry.IsStructured)
            .OrderBy(entry => entry.StartMinutes)
            .Select(SerializeEntry);
        var preserved = list
            .Where(entry => !entry.IsStructured)
            .Select(entry => entry.Raw)
            .Where(line => line.Length > 0);
        return string.Join("\n", structured.Concat(preserved));
    }

    public static string SerializeEntry(TimeGridEntry entry)
    {
        if (!entry.IsStructured)
        {
            return entry.Raw;
        }

        var line = "- " + entry.Marker + " " + FormatTime(entry.StartMinutes)
            + "–" + FormatTime(entry.StartMinutes + 30)
            + "　" + entry.Category.Trim();
        var content = entry.Content.Trim();
        return content.Length == 0 ? line : line + "｜" + content;
    }

    private static bool TryParseMinutes(string value, out int minutes)
    {
        if (value == "24:00")
        {
            minutes = 24 * 60;
            return true;
        }

        if (TimeOnly.TryParseExact(
                value,
                "HH:mm",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var time))
        {
            minutes = time.Hour * 60 + time.Minute;
            return true;
        }

        minutes = -1;
        return false;
    }

    [GeneratedRegex(
        @"^\-\s+(?<marker>\S+)[ \t]+(?<start>(?:[01]\d|2[0-3]):(?:00|30))–(?<end>(?:(?:[01]\d|2[0-3]):(?:00|30)|24:00))(?:[ \t\u3000]+)(?<rest>.+?)\s*$",
        RegexOptions.CultureInvariant)]
    private static partial Regex EntryLineRegex();
}
