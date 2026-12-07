using System.Text;

namespace ObsidianDiary.App;

internal static class AppLog
{
    private const long MaxBytes = 1_048_576;
    private static readonly object Gate = new();

    public static void Write(string message)
    {
        try
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ObsidianJournal",
                "logs");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, "app.log");
            if (File.Exists(path) && new FileInfo(path).Length >= MaxBytes)
            {
                File.Move(
                    path,
                    Path.Combine(directory, "app.previous.log"),
                    overwrite: true);
            }

            lock (Gate)
            {
                File.AppendAllText(
                    path,
                    $"[{DateTimeOffset.Now:O}] {message}{Environment.NewLine}",
                    new UTF8Encoding(false));
            }
        }
        catch
        {
            // Logging must never interfere with the application.
        }
    }

    public static void Write(Exception exception, string context) =>
        Write($"{context}{Environment.NewLine}{exception}");
}

