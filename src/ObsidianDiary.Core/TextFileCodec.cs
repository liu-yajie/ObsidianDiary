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
        return Decode(bytes);
    }

    public static TextFileData Decode(byte[] bytes)
    {
        var hasBom = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble);
        var content = hasBom
            ? Encoding.UTF8.GetString(bytes, Encoding.UTF8.Preamble.Length,
                bytes.Length - Encoding.UTF8.Preamble.Length)
            : Encoding.UTF8.GetString(bytes);
        return new TextFileData(content, hasBom, DetectNewLine(content));
    }

    public static async Task WriteAsync(
        string path,
        string content,
        bool writeBom,
        CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(path)
            ?? throw new InvalidOperationException("目标文件没有有效目录。");
        Directory.CreateDirectory(directory);

        var encoding = writeBom ? Utf8WithBom : Utf8NoBom;
        var exists = File.Exists(path);
        var originalBytes = exists
            ? await File.ReadAllBytesAsync(path, cancellationToken)
            : null;
        try
        {
            await using (var stream = new FileStream(
                             path,
                             exists ? FileMode.Open : FileMode.CreateNew,
                             FileAccess.Write,
                             FileShare.ReadWrite | FileShare.Delete,
                             4096,
                             FileOptions.Asynchronous | FileOptions.WriteThrough))
            await using (var writer = new StreamWriter(stream, encoding))
            {
                if (exists)
                {
                    stream.SetLength(0);
                }
                await writer.WriteAsync(content.AsMemory(), cancellationToken);
                await writer.FlushAsync(cancellationToken);
                stream.Flush(true);
            }
        }
        catch
        {
            if (originalBytes is not null)
            {
                try
                {
                    await using var restore = new FileStream(
                        path,
                        FileMode.Open,
                        FileAccess.Write,
                        FileShare.ReadWrite | FileShare.Delete,
                        4096,
                        FileOptions.Asynchronous | FileOptions.WriteThrough);
                    restore.SetLength(0);
                    await restore.WriteAsync(originalBytes, cancellationToken);
                    restore.Flush(true);
                }
                catch
                {
                    // Preserve the original write exception.
                }
            }
            throw;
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
