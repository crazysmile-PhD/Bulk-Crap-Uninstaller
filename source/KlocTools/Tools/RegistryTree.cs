using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace Klocman.Tools;

// Recursive removal covers the whole tree, including branches which cannot
// nominate a cleanup result. Keep at most the root and one child open.
internal static class RegistryTree
{
    internal static void Visit(RegistryKey root, Action<RegistryKey> inspect)
    {
        var budget = new ScanBudget(16_384, 8L * 1024 * 1024);
        var pending = new Stack<(string Path, int Depth)>();
        Inspect(root, "", 0);
        while (pending.TryPop(out var next))
        {
            using var child = root.OpenSubKey(next.Path) ??
                throw new IOException($"Registry key disappeared during inspection: {root.Name}\\{next.Path}");
            Inspect(child, next.Path, next.Depth);
        }

        void Inspect(RegistryKey key, string path, int depth)
        {
            if (depth > ScanBudget.MaxDepth || key.SubKeyCount > 4096 || key.ValueCount > 4096)
                throw new IOException($"Registry tree exceeds the review limit: {key.Name}");
            inspect(key);
            var names = key.GetSubKeyNames();
            // Enumeration order is unspecified. Review and validation need a stable order.
            Array.Sort(names, StringComparer.Ordinal);
            foreach (var name in names)
            {
                budget.Count(2L * (path.Length + 1 + name.Length));
                pending.Push((path.Length == 0 ? name : path + "\\" + name, depth + 1));
            }
        }
    }
}
