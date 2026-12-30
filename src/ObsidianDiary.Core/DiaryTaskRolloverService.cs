using System.Globalization;

namespace ObsidianDiary.Core;

public sealed record TaskRolloverResult(
    DateOnly TargetDate,
    int MovedTaskCount,
    int ChangedSourceFileCount);

public sealed class DiaryTaskRolloverService
{
    private readonly Func<AppSettings> _settings;
    private readonly DiaryFileService _diary;
    private readonly DiaryPathResolver _paths;

    public DiaryTaskRolloverService(
        Func<AppSettings> settings,
        DiaryFileService diary,
        DiaryPathResolver? paths = null)
    {
        _settings = settings;
        _diary = diary;
        _paths = paths ?? new DiaryPathResolver();
    }

    public async Task<TaskRolloverResult> RolloverAsync(
        DateOnly targetDate,
        CancellationToken cancellationToken = default)
    {
        var settings = _settings();
        if (string.IsNullOrWhiteSpace(settings.VaultPath)
            || !Directory.Exists(settings.VaultPath))
        {
            return new TaskRolloverResult(targetDate, 0, 0);
        }

        var dailyDirectory = _paths.ResolveDailyDirectory(settings);
        if (!Directory.Exists(dailyDirectory))
        {
            return new TaskRolloverResult(targetDate, 0, 0);
        }

        var sources = new List<SourceChange>();
        var groups = new List<TaskGroup>();
        foreach (var path in EnumerateDiaryFiles(dailyDirectory, settings, targetDate))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var originalBytes = await File.ReadAllBytesAsync(path, cancellationToken);
            var data = TextFileCodec.Decode(originalBytes);
            var document = DiaryMarkdown.Parse(data.Content, settings.ModuleNames);
            var replacements = new List<(SectionIdentity Identity, string Remaining)>();
            foreach (var section in document.Sections)
            {
                if (section.IsQuickThoughts || section.IsTimeGrid)
                {
                    continue;
                }
                var extracted = ChecklistMarkdown.ExtractUncheckedTasks(
                    document.EditorBody(section));
                if (extracted.UncheckedTasks.Count == 0)
                {
                    continue;
                }

                replacements.Add((section.Identity, extracted.RemainingMarkdown));
                groups.Add(new TaskGroup(
                    section.IsPreamble,
                    section.Level,
                    section.Title,
                    extracted.UncheckedTasks));
            }
            if (replacements.Count == 0)
            {
                continue;
            }

            var updated = data.Content;
            foreach (var replacement in replacements)
            {
                updated = DiaryMarkdown.Parse(updated, settings.ModuleNames)
                    .ReplaceBody(replacement.Identity, replacement.Remaining);
            }
            var updatedDocument = DiaryMarkdown.Parse(updated, settings.ModuleNames);
            var keepSource = updatedDocument.HasContent
                             || HasFrontmatter(updated);
            sources.Add(new SourceChange(
                path,
                originalBytes,
                updated,
                data.HasUtf8Bom,
                keepSource));
        }

        if (sources.Count == 0)
        {
            return new TaskRolloverResult(targetDate, 0, 0);
        }

        var targetPath = _paths.Resolve(settings, targetDate);
        var targetExisted = File.Exists(targetPath);
        var originalTargetBytes = targetExisted
            ? await File.ReadAllBytesAsync(targetPath, cancellationToken)
            : null;
        var targetData = originalTargetBytes is null
            ? null
            : TextFileCodec.Decode(originalTargetBytes);
        var targetContent = targetData?.Content
                            ?? _diary.BuildNewDiary(
                                settings.Template,
                                settings.ModuleNames.QuickThoughts);
        foreach (var group in groups)
        {
            var document = DiaryMarkdown.Parse(targetContent, settings.ModuleNames);
            targetContent = group.IsPreamble
                ? document.AppendPreambleTasks(group.Tasks)
                : document.AppendTasksUnderHeading(
                    group.Level,
                    group.Title,
                    group.Tasks);
        }

        var writtenSources = new List<SourceChange>();
        try
        {
            await TextFileCodec.WriteAsync(
                targetPath,
                targetContent,
                targetData?.HasUtf8Bom ?? false,
                cancellationToken);
            foreach (var source in sources)
            {
                if (source.KeepSource)
                {
                    await TextFileCodec.WriteAsync(
                        source.Path,
                        source.UpdatedContent,
                        source.HasUtf8Bom,
                        cancellationToken);
                }
                else if (File.Exists(source.Path))
                {
                    File.Delete(source.Path);
                }
                writtenSources.Add(source);
            }
        }
        catch (Exception exception)
        {
            try
            {
                foreach (var written in writtenSources)
                {
                    await File.WriteAllBytesAsync(
                        written.Path,
                        written.OriginalBytes,
                        CancellationToken.None);
                }
                if (originalTargetBytes is null)
                {
                    if (File.Exists(targetPath))
                    {
                        File.Delete(targetPath);
                    }
                }
                else
                {
                    await File.WriteAllBytesAsync(
                        targetPath,
                        originalTargetBytes,
                        CancellationToken.None);
                }
            }
            catch (Exception rollbackException)
            {
                throw new AggregateException(
                    "跨天移动待办失败，且未能完整恢复原文件。",
                    exception,
                    rollbackException);
            }
            throw new InvalidOperationException(
                "跨天移动待办失败，原文件已恢复。",
                exception);
        }

        return new TaskRolloverResult(
            targetDate,
            groups.Sum(group => group.Tasks.Count),
            sources.Count);
    }

    private IEnumerable<string> EnumerateDiaryFiles(
        string dailyDirectory,
        AppSettings settings,
        DateOnly targetDate)
    {
        var files = new List<(DateOnly Date, string Path)>();
        foreach (var yearDirectory in Directory.EnumerateDirectories(dailyDirectory))
        {
            if (!int.TryParse(
                    Path.GetFileName(yearDirectory),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out _))
            {
                continue;
            }
            foreach (var path in Directory.EnumerateFiles(
                         yearDirectory,
                         "*.md",
                         SearchOption.TopDirectoryOnly))
            {
                if (!DateOnly.TryParseExact(
                        Path.GetFileNameWithoutExtension(path),
                        "yyyy-MM-dd",
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.None,
                        out var date)
                    || date >= targetDate)
                {
                    continue;
                }
                var expected = _paths.Resolve(settings, date);
                if (string.Equals(
                        Path.GetFullPath(path),
                        expected,
                        StringComparison.OrdinalIgnoreCase))
                {
                    files.Add((date, path));
                }
            }
        }
        return files.OrderBy(item => item.Date).Select(item => item.Path);
    }

    private static bool HasFrontmatter(string content)
    {
        if (!content.StartsWith("---\n", StringComparison.Ordinal)
            && !content.StartsWith("---\r\n", StringComparison.Ordinal))
        {
            return false;
        }
        var lines = content.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        for (var index = 1; index < lines.Length; index++)
        {
            if (lines[index].Trim() is "---" or "...")
            {
                return true;
            }
        }
        return false;
    }

    private sealed record TaskGroup(
        bool IsPreamble,
        int Level,
        string Title,
        IReadOnlyList<string> Tasks);

    private sealed record SourceChange(
        string Path,
        byte[] OriginalBytes,
        string UpdatedContent,
        bool HasUtf8Bom,
        bool KeepSource);
}
