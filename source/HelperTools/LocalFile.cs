using System;
using System.IO;
using System.Threading;

namespace Klocman;

internal static class LocalFile
{
    internal static void Replace(string path, Action<Stream> write) => Replace(path, write, CancellationToken.None);

    internal static void Replace(string path, Action<Stream> write, CancellationToken cancellationToken) =>
        Write(path, write, overwrite: true, cancellationToken);

    internal static void CreateUnique(string path, Action<Stream> write) =>
        Write(path, write, overwrite: false, CancellationToken.None);

    private static void Write(string path, Action<Stream> write, bool overwrite, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath) ?? throw new ArgumentException("Missing parent directory.", nameof(path));
        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, Path.GetRandomFileName());
        var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream) write(stream);
            if (overwrite) PublishReplacement(temp, fullPath, cancellationToken);
            else PublishUnique(temp, directory, fullPath);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    private static void PublishReplacement(string temp, string path, CancellationToken cancellationToken)
    {
        // Windows can refuse to replace a file while a reader still holds it, even when
        // the reader allows delete sharing. Never rerun the writer or remove the old file.
        var original = ReplacementTarget(path);
        for (var delay = 10; ; delay *= 2)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                File.Move(temp, path, overwrite: true);
                return;
            }
            catch (Exception error) when (delay <= 80 && original != null &&
                error is IOException or UnauthorizedAccessException &&
                (error.HResult & 0xffff) is 5 or 32 or 33)
            {
                // Four waits totalling 150 ms at most. Do not overwrite a newer version
                // if the target changed while the rename was blocked.
                if (cancellationToken.CanBeCanceled) cancellationToken.WaitHandle.WaitOne(delay);
                else Thread.Sleep(delay);
                cancellationToken.ThrowIfCancellationRequested();
                if (ReplacementTarget(path) != original) throw;
            }
        }
    }

    private static FileSystemGuard.Identity? ReplacementTarget(string path)
    {
        // Failure to observe the target disables retries, not the initial atomic move.
        if (!OperatingSystem.IsWindows() || !File.Exists(path)) return null;
        try
        {
            if ((File.GetAttributes(path) & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) != 0) return null;
            return FileSystemGuard.ReadIdentity(path, directory: false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    private static void PublishUnique(string temp, string directory, string path)
    {
        var stem = Path.GetFileNameWithoutExtension(path);
        var extension = Path.GetExtension(path);
        var candidate = path;
        for (var suffix = 2; ; suffix++)
        {
            try
            {
                // The non-replacing move reserves the name even for concurrent writers.
                File.Move(temp, candidate, overwrite: false);
                return;
            }
            catch (IOException error) when ((error.HResult & 0xffff) is 80 or 183)
            {
                // Windows ERROR_FILE_EXISTS / ERROR_ALREADY_EXISTS. Other failures propagate.
                candidate = Path.Combine(directory, $"{stem} ({suffix}){extension}");
            }
        }
    }
}
