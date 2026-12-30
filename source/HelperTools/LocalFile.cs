using System;
using System.IO;

namespace Klocman;

internal static class LocalFile
{
    internal static void Replace(string path, Action<Stream> write) => Write(path, write, overwrite: true);

    internal static void CreateUnique(string path, Action<Stream> write) => Write(path, write, overwrite: false);

    private static void Write(string path, Action<Stream> write, bool overwrite)
    {
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath) ?? throw new ArgumentException("Missing parent directory.", nameof(path));
        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, Path.GetRandomFileName());
        var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream) write(stream);
            if (overwrite) File.Move(temp, fullPath, overwrite: true);
            else PublishUnique(temp, directory, fullPath);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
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
