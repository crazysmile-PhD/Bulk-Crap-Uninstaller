#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Xml;
using Klocman;

namespace UninstallTools.Factory;

// Inventory reads metadata only. A malformed package leaves the rest visible,
// but the incomplete inventory cannot authorize cleanup.
internal abstract class LocalPackageFactory : IIndependantUninstallerFactory
{
    public abstract string DisplayName { get; }

    public IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback progressCallback)
        => GetUninstallerEntries(progressCallback, CancellationToken.None);

    public IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback progressCallback,
        CancellationToken cancellationToken) => Scan(null, cancellationToken);

    internal abstract List<ApplicationUninstallerEntry> Scan(Action<Exception>? report, CancellationToken token);

    protected const int ManifestBytes = 1024 * 1024;

    protected static ScanBudget NewCatalog() => new(16_384, 32L * ManifestBytes);

    protected static void ReadDirectory(ScanBudget budget, string root, Func<DirectoryInfo, ApplicationUninstallerEntry?> read,
        List<ApplicationUninstallerEntry> results, Action<Exception>? report, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (budget.Exhausted || !Directory.Exists(root)) return;
        if (FileSystemGuard.HasLink(root)) throw new IOException("The package root is a link.");
        foreach (var folder in new DirectoryInfo(root).EnumerateDirectories())
        {
            token.ThrowIfCancellationRequested();
            try
            {
                budget.Count();
                if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException("The package directory is a link.");
                if (read(folder) is { } entry) results.Add(entry);
            }
            catch (Exception ex) when (report != null && (ExternalFailure.Path(ex) || ex is InvalidDataException or JsonException or XmlException))
            {
                report(new InvalidDataException($"Failed to inspect {folder.Name}.", ex));
                if (budget.Exhausted) break;
            }
        }
    }

    internal static string RequireId(string name)
    {
        if (name.Length is 0 or > 128 || !char.IsAsciiLetterOrDigit(name[0]) ||
            name[^1] == '.' || name.Equals("all", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Expected a single package identifier.");
        foreach (var c in name)
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.' or '+'))
                throw new InvalidDataException("Expected a single package identifier.");
        return name;
    }
}
