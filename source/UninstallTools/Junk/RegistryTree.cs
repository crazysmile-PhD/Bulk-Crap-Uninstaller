using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace UninstallTools.Junk;

// Recursive removal covers the whole tree, including branches which cannot
// nominate a cleanup result. Keep at most the root and one child open.
internal static class RegistryTree
{
    internal static void Visit(RegistryKey root, Action<RegistryKey> inspect)
    {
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
            // Windows registry trees have at most 512 levels. Stop on a link cycle.
            if (depth >= 512) throw new IOException($"Registry tree is too deep: {key.Name}");
            inspect(key);
            var names = key.GetSubKeyNames();
            // Enumeration order is unspecified. Review and validation need a stable order.
            Array.Sort(names, StringComparer.Ordinal);
            foreach (var name in names)
                pending.Push((path.Length == 0 ? name : path + "\\" + name, depth + 1));
        }
    }
}
