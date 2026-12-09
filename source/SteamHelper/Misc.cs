/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace SteamHelper
{
    [SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "Keep the existing public command parsing API for external consumers.")]
    public static class Misc
    {
        private static readonly SearchValues<char> ArgumentDelimiters = SearchValues.Create(" \t\r\n,:;?-=");
        private static readonly SearchValues<char> DirectoryContinuationDelimiters = SearchValues.Create(" \t\r\n\",:;?-=");

        public static KeyValuePair<string, string> SeparateArgsFromCommand(string fullCommand)
        {
            if (fullCommand == null)
                throw new ArgumentNullException(nameof(fullCommand));

            fullCommand = fullCommand.Trim();

            ArgumentException.ThrowIfNullOrEmpty(fullCommand);

            var firstDot = fullCommand.IndexOf('.', StringComparison.Ordinal);
            if (firstDot < 0)
                throw new FormatException();

            var pathEnd = fullCommand.IndexOf('"', 0, firstDot, StringComparison.Ordinal);

            if (pathEnd >= 0)
            {

                pathEnd = fullCommand.IndexOf('"', pathEnd + 1, StringComparison.Ordinal);

                if (pathEnd < 0)
                {

                    throw new FormatException();
                }
                pathEnd += 1;
            }

            if (pathEnd < 0)
            {
                var endIndex = 0;
                while (true)
                {
                    var dot = fullCommand.IndexOf('.', endIndex, StringComparison.Ordinal);
                    if (dot < 0)
                        break;

                    var space = fullCommand.AsSpan(dot).IndexOfAny(ArgumentDelimiters);
                    if (space >= 0) space += dot;
                    var dash = fullCommand.IndexOfAny("\\/", dot);
                    if (space < 0)
                        break;

                    // Valid filename punctuation belongs to a directory component
                    // when its continuation reaches a path separator before another
                    // argument delimiter (e.g. Steam.Library-SSD\\steam.exe).
                    if (dash > space && ",;-=".Contains(fullCommand[space], StringComparison.Ordinal))
                    {
                        var nextDelimiter = fullCommand.AsSpan(space + 1).IndexOfAny(DirectoryContinuationDelimiters);
                        if (nextDelimiter < 0 || dash < space + 1 + nextDelimiter)
                        {
                            endIndex = dash;
                            continue;
                        }
                    }

                    if (space < dash || dash < 0)
                    {
                        pathEnd = space;
                        break;
                    }
                    endIndex = dash;
                }
            }

            string filename;
            var args = string.Empty;

            if (pathEnd < 0 || pathEnd >= fullCommand.Length)
            {

                filename = fullCommand;
            }
            else
            {

                filename = fullCommand.Substring(0, pathEnd).TrimEnd();
                args = fullCommand.Substring(pathEnd).TrimStart();
            }

            filename = filename.Trim('"');
            return new KeyValuePair<string, string>(filename, args);
        }

        public static int IndexOfAny(this string str, IEnumerable<char> chars, int startIndex)
        {
            ArgumentNullException.ThrowIfNull(str);
            ArgumentNullException.ThrowIfNull(chars);

            var firstMatch = -1;
            foreach (var c in chars)
            {
                var index = str.IndexOf(c, startIndex, StringComparison.Ordinal);
                if (index >= 0 && (firstMatch < 0 || index < firstMatch))
                    firstMatch = index;
            }
            return firstMatch;
        }
    }
}
