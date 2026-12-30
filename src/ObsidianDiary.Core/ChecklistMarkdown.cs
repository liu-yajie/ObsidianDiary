using System.Text.RegularExpressions;

namespace ObsidianDiary.Core;

public readonly record struct ChecklistEditResult(
    string Text,
    int CaretIndex,
    bool Handled);

public sealed record ExtractedChecklistTasks(
    string RemainingMarkdown,
    IReadOnlyList<string> UncheckedTasks);

public static partial class ChecklistMarkdown
{
    public const char TaskSlot = '\u3000';
    public const char UncheckedMarker = '\u200B';
    public const char CheckedMarker = '\u200C';
    public const int TaskPrefixLength = 3;

    public static string ToEditorText(string markdown)
    {
        var normalized = Normalize(markdown);
        var lines = normalized.Split('\n');
        var inFence = false;
        var fenceCharacter = '\0';
        var fenceLength = 0;
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];
            if (TryReadFence(line.TrimStart(), out var nextCharacter, out var nextLength))
            {
                if (!inFence)
                {
                    inFence = true;
                    fenceCharacter = nextCharacter;
                    fenceLength = nextLength;
                }
                else if (nextCharacter == fenceCharacter && nextLength >= fenceLength)
                {
                    inFence = false;
                    fenceCharacter = '\0';
                    fenceLength = 0;
                }
                continue;
            }
            if (inFence)
            {
                continue;
            }

            var match = MarkdownTaskRegex().Match(line);
            if (!match.Success)
            {
                continue;
            }
            var marker = match.Groups["state"].Value is "x" or "X"
                ? CheckedMarker
                : UncheckedMarker;
            lines[index] = match.Groups["indent"].Value
                           + TaskSlot
                           + marker
                           + " "
                           + match.Groups["content"].Value;
        }
        return string.Join('\n', lines);
    }

    public static string ToMarkdownText(string editorText)
    {
        var normalized = Normalize(editorText);
        var lines = normalized.Split('\n');
        var inFence = false;
        var fenceCharacter = '\0';
        var fenceLength = 0;
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];
            if (TryReadFence(line.TrimStart(), out var nextCharacter, out var nextLength))
            {
                if (!inFence)
                {
                    inFence = true;
                    fenceCharacter = nextCharacter;
                    fenceLength = nextLength;
                }
                else if (nextCharacter == fenceCharacter && nextLength >= fenceLength)
                {
                    inFence = false;
                    fenceCharacter = '\0';
                    fenceLength = 0;
                }
                continue;
            }
            if (inFence)
            {
                continue;
            }

            var match = EditorTaskRegex().Match(line);
            if (!match.Success)
            {
                continue;
            }
            var state = match.Groups["state"].Value[0] == CheckedMarker ? "x" : " ";
            lines[index] = match.Groups["indent"].Value
                           + "- ["
                           + state
                           + "] "
                           + match.Groups["content"].Value;
        }
        return string.Join('\n', lines);
    }

    public static ExtractedChecklistTasks ExtractUncheckedTasks(string markdown)
    {
        var normalized = Normalize(markdown);
        var lines = normalized.Split('\n');
        var remaining = new List<string>(lines.Length);
        var tasks = new List<string>();
        var inFence = false;
        var fenceCharacter = '\0';
        var fenceLength = 0;
        foreach (var line in lines)
        {
            if (TryReadFence(line.TrimStart(), out var nextCharacter, out var nextLength))
            {
                if (!inFence)
                {
                    inFence = true;
                    fenceCharacter = nextCharacter;
                    fenceLength = nextLength;
                }
                else if (nextCharacter == fenceCharacter && nextLength >= fenceLength)
                {
                    inFence = false;
                    fenceCharacter = '\0';
                    fenceLength = 0;
                }
                remaining.Add(line);
                continue;
            }
            if (inFence)
            {
                remaining.Add(line);
                continue;
            }

            var match = MarkdownTaskRegex().Match(line);
            if (!match.Success || match.Groups["state"].Value != " ")
            {
                remaining.Add(line);
                continue;
            }
            tasks.Add("- [ ] " + match.Groups["content"].Value);
        }
        return new ExtractedChecklistTasks(
            string.Join('\n', remaining),
            tasks);
    }

    public static ChecklistEditResult ToggleTaskAtCaret(string text, int caretIndex)
    {
        text = Normalize(text);
        caretIndex = Math.Clamp(caretIndex, 0, text.Length);
        var line = FindLine(text, caretIndex);
        var lineText = text[line.Start..line.End];
        var indentLength = CountIndent(lineText);
        if (TryGetTaskPrefix(lineText, indentLength))
        {
            var markerIndex = line.Start + indentLength + 1;
            var marker = text[markerIndex] == CheckedMarker
                ? UncheckedMarker
                : CheckedMarker;
            return new ChecklistEditResult(
                text[..markerIndex] + marker + text[(markerIndex + 1)..],
                caretIndex,
                true);
        }

        var markdownMatch = MarkdownTaskRegex().Match(lineText);
        if (markdownMatch.Success)
        {
            var marker = markdownMatch.Groups["state"].Value is "x" or "X"
                ? CheckedMarker
                : UncheckedMarker;
            var replaced = markdownMatch.Groups["indent"].Value
                           + TaskSlot
                           + marker
                           + " "
                           + markdownMatch.Groups["content"].Value;
            var delta = replaced.Length - lineText.Length;
            return new ChecklistEditResult(
                text[..line.Start] + replaced + text[line.End..],
                Math.Clamp(caretIndex + delta, line.Start, line.Start + replaced.Length),
                true);
        }

        var insertAt = line.Start + indentLength;
        var prefix = TaskSlot.ToString() + UncheckedMarker + " ";
        var nextCaret = caretIndex < insertAt
            ? insertAt + prefix.Length
            : caretIndex + prefix.Length;
        return new ChecklistEditResult(
            text.Insert(insertAt, prefix),
            nextCaret,
            true);
    }

    public static ChecklistEditResult ContinueWithEnter(string text, int caretIndex)
    {
        text = Normalize(text);
        caretIndex = Math.Clamp(caretIndex, 0, text.Length);
        var line = FindLine(text, caretIndex);
        var lineText = text[line.Start..line.End];
        var indentLength = CountIndent(lineText);
        if (!TryGetTaskPrefix(lineText, indentLength) || caretIndex != line.End)
        {
            return new ChecklistEditResult(text, caretIndex, false);
        }

        var contentStart = line.Start + indentLength + TaskPrefixLength;
        var content = text[contentStart..line.End];
        if (string.IsNullOrWhiteSpace(content))
        {
            return new ChecklistEditResult(
                text[..line.Start] + lineText[..indentLength] + text[line.End..],
                line.Start + indentLength,
                true);
        }

        var insertion = "\n"
                        + lineText[..indentLength]
                        + TaskSlot
                        + UncheckedMarker
                        + " ";
        return new ChecklistEditResult(
            text.Insert(caretIndex, insertion),
            caretIndex + insertion.Length,
            true);
    }

    public static ChecklistEditResult RemovePrefixFromBackspace(
        string text,
        int caretIndex)
    {
        text = Normalize(text);
        caretIndex = Math.Clamp(caretIndex, 0, text.Length);
        var line = FindLine(text, caretIndex);
        var lineText = text[line.Start..line.End];
        var indentLength = CountIndent(lineText);
        var markerStart = line.Start + indentLength;
        if (!TryGetTaskPrefix(lineText, indentLength)
            || (caretIndex != markerStart + 2
                && caretIndex != markerStart + TaskPrefixLength))
        {
            return new ChecklistEditResult(text, caretIndex, false);
        }

        return new ChecklistEditResult(
            text.Remove(markerStart, TaskPrefixLength),
            markerStart,
            true);
    }

    public static ChecklistEditResult TryExpandShorthand(
        string text,
        int caretIndex,
        string insertedText)
    {
        text = Normalize(text);
        caretIndex = Math.Clamp(caretIndex, 0, text.Length);
        if (!string.Equals(insertedText, " ", StringComparison.Ordinal)
            || caretIndex < 2
            || text[(caretIndex - 2)..caretIndex] != "[]")
        {
            return new ChecklistEditResult(text, caretIndex, false);
        }

        var lineStart = text.LastIndexOf('\n', Math.Max(0, caretIndex - 1));
        lineStart = lineStart < 0 ? 0 : lineStart + 1;
        var triggerStart = caretIndex - 2;
        if (text[lineStart..triggerStart].Any(character => character is not (' ' or '\t')))
        {
            return new ChecklistEditResult(text, caretIndex, false);
        }

        var replacement = TaskSlot.ToString() + UncheckedMarker + " ";
        return new ChecklistEditResult(
            text[..triggerStart] + replacement + text[caretIndex..],
            triggerStart + replacement.Length,
            true);
    }

    public static ChecklistEditResult ToggleMarkerAt(string text, int markerIndex)
    {
        text = Normalize(text);
        if (markerIndex < 0
            || markerIndex >= text.Length
            || text[markerIndex] is not (UncheckedMarker or CheckedMarker))
        {
            return new ChecklistEditResult(text, Math.Clamp(markerIndex, 0, text.Length), false);
        }

        var marker = text[markerIndex] == CheckedMarker
            ? UncheckedMarker
            : CheckedMarker;
        return new ChecklistEditResult(
            text[..markerIndex] + marker + text[(markerIndex + 1)..],
            Math.Min(text.Length, markerIndex + 2),
            true);
    }

    public static bool IsChecked(string editorLine)
    {
        var indentLength = CountIndent(editorLine);
        return TryGetTaskPrefix(editorLine, indentLength)
               && editorLine[indentLength + 1] == CheckedMarker;
    }

    private static string Normalize(string text) =>
        (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');

    private static (int Start, int End) FindLine(string text, int caretIndex)
    {
        var start = caretIndex == 0
            ? 0
            : text.LastIndexOf('\n', caretIndex - 1) + 1;
        var lineFeed = text.IndexOf('\n', caretIndex);
        return (start, lineFeed < 0 ? text.Length : lineFeed);
    }

    private static int CountIndent(string line)
    {
        var length = 0;
        while (length < line.Length && line[length] is ' ' or '\t')
        {
            length++;
        }
        return length;
    }

    private static bool TryGetTaskPrefix(string line, int indentLength) =>
        indentLength + TaskPrefixLength <= line.Length
        && line[indentLength] == TaskSlot
        && line[indentLength + 1] is UncheckedMarker or CheckedMarker
        && line[indentLength + 2] == ' ';

    private static bool TryReadFence(string trimmed, out char character, out int length)
    {
        character = '\0';
        length = 0;
        if (!trimmed.StartsWith("```", StringComparison.Ordinal)
            && !trimmed.StartsWith("~~~", StringComparison.Ordinal))
        {
            return false;
        }
        character = trimmed[0];
        while (length < trimmed.Length && trimmed[length] == character)
        {
            length++;
        }
        return true;
    }

    [GeneratedRegex("^(?<indent>[ \\t]*)- \\[(?<state>[ xX])\\] (?<content>.*)$")]
    private static partial Regex MarkdownTaskRegex();

    [GeneratedRegex("^(?<indent>[ \\t]*)\\u3000(?<state>[\\u200B\\u200C]) (?<content>.*)$")]
    private static partial Regex EditorTaskRegex();
}
