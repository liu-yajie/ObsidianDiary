using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ObsidianDiary.Core;

public sealed record DiaryMetadata(string? Title, int? Rating)
{
    public static DiaryMetadata Empty { get; } = new(null, null);

    public bool HasUserMetadata => Title is not null || Rating is not null;
}

public static partial class DiaryMetadataMarkdown
{
    public const int MinimumRating = 1;
    public const int MaximumRating = 10;

    public static DiaryMetadata Read(string content)
    {
        var frontmatter = FindFrontmatter(content ?? string.Empty);
        if (frontmatter is null)
        {
            return DiaryMetadata.Empty;
        }

        string? title = null;
        int? rating = null;
        foreach (var line in frontmatter.Value.Lines.Skip(1).Take(frontmatter.Value.ClosingIndex - 1))
        {
            if (!TryReadTopLevelProperty(line.Text, out var key, out var rawValue))
            {
                continue;
            }

            if (key == "title" && title is null)
            {
                title = ParseTitle(rawValue);
            }
            else if (key == "rating" && rating is null)
            {
                rating = ParseRating(rawValue);
            }
        }

        return new DiaryMetadata(title, rating);
    }

    public static string SetTitle(string content, DateOnly date, string? title)
    {
        content ??= string.Empty;
        title = NormalizeTitle(title);
        if (title is not null && title.IndexOfAny(['\r', '\n', '\0']) >= 0)
        {
            throw new ArgumentException("日记名只能包含一行文字。", nameof(title));
        }

        return UpdateProperty(content, date, "title", title);
    }

    public static string SetRating(string content, DateOnly date, int? rating)
    {
        content ??= string.Empty;
        if (rating is < MinimumRating or > MaximumRating)
        {
            throw new ArgumentOutOfRangeException(
                nameof(rating),
                $"评分必须是 {MinimumRating}～{MaximumRating} 的整数。");
        }

        return UpdateProperty(content, date, "rating", rating?.ToString(CultureInfo.InvariantCulture));
    }

    private static string UpdateProperty(
        string content,
        DateOnly date,
        string property,
        string? value)
    {
        var frontmatter = FindFrontmatter(content);
        var newLine = TextFileCodec.DetectNewLine(content);
        var dateLine = $"date: {date:yyyy-MM-dd}";
        if (frontmatter is null)
        {
            var lines = new List<string> { dateLine };
            if (property == "title" && value is not null)
            {
                lines.Add($"title: {FormatTitle(value)}");
            }
            else if (property == "rating" && value is not null)
            {
                lines.Add($"rating: {value}");
            }

            var header = string.Join(newLine, lines);
            return $"---{newLine}{header}{newLine}---{newLine}{content}";
        }

        var source = frontmatter.Value;
        var body = source.Lines
            .Skip(1)
            .Take(source.ClosingIndex - 1)
            .Select(line => new MutableLine(line.Text, line.Ending))
            .ToList();
        var dateIndex = FindProperty(body, "date", allowDuplicate: false);
        if (dateIndex < 0)
        {
            body.Insert(0, new MutableLine(dateLine, newLine));
        }
        else
        {
            body[dateIndex] = body[dateIndex] with { Text = dateLine };
        }

        var propertyIndex = FindProperty(body, property, allowDuplicate: false);
        if (propertyIndex >= 0)
        {
            EnsureSingleLineProperty(body, propertyIndex, property);
            if (value is null)
            {
                body.RemoveAt(propertyIndex);
            }
            else
            {
                body[propertyIndex] = body[propertyIndex] with
                {
                    Text = $"{property}: {(property == "title" ? FormatTitle(value) : value)}"
                };
            }
        }
        else if (value is not null)
        {
            var titleIndex = FindProperty(body, "title", allowDuplicate: false);
            var insertAfter = property == "rating" && titleIndex >= 0
                ? titleIndex
                : FindProperty(body, "date", allowDuplicate: false);
            body.Insert(
                insertAfter + 1,
                new MutableLine(
                    $"{property}: {(property == "title" ? FormatTitle(value) : value)}",
                    newLine));
        }

        var builder = new StringBuilder(content.Length + 32);
        foreach (var line in source.Lines.Take(source.ClosingIndex))
        {
            if (line.Index == 0)
            {
                builder.Append(line.Raw);
            }
        }
        foreach (var line in body)
        {
            builder.Append(line.Text);
            builder.Append(line.Ending);
        }
        builder.Append(source.Lines[source.ClosingIndex].Raw);
        if (source.ClosingIndex + 1 < source.Lines.Count)
        {
            builder.Append(content[source.Lines[source.ClosingIndex].End..]);
        }
        return builder.ToString();
    }

    private static string? NormalizeTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }
        return title.Trim();
    }

    private static int FindProperty(
        IReadOnlyList<MutableLine> lines,
        string property,
        bool allowDuplicate)
    {
        var found = -1;
        for (var index = 0; index < lines.Count; index++)
        {
            if (!TryReadTopLevelProperty(lines[index].Text, out var key, out _)
                || !string.Equals(key, property, StringComparison.Ordinal))
            {
                continue;
            }
            if (found >= 0 && !allowDuplicate)
            {
                throw new InvalidOperationException($"Frontmatter 中的 {property} 属性重复，无法安全保存。");
            }
            found = index;
        }
        return found;
    }

    private static void EnsureSingleLineProperty(
        IReadOnlyList<MutableLine> lines,
        int index,
        string property)
    {
        TryReadTopLevelProperty(lines[index].Text, out _, out var rawValue);
        var value = rawValue.TrimStart();
        if (value.StartsWith('|') || value.StartsWith('>'))
        {
            throw new InvalidOperationException($"暂不支持编辑多行 {property} 属性。");
        }
        for (var next = index + 1; next < lines.Count; next++)
        {
            var text = lines[next].Text;
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }
            if (char.IsWhiteSpace(text[0]))
            {
                throw new InvalidOperationException($"暂不支持编辑多行 {property} 属性。");
            }
            break;
        }
    }

    private static string? ParseTitle(string rawValue)
    {
        var value = rawValue.Trim();
        if (value.Length == 0 || value is "~" || value.Equals("null", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (value[0] == '"')
        {
            var end = FindClosingDoubleQuote(value);
            if (end > 0)
            {
                try
                {
                    var quoted = value[..(end + 1)];
                    var parsed = JsonSerializer.Deserialize<string>(quoted);
                    return NormalizeTitle(parsed);
                }
                catch (JsonException)
                {
                    return null;
                }
            }
        }
        else if (value[0] == '\'')
        {
            var end = FindClosingSingleQuote(value);
            if (end > 0)
            {
                return NormalizeTitle(value[1..end].Replace("''", "'", StringComparison.Ordinal));
            }
        }
        else
        {
            for (var index = 1; index < value.Length; index++)
            {
                if (value[index] == '#' && char.IsWhiteSpace(value[index - 1]))
                {
                    value = value[..index].TrimEnd();
                    break;
                }
            }
            return NormalizeTitle(value);
        }
        return null;
    }

    private static int FindClosingDoubleQuote(string value)
    {
        var escaped = false;
        for (var index = 1; index < value.Length; index++)
        {
            if (escaped)
            {
                escaped = false;
            }
            else if (value[index] == '\\')
            {
                escaped = true;
            }
            else if (value[index] == '"')
            {
                return index;
            }
        }
        return -1;
    }

    private static int FindClosingSingleQuote(string value)
    {
        for (var index = 1; index < value.Length; index++)
        {
            if (value[index] != '\'')
            {
                continue;
            }
            if (index + 1 < value.Length && value[index + 1] == '\'')
            {
                index++;
                continue;
            }
            return index;
        }
        return -1;
    }

    private static int? ParseRating(string rawValue)
    {
        var value = rawValue.Trim();
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var rating)
               && rating is >= MinimumRating and <= MaximumRating
            ? rating
            : null;
    }

    private static string FormatTitle(string title)
    {
        if (IsPlainTitle(title))
        {
            return title;
        }

        var builder = new StringBuilder(title.Length + 2);
        builder.Append('"');
        foreach (var character in title)
        {
            switch (character)
            {
                case '\\': builder.Append("\\\\"); break;
                case '"': builder.Append("\\\""); break;
                case '\t': builder.Append("\\t"); break;
                case '\r': builder.Append("\\r"); break;
                case '\n': builder.Append("\\n"); break;
                default:
                    if (char.IsControl(character))
                    {
                        builder.Append("\\u");
                        builder.Append(((int)character).ToString("X4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        builder.Append(character);
                    }
                    break;
            }
        }
        builder.Append('"');
        return builder.ToString();
    }

    private static bool IsPlainTitle(string title)
    {
        if (title.Length == 0
            || char.IsWhiteSpace(title[0])
            || char.IsWhiteSpace(title[^1])
            || title.EndsWith(':')
            || title.Contains(": ", StringComparison.Ordinal)
            || title.Contains(" #", StringComparison.Ordinal)
            || title.IndexOfAny(['\r', '\n', '\t', '\\', '"', '\'', '#', '[', ']', '{', '}', ',']) >= 0
            || "-?:!&*|>%@`".Contains(title[0]))
        {
            return false;
        }

        return !title.Equals("true", StringComparison.OrdinalIgnoreCase)
               && !title.Equals("false", StringComparison.OrdinalIgnoreCase)
               && !title.Equals("null", StringComparison.OrdinalIgnoreCase)
               && !double.TryParse(title, NumberStyles.Float, CultureInfo.InvariantCulture, out _)
               && !IsoDateRegex().IsMatch(title);
    }

    private static bool TryReadTopLevelProperty(
        string line,
        out string key,
        out string value)
    {
        var match = PropertyRegex().Match(line);
        if (!match.Success)
        {
            key = string.Empty;
            value = string.Empty;
            return false;
        }
        key = match.Groups["key"].Value;
        value = match.Groups["value"].Value;
        return true;
    }

    private static Frontmatter? FindFrontmatter(string content)
    {
        var lines = EnumerateLines(content).ToList();
        if (lines.Count == 0 || !string.Equals(lines[0].Text.Trim(), "---", StringComparison.Ordinal))
        {
            return null;
        }
        for (var index = 1; index < lines.Count; index++)
        {
            if (lines[index].Text.Trim() is "---" or "...")
            {
                return new Frontmatter(lines, index);
            }
        }
        return null;
    }

    private static IEnumerable<SourceLine> EnumerateLines(string content)
    {
        var start = 0;
        var index = 0;
        while (start < content.Length)
        {
            var lineFeed = content.IndexOf('\n', start);
            var end = lineFeed < 0 ? content.Length : lineFeed + 1;
            var textEnd = lineFeed < 0
                ? content.Length
                : lineFeed > start && content[lineFeed - 1] == '\r'
                    ? lineFeed - 1
                    : lineFeed;
            yield return new SourceLine(
                index++,
                content[start..textEnd],
                content[textEnd..end],
                content[start..end],
                end);
            if (lineFeed < 0)
            {
                yield break;
            }
            start = end;
        }
    }

    [GeneratedRegex(@"^(?<key>[A-Za-z_][A-Za-z0-9_-]*):[ \t]*(?<value>.*)$")]
    private static partial Regex PropertyRegex();

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$")]
    private static partial Regex IsoDateRegex();

    private readonly record struct SourceLine(
        int Index,
        string Text,
        string Ending,
        string Raw,
        int End);

    private readonly record struct MutableLine(string Text, string Ending);

    private readonly record struct Frontmatter(IReadOnlyList<SourceLine> Lines, int ClosingIndex);
}
