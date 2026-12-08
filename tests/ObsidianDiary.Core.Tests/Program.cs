using System.Text;
using ObsidianDiary.Core;

var tests = new (string Name, Func<Task> Run)[]
{
    ("路径按年份生成", TestPaths),
    ("日记目录不能逃逸 vault", TestPathEscape),
    ("解析 Frontmatter、文首和多级标题", TestParse),
    ("代码块不识别标题", TestFence),
    ("只替换目标模块正文", TestReplaceBody),
    ("删除标题保留正文和子标题", TestDeleteHeading),
    ("子标题插入当前子树末尾", TestInsertChild),
    ("同父标题禁止重名", TestDuplicateHeadings),
    ("不同父标题允许同名", TestDifferentParentsCanShareTitle),
    ("碎碎念保留其他内容", TestQuickThoughts),
    ("CRLF 和新日记模板", TestFileService),
    ("冲突时只覆盖目标模块", TestConflictOverwrite),
    ("外部打开文件时原位覆盖", TestInPlaceRewrite),
    ("设置规范化", TestSettings),
    ("设置保存与损坏恢复", TestSettingsStore)
};

var failed = 0;
foreach (var test in tests)
{
    try
    {
        await test.Run();
        Console.WriteLine($"PASS {test.Name}");
    }
    catch (Exception exception)
    {
        failed++;
        Console.WriteLine($"FAIL {test.Name}: {exception.Message}");
    }
}

Console.WriteLine($"{tests.Length - failed}/{tests.Length} passed");
return failed == 0 ? 0 : 1;

static Task TestPaths()
{
    var settings = AppSettings.CreateDefault();
    settings.VaultPath = Path.Combine(Path.GetTempPath(), "vault");
    var resolver = new DiaryPathResolver();
    var path = resolver.Resolve(settings, new DateOnly(2027, 1, 2));
    Equal(
        Path.Combine(settings.VaultPath, "01每日记录", "2027", "2027-01-02.md"),
        path);
    return Task.CompletedTask;
}

static Task TestPathEscape()
{
    var settings = AppSettings.CreateDefault();
    settings.VaultPath = Path.Combine(Path.GetTempPath(), "vault");
    settings.DailyFolder = @"..\outside";
    try
    {
        _ = new DiaryPathResolver().Resolve(settings, new DateOnly(2026, 12, 7));
        throw new InvalidOperationException("目录逃逸没有被拒绝。");
    }
    catch (InvalidOperationException exception)
    {
        True(exception.Message.Contains("不能超出", StringComparison.Ordinal));
    }
    return Task.CompletedTask;
}

static Task TestParse()
{
    const string markdown = """
        ---
        tags: [日记]
        ---
        文首内容

        ## 今日完成

        正文

        ### 工作

        子正文

        ## 碎碎念
        """;
    var document = DiaryMarkdown.Parse(markdown);
    Equal(4, document.Sections.Count);
    True(document.Sections[0].IsPreamble);
    Equal("今日完成", document.Sections[1].Title);
    Equal(3, document.Sections[2].Level);
    True(document.Sections[3].IsQuickThoughts);
    return Task.CompletedTask;
}

static Task TestFence()
{
    const string markdown = """
        ## 标题

        ```markdown
        ## 不是标题
        ```

        ### 子标题
        """;
    var document = DiaryMarkdown.Parse(markdown);
    Equal(2, document.Sections.Count);
    Equal("子标题", document.Sections[1].Title);
    return Task.CompletedTask;
}

static Task TestReplaceBody()
{
    const string markdown = """
        ## 今日完成

        旧正文

        ### 工作

        子正文

        ## 想法
        """;
    var document = DiaryMarkdown.Parse(markdown);
    var target = document.Sections.First(section => section.Title == "今日完成");
    var updated = document.ReplaceBody(target.Identity, "新正文");
    var reparsed = DiaryMarkdown.Parse(updated);
    Equal("新正文", reparsed.EditorBody(reparsed.Sections[0]).Trim());
    Equal("子正文", reparsed.EditorBody(reparsed.Sections[1]).Trim());

    var compacted = document.ReplaceBody(target.Identity, string.Empty);
    True(compacted.StartsWith(
        "## 今日完成\n### 工作",
        StringComparison.Ordinal));
    return Task.CompletedTask;
}

static Task TestDeleteHeading()
{
    const string markdown = """
        ## 今日完成

        ### 工作

        需要保留

        ### 生活

        生活内容
        """;
    var document = DiaryMarkdown.Parse(markdown);
    var target = document.Sections.First(section => section.Title == "工作");
    var updated = document.RemoveHeadingOnly(target.Identity);
    True(!updated.Contains("### 工作", StringComparison.Ordinal));
    True(updated.Contains("需要保留", StringComparison.Ordinal));
    True(updated.Contains("### 生活", StringComparison.Ordinal));
    return Task.CompletedTask;
}

static Task TestInsertChild()
{
    const string markdown = """
        ## 今日完成

        正文

        ### 工作

        工作正文

        ## 想法
        """;
    var document = DiaryMarkdown.Parse(markdown);
    var target = document.Sections.First(section => section.Title == "今日完成");
    var result = document.InsertHeading(target.Identity, child: true, "生活");
    var reparsed = DiaryMarkdown.Parse(result.Content);
    Equal("生活", reparsed.Sections[2].Title);
    Equal("想法", reparsed.Sections[3].Title);
    True(result.Content.Contains(
        "### 生活\n## 想法",
        StringComparison.Ordinal));
    return Task.CompletedTask;
}

static Task TestDuplicateHeadings()
{
    const string markdown = """
        ## 今日完成

        ## 想法
        """;
    var document = DiaryMarkdown.Parse(markdown);
    var target = document.Sections.First(section => section.Title == "想法");
    try
    {
        _ = document.ReplaceHeading(target.Identity, 2, "今日完成");
        throw new InvalidOperationException("同名标题没有被拒绝。");
    }
    catch (InvalidOperationException exception)
    {
        True(exception.Message.Contains("不能有同名标题", StringComparison.Ordinal));
    }
    return Task.CompletedTask;
}

static Task TestDifferentParentsCanShareTitle()
{
    const string markdown = """
        ## 今日完成

        ### 备注

        ## 想法

        ## 计划
        """;
    var document = DiaryMarkdown.Parse(markdown);
    var target = document.Sections.First(section => section.Title == "计划");
    var updated = document.ReplaceHeading(target.Identity, 3, "备注");
    var reparsed = DiaryMarkdown.Parse(updated);
    Equal(2, reparsed.Sections.Count(section => section.Title == "备注"));
    return Task.CompletedTask;
}

static Task TestQuickThoughts()
{
    const string markdown = """
        ## 碎碎念

        - 09:20 旧内容

        无法解析但必须保留
        """;
    var document = DiaryMarkdown.Parse(markdown);
    var updated = document.AppendQuickThought(markdown, new TimeOnly(14, 35), "第一行\n第二行");
    True(updated.Contains("- 09:20 旧内容", StringComparison.Ordinal));
    True(updated.Contains("无法解析但必须保留", StringComparison.Ordinal));
    True(updated.Contains("- 14:35 第一行", StringComparison.Ordinal));
    True(updated.Contains("  第二行", StringComparison.Ordinal));

    var entries = QuickThoughtMarkdown.Parse(
        DiaryMarkdown.Parse(updated).Sections[0].Body);
    Equal(3, entries.Count);
    Equal("第一行\n第二行", entries[2].Text);
    return Task.CompletedTask;
}

static async Task TestFileService()
{
    var root = Path.Combine(Path.GetTempPath(), "ObsidianDiaryTests", Guid.NewGuid().ToString("N"));
    try
    {
        Directory.CreateDirectory(root);
        var settings = AppSettings.CreateDefault();
        settings.VaultPath = root;
        var service = new DiaryFileService(() => settings);
        var nestedTemplate = service.BuildNewDiary(
        [
            new TemplateHeading(2, "今日完成"),
            new TemplateHeading(3, "工作"),
            new TemplateHeading(2, "碎碎念")
        ]);
        True(nestedTemplate.Contains(
            "## 今日完成\n### 工作\n## 碎碎念\n",
            StringComparison.Ordinal));
        var date = new DateOnly(2026, 12, 7);
        var snapshot = await service.LoadAsync(date, createIfMissing: true);
        True(File.Exists(snapshot.Path));
        True(snapshot.Content.Contains("## 今日完成", StringComparison.Ordinal));

        var crlfPath = snapshot.Path;
        await File.WriteAllTextAsync(
            crlfPath,
            "## 碎碎念\r\n\r\n- 08:00 测试\r\n");
        var updated = await service.AppendQuickThoughtAsync(
            date,
            new TimeOnly(9, 0),
            "新增");
        True(updated.Content.Contains("\r\n", StringComparison.Ordinal));
        True(updated.Content.Contains("- 09:00 新增", StringComparison.Ordinal));
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static async Task TestConflictOverwrite()
{
    var root = Path.Combine(Path.GetTempPath(), "ObsidianDiaryTests", Guid.NewGuid().ToString("N"));
    try
    {
        Directory.CreateDirectory(root);
        var settings = AppSettings.CreateDefault();
        settings.VaultPath = root;
        settings.Template =
        [
            new TemplateHeading(2, "今日完成"),
            new TemplateHeading(3, "工作"),
            new TemplateHeading(3, "生活"),
            new TemplateHeading(2, "碎碎念")
        ];
        var service = new DiaryFileService(() => settings);
        var date = new DateOnly(2026, 12, 7);
        var snapshot = await service.LoadAsync(date, createIfMissing: true);
        var section = snapshot.Document.Sections.First(item => item.Title == "工作");

        File.WriteAllText(
            snapshot.Path,
            """
            ## 今日完成

            外部会话正文

            ### 工作

            外部工作修改

            ### 生活

            外部生活修改

            ## 碎碎念
            """);

        var updated = await service.ReplaceBodyAsync(date, section.Identity, "软件版本");
        True(updated.Content.Contains("外部会话正文", StringComparison.Ordinal));
        True(updated.Content.Contains("软件版本", StringComparison.Ordinal));
        True(!updated.Content.Contains("外部工作修改", StringComparison.Ordinal));
        True(updated.Content.Contains("外部生活修改", StringComparison.Ordinal));
        True(updated.Content.Contains("### 工作", StringComparison.Ordinal));
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static Task TestSettings()
{
    var settings = new AppSettings
    {
        DailyFolder = "  /日记/  ",
        QuickCaptureHotkey = " ",
        Template = [new TemplateHeading(1, "无效"), new TemplateHeading(2, "今日完成")]
    }.Normalize();
    Equal("日记", settings.DailyFolder);
    Equal(AppSettings.DefaultHotkey, settings.QuickCaptureHotkey);
    Equal(AppSettings.DefaultMainWindowHotkey, settings.MainWindowHotkey);
    True(AppSettings.DefaultHotkey == "Ctrl+Shift+D");
    True(AppSettings.DefaultMainWindowHotkey == "Ctrl+Shift+Space");
    var migrated = new AppSettings
    {
        QuickCaptureHotkey = AppSettings.LegacyDefaultHotkey
    }.Normalize();
    Equal(AppSettings.DefaultHotkey, migrated.QuickCaptureHotkey);
    True(settings.Template.Any(item => item.Text == "碎碎念"));
    True(settings.Template.All(item => item.Level is >= 2 and <= 6));
    return Task.CompletedTask;
}

static async Task TestInPlaceRewrite()
{
    var root = Path.Combine(
        Path.GetTempPath(),
        "ObsidianDiaryTests",
        Guid.NewGuid().ToString("N"));
    var path = Path.Combine(root, "2026-12-08.md");
    try
    {
        Directory.CreateDirectory(root);
        await TextFileCodec.WriteAsync(path, "before", writeBom: false);
        await using var held = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);

        await TextFileCodec.WriteAsync(path, "after", writeBom: false);

        held.Position = 0;
        using var reader = new StreamReader(
            held,
            Encoding.UTF8,
            detectEncodingFromByteOrderMarks: true,
            leaveOpen: true);
        Equal("after", await reader.ReadToEndAsync());
        Equal(1, Directory.GetFiles(root, "*.md").Length);
        await held.DisposeAsync();
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static Task TestSettingsStore()
{
    var root = Path.Combine(
        Path.GetTempPath(),
        "ObsidianDiaryTests",
        Guid.NewGuid().ToString("N"));
    var path = Path.Combine(root, "settings.json");
    try
    {
        Directory.CreateDirectory(root);
        var store = new SettingsStore(path);
        var settings = AppSettings.CreateDefault();
        settings.VaultPath = Path.Combine(root, "vault");
        settings.PinWindowOnTop = true;
        settings.MainWindowHotkey = "Ctrl+Shift+Space";
        store.Save(settings);

        var loaded = store.Load();
        Equal(settings.VaultPath, loaded.VaultPath);
        True(loaded.PinWindowOnTop);
        Equal(settings.MainWindowHotkey, loaded.MainWindowHotkey);

        File.WriteAllText(path, "{");
        var recovered = store.Load();
        Equal(string.Empty, recovered.VaultPath);
        Equal(AppSettings.DefaultHotkey, recovered.QuickCaptureHotkey);
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
    return Task.CompletedTask;
}

static void True(bool condition, string? message = null)
{
    if (!condition)
    {
        throw new InvalidOperationException(message ?? "断言失败。");
    }
}

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        throw new InvalidOperationException($"期望：{expected}，实际：{actual}");
    }
}
