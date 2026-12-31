using System;
using System.IO;
using System.Threading;

namespace Klocman;

internal sealed class ScanBudget(int maxItems, long maxBytes = long.MaxValue, int maxDirectories = 2048)
{
    internal const int MaxDepth = 32;
    internal static ScanBudget FileTree() => new(100_000, 32L * 1024 * 1024);
    private int _directories = maxDirectories;

    internal void EnterDirectory(int depth)
    {
        if (depth > MaxDepth || Interlocked.Decrement(ref _directories) < 0)
            throw new IOException("The directory scan exceeded its depth or folder limit.");
    }

    private int _items = maxItems;
    private long _bytes = maxBytes;
    internal bool Exhausted => Volatile.Read(ref _items) < 0 || Volatile.Read(ref _bytes) < 0 || Volatile.Read(ref _directories) < 0;

    internal void Count(long bytes = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        if (Exhausted || Interlocked.Decrement(ref _items) < 0 ||
            bytes != 0 && Interlocked.Add(ref _bytes, -bytes) < 0)
            throw new IOException("The scan limit was reached. Partial results cannot be used for removal.");
    }
}
