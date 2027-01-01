using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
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
        // Allow the rename, but keep uncommitted data closed to readers throughout
        // serialization and every retry. Writers borrow this stream and must leave it open.
        using var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.Delete);
        try
        {
            write(stream);
            stream.Flush();
            cancellationToken.ThrowIfCancellationRequested();
            if (overwrite) PublishReplacement(stream, fullPath, cancellationToken);
            else PublishUnique(stream, directory, fullPath);
        }
        catch
        {
            Discard(stream, temp);
            throw;
        }
    }

    private static void Discard(FileStream staged, string temp)
    {
        try
        {
            if (!OperatingSystem.IsWindows()) File.Delete(temp);
            else if (FileSystemGuard.ReadIdentity(staged.SafeFileHandle, temp, false) is { } identity)
            {
                // FileShare.Delete also permits a rename. Never delete another file
                // substituted at our old name while publication was blocked.
                using var held = FileSystemGuard.OpenReviewed(temp, false, identity, removing: true);
                FileSystemGuard.DeleteReviewed(held, temp);
            }
        }
        catch (Exception error) when (ExternalFailure.Deployment(error))
        {
            Trace.TraceWarning("Could not discard temporary file {0}: {1}", temp, error);
        }
    }

    private static void Move(FileStream staged, string path, bool overwrite)
    {
        if (OperatingSystem.IsWindows() &&
            (FileSystemGuard.ReadIdentity(staged.SafeFileHandle, staged.Name, false) is not { } identity ||
             FileSystemGuard.ReadIdentity(staged.Name, false) != identity))
            throw new IOException($"The temporary file changed: {staged.Name}");
        File.Move(staged.Name, path, overwrite);
    }

    private static void PublishReplacement(FileStream staged, string path, CancellationToken cancellationToken)
    {
        // Windows can refuse to replace a file while a reader still holds it, even when
        // the reader allows delete sharing. Never rerun the writer or remove the old file.
        var original = ReplacementTarget(path);
        for (var delay = 10; ; delay *= 2)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                Move(staged, path, overwrite: true);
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
                if (ReplacementTarget(path) != original)
                    throw new IOException($"The destination changed or could not be verified: {path}", error.HResult);
            }
        }
    }

    private readonly record struct Version(FileSystemGuard.Identity Identity, string Digest);

    private static Version? ReplacementTarget(string path)
    {
        // Failure to observe the target disables retries, not the initial atomic move.
        if (!OperatingSystem.IsWindows() || !File.Exists(path)) return null;
        try
        {
            if ((File.GetAttributes(path) & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) != 0) return null;
            // Length and timestamps alone cannot identify in-place edits. Read the
            // contents and metadata from the same handle, excluding concurrent writers.
            using var input = File.OpenRead(path);
            if (FileSystemGuard.ReadIdentity(input.SafeFileHandle, path, directory: false) is not { } identity) return null;
            return new Version(identity, Convert.ToHexString(SHA256.HashData(input)));
        }
        catch (Exception error) when (ExternalFailure.Path(error)) { return null; }
    }

    private static void PublishUnique(FileStream staged, string directory, string path)
    {
        var stem = Path.GetFileNameWithoutExtension(path);
        var extension = Path.GetExtension(path);
        var candidate = path;
        for (var suffix = 2; ; suffix++)
        {
            try
            {
                // The non-replacing move reserves the name even for concurrent writers.
                Move(staged, candidate, overwrite: false);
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
