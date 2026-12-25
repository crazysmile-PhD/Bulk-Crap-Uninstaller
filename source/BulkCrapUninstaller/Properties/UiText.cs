#nullable enable
using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace BulkCrapUninstaller.Properties;

// Only resource templates belong in this cache. Keying on the translated
// template lets the UI switch languages without reusing an old translation.
internal static class UiText
{
    private static readonly ConcurrentDictionary<string, CompositeFormat> Formats = new(StringComparer.Ordinal);

    private static CompositeFormat Template(string text) => Formats.GetOrAdd(text, CompositeFormat.Parse);

    internal static string Format<T>(string template, T value) =>
        string.Format(CultureInfo.CurrentCulture, Template(template), value);

    internal static string Format<T1, T2>(string template, T1 first, T2 second) =>
        string.Format(CultureInfo.CurrentCulture, Template(template), first, second);

    internal static string Format<T1, T2, T3>(string template, T1 first, T2 second, T3 third) =>
        string.Format(CultureInfo.CurrentCulture, Template(template), first, second, third);
}
