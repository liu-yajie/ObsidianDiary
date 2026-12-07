namespace ObsidianDiary.Core;

public sealed record TemplateHeading(int Level, string Text);

public sealed class AppSettings
{
    public const string DefaultDailyFolder = "01每日记录";
    public const string DefaultHotkey = "Ctrl+Shift+D";
    public const string DefaultMainWindowHotkey = "Ctrl+Shift+Space";
    public const string LegacyDefaultHotkey = "Ctrl+Alt+J";
    public const string QuickThoughtsHeading = "碎碎念";

    public int Version { get; set; } = 1;
    public string VaultPath { get; set; } = string.Empty;
    public string DailyFolder { get; set; } = DefaultDailyFolder;
    public string QuickCaptureHotkey { get; set; } = DefaultHotkey;
    public string MainWindowHotkey { get; set; } = DefaultMainWindowHotkey;
    public bool StartWithWindows { get; set; }
    public bool PinWindowOnTop { get; set; }
    public List<TemplateHeading> Template { get; set; } = CreateDefaultTemplate();

    public static AppSettings CreateDefault() => new();

    public static List<TemplateHeading> CreateDefaultTemplate() =>
    [
        new(2, "今日完成"),
        new(2, "想法"),
        new(2, QuickThoughtsHeading)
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
            .ToList()
    };
}
