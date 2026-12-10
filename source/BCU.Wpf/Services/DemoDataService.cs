using System;
using Klocman.IO;
using UninstallTools;

namespace BCU.Wpf.Services;

/// <summary>A display-only entry. It never represents a program installed on this PC.</summary>
public sealed class DemoApplicationEntry : ApplicationUninstallerEntry { }

public static class DemoDataService
{
    public static ApplicationUninstallerEntry CreateExample() => new DemoApplicationEntry
    {
        DisplayName = "Aurora Notes (Demo)",
        Publisher = "Aurora Studio · Example",
        DisplayVersion = "2.4.1",
        EstimatedSize = new FileSize(86 * 1024),
        InstallDate = new DateTime(2025, 10, 12),
        Comment = "A fictional notes app provided to explore the interface. It is not installed.",
        IsValid = true,
        IsProtected = true
        // Deliberately no uninstall command, registry key, or install location.
    };
}
