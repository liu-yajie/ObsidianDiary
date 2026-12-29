using System.Globalization;

namespace ObsidianDiary.Core;

public sealed record DiaryMigrationProgress(int ScannedFiles, int UpdatedFiles, string Path);

public sealed record DiaryMigrationIssue(string Path, string Reason);

public sealed record DiaryModuleMigrationResult(
    int ScannedFiles,
    int UpdatedFiles,
    IReadOnlyList<DiaryMigrationIssue> Conflicts,
    IReadOnlyList<DiaryMigrationIssue> Failures);

public sealed class DiaryModuleMigrationService
{
    private readonly DiaryPathResolver _paths = new();

    public async Task<DiaryModuleMigrationResult> RenameAsync(
        AppSettings settings,
        DiaryModuleNames sourceNames,
        IProgress<DiaryMigrationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var dailyDirectory = _paths.ResolveDailyDirectory(settings);
        var conflicts = new List<DiaryMigrationIssue>();
        var failures = new List<DiaryMigrationIssue>();
        if (!Directory.Exists(dailyDirectory))
        {
            return new DiaryModuleMigrationResult(0, 0, conflicts, failures);
        }

        var scanned = 0;
        var updated = 0;
        foreach (var path in EnumerateDiaryFiles(dailyDirectory, settings))
        {
            cancellationToken.ThrowIfCancellationRequested();
            scanned++;
            progress?.Report(new DiaryMigrationProgress(scanned, updated, path));
            try
            {
                var data = await TextFileCodec.ReadAsync(path, cancellationToken);
                var migration = BuildMigration(
                    data.Content,
                    sourceNames,
                    settings.ModuleNames,
                    settings.QuickThoughtsHeading,
                    settings.TimeGridHeading);
                if (migration.Conflict is not null)
                {
                    conflicts.Add(new DiaryMigrationIssue(path, migration.Conflict));
                    continue;
                }
                if (string.Equals(migration.Content, data.Content, StringComparison.Ordinal))
                {
                    continue;
                }

                await TextFileCodec.WriteAsync(
                    path,
                    migration.Content,
                    data.HasUtf8Bom,
                    cancellationToken);
                updated++;
                progress?.Report(new DiaryMigrationProgress(scanned, updated, path));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                failures.Add(new DiaryMigrationIssue(path, exception.Message));
            }
        }

        return new DiaryModuleMigrationResult(scanned, updated, conflicts, failures);
    }

    private IEnumerable<string> EnumerateDiaryFiles(
        string dailyDirectory,
        AppSettings settings)
    {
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
                        out var date))
                {
                    continue;
                }
                if (string.Equals(
                        Path.GetFullPath(path),
                        _paths.Resolve(settings, date),
                        OperatingSystem.IsWindows()
                            ? StringComparison.OrdinalIgnoreCase
                            : StringComparison.Ordinal))
                {
                    yield return path;
                }
            }
        }
    }

    private static ModuleMigration BuildMigration(
        string content,
        DiaryModuleNames sourceNames,
        DiaryModuleNames targetNames,
        string quickThoughtsTarget,
        string timeGridTarget)
    {
        var source = DiaryMarkdown.Parse(content, sourceNames);
        if (!TryGetUniqueSection(
                source,
                section => section.IsQuickThoughts,
                "碎碎念",
                out var quickThoughts,
                out var conflict)
            || !TryGetUniqueSection(
                source,
                section => section.IsTimeGrid,
                "时间格",
                out var timeGrid,
                out conflict))
        {
            return new ModuleMigration(content, conflict);
        }

        var replacements = new List<(DiarySection Section, string Target)>();
        if (quickThoughts is not null
            && !string.Equals(quickThoughts.Title, quickThoughtsTarget, StringComparison.Ordinal))
        {
            if (HasTitleConflict(source, quickThoughts, quickThoughtsTarget))
            {
                return new ModuleMigration(
                    content,
                    $"已有普通标题“{quickThoughtsTarget}”，无法安全重命名“{quickThoughts.Title}”。");
            }
            replacements.Add((quickThoughts, quickThoughtsTarget));
        }
        if (timeGrid is not null
            && !string.Equals(timeGrid.Title, timeGridTarget, StringComparison.Ordinal))
        {
            if (HasTitleConflict(source, timeGrid, timeGridTarget))
            {
                return new ModuleMigration(
                    content,
                    $"已有普通标题“{timeGridTarget}”，无法安全重命名“{timeGrid.Title}”。");
            }
            replacements.Add((timeGrid, timeGridTarget));
        }
        if (replacements.Count == 0)
        {
            return new ModuleMigration(content, null);
        }

        var migrated = content;
        foreach (var replacement in replacements.OrderByDescending(item => item.Section.HeadingStart))
        {
            var originalHeading = content[
                replacement.Section.HeadingStart..replacement.Section.HeadingEnd];
            var lineEnding = originalHeading.EndsWith("\r\n", StringComparison.Ordinal)
                ? "\r\n"
                : originalHeading.EndsWith('\n') ? "\n" : string.Empty;
            migrated = migrated[..replacement.Section.HeadingStart]
                       + "## " + replacement.Target + lineEnding
                       + migrated[replacement.Section.HeadingEnd..];
        }

        var verified = DiaryMarkdown.Parse(migrated, targetNames);
        if (verified.Sections.Count(section => section.IsQuickThoughts)
                > source.Sections.Count(section => section.IsQuickThoughts)
            || verified.Sections.Count(section => section.IsTimeGrid)
                > source.Sections.Count(section => section.IsTimeGrid))
        {
            return new ModuleMigration(content, "重命名后会与现有固定模块标题冲突。");
        }
        return new ModuleMigration(migrated, null);
    }

    private static bool TryGetUniqueSection(
        DiaryMarkdown document,
        Func<DiarySection, bool> predicate,
        string roleName,
        out DiarySection? section,
        out string? conflict)
    {
        var sections = document.Sections.Where(predicate).ToList();
        if (sections.Count > 1)
        {
            section = null;
            conflict = $"文件中有多个被识别为{roleName}的二级标题，未自动合并。";
            return false;
        }
        section = sections.FirstOrDefault();
        conflict = null;
        return true;
    }

    private static bool HasTitleConflict(
        DiaryMarkdown document,
        DiarySection source,
        string target)
    {
        return document.Sections.Any(section =>
            !section.IsPreamble
            && section.Order != source.Order
            && section.Level == 2
            && string.Equals(section.Title, target, StringComparison.Ordinal));
    }

    private sealed record ModuleMigration(string Content, string? Conflict);
}
