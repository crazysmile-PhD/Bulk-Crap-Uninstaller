using System.Collections.Generic;
using UninstallTools;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;

namespace BulkCrapUninstallerTests;

internal sealed class CandidateScanner : IJunkCreator
{
    internal List<IJunkResult> Items { get; } = [];
    public string CategoryName => "Fixture";
    public void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers) { }
    public IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target) => Items;
}
