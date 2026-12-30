namespace ObsidianDiary.Core;

public sealed record TemplateHeading(int Level, string Text);

public sealed record TimeGridCategory(string Name, string Marker);

public sealed record TimeGridColor(string Marker, string Name);

public sealed record DiaryModuleNames(
    string QuickThoughts,
    string TimeGrid,
    IReadOnlyList<string> QuickThoughtsAliases,
    IReadOnlyList<string> TimeGridAliases)
{
    public static DiaryModuleNames Default { get; } = new(
        AppSettings.DefaultQuickThoughtsHeading,
        AppSettings.DefaultTimeGridHeading,
        [AppSettings.DefaultQuickThoughtsHeading],
        [AppSettings.DefaultTimeGridHeading]);

    public bool MatchesQuickThoughts(int level, string title) =>
        level == 2
        && QuickThoughtsAliases.Any(alias =>
            string.Equals(title, alias, StringComparison.Ordinal));

    public bool MatchesTimeGrid(int level, string title) =>
        level == 2
        && TimeGridAliases.Any(alias =>
            string.Equals(title, alias, StringComparison.Ordinal));
}

public static class TimeGridPalette
{
    public static IReadOnlyList<TimeGridColor> Colors { get; } =
    [
        new("🟥", "红色"),
        new("🟧", "橙色"),
        new("🟨", "黄色"),
        new("🟩", "绿色"),
        new("🟦", "蓝色"),
        new("🟪", "紫色"),
        new("🟫", "棕色"),
        new("⬛", "黑色"),
        new("⬜", "白色")
    ];

    public static bool IsMarker(string? marker) =>
        Colors.Any(color => string.Equals(color.Marker, marker, StringComparison.Ordinal));
}

public sealed class AppSettings
{
    public const string DefaultDailyFolder = "01每日记录";
    public const string DefaultHotkey = "Ctrl+Shift+D";
    public const string DefaultMainWindowHotkey = "Ctrl+Shift+Space";
    public const string LegacyDefaultHotkey = "Ctrl+Alt+J";
    public const string DefaultQuickThoughtsHeading = "碎碎念";
    public const string DefaultTimeGridHeading = "时间格";

    public int Version { get; set; } = 1;
    public string VaultPath { get; set; } = string.Empty;
    public string DailyFolder { get; set; } = DefaultDailyFolder;
    public string QuickCaptureHotkey { get; set; } = DefaultHotkey;
    public string MainWindowHotkey { get; set; } = DefaultMainWindowHotkey;
    public bool StartWithWindows { get; set; }
    public bool PinWindowOnTop { get; set; }
    public string QuickThoughtsHeading { get; set; } = DefaultQuickThoughtsHeading;
    public string TimeGridHeading { get; set; } = DefaultTimeGridHeading;
    public string CompletedTaskColor { get; set; } = TaskColorPalette.DefaultAccent;
    public List<string> QuickThoughtsHeadingAliases { get; set; } =
        [DefaultQuickThoughtsHeading];
    public List<string> TimeGridHeadingAliases { get; set; } =
        [DefaultTimeGridHeading];
    public List<TemplateHeading> Template { get; set; } = CreateDefaultTemplate();
    public List<TimeGridCategory> TimeGridCategories { get; set; } =
        CreateDefaultTimeGridCategories();

    public static AppSettings CreateDefault() => new();

    public static List<TemplateHeading> CreateDefaultTemplate() =>
    [
        new(2, "今日完成"),
        new(2, "想法"),
        new(2, DefaultQuickThoughtsHeading)
    ];

    public DiaryModuleNames ModuleNames => new(
        QuickThoughtsHeading,
        TimeGridHeading,
        QuickThoughtsHeadingAliases,
        TimeGridHeadingAliases);

    public static List<TimeGridCategory> CreateDefaultTimeGridCategories() =>
    [
        new("学习", "🟨"),
        new("生活", "🟦"),
        new("运动", "🟩"),
        new("工作", "🟧"),
        new("娱乐", "🟪"),
        new("其他", "🟫")
    ];

    public AppSettings Normalize()
    {
        DailyFolder = string.IsNullOrWhiteSpace(DailyFolder)
            ? DefaultDailyFolder
            : DailyFolder.Trim().Trim('\\', '/');
        QuickCaptureHotkey = string.IsNullOrWhiteSpace(QuickCaptureHotkey)
            || string.Equals(
                QuickCaptureHotkey.Trim(),
                LegacyDefaultHotkey,
                StringComparison.OrdinalIgnoreCase)
            ? DefaultHotkey
            : QuickCaptureHotkey.Trim();
        MainWindowHotkey = string.IsNullOrWhiteSpace(MainWindowHotkey)
            ? DefaultMainWindowHotkey
            : MainWindowHotkey.Trim();
        QuickThoughtsHeading = string.IsNullOrWhiteSpace(QuickThoughtsHeading)
            ? DefaultQuickThoughtsHeading
            : QuickThoughtsHeading.Trim();
        TimeGridHeading = string.IsNullOrWhiteSpace(TimeGridHeading)
            ? DefaultTimeGridHeading
            : TimeGridHeading.Trim();
        if (string.Equals(
                QuickThoughtsHeading,
                TimeGridHeading,
                StringComparison.Ordinal)
            || string.Equals(
                QuickThoughtsHeading,
                DefaultTimeGridHeading,
                StringComparison.Ordinal)
            || string.Equals(
                TimeGridHeading,
                DefaultQuickThoughtsHeading,
                StringComparison.Ordinal))
        {
            QuickThoughtsHeading = DefaultQuickThoughtsHeading;
            TimeGridHeading = DefaultTimeGridHeading;
        }
        QuickThoughtsHeadingAliases = NormalizeHeadingAliases(
            QuickThoughtsHeadingAliases,
            QuickThoughtsHeading,
            DefaultQuickThoughtsHeading);
        TimeGridHeadingAliases = NormalizeHeadingAliases(
            TimeGridHeadingAliases,
            TimeGridHeading,
            DefaultTimeGridHeading);
        CompletedTaskColor = TaskColorPalette.Normalize(CompletedTaskColor);

        Template ??= [];
        Template = Template
            .Where(item => item.Level is >= 2 and <= 6)
            .Where(item => !string.IsNullOrWhiteSpace(item.Text))
            .Select(item => item with { Text = item.Text.Trim() })
            .ToList();

        if (!string.Equals(
                QuickThoughtsHeading,
                DefaultQuickThoughtsHeading,
                StringComparison.Ordinal))
        {
            for (var index = 0; index < Template.Count; index++)
            {
                if (Template[index].Level == 2
                    && string.Equals(
                        Template[index].Text,
                        DefaultQuickThoughtsHeading,
                        StringComparison.Ordinal))
                {
                    Template[index] = Template[index] with { Text = QuickThoughtsHeading };
                }
            }
        }
        if (!Template.Any(item =>
                item.Level == 2
                && string.Equals(
                    item.Text,
                    QuickThoughtsHeading,
                    StringComparison.Ordinal)))
        {
            Template.Add(new TemplateHeading(2, QuickThoughtsHeading));
        }

        TimeGridCategories ??= CreateDefaultTimeGridCategories();
        var categoryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var categoryMarkers = new HashSet<string>(StringComparer.Ordinal);
        var normalizedCategories = new List<TimeGridCategory>();
        foreach (var category in TimeGridCategories)
        {
            if (category is null
                || string.IsNullOrWhiteSpace(category.Name)
                || category.Name.Contains('｜')
                || category.Name.Contains('\n')
                || category.Name.Contains('\r')
                || !TimeGridPalette.IsMarker(category.Marker))
            {
                continue;
            }

            var name = category.Name.Trim();
            if (!categoryNames.Add(name) || !categoryMarkers.Add(category.Marker))
            {
                continue;
            }
            normalizedCategories.Add(new TimeGridCategory(name, category.Marker));
        }
        TimeGridCategories = normalizedCategories;

        return this;
    }

    public void RenameQuickThoughtsHeading(string nextHeading)
    {
        nextHeading = nextHeading.Trim();
        var previousHeading = QuickThoughtsHeading;
        for (var index = 0; index < Template.Count; index++)
        {
            if (Template[index].Level == 2
                && (string.Equals(
                        Template[index].Text,
                        previousHeading,
                        StringComparison.Ordinal)
                    || string.Equals(
                        Template[index].Text,
                        DefaultQuickThoughtsHeading,
                        StringComparison.Ordinal)))
            {
                Template[index] = Template[index] with { Text = nextHeading };
            }
        }
        QuickThoughtsHeading = nextHeading;
        AddHeadingAlias(QuickThoughtsHeadingAliases, previousHeading, nextHeading);
    }

    public void RenameTimeGridHeading(string nextHeading)
    {
        nextHeading = nextHeading.Trim();
        var previousHeading = TimeGridHeading;
        TimeGridHeading = nextHeading;
        AddHeadingAlias(TimeGridHeadingAliases, previousHeading, nextHeading);
    }

    public AppSettings Clone() => new()
    {
        Version = Version,
        VaultPath = VaultPath,
        DailyFolder = DailyFolder,
        QuickCaptureHotkey = QuickCaptureHotkey,
        MainWindowHotkey = MainWindowHotkey,
        StartWithWindows = StartWithWindows,
        PinWindowOnTop = PinWindowOnTop,
        QuickThoughtsHeading = QuickThoughtsHeading,
        TimeGridHeading = TimeGridHeading,
        CompletedTaskColor = CompletedTaskColor,
        QuickThoughtsHeadingAliases = QuickThoughtsHeadingAliases.ToList(),
        TimeGridHeadingAliases = TimeGridHeadingAliases.ToList(),
        Template = Template
            .Select(item => new TemplateHeading(item.Level, item.Text))
            .ToList(),
        TimeGridCategories = TimeGridCategories
            .Select(item => new TimeGridCategory(item.Name, item.Marker))
            .ToList()
    };

    private static List<string> NormalizeHeadingAliases(
        IEnumerable<string>? aliases,
        string currentHeading,
        string defaultHeading)
    {
        var result = new List<string>();
        foreach (var heading in (aliases ?? [])
                     .Append(defaultHeading)
                     .Append(currentHeading))
        {
            if (string.IsNullOrWhiteSpace(heading))
            {
                continue;
            }
            var trimmed = heading.Trim();
            if (!result.Contains(trimmed, StringComparer.Ordinal))
            {
                result.Add(trimmed);
            }
        }
        return result;
    }

    private static void AddHeadingAlias(
        ICollection<string> aliases,
        params string[] headings)
    {
        foreach (var heading in headings)
        {
            if (!aliases.Contains(heading, StringComparer.Ordinal))
            {
                aliases.Add(heading);
            }
        }
    }
}
