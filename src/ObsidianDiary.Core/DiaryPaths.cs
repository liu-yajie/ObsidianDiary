namespace ObsidianDiary.Core;

public sealed class DiaryPathResolver
{
    public string Resolve(AppSettings settings, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (string.IsNullOrWhiteSpace(settings.VaultPath))
        {
            throw new InvalidOperationException("尚未选择 Obsidian vault。");
        }
        if (!Path.IsPathFullyQualified(settings.VaultPath))
        {
            throw new InvalidOperationException("vault 必须是完整文件夹路径。");
        }

        var vault = Path.GetFullPath(settings.VaultPath);
        var dailyFolder = (settings.DailyFolder ?? string.Empty)
            .Trim()
            .Trim('\\', '/');
        if (dailyFolder.Length == 0 || Path.IsPathRooted(dailyFolder))
        {
            throw new InvalidOperationException("日记目录必须是 vault 内的相对路径。");
        }

        var baseDirectory = Path.GetFullPath(Path.Combine(vault, dailyFolder));
        if (!IsWithin(vault, baseDirectory))
        {
            throw new InvalidOperationException("日记目录不能超出 vault。");
        }

        var year = date.Year.ToString("0000");
        var yearDirectory = Path.GetFullPath(Path.Combine(baseDirectory, year));
        if (!IsWithin(baseDirectory, yearDirectory))
        {
            throw new InvalidOperationException("年份目录不能超出日记目录。");
        }

        return Path.Combine(yearDirectory, $"{date:yyyy-MM-dd}.md");
    }

    public string ResolveDailyDirectory(AppSettings settings) =>
        Path.GetDirectoryName(Resolve(settings, DateOnly.FromDateTime(DateTime.Today)))
        is { } yearDirectory
            ? Path.GetDirectoryName(yearDirectory) ?? yearDirectory
            : throw new InvalidOperationException("日记目录无效。");

    private static bool IsWithin(string root, string candidate)
    {
        var normalizedRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root))
            + Path.DirectorySeparatorChar;
        var normalizedCandidate = Path.GetFullPath(candidate);
        return normalizedCandidate.StartsWith(
            normalizedRoot,
            OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal);
    }
}
