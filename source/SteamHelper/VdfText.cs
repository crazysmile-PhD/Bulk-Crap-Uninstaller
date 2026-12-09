/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Text;

#nullable enable
namespace SteamHelper
{
    // Steam's manifests and library configuration both use quoted VDF pairs.
    internal static class VdfText
    {
        internal static bool TryReadPair(string line, out string key, out string value)
        {
            var index = 0;
            value = string.Empty;
            return TryReadQuoted(line, ref index, out key) && TryReadQuoted(line, ref index, out value);
        }

        private static bool TryReadQuoted(string line, ref int index, out string value)
        {
            value = string.Empty;
            while (index < line.Length && char.IsWhiteSpace(line[index])) index++;
            if (index >= line.Length || line[index++] != '"') return false;

            var start = index;
            StringBuilder? result = null;
            while (index < line.Length)
            {
                var current = line[index++];
                if (current == '"')
                {
                    value = result == null ? line.Substring(start, index - start - 1) : result.ToString();
                    return true;
                }
                if (current == '\\' && index < line.Length && (line[index] == '\\' || line[index] == '"'))
                {
                    result ??= new StringBuilder().Append(line, start, index - start - 1);
                    current = line[index++];
                }
                result?.Append(current);
            }
            return false;
        }
    }
}
