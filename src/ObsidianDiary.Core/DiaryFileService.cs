using System.Globalization;

namespace ObsidianDiary.Core;

public sealed record DiarySnapshot(
    DateOnly Date,
    string Path,
    bool Existed,
    string Content,
    bool HasUtf8Bom,
    string NewLine)
{
    public DiaryModuleNames ModuleNames { get; init; } = DiaryModuleNames.Default;
    public DiaryMarkdown Document => DiaryMarkdown.Parse(Content, ModuleNames);
    public DiaryMetadata Metadata => DiaryMetadataMarkdown.Read(Content);
}

public sealed class DiaryFileService
{
    private readonly DiaryPathResolver _paths;
    private readonly Func<AppSettings> _settings;

    public DiaryFileService(Func<AppSettings> settings, DiaryPathResolver? paths = null)
    {
        _settings = settings;
        _paths = paths ?? new DiaryPathResolver();
    }

    public async Task<DiarySnapshot> LoadAsync(
        DateOnly date,
        bool createIfMissing,
        CancellationToken cancellationToken = default)
    {
        var path = _paths.Resolve(_settings(), date);
        if (!File.Exists(path))
        {
            EnsureVaultAvailable();
            var content = createIfMissing
                ? BuildNewDiary(
                    _settings().Template,
                    _settings().ModuleNames.QuickThoughts)
                : string.Empty;
            return CreateVirtualSnapshot(
                date,
                path,
                content,
                _settings().ModuleNames);
        }

        var data = await TextFileCodec.ReadAsync(path, cancellationToken);
        var snapshot = new DiarySnapshot(
            date,
            path,
            true,
            data.Content,
            data.HasUtf8Bom,
            data.NewLine)
        {
            ModuleNames = _settings().ModuleNames
        };
        if (snapshot.Document.HasContent || snapshot.Metadata.HasUserMetadata)
        {
            return snapshot;
        }

        File.Delete(path);
        var emptyContent = createIfMissing
            ? BuildNewDiary(
                _settings().Template,
                _settings().ModuleNames.QuickThoughts)
            : string.Empty;
        return new DiarySnapshot(
            date,
            path,
            false,
            emptyContent,
            false,
            createIfMissing ? "\n" : data.NewLine)
        {
            ModuleNames = _settings().ModuleNames
        };
    }

    public Task<DiarySnapshot> CreateAsync(
        DateOnly date,
        CancellationToken cancellationToken = default) =>
        LoadAsync(date, true, cancellationToken);

    public Task<DiarySnapshot> ReplaceBodyAsync(
        DateOnly date,
        SectionIdentity identity,
        string body,
        CancellationToken cancellationToken = default) =>
        ReplaceBodyAsync(date, identity, body, null, cancellationToken);

    public Task<DiarySnapshot> ReplaceTitleAsync(
        DateOnly date,
        string? title,
        CancellationToken cancellationToken = default) =>
        ReplaceTitleAsync(date, title, null, cancellationToken);

    public async Task<DiarySnapshot> ReplaceTitleAsync(
        DateOnly date,
        string? title,
        string? draftContent,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await LoadForEditAsync(
            date,
            draftContent,
            createIfMissing: true,
            cancellationToken);
        var updated = DiaryMetadataMarkdown.SetTitle(snapshot.Content, date, title);
        return await PersistIfHasContentAsync(snapshot, updated, cancellationToken);
    }

    public Task<DiarySnapshot> ReplaceRatingAsync(
        DateOnly date,
        int? rating,
        CancellationToken cancellationToken = default) =>
        ReplaceRatingAsync(date, rating, null, cancellationToken);

    public async Task<DiarySnapshot> ReplaceRatingAsync(
        DateOnly date,
        int? rating,
        string? draftContent,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await LoadForEditAsync(
            date,
            draftContent,
            createIfMissing: true,
            cancellationToken);
        var updated = DiaryMetadataMarkdown.SetRating(snapshot.Content, date, rating);
        return await PersistIfHasContentAsync(snapshot, updated, cancellationToken);
    }

    public async Task<DiarySnapshot> ReplaceBodyAsync(
        DateOnly date,
        SectionIdentity identity,
        string body,
        string? draftContent,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await LoadForEditAsync(
            date,
            draftContent,
            createIfMissing: false,
            cancellationToken);
        EnsureEditable(snapshot, draftContent);
        var updated = snapshot.Document.ReplaceBody(identity, body);
        return await PersistIfHasContentAsync(snapshot, updated, cancellationToken);
    }

    public Task<DiarySnapshot> ReplaceHeadingAsync(
        DateOnly date,
        SectionIdentity identity,
        int level,
        string title,
        CancellationToken cancellationToken = default) =>
        ReplaceHeadingAsync(date, identity, level, title, null, cancellationToken);

    public async Task<DiarySnapshot> ReplaceHeadingAsync(
        DateOnly date,
        SectionIdentity identity,
        int level,
        string title,
        string? draftContent,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await LoadForEditAsync(
            date,
            draftContent,
            createIfMissing: false,
            cancellationToken);
        EnsureEditable(snapshot, draftContent);
        var updated = snapshot.Document.ReplaceHeading(identity, level, title);
        return await PersistIfHasContentAsync(snapshot, updated, cancellationToken);
    }

    public Task<DiarySnapshot> DeleteHeadingAsync(
        DateOnly date,
        SectionIdentity identity,
        CancellationToken cancellationToken = default) =>
        DeleteHeadingAsync(date, identity, null, cancellationToken);

    public async Task<DiarySnapshot> DeleteHeadingAsync(
        DateOnly date,
        SectionIdentity identity,
        string? draftContent,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await LoadForEditAsync(
            date,
            draftContent,
            createIfMissing: false,
            cancellationToken);
        EnsureEditable(snapshot, draftContent);
        var updated = snapshot.Document.RemoveHeadingOnly(identity);
        return await PersistIfHasContentAsync(snapshot, updated, cancellationToken);
    }

    public Task<DiarySnapshot> InsertHeadingAsync(
        DateOnly date,
        SectionIdentity? anchor,
        bool child,
        string title,
        CancellationToken cancellationToken = default) =>
        InsertHeadingAsync(date, anchor, child, title, null, cancellationToken);

    public async Task<DiarySnapshot> InsertHeadingAsync(
        DateOnly date,
        SectionIdentity? anchor,
        bool child,
        string title,
        string? draftContent,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await LoadForEditAsync(
            date,
            draftContent,
            createIfMissing: false,
            cancellationToken);
        EnsureEditable(snapshot, draftContent);
        var result = snapshot.Document.InsertHeading(anchor, child, title);
        return await PersistIfHasContentAsync(snapshot, result.Content, cancellationToken);
    }

    public Task<DiarySnapshot> MoveHeadingAsync(
        DateOnly date,
        SectionIdentity identity,
        int siblingOffset,
        CancellationToken cancellationToken = default) =>
        MoveHeadingAsync(date, identity, siblingOffset, null, cancellationToken);

    public async Task<DiarySnapshot> MoveHeadingAsync(
        DateOnly date,
        SectionIdentity identity,
        int siblingOffset,
        string? draftContent,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await LoadForEditAsync(
            date,
            draftContent,
            createIfMissing: false,
            cancellationToken);
        EnsureEditable(snapshot, draftContent);
        var result = snapshot.Document.MoveHeading(identity, siblingOffset);
        if (!result.Moved)
        {
            throw new InvalidOperationException("标题已经无法继续向该方向移动。");
        }
        return await PersistIfHasContentAsync(snapshot, result.Content, cancellationToken);
    }

    public async Task<DiarySnapshot> AppendQuickThoughtAsync(
        DateOnly date,
        TimeOnly time,
        string text,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await LoadForEditAsync(
            date,
            draftContent: null,
            createIfMissing: true,
            cancellationToken);
        var updated = snapshot.Document
            .AppendQuickThought(snapshot.Content, time, text);
        return await PersistIfHasContentAsync(snapshot, updated, cancellationToken);
    }

    public Task<DiarySnapshot> ReplaceTimeGridAsync(
        DateOnly date,
        string body,
        CancellationToken cancellationToken = default) =>
        ReplaceTimeGridAsync(date, body, null, cancellationToken);

    public async Task<DiarySnapshot> ReplaceTimeGridAsync(
        DateOnly date,
        string body,
        string? draftContent,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await LoadForEditAsync(
            date,
            draftContent,
            createIfMissing: false,
            cancellationToken);
        EnsureEditable(snapshot, draftContent);
        var canonicalBody = TimeGridMarkdown.Serialize(
            TimeGridMarkdown.Parse(body));
        var updated = snapshot.Document.ReplaceTimeGrid(canonicalBody);
        return await PersistIfHasContentAsync(snapshot, updated, cancellationToken);
    }

    public async Task<IReadOnlyList<string>> DeleteEmptyDiariesAsync(
        CancellationToken cancellationToken = default)
    {
        EnsureVaultAvailable();
        var settings = _settings();
        var dailyDirectory = _paths.ResolveDailyDirectory(settings);
        if (!Directory.Exists(dailyDirectory))
        {
            return [];
        }

        var deleted = new List<string>();
        foreach (var yearDirectory in Directory.EnumerateDirectories(dailyDirectory))
        {
            cancellationToken.ThrowIfCancellationRequested();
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
                cancellationToken.ThrowIfCancellationRequested();
                if (!DateOnly.TryParseExact(
                        Path.GetFileNameWithoutExtension(path),
                        "yyyy-MM-dd",
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.None,
                        out var date))
                {
                    continue;
                }

                var expectedPath = _paths.Resolve(settings, date);
                if (!string.Equals(
                        Path.GetFullPath(path),
                        expectedPath,
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var data = await TextFileCodec.ReadAsync(path, cancellationToken);
                if (DiaryMarkdown.Parse(
                        data.Content,
                        settings.ModuleNames).HasContent
                    || DiaryMetadataMarkdown.Read(data.Content).HasUserMetadata)
                {
                    continue;
                }

                File.Delete(path);
                deleted.Add(path);
            }
        }

        return deleted;
    }

    public string BuildNewDiary(
        IReadOnlyList<TemplateHeading> template,
        string? quickThoughtsHeading = null)
    {
        quickThoughtsHeading = string.IsNullOrWhiteSpace(quickThoughtsHeading)
            ? AppSettings.DefaultQuickThoughtsHeading
            : quickThoughtsHeading.Trim();
        var headings = (template ?? [])
            .Where(item => item.Level is >= 2 and <= 6)
            .Where(item => !string.IsNullOrWhiteSpace(item.Text))
            .ToList();
        if (!headings.Any(item =>
                item.Level == 2
                && string.Equals(
                    item.Text,
                    quickThoughtsHeading,
                    StringComparison.Ordinal)))
        {
            headings.Add(new TemplateHeading(2, quickThoughtsHeading));
        }

        return string.Join(
            "\n",
            headings.Select(item => new string('#', item.Level) + " " + item.Text.Trim()))
            + "\n";
    }

    private async Task<DiarySnapshot> LoadForEditAsync(
        DateOnly date,
        string? draftContent,
        bool createIfMissing,
        CancellationToken cancellationToken)
    {
        var path = _paths.Resolve(_settings(), date);
        if (File.Exists(path))
        {
            var data = await TextFileCodec.ReadAsync(path, cancellationToken);
            var snapshot = new DiarySnapshot(
                date,
                path,
                true,
                data.Content,
                data.HasUtf8Bom,
                data.NewLine)
            {
                ModuleNames = _settings().ModuleNames
            };
            if (snapshot.Document.HasContent || snapshot.Metadata.HasUserMetadata)
            {
                return snapshot;
            }

            File.Delete(path);
            var replacement = draftContent
                ?? (createIfMissing
                    ? BuildNewDiary(
                        _settings().Template,
                        _settings().ModuleNames.QuickThoughts)
                    : string.Empty);
            return CreateVirtualSnapshot(
                date,
                path,
                replacement,
                _settings().ModuleNames);
        }

        EnsureVaultAvailable();
        var content = draftContent
            ?? (createIfMissing
                ? BuildNewDiary(
                    _settings().Template,
                    _settings().ModuleNames.QuickThoughts)
                : string.Empty);
        return CreateVirtualSnapshot(
            date,
            path,
            content,
            _settings().ModuleNames);
    }

    private static DiarySnapshot CreateVirtualSnapshot(
        DateOnly date,
        string path,
        string content,
        DiaryModuleNames? moduleNames = null) =>
        new(
            date,
            path,
            false,
            content,
            false,
            TextFileCodec.DetectNewLine(content))
        {
            ModuleNames = moduleNames ?? DiaryModuleNames.Default
        };

    private static void EnsureEditable(
        DiarySnapshot snapshot,
        string? draftContent)
    {
        if (!snapshot.Existed && draftContent is null)
        {
            throw new InvalidOperationException("日记文件不存在。");
        }
    }

    private static async Task<DiarySnapshot> PersistIfHasContentAsync(
        DiarySnapshot snapshot,
        string content,
        CancellationToken cancellationToken)
    {
        var updated = snapshot with
        {
            Content = content,
            NewLine = TextFileCodec.DetectNewLine(content)
        };
        if (!updated.Document.HasContent && !updated.Metadata.HasUserMetadata)
        {
            if (File.Exists(snapshot.Path))
            {
                File.Delete(snapshot.Path);
            }
            return updated with
            {
                Existed = false,
                HasUtf8Bom = false
            };
        }

        await TextFileCodec.WriteAsync(
            snapshot.Path,
            content,
            snapshot.HasUtf8Bom,
            cancellationToken);
        return updated with { Existed = true };
    }

    private void EnsureVaultAvailable()
    {
        var vaultPath = _settings().VaultPath;
        if (string.IsNullOrWhiteSpace(vaultPath)
            || !Directory.Exists(vaultPath))
        {
            throw new InvalidOperationException(
                "Obsidian vault 不可用，请检查文件夹是否被移动或断开。");
        }
    }
}
