namespace ObsidianDiary.Core;

public sealed record DiarySnapshot(
    DateOnly Date,
    string Path,
    bool Existed,
    string Content,
    bool HasUtf8Bom,
    string NewLine)
{
    public DiaryMarkdown Document => DiaryMarkdown.Parse(Content);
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
            if (!createIfMissing)
            {
                return new DiarySnapshot(
                    date,
                    path,
                    false,
                    string.Empty,
                    false,
                    "\n");
            }

            var content = BuildNewDiary(_settings().Template);
            await TextFileCodec.WriteAtomicAsync(
                path,
                content,
                writeBom: false,
                cancellationToken);
            return new DiarySnapshot(date, path, true, content, false, "\n");
        }

        var data = await TextFileCodec.ReadAsync(path, cancellationToken);
        return new DiarySnapshot(
            date,
            path,
            true,
            data.Content,
            data.HasUtf8Bom,
            data.NewLine);
    }

    public async Task<DiarySnapshot> CreateAsync(
        DateOnly date,
        CancellationToken cancellationToken = default)
    {
        var path = _paths.Resolve(_settings(), date);
        if (File.Exists(path))
        {
            return await LoadAsync(date, false, cancellationToken);
        }
        EnsureVaultAvailable();
        var content = BuildNewDiary(_settings().Template);
        await TextFileCodec.WriteAtomicAsync(path, content, false, cancellationToken);
        return new DiarySnapshot(date, path, true, content, false, "\n");
    }

    public async Task<DiarySnapshot> ReplaceBodyAsync(
        DateOnly date,
        SectionIdentity identity,
        string body,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await LoadAsync(date, false, cancellationToken);
        if (!snapshot.Existed)
        {
            throw new InvalidOperationException("日记文件不存在。");
        }
        var updated = snapshot.Document.ReplaceBody(identity, body);
        await WriteAsync(snapshot, updated, cancellationToken);
        return snapshot with { Content = updated };
    }

    public async Task<DiarySnapshot> ReplaceHeadingAsync(
        DateOnly date,
        SectionIdentity identity,
        int level,
        string title,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await LoadAsync(date, false, cancellationToken);
        if (!snapshot.Existed)
        {
            throw new InvalidOperationException("日记文件不存在。");
        }
        var updated = snapshot.Document.ReplaceHeading(identity, level, title);
        await WriteAsync(snapshot, updated, cancellationToken);
        return snapshot with { Content = updated };
    }

    public async Task<DiarySnapshot> DeleteHeadingAsync(
        DateOnly date,
        SectionIdentity identity,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await LoadAsync(date, false, cancellationToken);
        if (!snapshot.Existed)
        {
            throw new InvalidOperationException("日记文件不存在。");
        }
        var updated = snapshot.Document.RemoveHeadingOnly(identity);
        await WriteAsync(snapshot, updated, cancellationToken);
        return snapshot with { Content = updated };
    }

    public async Task<DiarySnapshot> InsertHeadingAsync(
        DateOnly date,
        SectionIdentity? anchor,
        bool child,
        string title,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await LoadAsync(date, false, cancellationToken);
        if (!snapshot.Existed)
        {
            throw new InvalidOperationException("日记文件不存在。");
        }
        var result = snapshot.Document.InsertHeading(anchor, child, title);
        await WriteAsync(snapshot, result.Content, cancellationToken);
        return snapshot with { Content = result.Content };
    }

    public async Task<DiarySnapshot> AppendQuickThoughtAsync(
        DateOnly date,
        TimeOnly time,
        string text,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await LoadAsync(date, true, cancellationToken);
        var updated = DiaryMarkdown.Parse(snapshot.Content)
            .AppendQuickThought(snapshot.Content, time, text);
        await WriteAsync(snapshot, updated, cancellationToken);
        return snapshot with { Content = updated, Existed = true };
    }

    public string BuildNewDiary(IReadOnlyList<TemplateHeading> template)
    {
        var headings = (template ?? [])
            .Where(item => item.Level is >= 2 and <= 6)
            .Where(item => !string.IsNullOrWhiteSpace(item.Text))
            .ToList();
        if (!headings.Any(item =>
                item.Level == 2
                && string.Equals(
                    item.Text,
                    AppSettings.QuickThoughtsHeading,
                    StringComparison.Ordinal)))
        {
            headings.Add(new TemplateHeading(2, AppSettings.QuickThoughtsHeading));
        }

        return string.Join(
            "\n\n",
            headings.Select(item => new string('#', item.Level) + " " + item.Text.Trim()))
            + "\n";
    }

    private static Task WriteAsync(
        DiarySnapshot snapshot,
        string content,
        CancellationToken cancellationToken) =>
        TextFileCodec.WriteAtomicAsync(
            snapshot.Path,
            content,
            snapshot.HasUtf8Bom,
            cancellationToken);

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
