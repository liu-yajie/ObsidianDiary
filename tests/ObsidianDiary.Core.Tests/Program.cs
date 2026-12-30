using System.Text;
using ObsidianDiary.Core;

var tests = new (string Name, Func<Task> Run)[]
{
    ("路径按年份生成", TestPaths),
    ("日记目录不能逃逸 vault", TestPathEscape),
    ("解析 Frontmatter、文首和多级标题", TestParse),
    ("读写名字和评分并保留其他属性", TestDiaryMetadata),
    ("名字评分按需写入并保留正文", TestDiaryMetadataFileService),
    ("只有名字或评分的日记不会被清理", TestMetadataOnlyLifecycle),
    ("代码块不识别标题", TestFence),
    ("只替换目标模块正文", TestReplaceBody),
    ("删除标题保留正文和子标题", TestDeleteHeading),
    ("子标题插入当前子树末尾", TestInsertChild),
    ("标题子树按同级顺序移动且不越过固定尾段", TestMoveHeadingSubtree),
    ("同父标题禁止重名", TestDuplicateHeadings),
    ("不同父标题允许同名", TestDifferentParentsCanShareTitle),
    ("碎碎念保留其他内容", TestQuickThoughts),
    ("时间格解析、可选内容与自动排序", TestTimeGridMarkdown),
    ("时间格写入碎碎念后并保持稀疏", TestTimeGridFileService),
    ("正文待办显示与快捷编辑", TestChecklistEditing),
    ("未完成待办跨天进入同名标题", TestTaskRollover),
    ("只有标题和 Frontmatter 不算正文", TestContentDetection),
    ("空标题日记不落盘且首次正文才创建", TestOutlineOnlyLifecycle),
    ("加载与启动清理历史空标题日记", TestDeleteExistingOutlineOnly),
    ("CRLF 和碎碎念模板", TestFileService),
    ("冲突时只覆盖目标模块", TestConflictOverwrite),
    ("外部打开文件时原位覆盖", TestInPlaceRewrite),
    ("设置规范化", TestSettings),
    ("时间格类别默认映射与规范化", TestTimeGridCategories),
    ("固定模块名称可配置并兼容历史名称", TestConfigurableModuleHeadings),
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

static Task TestDiaryMetadata()
{
    var date = new DateOnly(2026, 11, 18);
    const string original =
        "---\r\n"
        + "title: '旧名字'\r\n"
        + "rating: 8\r\n"
        + "tags:\r\n"
        + "  - 日记\r\n"
        + "---\r\n"
        + "\r\n"
        + "## 做了什么\r\n"
        + "\r\n正文保持原样";
    var metadata = DiaryMetadataMarkdown.Read(original);
    Equal("旧名字", metadata.Title);
    Equal<int?>(8, metadata.Rating);
    True(metadata.HasUserMetadata);

    var renamed = DiaryMetadataMarkdown.SetTitle(original, date, "  格记：开发 #1  ");
    Equal("格记：开发 #1", DiaryMetadataMarkdown.Read(renamed).Title);
    Equal<int?>(8, DiaryMetadataMarkdown.Read(renamed).Rating);
    True(renamed.Contains("title: \"格记：开发 #1\"\r\n", StringComparison.Ordinal));
    True(renamed.Contains("tags:\r\n  - 日记\r\n", StringComparison.Ordinal));
    True(renamed.Contains("\r\n\r\n## 做了什么\r\n\r\n正文保持原样", StringComparison.Ordinal));
    True(!renamed.Replace("\r\n", string.Empty, StringComparison.Ordinal).Contains('\n'));

    var withoutRating = DiaryMetadataMarkdown.SetRating(renamed, date, null);
    Equal("格记：开发 #1", DiaryMetadataMarkdown.Read(withoutRating).Title);
    Equal<int?>(null, DiaryMetadataMarkdown.Read(withoutRating).Rating);
    True(!withoutRating.Contains("rating:", StringComparison.Ordinal));
    True(withoutRating.Contains("tags:\r\n  - 日记\r\n", StringComparison.Ordinal));

    var plain = "## Success\n\n正文\n";
    var rated = DiaryMetadataMarkdown.SetRating(plain, date, 6);
    True(rated.StartsWith("---\ndate: 2026-11-18\nrating: 6\n---\n", StringComparison.Ordinal));
    var titled = DiaryMetadataMarkdown.SetTitle(rated, date, "格记开发");
    True(titled.StartsWith(
        "---\ndate: 2026-11-18\ntitle: 格记开发\nrating: 6\n---\n",
        StringComparison.Ordinal));
    Equal("格记开发", DiaryMetadataMarkdown.Read(titled).Title);
    Equal<int?>(6, DiaryMetadataMarkdown.Read(titled).Rating);
    True(titled.EndsWith("## Success\n\n正文\n", StringComparison.Ordinal));

    foreach (var invalid in new[] { 0, 11, -1 })
    {
        var rejected = false;
        try
        {
            _ = DiaryMetadataMarkdown.SetRating(plain, date, invalid);
        }
        catch (ArgumentOutOfRangeException)
        {
            rejected = true;
        }
        True(rejected, $"评分 {invalid} 应被拒绝。");
    }
    return Task.CompletedTask;
}

static async Task TestDiaryMetadataFileService()
{
    var root = Path.Combine(
        Path.GetTempPath(),
        "ObsidianDiaryTests",
        Guid.NewGuid().ToString("N"));
    try
    {
        var settings = AppSettings.CreateDefault();
        settings.VaultPath = root;
        Directory.CreateDirectory(root);
        var service = new DiaryFileService(() => settings);
        var date = new DateOnly(2026, 12, 30);
        var path = new DiaryPathResolver().Resolve(settings, date);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        const string body = "## 做了什么\r\n\r\n保留正文";
        await File.WriteAllTextAsync(path, body, new UTF8Encoding(false));

        var titled = await service.ReplaceTitleAsync(date, "年底整理");
        Equal("年底整理", titled.Metadata.Title);
        Equal<int?>(null, titled.Metadata.Rating);
        True(titled.Content.EndsWith(body, StringComparison.Ordinal));
        True(titled.Content.Contains("\r\n", StringComparison.Ordinal));

        var rated = await service.ReplaceRatingAsync(date, 7);
        Equal("年底整理", rated.Metadata.Title);
        Equal<int?>(7, rated.Metadata.Rating);
        True(rated.Content.EndsWith(body, StringComparison.Ordinal));
        var disk = await File.ReadAllTextAsync(path);
        Equal(rated.Content, disk);

        var clearedTitle = await service.ReplaceTitleAsync(date, "  ");
        Equal<string?>(null, clearedTitle.Metadata.Title);
        Equal<int?>(7, clearedTitle.Metadata.Rating);
        True(!clearedTitle.Content.Contains("title:", StringComparison.Ordinal));
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static async Task TestMetadataOnlyLifecycle()
{
    var root = Path.Combine(
        Path.GetTempPath(),
        "ObsidianDiaryTests",
        Guid.NewGuid().ToString("N"));
    try
    {
        var settings = AppSettings.CreateDefault();
        settings.VaultPath = root;
        Directory.CreateDirectory(root);
        var service = new DiaryFileService(() => settings);
        var date = new DateOnly(2027, 1, 1);
        var path = new DiaryPathResolver().Resolve(settings, date);

        var titled = await service.ReplaceTitleAsync(date, "新年的第一天");
        True(titled.Existed);
        True(File.Exists(path));
        Equal("新年的第一天", titled.Metadata.Title);
        Equal<int?>(null, titled.Metadata.Rating);
        Equal(0, (await service.DeleteEmptyDiariesAsync()).Count);
        var reloaded = await service.LoadAsync(date, createIfMissing: false);
        True(reloaded.Existed);
        Equal("新年的第一天", reloaded.Metadata.Title);

        var cleared = await service.ReplaceTitleAsync(date, null);
        True(!cleared.Existed);
        True(!File.Exists(path));

        var rated = await service.ReplaceRatingAsync(date, 10);
        True(File.Exists(path));
        Equal<int?>(10, rated.Metadata.Rating);
        Equal(0, (await service.DeleteEmptyDiariesAsync()).Count);
        var clearedRating = await service.ReplaceRatingAsync(date, null);
        True(!clearedRating.Existed);
        True(!File.Exists(path));
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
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

static Task TestMoveHeadingSubtree()
{
    const string markdown = """
        ## 今日完成

        今天正文

        ### 工作

        工作正文

        ### 学习

        学习正文

        ## 想法

        想法正文

        ## 碎碎念

        - 09:00 想法

        ## 时间格

        - 🟨 09:00–09:30　学习
        """;
    var document = DiaryMarkdown.Parse(markdown);
    var today = document.Sections.First(section => section.Title == "今日完成");
    var movedToday = document.MoveHeading(today.Identity, 1);
    True(movedToday.Moved);
    var reparsed = DiaryMarkdown.Parse(movedToday.Content);
    Equal("想法", reparsed.Sections.First(section => !section.IsPreamble).Title);
    var nested = reparsed.Sections
        .Where(section => section.Level == 3)
        .Select(section => section.Title)
        .ToList();
    Equal("工作,学习", string.Join(",", nested));
    True(reparsed.Content.IndexOf("## 想法", StringComparison.Ordinal)
        < reparsed.Content.IndexOf("## 今日完成", StringComparison.Ordinal));
    True(reparsed.Content.IndexOf("今天正文", StringComparison.Ordinal)
        < reparsed.Content.IndexOf("工作正文", StringComparison.Ordinal));
    True(reparsed.Content.IndexOf("今天正文", StringComparison.Ordinal)
        < reparsed.Content.IndexOf("学习正文", StringComparison.Ordinal));

    var work = reparsed.Sections.First(section => section.Title == "工作");
    var movedWork = reparsed.MoveHeading(work.Identity, 1);
    True(movedWork.Moved);
    var reorderedChildren = DiaryMarkdown.Parse(movedWork.Content).Sections
        .Where(section => section.Level == 3)
        .Select(section => section.Title)
        .ToList();
    Equal("学习,工作", string.Join(",", reorderedChildren));
    var todayAgain = DiaryMarkdown.Parse(movedWork.Content).Sections
        .First(section => section.Title == "今日完成");
    True(!DiaryMarkdown.Parse(movedWork.Content).MoveHeading(todayAgain.Identity, 1).Moved);

    var fixedQuick = reparsed.Sections.First(section => section.IsQuickThoughts);
    True(!reparsed.MoveHeading(fixedQuick.Identity, -1).Moved);
    var inserted = reparsed.InsertHeading(null, child: false, "新增标题");
    var insertedDocument = DiaryMarkdown.Parse(inserted.Content);
    var insertedIndex = insertedDocument.Content.IndexOf("## 新增标题", StringComparison.Ordinal);
    True(insertedIndex < insertedDocument.Content.IndexOf("## 碎碎念", StringComparison.Ordinal));
    True(insertedIndex < insertedDocument.Content.IndexOf("## 时间格", StringComparison.Ordinal));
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

static Task TestTimeGridMarkdown()
{
    Equal(9 * 60, TimeGridMarkdown.GetHalfHourStart(new DateTime(2026, 12, 29, 9, 29, 0)));
    Equal(9 * 60 + 30, TimeGridMarkdown.GetHalfHourStart(new DateTime(2026, 12, 29, 9, 30, 0)));
    Equal(23 * 60 + 30, TimeGridMarkdown.GetHalfHourStart(new DateTime(2026, 12, 29, 23, 59, 0)));
    Equal(
        10 * 60,
        TimeGridMarkdown.FindNearestAvailableStart(
            new DateTime(2026, 12, 29, 11, 12, 0),
            [9 * 60, 10 * 60 + 30, 11 * 60]));
    Equal(
        -1,
        TimeGridMarkdown.FindNearestAvailableStart(
            new DateTime(2026, 12, 29, 23, 50, 0),
            Enumerable.Range(0, 48).Select(index => index * 30)));

    const string body = """
        - 🟪 14:30–15:00　娱乐
        - 🟧 09:00–09:30　工作｜整理需求｜补充说明
        用户手工写的其他内容
        - 🟨 23:30–24:00　学习
        - 🟦 10:00–10:30　生活｜午餐
        """;
    var entries = TimeGridMarkdown.Parse(body);
    Equal(5, entries.Count);
    Equal(4, entries.Count(entry => entry.IsStructured));
    var work = entries.First(entry => entry.Category == "工作");
    Equal("09:00", work.StartLabel);
    Equal("09:30", work.EndLabel);
    Equal("整理需求｜补充说明", work.Content);
    var study = entries.First(entry => entry.Category == "学习");
    Equal("23:30", study.StartLabel);
    Equal("24:00", study.EndLabel);
    Equal("用户手工写的其他内容", entries.Single(entry => !entry.IsStructured).Raw);

    var serialized = TimeGridMarkdown.Serialize(entries);
    var lines = serialized.Split('\n');
    Equal("- 🟧 09:00–09:30　工作｜整理需求｜补充说明", lines[0]);
    Equal("- 🟦 10:00–10:30　生活｜午餐", lines[1]);
    Equal("- 🟪 14:30–15:00　娱乐", lines[2]);
    Equal("- 🟨 23:30–24:00　学习", lines[3]);
    Equal("用户手工写的其他内容", lines[4]);

    var movable = DiaryMarkdown.Parse("""
        ## 碎碎念

        - 09:00 想法

        ## 时间格

        - 🟨 09:00–09:30　学习

        ## 附录

        保留内容
        """);
    var moved = movable.ReplaceTimeGrid("- 🟧 10:00–10:30　工作");
    True(moved.EndsWith(
        "## 时间格\n\n- 🟧 10:00–10:30　工作\n",
        StringComparison.Ordinal));
    True(moved.Contains("## 附录\n\n保留内容", StringComparison.Ordinal));
    var added = DiaryMarkdown.Parse("""
        ## 碎碎念

        - 09:00 想法

        ## 时间格

        - 🟨 09:00–09:30　学习
        """).InsertHeading(null, child: false, "新标题");
    True(added.Content.IndexOf("## 新标题", StringComparison.Ordinal)
        < added.Content.IndexOf("## 时间格", StringComparison.Ordinal));
    return Task.CompletedTask;
}

static Task TestChecklistEditing()
{
    const string todo = "\u3000\u200B ";
    const string done = "\u3000\u200C ";
    const string markdown = "- [ ] 买菜\n- [x] 整理需求\n普通文字";
    var editor = ChecklistMarkdown.ToEditorText(markdown);
    Equal(todo + "买菜\n" + done + "整理需求\n普通文字", editor);
    Equal(markdown, ChecklistMarkdown.ToMarkdownText(editor));

    var created = ChecklistMarkdown.ToggleTaskAtCaret("写周报", 2);
    True(created.Handled);
    Equal(todo + "写周报", created.Text);
    Equal(5, created.CaretIndex);

    var completed = ChecklistMarkdown.ToggleTaskAtCaret(created.Text, created.CaretIndex);
    Equal(done + "写周报", completed.Text);

    var next = ChecklistMarkdown.ContinueWithEnter(todo + "买菜", todo.Length + 2);
    True(next.Handled);
    Equal(todo + "买菜\n" + todo, next.Text);
    Equal(todo.Length + 2 + 1 + todo.Length, next.CaretIndex);

    var exited = ChecklistMarkdown.ContinueWithEnter(todo, todo.Length);
    True(exited.Handled);
    Equal(string.Empty, exited.Text);
    Equal(0, exited.CaretIndex);

    var plain = ChecklistMarkdown.RemovePrefixFromBackspace(todo + "买菜", todo.Length);
    True(plain.Handled);
    Equal("买菜", plain.Text);
    Equal(0, plain.CaretIndex);

    var expanded = ChecklistMarkdown.TryExpandShorthand("[]", 2, " ");
    True(expanded.Handled);
    Equal(todo, expanded.Text);
    Equal(todo.Length, expanded.CaretIndex);

    const string fenced = "```\n- [ ] 示例\n```";
    Equal(fenced, ChecklistMarkdown.ToEditorText(fenced));
    Equal(fenced, ChecklistMarkdown.ToMarkdownText(fenced));

    Equal(9, TaskColorPalette.Options.Count);
    var appearance = AppSettings.CreateDefault();
    Equal(TaskColorPalette.DefaultAccent, appearance.CompletedTaskColor);
    appearance.CompletedTaskColor = "#0D9488";
    Equal("#0D9488", appearance.Normalize().CompletedTaskColor);
    appearance.CompletedTaskColor = "not-a-color";
    Equal(TaskColorPalette.DefaultAccent, appearance.Normalize().CompletedTaskColor);
    return Task.CompletedTask;
}

static async Task TestTaskRollover()
{
    var root = Path.Combine(
        Path.GetTempPath(),
        "ObsidianDiaryTests",
        Guid.NewGuid().ToString("N"));
    try
    {
        var settings = AppSettings.CreateDefault();
        settings.VaultPath = Path.Combine(root, "vault");
        var resolver = new DiaryPathResolver();
        var diary = new DiaryFileService(() => settings, resolver);
        var rollover = new DiaryTaskRolloverService(() => settings, diary, resolver);

        var day29 = new DateOnly(2026, 12, 29);
        var day30 = new DateOnly(2026, 12, 30);
        var day31 = new DateOnly(2026, 12, 31);
        var path29 = resolver.Resolve(settings, day29);
        var path30 = resolver.Resolve(settings, day30);
        var path31 = resolver.Resolve(settings, day31);
        Directory.CreateDirectory(Path.GetDirectoryName(path29)!);

        await File.WriteAllTextAsync(
            path29,
            "## 工作\n\n- [ ] 旧事项\n");
        var source30 =
            "## 工作\r\n\r\n今天重点\r\n- [ ] 整理需求\r\n- [x] 已发邮件\r\n\r\n"
            + "```text\r\n- [ ] 代码示例\r\n```\r\n\r\n"
            + "## 生活\r\n\r\n- [ ] 买牛奶\r\n";
        await File.WriteAllBytesAsync(
            path30,
            new UTF8Encoding(true).GetPreamble()
            .Concat(new UTF8Encoding(true).GetBytes(source30))
            .ToArray());
        await File.WriteAllTextAsync(
            path31,
            "## 工作\n\n- [ ] 今日原有\n\n## 学习\n\n## 碎碎念\n");

        var result = await rollover.RolloverAsync(day31);
        Equal(3, result.MovedTaskCount);
        Equal(2, result.ChangedSourceFileCount);
        True(!File.Exists(path29));

        var sourceAfter = TextFileCodec.Decode(await File.ReadAllBytesAsync(path30));
        True(sourceAfter.HasUtf8Bom);
        True(sourceAfter.Content.Contains("\r\n", StringComparison.Ordinal));
        True(sourceAfter.Content.Contains("- [x] 已发邮件", StringComparison.Ordinal));
        True(sourceAfter.Content.Contains("今天重点", StringComparison.Ordinal));
        True(!sourceAfter.Content.Contains("- [ ] 整理需求", StringComparison.Ordinal));
        True(sourceAfter.Content.Contains("- [ ] 代码示例", StringComparison.Ordinal));

        var target = await diary.LoadAsync(day31, createIfMissing: true);
        var work = target.Document.Sections.Single(section => section.Title == "工作");
        Equal(
            "- [ ] 今日原有\n- [ ] 旧事项\n- [ ] 整理需求",
            target.Document.EditorBody(work));
        var life = target.Document.Sections.Single(section => section.Title == "生活");
        Equal("- [ ] 买牛奶", target.Document.EditorBody(life));
        True(!target.Content.Contains("已发邮件", StringComparison.Ordinal));
        True(!target.Content.Contains("昨天", StringComparison.Ordinal));
        True(
            life.HeadingStart
            < target.Document.Sections.First(section => section.IsQuickThoughts).HeadingStart);
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static async Task TestTimeGridFileService()
{
    var root = Path.Combine(
        Path.GetTempPath(),
        "ObsidianDiaryTests",
        Guid.NewGuid().ToString("N"));
    try
    {
        Directory.CreateDirectory(root);
        var settings = AppSettings.CreateDefault();
        settings.VaultPath = root;
        var service = new DiaryFileService(() => settings);
        var date = new DateOnly(2026, 12, 29);

        var draft = await service.LoadAsync(date, createIfMissing: true);
        True(!draft.Existed);
        const string unsorted = """
            - 🟦 10:00–10:30　生活｜午餐
            - 🟧 09:00–09:30　工作
            """;
        var withGrid = await service.ReplaceTimeGridAsync(
            date,
            unsorted,
            draft.Content);
        True(withGrid.Existed);
        True(File.Exists(withGrid.Path));
        True(withGrid.Content.IndexOf("## 碎碎念", StringComparison.Ordinal)
            < withGrid.Content.IndexOf("## 时间格", StringComparison.Ordinal));
        var timeGridStart = withGrid.Content.IndexOf("## 时间格", StringComparison.Ordinal);
        var timeGrid = withGrid.Content[timeGridStart..];
        True(timeGrid.Contains(
            "- 🟧 09:00–09:30　工作\n- 🟦 10:00–10:30　生活｜午餐",
            StringComparison.Ordinal));
        True(!timeGrid.Contains("09:30–10:00", StringComparison.Ordinal));

        var cleared = await service.ReplaceTimeGridAsync(
            date,
            string.Empty,
            withGrid.Content);
        True(!cleared.Existed);
        True(!File.Exists(withGrid.Path));
        True(!cleared.Content.Contains("## 时间格", StringComparison.Ordinal));

        var withThought = await service.AppendQuickThoughtAsync(
            date,
            new TimeOnly(8, 5),
            "保留这条碎碎念");
        var withBoth = await service.ReplaceTimeGridAsync(
            date,
            "- 🟩 08:30–09:00　运动",
            withThought.Content);
        var gridRemoved = await service.ReplaceTimeGridAsync(
            date,
            string.Empty,
            withBoth.Content);
        True(gridRemoved.Existed);
        True(File.Exists(withBoth.Path));
        True(gridRemoved.Content.Contains("保留这条碎碎念", StringComparison.Ordinal));
        True(!gridRemoved.Content.Contains("## 时间格", StringComparison.Ordinal));
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static Task TestContentDetection()
{
    True(!DiaryMarkdown.Parse(
        "---\ntags: [日记]\n---\n## 今日完成\n### 工作\n\n## 碎碎念\n").HasContent);
    True(DiaryMarkdown.Parse(
        "## 今日完成\n\n完成了一件事\n\n## 碎碎念\n").HasContent);
    True(!DiaryMarkdown.Parse(
        "---\ntags: [日记]\n---\n\n").HasContent);
    True(DiaryMarkdown.Parse(
        "## 今日完成\n\n```md\n## 代码示例\n```\n").HasContent);
    return Task.CompletedTask;
}

static async Task TestOutlineOnlyLifecycle()
{
    var root = Path.Combine(
        Path.GetTempPath(),
        "ObsidianDiaryTests",
        Guid.NewGuid().ToString("N"));
    try
    {
        Directory.CreateDirectory(root);
        var settings = AppSettings.CreateDefault();
        settings.VaultPath = root;
        var service = new DiaryFileService(() => settings);
        var date = new DateOnly(2026, 12, 28);

        var draft = await service.LoadAsync(date, createIfMissing: true);
        True(!draft.Existed);
        True(!File.Exists(draft.Path));
        True(draft.Content.Contains("## 今日完成", StringComparison.Ordinal));

        var renamedSection = draft.Document.Sections.First(
            section => section.Title == "今日完成");
        var renamed = await service.ReplaceHeadingAsync(
            date,
            renamedSection.Identity,
            2,
            "今日进展",
            draft.Content);
        True(!renamed.Existed);
        True(!File.Exists(renamed.Path));
        True(renamed.Content.Contains("## 今日进展", StringComparison.Ordinal));

        var target = renamed.Document.Sections.First(
            section => section.Title == "今日进展");
        var withBody = await service.ReplaceBodyAsync(
            date,
            target.Identity,
            "第一段真正的内容",
            renamed.Content);
        True(withBody.Existed);
        True(File.Exists(withBody.Path));
        True(withBody.Content.Contains("## 今日进展", StringComparison.Ordinal));
        True(withBody.Content.Contains("第一段真正的内容", StringComparison.Ordinal));

        var savedTarget = withBody.Document.Sections.First(
            section => section.Title == "今日进展");
        var cleared = await service.ReplaceBodyAsync(
            date,
            savedTarget.Identity,
            " \n",
            withBody.Content);
        True(!cleared.Existed);
        True(!File.Exists(cleared.Path));
        True(cleared.Content.Contains("## 今日进展", StringComparison.Ordinal));

        var blankThought = await service.AppendQuickThoughtAsync(
            date,
            new TimeOnly(9, 0),
            "   ");
        True(!blankThought.Existed);
        True(!File.Exists(blankThought.Path));
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static async Task TestDeleteExistingOutlineOnly()
{
    var root = Path.Combine(
        Path.GetTempPath(),
        "ObsidianDiaryTests",
        Guid.NewGuid().ToString("N"));
    try
    {
        Directory.CreateDirectory(root);
        var settings = AppSettings.CreateDefault();
        settings.VaultPath = root;
        var resolver = new DiaryPathResolver();
        var service = new DiaryFileService(() => settings);
        var outlineDate = new DateOnly(2026, 12, 11);
        var blankDate = new DateOnly(2026, 12, 13);
        var metadataOutlineDate = new DateOnly(2026, 12, 14);
        var bodyDate = new DateOnly(2026, 12, 28);
        var outlinePath = resolver.Resolve(settings, outlineDate);
        var blankPath = resolver.Resolve(settings, blankDate);
        var metadataOutlinePath = resolver.Resolve(settings, metadataOutlineDate);
        var bodyPath = resolver.Resolve(settings, bodyDate);
        var directory = Path.GetDirectoryName(outlinePath)!;
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(outlinePath, "## 今日完成\n### 工作\n## 碎碎念\n");
        await File.WriteAllTextAsync(blankPath, " \r\n\r\n");
        await File.WriteAllTextAsync(
            metadataOutlinePath,
            "---\ntags: [日记]\n---\n## 今日完成\n## 碎碎念\n");
        const string bodyContent = "## 今日完成\n\n保留了正文\n";
        await File.WriteAllTextAsync(bodyPath, bodyContent);
        var unrelatedPath = Path.Combine(directory, "临时清单.md");
        await File.WriteAllTextAsync(unrelatedPath, "## 待办\n");

        var loadedOutline = await service.LoadAsync(outlineDate, createIfMissing: false);
        True(!loadedOutline.Existed);
        True(!File.Exists(outlinePath));

        var deleted = await service.DeleteEmptyDiariesAsync();
        Equal(2, deleted.Count);
        True(!File.Exists(blankPath));
        True(!File.Exists(metadataOutlinePath));
        True(File.Exists(bodyPath));
        Equal(bodyContent, await File.ReadAllTextAsync(bodyPath));
        True(File.Exists(unrelatedPath));
        Equal("## 待办\n", await File.ReadAllTextAsync(unrelatedPath));
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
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
        True(!snapshot.Existed);
        True(!File.Exists(snapshot.Path));
        True(snapshot.Content.Contains("## 今日完成", StringComparison.Ordinal));

        var created = await service.AppendQuickThoughtAsync(
            date,
            new TimeOnly(8, 0),
            "初始内容");
        True(created.Existed);
        True(File.Exists(created.Path));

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
        var created = await service.AppendQuickThoughtAsync(
            date,
            new TimeOnly(8, 0),
            "初始内容");
        True(created.Existed);
        var snapshot = await service.LoadAsync(date, createIfMissing: false);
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

static async Task TestTimeGridCategories()
{
    var defaults = AppSettings.CreateDefault().TimeGridCategories;
    Equal(6, defaults.Count);
    Equal("学习:🟨", defaults[0].Name + ":" + defaults[0].Marker);
    Equal("生活:🟦", defaults[1].Name + ":" + defaults[1].Marker);
    Equal("运动:🟩", defaults[2].Name + ":" + defaults[2].Marker);
    Equal("工作:🟧", defaults[3].Name + ":" + defaults[3].Marker);
    Equal("娱乐:🟪", defaults[4].Name + ":" + defaults[4].Marker);
    Equal("其他:🟫", defaults[5].Name + ":" + defaults[5].Marker);
    Equal(9, TimeGridPalette.Colors.Count);

    var normalized = new AppSettings
    {
        TimeGridCategories =
        [
            new TimeGridCategory(" 学习 ", "🟨"),
            new TimeGridCategory("工作", "🟧"),
            new TimeGridCategory("学习", "🟥"),
            new TimeGridCategory("重复颜色", "🟧"),
            new TimeGridCategory(" ", "🟩"),
            new TimeGridCategory("无效颜色", "X")
        ]
    }.Normalize();
    Equal(2, normalized.TimeGridCategories.Count);
    Equal("学习:🟨", normalized.TimeGridCategories[0].Name
        + ":" + normalized.TimeGridCategories[0].Marker);
    Equal("工作:🟧", normalized.TimeGridCategories[1].Name
        + ":" + normalized.TimeGridCategories[1].Marker);

    var clone = normalized.Clone();
    clone.TimeGridCategories[0] = new TimeGridCategory("专注", "🟥");
    Equal("学习", normalized.TimeGridCategories[0].Name);

    var root = Path.Combine(
        Path.GetTempPath(),
        "ObsidianDiaryTests",
        Guid.NewGuid().ToString("N"));
    var path = Path.Combine(root, "settings.json");
    try
    {
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(
            path,
            "{\"Version\":1,\"VaultPath\":\"\",\"Template\":[]}");
        var migrated = new SettingsStore(path).Load();
        Equal(6, migrated.TimeGridCategories.Count);
        Equal("学习:🟨", migrated.TimeGridCategories[0].Name
            + ":" + migrated.TimeGridCategories[0].Marker);
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static async Task TestConfigurableModuleHeadings()
{
    var settings = AppSettings.CreateDefault();
    settings.RenameQuickThoughtsHeading("随手记");
    settings.RenameTimeGridHeading("时间账本");
    settings.Normalize();
    Equal("随手记", settings.QuickThoughtsHeading);
    Equal("时间账本", settings.TimeGridHeading);
    True(settings.QuickThoughtsHeadingAliases.Contains("碎碎念"));
    True(settings.QuickThoughtsHeadingAliases.Contains("随手记"));
    True(settings.TimeGridHeadingAliases.Contains("时间格"));
    True(settings.TimeGridHeadingAliases.Contains("时间账本"));
    Equal(1, settings.Template.Count(item => item.Text == "随手记"));
    True(!settings.Template.Any(item => item.Text == "碎碎念"));

    settings.RenameQuickThoughtsHeading("日志");
    settings.Normalize();
    True(settings.QuickThoughtsHeadingAliases.Contains("随手记"));
    var configured = DiaryMarkdown.Parse(
        "## 日志\n\n- 08:00 新内容\n\n## 时间账本\n\n- 🟨 08:00–08:30　学习",
        settings.ModuleNames);
    True(configured.Sections[0].IsQuickThoughts);
    True(configured.Sections[1].IsTimeGrid);

    var historical = DiaryMarkdown.Parse(
        "## 碎碎念\n\n- 07:00 旧内容\n\n## 随手记\n\n- 08:00 二次改名后的历史内容\n\n## 时间格\n",
        settings.ModuleNames);
    Equal(2, historical.Sections.Count(section => section.IsQuickThoughts));
    True(historical.Sections.Last().IsTimeGrid);

    var root = Path.Combine(
        Path.GetTempPath(),
        "ObsidianDiaryTests",
        Guid.NewGuid().ToString("N"));
    try
    {
        Directory.CreateDirectory(root);
        settings.VaultPath = root;
        var service = new DiaryFileService(() => settings);
        var date = new DateOnly(2026, 12, 29);
        var draft = await service.LoadAsync(date, createIfMissing: true);
        True(draft.Content.Contains("## 日志", StringComparison.Ordinal));
        True(!draft.Content.Contains("## 碎碎念", StringComparison.Ordinal));
        var withThought = await service.AppendQuickThoughtAsync(
            date,
            new TimeOnly(9, 0),
            "新名称记录");
        True(withThought.Content.Contains("## 日志", StringComparison.Ordinal));
        var withGrid = await service.ReplaceTimeGridAsync(
            date,
            "- 🟦 09:00–09:30　生活",
            withThought.Content);
        True(withGrid.Content.Contains("## 时间账本", StringComparison.Ordinal));
        True(withGrid.Document.Sections.Any(section => section.IsQuickThoughts));
        True(withGrid.Document.Sections.Any(section => section.IsTimeGrid));

        var legacyDate = date.AddDays(-1);
        var legacyPath = new DiaryPathResolver().Resolve(settings, legacyDate);
        Directory.CreateDirectory(Path.GetDirectoryName(legacyPath)!);
        await File.WriteAllTextAsync(
            legacyPath,
            "## 碎碎念\n\n- 07:00 旧名称\n\n## 时间格\n\n- 🟨 07:00–07:30　学习");
        var legacy = await service.LoadAsync(legacyDate, createIfMissing: false);
        True(legacy.Document.Sections.Any(section => section.IsQuickThoughts));
        True(legacy.Document.Sections.Any(section => section.IsTimeGrid));
        var legacyUpdated = await service.AppendQuickThoughtAsync(
            legacyDate,
            new TimeOnly(8, 0),
            "继续使用旧标题");
        True(legacyUpdated.Content.Contains("## 碎碎念", StringComparison.Ordinal));
        True(!legacyUpdated.Content.Contains("## 日志", StringComparison.Ordinal));
        var legacyGrid = await service.ReplaceTimeGridAsync(
            legacyDate,
            "- 🟦 08:00–08:30　生活",
            legacyUpdated.Content);
        True(legacyGrid.Content.Contains("## 时间格", StringComparison.Ordinal));
        True(!legacyGrid.Content.Contains("## 时间账本", StringComparison.Ordinal));

        var conflictDate = date.AddDays(-2);
        var conflictPath = new DiaryPathResolver().Resolve(settings, conflictDate);
        var conflictContent =
            "## 记录\n\n普通内容\n\n## 日志\n\n- 06:00 旧记录\n\n## 时间账本\n\n- 🟨 06:00–06:30　学习";
        await File.WriteAllTextAsync(conflictPath, conflictContent);

        var sourceNames = settings.ModuleNames;
        var renamedSettings = settings.Clone();
        renamedSettings.RenameQuickThoughtsHeading("记录");
        renamedSettings.RenameTimeGridHeading("用时");
        renamedSettings.Normalize();
        var migrationResult = await new DiaryModuleMigrationService().RenameAsync(
            renamedSettings,
            sourceNames);
        Equal(3, migrationResult.ScannedFiles);
        Equal(2, migrationResult.UpdatedFiles);
        Equal(1, migrationResult.Conflicts.Count);
        Equal(0, migrationResult.Failures.Count);
        True(migrationResult.Conflicts[0].Path.EndsWith(
            $"{conflictDate:yyyy-MM-dd}.md",
            StringComparison.Ordinal));
        Equal(conflictContent, await File.ReadAllTextAsync(conflictPath));
        True((await File.ReadAllTextAsync(withGrid.Path)).Contains(
            "## 记录",
            StringComparison.Ordinal));
        True((await File.ReadAllTextAsync(withGrid.Path)).Contains(
            "## 用时",
            StringComparison.Ordinal));
        var migratedLegacy = await File.ReadAllTextAsync(legacyPath);
        True(migratedLegacy.Contains("## 记录", StringComparison.Ordinal));
        True(migratedLegacy.Contains("## 用时", StringComparison.Ordinal));
        True(!migratedLegacy.Contains("## 碎碎念", StringComparison.Ordinal));
        True(!migratedLegacy.Contains("## 时间格", StringComparison.Ordinal));
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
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
        settings.TimeGridCategories =
        [
            new TimeGridCategory("专注", "🟥"),
            new TimeGridCategory("琐事", "🟫")
        ];
        store.Save(settings);

        var loaded = store.Load();
        Equal(settings.VaultPath, loaded.VaultPath);
        True(loaded.PinWindowOnTop);
        Equal(settings.MainWindowHotkey, loaded.MainWindowHotkey);
        Equal(2, loaded.TimeGridCategories.Count);
        Equal("专注:🟥", loaded.TimeGridCategories[0].Name
            + ":" + loaded.TimeGridCategories[0].Marker);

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
