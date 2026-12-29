namespace ObsidianDiary.Core;

public sealed record TemplateHeading(int Level, string Text);

public sealed record TimeGridCategory(string Name, string Marker);

public sealed record TimeGridColor(string Marker, string Name);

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
    public const string QuickThoughtsHeading = "碎碎念";
    public const string TimeGridHeading = "时间格";

    public int Version { get; set; } = 1;
    public string VaultPath { get; set; } = string.Empty;
    public string DailyFolder { get; set; } = DefaultDailyFolder;
    public string QuickCaptureHotkey { get; set; } = DefaultHotkey;
    public string MainWindowHotkey { get; set; } = DefaultMainWindowHotkey;
    public bool StartWithWindows { get; set; }
    public bool PinWindowOnTop { get; set; }
    public List<TemplateHeading> Template { get; set; } = CreateDefaultTemplate();
    public List<TimeGridCategory> TimeGridCategories { get; set; } =
        CreateDefaultTimeGridCategories();

    public static AppSettings CreateDefault() => new();

    public static List<TemplateHeading> CreateDefaultTemplate() =>
    [
        new(2, "今日完成"),
        new(2, "想法"),
        new(2, QuickThoughtsHeading)
    ];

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

        Template ??= [];
        Template = Template
            .Where(item => item.Level is >= 2 and <= 6)
            .Where(item => !string.IsNullOrWhiteSpace(item.Text))
            .Select(item => item with { Text = item.Text.Trim() })
            .ToList();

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

    public AppSettings Clone() => new()
    {
        Version = Version,
        VaultPath = VaultPath,
        DailyFolder = DailyFolder,
        QuickCaptureHotkey = QuickCaptureHotkey,
        MainWindowHotkey = MainWindowHotkey,
        StartWithWindows = StartWithWindows,
        PinWindowOnTop = PinWindowOnTop,
        Template = Template
            .Select(item => new TemplateHeading(item.Level, item.Text))
            .ToList(),
        TimeGridCategories = TimeGridCategories
            .Select(item => new TimeGridCategory(item.Name, item.Marker))
            .ToList()
    };
}
