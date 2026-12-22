using System.IO;

namespace StreamDecky.Helpers;

public static class DurableFile
{
    private const int ReadAttempts = 10;
    private static readonly TimeSpan ReadRetryDelay = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Like File.ReadAllText, but waits up to a second for a program that has the file
    /// locked, such as a backup or antivirus scan. Throws as File.ReadAllText does when
    /// the file is still unreadable then; see <see cref="IsUnavailable"/>.
    /// </summary>
    public static string ReadAllText(string path)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return File.ReadAllText(path);
            }
            catch (Exception ex) when (IsUnavailable(ex) && attempt < ReadAttempts)
            {
                Thread.Sleep(ReadRetryDelay);
            }
        }
    }

    /// <summary>
    /// True when <paramref name="exception"/> means that a file could not be opened or read,
    /// which says nothing about whether its contents are intact.
    /// </summary>
    public static bool IsUnavailable(Exception exception) =>
        exception is IOException or UnauthorizedAccessException;
    /// <summary>
    /// Like File.WriteAllText, but forces the data to disk before returning. A rename
    /// after a plain write is journaled by NTFS while the file contents may still sit
    /// in the cache, so a power cut can leave the renamed file zero-filled.
    /// </summary>
    public static void WriteAllText(string path, string content)
    {
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using (var writer = new StreamWriter(stream, leaveOpen: true))
        {
            writer.Write(content);
        }

        stream.Flush(flushToDisk: true);
    }

    public static async Task WriteAllTextAsync(string path, string content, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true);
        await using (var writer = new StreamWriter(stream, leaveOpen: true))
        {
            await writer.WriteAsync(content.AsMemory(), cancellationToken);
        }

        stream.Flush(flushToDisk: true);
    }
}
