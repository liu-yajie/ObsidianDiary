using System.Text;

namespace ObsidianDiary.Core;

public sealed record TextFileData(string Content, bool HasUtf8Bom, string NewLine)
{
    public static TextFileData Empty { get; } = new(string.Empty, false, "\n");
}

public static class TextFileCodec
{
    private static readonly UTF8Encoding Utf8NoBom = new(false, true);
    private static readonly UTF8Encoding Utf8WithBom = new(true, true);

    public static async Task<TextFileData> ReadAsync(
        string path,
        CancellationToken cancellationToken = default)
    {
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken);
        var hasBom = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble);
        var content = hasBom
            ? Encoding.UTF8.GetString(bytes, Encoding.UTF8.Preamble.Length,
                bytes.Length - Encoding.UTF8.Preamble.Length)
            : Encoding.UTF8.GetString(bytes);
        return new TextFileData(content, hasBom, DetectNewLine(content));
    }

    public static async Task WriteAtomicAsync(
        string path,
        string content,
        bool writeBom,
        CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(path)
            ?? throw new InvalidOperationException("目标文件没有有效目录。");
        Directory.CreateDirectory(directory);

        var encoding = writeBom ? Utf8WithBom : Utf8NoBom;
        var temp = Path.Combine(directory, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = new FileStream(
                             temp,
                             FileMode.CreateNew,
                             FileAccess.Write,
                             FileShare.None,
                             4096,
                             FileOptions.Asynchronous | FileOptions.WriteThrough))
            await using (var writer = new StreamWriter(stream, encoding))
            {
                await writer.WriteAsync(content.AsMemory(), cancellationToken);
                await writer.FlushAsync(cancellationToken);
                stream.Flush(true);
            }
            try
            {
                File.Move(temp, path, overwrite: true);
            }
            catch (UnauthorizedAccessException) when (File.Exists(path))
            {
                // Cloud file providers can deny replace-by-rename while still
                // allowing the existing target to be overwritten in place.
                File.Copy(temp, path, overwrite: true);
            }
            catch (IOException) when (File.Exists(path))
            {
                File.Copy(temp, path, overwrite: true);
            }
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }

    public static string DetectNewLine(string content)
    {
        var lineFeed = content.IndexOf('\n');
        return lineFeed > 0 && content[lineFeed - 1] == '\r'
            ? "\r\n"
            : "\n";
    }

    public static string NormalizeLineEndings(string text, string newLine)
    {
        var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        return newLine == "\n" ? normalized : normalized.Replace("\n", newLine);
    }
}
