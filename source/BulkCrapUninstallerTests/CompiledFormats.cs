#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Resources;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

internal static class CompiledFormats
{
    internal static IEnumerable<(CultureInfo Culture, CompositeFormat Template)> Read(
        Assembly assembly, ResourceManager resources, string key, string requiredCulture, int arguments = 1)
    {
        var file = assembly.GetName().Name + ".resources.dll";
        var cultures = new List<CultureInfo> { CultureInfo.InvariantCulture };
        foreach (var folder in Directory.EnumerateDirectories(AppContext.BaseDirectory))
            if (File.Exists(Path.Combine(folder, file)))
                cultures.Add(CultureInfo.GetCultureInfo(Path.GetFileName(folder)));
        Assert.IsTrue(cultures.Exists(c => c.Name == requiredCulture), "Missing satellite " + requiredCulture);
        foreach (var culture in cultures)
        {
            // Read the actual satellite, so a fallback cannot mask a missing translation.
            var value = resources.GetResourceSet(culture, true, false)?.GetString(key);
            Assert.IsNotNull(value, culture.Name);
            var template = CompositeFormat.Parse(value);
            Assert.AreEqual(arguments, template.MinimumArgumentCount, culture.Name);
            yield return (culture, template);
        }
    }
}
