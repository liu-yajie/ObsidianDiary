namespace ObsidianDiary.Core;

public sealed record TaskColorOption(string Name, string Accent, string Fill);

public static class TaskColorPalette
{
    public const string DefaultAccent = "#7C5CFC";

    public static IReadOnlyList<TaskColorOption> Options { get; } =
    [
        new("紫罗兰", DefaultAccent, "#F1EEFF"),
        new("蓝色", "#3B82F6", "#EAF2FF"),
        new("绿色", "#16A36A", "#E8F7EF"),
        new("青绿色", "#0D9488", "#E6F7F2"),
        new("橙色", "#E8792E", "#FFF1E6"),
        new("玫红", "#DB4B78", "#FDEBF1"),
        new("红色", "#D95252", "#FDECEC"),
        new("金棕", "#B7791F", "#FFF5DF"),
        new("石墨灰", "#5F6B7A", "#EEF1F4")
    ];

    public static TaskColorOption Find(string? accent)
    {
        var normalized = Normalize(accent);
        return Options.First(option =>
            string.Equals(option.Accent, normalized, StringComparison.Ordinal));
    }

    public static string Normalize(string? accent)
    {
        var candidate = (accent ?? string.Empty).Trim();
        return Options.Any(option =>
            string.Equals(option.Accent, candidate, StringComparison.OrdinalIgnoreCase))
            ? Options.First(option =>
                string.Equals(option.Accent, candidate, StringComparison.OrdinalIgnoreCase)).Accent
            : DefaultAccent;
    }
}
