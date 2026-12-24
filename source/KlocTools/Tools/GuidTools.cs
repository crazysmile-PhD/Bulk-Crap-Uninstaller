/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable

using System;

namespace Klocman.Tools;

internal static class GuidTools
{
    public static bool TryExtractGuid(string? source, out Guid result)
    {
        var text = source.AsSpan();
        var start = text.IndexOfAny('{', '(');
        if (start < 0)
            return Guid.TryParse(text, out result);

        var token = text[start..];
        var end = token.IndexOf(token[0] == '{' ? '}' : ')');
        return Guid.TryParse(end < 0 ? token : token[..(end + 1)], out result);
    }
}
