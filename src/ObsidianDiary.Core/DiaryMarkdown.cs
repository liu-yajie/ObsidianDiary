using System.Text.RegularExpressions;

namespace ObsidianDiary.Core;

public sealed record SectionIdentity(
    bool IsPreamble,
    int Order,
    int Level,
    string Title,
    int Occurrence);

public sealed record DiarySection(
    bool IsPreamble,
    int Order,
    int Level,
    string Title,
    int Occurrence,
    int HeadingStart,
    int HeadingEnd,
    int BodyStart,
    int BodyEnd,
    string Body)
{
    public SectionIdentity Identity =>
        new(IsPreamble, Order, Level, Title, Occurrence);

    public bool IsQuickThoughts { get; init; }
    public bool IsTimeGrid { get; init; }
}

public sealed partial class DiaryMarkdown
{
    private readonly List<DiarySection> _sections;

    private DiaryMarkdown(
        string content,
        int frontmatterEnd,
        IReadOnlyList<DiarySection> sections,
        bool hasContent,
        DiaryModuleNames moduleNames)
    {
        Content = content;
        FrontmatterEnd = frontmatterEnd;
        _sections = sections.ToList();
        NewLine = TextFileCodec.DetectNewLine(content);
        HasContent = hasContent;
        ModuleNames = moduleNames;
    }

    public string Content { get; }
    public int FrontmatterEnd { get; }
    public string NewLine { get; }
    public bool HasContent { get; }
    public DiaryModuleNames ModuleNames { get; }
    public IReadOnlyList<DiarySection> Sections => _sections;

    public static DiaryMarkdown Parse(
        string content,
        DiaryModuleNames? moduleNames = null)
    {
        content ??= string.Empty;
        moduleNames ??= DiaryModuleNames.Default;
        var lines = EnumerateLines(content).ToList();
        var frontmatterEnd = DetectFrontmatterEnd(lines);

        var headingRows = new List<HeadingRow>();
        var inFence = false;
        char fenceCharacter = '\0';
        var fenceLength = 0;

        foreach (var line in lines.Where(line => line.Start >= frontmatterEnd))
        {
            var trimmedStart = line.Text.TrimStart();
            if (TryReadFence(trimmedStart, out var nextFenceCharacter, out var nextFenceLength))
            {
                if (!inFence)
                {
                    inFence = true;
                    fenceCharacter = nextFenceCharacter;
                    fenceLength = nextFenceLength;
                }
                else if (nextFenceCharacter == fenceCharacter
                         && nextFenceLength >= fenceLength)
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

            var match = AtxHeadingRegex().Match(line.Text);
            if (!match.Success)
            {
                continue;
            }

            var title = match.Groups["title"].Value.Trim().TrimEnd('#').Trim();
            headingRows.Add(new HeadingRow(
                line.Start,
                line.End,
                match.Groups["hashes"].Length,
                title));
        }

        var sections = new List<DiarySection>();
        var firstHeadingStart = headingRows.Count > 0
            ? headingRows[0].Start
            : content.Length;
        var preambleBody = content[frontmatterEnd..firstHeadingStart];
        if (!string.IsNullOrWhiteSpace(preambleBody))
        {
            sections.Add(new DiarySection(
                true,
                0,
                0,
                "文首内容",
                0,
                frontmatterEnd,
                frontmatterEnd,
                frontmatterEnd,
                firstHeadingStart,
                preambleBody));
        }

        var occurrences = new Dictionary<(int Level, string Title), int>();
        for (var index = 0; index < headingRows.Count; index++)
        {
            var row = headingRows[index];
            var bodyEnd = index + 1 < headingRows.Count
                ? headingRows[index + 1].Start
                : content.Length;
            var key = (row.Level, row.Title);
            occurrences.TryGetValue(key, out var occurrence);
            occurrences[key] = occurrence + 1;
            sections.Add(new DiarySection(
                false,
                index + 1,
                row.Level,
                row.Title,
                occurrence,
                row.Start,
                row.End,
                row.End,
                bodyEnd,
                content[row.End..bodyEnd])
            {
                IsQuickThoughts = moduleNames.MatchesQuickThoughts(row.Level, row.Title),
                IsTimeGrid = moduleNames.MatchesTimeGrid(row.Level, row.Title)
            });
        }

        var headingStarts = headingRows.Select(row => row.Start).ToHashSet();
        var hasContent = lines.Any(line =>
            line.Start >= frontmatterEnd
            && !string.IsNullOrWhiteSpace(line.Text)
            && !headingStarts.Contains(line.Start));
        return new DiaryMarkdown(
            content,
            frontmatterEnd,
            sections,
            hasContent,
            moduleNames);
    }

    public string EditorBody(DiarySection section) =>
        TextFileCodec.NormalizeLineEndings(section.Body, NewLine)
            .Trim('\r', '\n');

    public DiarySection? Find(SectionIdentity identity)
    {
        if (identity.IsPreamble)
        {
            return _sections.FirstOrDefault(section => section.IsPreamble);
        }

        var exact = _sections
            .Where(section => !section.IsPreamble)
            .Where(section => section.Level == identity.Level)
            .Where(section => string.Equals(section.Title, identity.Title, StringComparison.Ordinal))
            .Skip(Math.Max(0, identity.Occurrence))
            .FirstOrDefault();
        return exact ?? _sections.FirstOrDefault(section =>
            !section.IsPreamble && section.Order == identity.Order);
    }

    public string ReplaceBody(SectionIdentity identity, string body)
    {
        var section = Find(identity)
            ?? throw new InvalidOperationException("要保存的模块已不存在。");
        var normalized = TextFileCodec
            .NormalizeLineEndings(body ?? string.Empty, NewLine)
            .Trim('\r', '\n');
        var isEmpty = string.IsNullOrWhiteSpace(normalized);

        string replacement;
        if (section.IsPreamble)
        {
            replacement = isEmpty
                ? string.Empty
                : normalized + NewLine;
        }
        else if (isEmpty)
        {
            replacement = string.Empty;
        }
        else
        {
            replacement = NewLine + normalized + NewLine;
            if (section.BodyEnd < Content.Length)
            {
                replacement += NewLine;
            }
        }

        return Content[..section.BodyStart] + replacement + Content[section.BodyEnd..];
    }

    public string ReplaceHeading(SectionIdentity identity, int level, string title)
    {
        var section = Find(identity)
            ?? throw new InvalidOperationException("要修改的标题已不存在。");
        if (section.IsPreamble)
        {
            throw new InvalidOperationException("文首内容没有标题。");
        }
        if (section.IsQuickThoughts
            && (level != section.Level
                || !string.Equals(title.Trim(), section.Title, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("“碎碎念”标题不能改名或修改层级。");
        }
        if (level is < 2 or > 6)
        {
            throw new InvalidOperationException("标题层级必须在二级到六级之间。");
        }

        title = title.Trim();
        if (title.Length == 0)
        {
            throw new InvalidOperationException("标题不能为空。");
        }
        var parentOrder = FindParentOrder(section.Order, level);
        var duplicate = _sections
            .Where(candidate => !candidate.IsPreamble)
            .Where(candidate => candidate.Order != section.Order)
            .Where(candidate => candidate.Level == level)
            .Where(candidate => string.Equals(
                candidate.Title,
                title,
                StringComparison.Ordinal))
            .Any(candidate => FindParentOrder(candidate.Order, candidate.Level) == parentOrder);
        if (duplicate)
        {
            throw new InvalidOperationException("同一个父标题下不能有同名标题。");
        }

        var heading = new string('#', level) + " " + title + NewLine;
        return Content[..section.HeadingStart] + heading + Content[section.HeadingEnd..];
    }

    public string RemoveHeadingOnly(SectionIdentity identity)
    {
        var section = Find(identity)
            ?? throw new InvalidOperationException("要删除的标题已不存在。");
        if (section.IsPreamble || section.IsQuickThoughts)
        {
            throw new InvalidOperationException("该标题不能删除。");
        }
        return Content[..section.HeadingStart] + Content[section.HeadingEnd..];
    }

    public InsertHeadingResult InsertHeading(
        SectionIdentity? anchorIdentity,
        bool child,
        string requestedTitle)
    {
        var title = string.IsNullOrWhiteSpace(requestedTitle)
            ? "新标题"
            : requestedTitle.Trim();

        if (anchorIdentity is null)
        {
            title = MakeSiblingTitleUnique(title, 2, parentOrder: 0);
            var fixedTail = _sections.FirstOrDefault(section =>
                section.IsQuickThoughts || section.IsTimeGrid);
            var appendAt = fixedTail?.HeadingStart ?? Content.Length;
            var separator = appendAt == 0
                            || Content[Math.Max(0, appendAt - 1)] == '\n'
                ? string.Empty
                : NewLine;
            var inserted = separator + "## " + title + NewLine;
            var appendedContent = Content.Insert(appendAt, inserted);
            var appendedDocument = Parse(appendedContent, ModuleNames);
            var appendedSection = appendedDocument.Sections.Last(section =>
                !section.IsPreamble
                && section.Level == 2
                && string.Equals(section.Title, title, StringComparison.Ordinal));
            return new InsertHeadingResult(appendedContent, appendedSection.Identity);
        }

        var anchor = Find(anchorIdentity)
            ?? throw new InvalidOperationException("插入位置已不存在。");
        if (anchor.IsPreamble)
        {
            throw new InvalidOperationException("文首内容不能作为标题插入位置。");
        }

        var level = child ? Math.Min(anchor.Level + 1, 6) : anchor.Level;
        var parentOrder = child
            ? anchor.Order
            : FindParentOrder(anchor.Order, anchor.Level);
        title = MakeSiblingTitleUnique(title, level, parentOrder);
        var insertAt = FindSubtreeEnd(anchor);
        var prefix = insertAt == 0
                     || Content[Math.Max(0, insertAt - 1)] == '\n'
            ? string.Empty
            : NewLine;
        var headingBlock = new string('#', level) + " " + title + NewLine;
        var insertedContent = Content.Insert(insertAt, prefix + headingBlock);
        var insertedDocument = Parse(insertedContent, ModuleNames);
        var insertedSection = insertedDocument.Sections
            .Where(section => !section.IsPreamble)
            .Where(section => section.Level == level)
            .Where(section => string.Equals(section.Title, title, StringComparison.Ordinal))
            .OrderByDescending(section => section.HeadingStart <= insertAt)
            .First();
        return new InsertHeadingResult(insertedContent, insertedSection.Identity);
    }

    public MoveHeadingResult MoveHeading(SectionIdentity identity, int siblingOffset)
    {
        var target = Find(identity);
        if (target is null || !IsMovable(target) || siblingOffset == 0)
        {
            return new MoveHeadingResult(Content, identity, false);
        }

        var siblings = GetSiblings(target);
        var currentIndex = siblings.FindIndex(section => section.Order == target.Order);
        var targetIndex = currentIndex + siblingOffset;
        if (currentIndex < 0 || targetIndex < 0 || targetIndex >= siblings.Count)
        {
            return new MoveHeadingResult(Content, identity, false);
        }

        var content = Content;
        var currentIdentity = target.Identity;
        var step = Math.Sign(siblingOffset);
        for (var index = 0; index < Math.Abs(siblingOffset); index++)
        {
            var document = Parse(content, ModuleNames);
            var section = document.Find(currentIdentity);
            if (section is null
                || !document.TrySwapWithAdjacentSibling(
                    section,
                    step,
                    out content,
                    out currentIdentity))
            {
                return new MoveHeadingResult(Content, identity, false);
            }
        }
        return new MoveHeadingResult(content, currentIdentity, true);
    }

    public string EnsureQuickThoughts()
    {
        if (_sections.Any(section => section.IsQuickThoughts))
        {
            return Content;
        }

        var separator = Content.Length == 0 || Content.EndsWith('\n')
            ? string.Empty
            : NewLine;
        return Content
               + separator
               + "## "
               + ModuleNames.QuickThoughts
               + NewLine;
    }

    public string ReplaceTimeGrid(string body)
    {
        var normalized = TextFileCodec
            .NormalizeLineEndings(body ?? string.Empty, NewLine)
            .Trim('\r', '\n');
        var section = _sections.FirstOrDefault(item => item.IsTimeGrid);
        if (normalized.Length == 0)
        {
            return section is null ? Content : RemoveSection(section);
        }

        if (section is not null)
        {
            return Parse(RemoveSection(section), ModuleNames)
                .AppendTimeGrid(normalized, section.Title);
        }

        return AppendTimeGrid(normalized, ModuleNames.TimeGrid);
    }

    private string AppendTimeGrid(string normalizedBody, string headingTitle)
    {
        var trailingLineFeeds = 0;
        for (var index = Content.Length - 1;
             index >= 0 && Content[index] is '\r' or '\n';
             index--)
        {
            if (Content[index] == '\n')
            {
                trailingLineFeeds++;
            }
        }
        var separator = Content.Length == 0 || trailingLineFeeds >= 2
            ? string.Empty
            : trailingLineFeeds == 1
                ? NewLine
                : NewLine + NewLine;
        return Content
               + separator
               + "## " + headingTitle + NewLine
               + NewLine
               + normalizedBody + NewLine;
    }

    public string AppendQuickThought(string content, TimeOnly time, string text)
    {
        var document = Parse(content, ModuleNames).EnsureQuickThoughtsDocument();
        var section = document.Sections.First(section => section.IsQuickThoughts);
        var normalized = TextFileCodec
            .NormalizeLineEndings(text, document.NewLine)
            .Trim();
        if (normalized.Length == 0)
        {
            return document.Content;
        }

        var lines = normalized.Split('\n');
        var entry = "- " + time.ToString("HH:mm") + " " + lines[0];
        if (lines.Length > 1)
        {
            entry += document.NewLine
                     + string.Join(
                         document.NewLine,
                         lines.Skip(1).Select(line => "  " + line));
        }

        var body = document.EditorBody(section);
        body = body.Length == 0
            ? entry
            : body.TrimEnd() + document.NewLine + entry;
        return document.ReplaceBody(section.Identity, body);
    }

    public string AppendPreambleTasks(IEnumerable<string> taskLines)
    {
        var tasks = NormalizeTaskLines(taskLines);
        if (tasks.Length == 0)
        {
            return Content;
        }

        var preamble = _sections.FirstOrDefault(section => section.IsPreamble);
        if (preamble is not null)
        {
            var body = EditorBody(preamble);
            var combined = body.Length == 0
                ? tasks
                : body + NewLine + tasks;
            return ReplaceBody(preamble.Identity, combined);
        }

        var firstHeading = _sections
            .Where(section => !section.IsPreamble)
            .OrderBy(section => section.HeadingStart)
            .Select(section => (int?)section.HeadingStart)
            .FirstOrDefault();
        var insertAt = firstHeading ?? Content.Length;
        var prefix = Content[..insertAt];
        var suffix = Content[insertAt..];
        var separatorBefore = prefix.Length == 0
            ? string.Empty
            : prefix.EndsWith('\n') ? NewLine : NewLine + NewLine;
        return prefix
               + separatorBefore
               + tasks
               + NewLine
               + (suffix.Length == 0 ? string.Empty : NewLine + suffix);
    }

    public string AppendTasksUnderHeading(
        int level,
        string headingTitle,
        IEnumerable<string> taskLines)
    {
        var tasks = NormalizeTaskLines(taskLines);
        if (tasks.Length == 0)
        {
            return Content;
        }

        level = Math.Clamp(level, 2, 6);
        var title = headingTitle.Trim();
        if (title.Length == 0)
        {
            return AppendPreambleTasks(tasks.Split('\n'));
        }

        var section = _sections
                           .Where(candidate => !candidate.IsPreamble)
                           .Where(candidate => !candidate.IsQuickThoughts && !candidate.IsTimeGrid)
                           .Where(candidate => string.Equals(
                               candidate.Title,
                               title,
                               StringComparison.Ordinal))
                           .OrderByDescending(candidate => candidate.Level == level)
                           .FirstOrDefault();
        if (section is not null)
        {
            var body = EditorBody(section);
            var combined = body.Length == 0
                ? tasks
                : body + NewLine + tasks;
            return ReplaceBody(section.Identity, combined);
        }

        var fixedTail = _sections.FirstOrDefault(candidate =>
            candidate.IsQuickThoughts || candidate.IsTimeGrid);
        var appendAt = fixedTail?.HeadingStart ?? Content.Length;
        var left = Content[..appendAt].TrimEnd('\r', '\n');
        var right = Content[appendAt..].TrimStart('\r', '\n');
        var heading = new string('#', level) + " " + title;
        var block = heading + NewLine + NewLine + tasks + NewLine;
        var result = left.Length == 0
            ? block
            : left + NewLine + NewLine + block;
        return right.Length == 0
            ? result
            : result + NewLine + right;
    }

    private string NormalizeTaskLines(IEnumerable<string> taskLines) =>
        string.Join(
            NewLine,
            taskLines
                .Select(line => (line ?? string.Empty).TrimEnd('\r', '\n'))
                .Where(line => line.Length > 0));

    public int FindSubtreeEnd(DiarySection anchor)
    {
        var next = _sections
            .Where(section => !section.IsPreamble)
            .Where(section => section.Order > anchor.Order)
            .FirstOrDefault(section => section.Level <= anchor.Level);
        return next?.HeadingStart ?? Content.Length;
    }

    private static bool IsMovable(DiarySection section) =>
        !section.IsPreamble && !section.IsQuickThoughts && !section.IsTimeGrid;

    private List<DiarySection> GetSiblings(DiarySection section)
    {
        var parentOrder = FindParentOrder(section.Order, section.Level);
        return _sections
            .Where(IsMovable)
            .Where(candidate => candidate.Level == section.Level)
            .Where(candidate => FindParentOrder(candidate.Order, candidate.Level) == parentOrder)
            .ToList();
    }

    private bool TrySwapWithAdjacentSibling(
        DiarySection target,
        int direction,
        out string content,
        out SectionIdentity identity)
    {
        content = Content;
        identity = target.Identity;
        var siblings = GetSiblings(target);
        var index = siblings.FindIndex(section => section.Order == target.Order);
        var adjacentIndex = index + direction;
        if (index < 0 || adjacentIndex < 0 || adjacentIndex >= siblings.Count)
        {
            return false;
        }

        var adjacent = siblings[adjacentIndex];
        var earlier = direction < 0 ? adjacent : target;
        var later = direction < 0 ? target : adjacent;
        var laterEnd = FindSubtreeEnd(later);
        if (FindSubtreeEnd(earlier) != later.HeadingStart)
        {
            return false;
        }

        var before = Content[..earlier.HeadingStart];
        var (earlierCore, separator) = SplitTrailingSeparator(
            Content,
            earlier.HeadingStart,
            later.HeadingStart);
        var (laterCore, trailingSeparator) = SplitTrailingSeparator(
            Content,
            later.HeadingStart,
            laterEnd);
        var movedStart = direction < 0
            ? before.Length
            : before.Length + laterCore.Length + separator.Length;
        content = before
                  + laterCore
                  + separator
                  + earlierCore
                  + trailingSeparator
                  + Content[laterEnd..];

        var moved = Parse(content, ModuleNames).Sections.FirstOrDefault(section =>
            !section.IsPreamble && section.HeadingStart == movedStart);
        if (moved is null)
        {
            content = Content;
            return false;
        }
        identity = moved.Identity;
        return true;
    }

    private static (string Core, string Separator) SplitTrailingSeparator(
        string content,
        int start,
        int end)
    {
        var lastContent = end - 1;
        while (lastContent >= start && char.IsWhiteSpace(content[lastContent]))
        {
            lastContent--;
        }
        if (lastContent < start)
        {
            return (content[start..end], string.Empty);
        }

        var coreEnd = content.IndexOf('\n', lastContent);
        coreEnd = coreEnd >= 0 && coreEnd < end ? coreEnd + 1 : end;
        return (content[start..coreEnd], content[coreEnd..end]);
    }

    public DiaryMarkdown EnsureQuickThoughtsDocument() =>
        _sections.Any(section => section.IsQuickThoughts)
            ? this
            : Parse(EnsureQuickThoughts(), ModuleNames);

    private string RemoveSection(DiarySection section)
    {
        var before = Content[..section.HeadingStart].TrimEnd('\r', '\n');
        var after = Content[section.BodyEnd..];
        if (after.Length == 0)
        {
            return before.Length == 0 ? string.Empty : before + NewLine;
        }
        if (before.Length == 0)
        {
            return after;
        }
        return before + NewLine + NewLine + after;
    }

    private string MakeSiblingTitleUnique(
        string requested,
        int level,
        int parentOrder)
    {
        var siblingTitles = _sections
            .Where(section => !section.IsPreamble)
            .Where(section => section.Level == level)
            .Where(section => FindParentOrder(section.Order, level) == parentOrder)
            .Select(section => section.Title)
            .ToHashSet(StringComparer.Ordinal);
        if (!siblingTitles.Contains(requested))
        {
            return requested;
        }

        for (var suffix = 2; suffix < 10_000; suffix++)
        {
            var candidate = $"{requested} {suffix}";
            if (!siblingTitles.Contains(candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("无法生成不重复的标题。");
    }

    private int FindParentOrder(int order, int level)
    {
        if (order <= 0)
        {
            return 0;
        }
        return _sections
            .Where(section => !section.IsPreamble && section.Order < order)
            .Where(section => section.Level < level)
            .OrderByDescending(section => section.Order)
            .Select(section => section.Order)
            .FirstOrDefault();
    }

    private static int DetectFrontmatterEnd(IReadOnlyList<MarkdownLine> lines)
    {
        if (lines.Count == 0 || !string.Equals(lines[0].Text.Trim(), "---", StringComparison.Ordinal))
        {
            return 0;
        }

        for (var index = 1; index < lines.Count; index++)
        {
            if (lines[index].Text.Trim() is "---" or "...")
            {
                return lines[index].End;
            }
        }
        return 0;
    }

    private static bool TryReadFence(string trimmed, out char character, out int length)
    {
        character = '\0';
        length = 0;
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            character = '`';
            length = CountPrefix(trimmed, '`');
            return true;
        }
        if (trimmed.StartsWith("~~~", StringComparison.Ordinal))
        {
            character = '~';
            length = CountPrefix(trimmed, '~');
            return true;
        }
        return false;
    }

    private static int CountPrefix(string value, char character)
    {
        var count = 0;
        while (count < value.Length && value[count] == character)
        {
            count++;
        }
        return count;
    }

    private static IEnumerable<MarkdownLine> EnumerateLines(string content)
    {
        var start = 0;
        while (start < content.Length)
        {
            var lineFeed = content.IndexOf('\n', start);
            if (lineFeed < 0)
            {
                yield return new MarkdownLine(start, content.Length, content[start..]);
                yield break;
            }

            var textEnd = lineFeed > start && content[lineFeed - 1] == '\r'
                ? lineFeed - 1
                : lineFeed;
            yield return new MarkdownLine(start, lineFeed + 1, content[start..textEnd]);
            start = lineFeed + 1;
        }
    }

    [GeneratedRegex(@"^ {0,3}(?<hashes>#{1,6})[ \t]+(?<title>.+?)\s*$")]
    private static partial Regex AtxHeadingRegex();

    private sealed record MarkdownLine(int Start, int End, string Text);
    private sealed record HeadingRow(int Start, int End, int Level, string Title);
}

public sealed record InsertHeadingResult(string Content, SectionIdentity Identity);

public sealed record MoveHeadingResult(
    string Content,
    SectionIdentity Identity,
    bool Moved);
