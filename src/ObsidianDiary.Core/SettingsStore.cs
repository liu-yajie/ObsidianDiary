using System.Text.Json;

namespace ObsidianDiary.Core;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly string _path;

    public SettingsStore(string? path = null)
    {
        _path = path ?? GetDefaultPath();
    }

    public string Path => _path;

    public static string GetDefaultPath()
    {
        var overridePath = Environment.GetEnvironmentVariable(
            "OBSIDIAN_DIARY_SETTINGS");
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            return System.IO.Path.GetFullPath(overridePath);
        }
        return System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ObsidianJournal",
            "settings.json");
    }

    public AppSettings Load()
    {
        if (!File.Exists(_path))
        {
            return AppSettings.CreateDefault();
        }

        try
        {
            var json = File.ReadAllText(_path);
            return (JsonSerializer.Deserialize<AppSettings>(json, JsonOptions)
                    ?? AppSettings.CreateDefault())
                .Normalize();
        }
        catch (JsonException)
        {
            return AppSettings.CreateDefault();
        }
    }

    public void Save(AppSettings settings)
    {
        var normalized = settings.Normalize();
        var directory = System.IO.Path.GetDirectoryName(_path)
            ?? throw new InvalidOperationException("配置文件路径无效。");
        Directory.CreateDirectory(directory);

        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(normalized, JsonOptions));
        File.Move(temp, _path, overwrite: true);
    }
}
