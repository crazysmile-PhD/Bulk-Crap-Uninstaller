using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public sealed class ApplicationEntryMergerTests
    {
        [TestMethod]
        public void DerivedNameTracksTheEffectiveNameIncludingTheRegistryFallback()
        {
            var app = new ApplicationUninstallerEntry { RegistryKeyName = "FictionalEditor 1.2" };
            Assert.AreEqual("FictionalEditor", app.DisplayNameTrimmed);
            app.RegistryKeyName = "ExampleBrowser 3.4";
            Assert.AreEqual("ExampleBrowser", app.DisplayNameTrimmed);
            app.DisplayName = "ExampleStudio 4.5";
            Assert.AreEqual("ExampleStudio", app.DisplayNameTrimmed);
            app.DisplayName = null;
            Assert.AreEqual("ExampleBrowser", app.DisplayNameTrimmed);
        }

        [TestMethod]
        public void OrphanMatchRequiresAnActualUninstallerAncestor()
        {
            var sibling = new ApplicationUninstallerEntry { UninstallString = @"""C:\Apps\FooBar\uninstall.exe"" /log C:\Apps\Foo" };
            var correct = new ApplicationUninstallerEntry { UninstallerLocation = @"C:\Apps\Foo\bin" };
            var orphan = new ApplicationUninstallerEntry { InstallLocation = @"c:\apps\foo", IsOrphaned = true, Comment = "matched" };
            Assert.IsTrue(ApplicationEntryTools.AreEntriesRelated(sibling, orphan) < 100);
            Assert.AreEqual(100, ApplicationEntryTools.AreEntriesRelated(correct, orphan));
            ApplicationEntryMerger.MergeResults(new List<ApplicationUninstallerEntry> { sibling, correct }, [orphan], null);
            Assert.IsNull(sibling.Comment);
            Assert.AreEqual(orphan.Comment, correct.Comment);
        }

        [TestMethod]
        public void UncOrphanMatchesTheRegisteredUninstallerWithinTheSameShare()
        {
            var registered = new ApplicationUninstallerEntry
            {
                DisplayName = "Registered Suite", IsRegistered = true,
                UninstallerFullFilename = @"\\server\share\Product\bin\remove.exe"
            };
            var orphan = new ApplicationUninstallerEntry
            {
                DisplayName = "Different Name", IsOrphaned = true,
                InstallLocation = @"//SERVER/Share/Other/../product/", Comment = "matched"
            };
            var entries = new List<ApplicationUninstallerEntry> { registered };
            Assert.AreEqual(100, ApplicationEntryTools.AreEntriesRelated(registered, orphan));
            ApplicationEntryMerger.MergeResults(entries, [orphan], null);
            Assert.AreSame(registered, entries.Single());
            Assert.AreEqual(orphan.Comment, registered.Comment);
        }

        [TestMethod]
        public void DirectoryKeysStopBelowTheShareRootAndRejectOtherHostsAndShares()
        {
            var registered = new ApplicationUninstallerEntry { UninstallerLocation = @"\\server\share\Product\bin" };
            CollectionAssert.AreEqual((string[])[@"\\server\share\Product\bin", @"\\server\share\Product"],
                EntryMatchIndex.UninstallerParents(registered).ToArray());
            Assert.IsNull(EntryMatchIndex.DirectoryKey(@"\\server\share\"));
            Assert.IsNull(EntryMatchIndex.DirectoryKey(@"C:\"));
            Assert.IsNull(EntryMatchIndex.DirectoryKey(@"server\share\Product"));
            foreach (var path in new[] { @"\\server\other\Product", @"\\other\share\Product", @"\\server\share\Prod" })
            {
                var orphan = new ApplicationUninstallerEntry { IsOrphaned = true, InstallLocation = path };
                Assert.IsTrue(ApplicationEntryTools.AreEntriesRelated(registered, orphan) < 100);
            }
        }

        [TestMethod]
        public void EarlierCommandBeatsALaterLocationMatchAndRefreshesChangedKeys()
        {
            var first = new ApplicationUninstallerEntry { InstallLocation = @"C:\Old", UninstallString = @"C:\Other\remove.exe" };
            var second = new ApplicationUninstallerEntry { InstallLocation = @"C:\LongerLocation" };
            var incoming = new ApplicationUninstallerEntry { InstallLocation = second.InstallLocation, UninstallString = first.UninstallString };
            var later = new ApplicationUninstallerEntry { InstallLocation = second.InstallLocation, Comment = "new location" };
            var old = new ApplicationUninstallerEntry { InstallLocation = @"C:\Old", Comment = "different" };
            var entries = new List<ApplicationUninstallerEntry> { first, second };

            ApplicationEntryMerger.MergeResults(entries, [incoming, later, old], null);

            Assert.AreEqual(later.Comment, first.Comment);
            Assert.IsNull(second.Comment);
            Assert.AreSame(old, entries.Last());
        }

        [TestMethod]
        public void MergeMatchesPreviousSelectionOnVariedInputs()
        {
            for (var seed = 0; seed < 30; seed++)
            {
                (List<ApplicationUninstallerEntry> Existing, List<ApplicationUninstallerEntry> Incoming) Fixture()
                {
                    // Cycle through explicit missing-field and collision patterns so failures
                    // reproduce across runtime updates, independent of the Random algorithm.
                    ApplicationUninstallerEntry Entry(int index)
                    {
                        var pattern = (seed * 21 + index) % 32;
                        var product = (index + seed) % 6;
                        var version = (index + seed / 2) % 4;
                        return new ApplicationUninstallerEntry
                        {
                            DisplayName = (pattern & 1) == 0 ? null : $"Product {product} {version}.0",
                            InstallLocation = (pattern & 2) == 0 ? null : $@"C:\Apps\Product{(index + seed / 3) % 6}",
                            Publisher = (pattern & 4) == 0 ? null : $"Publisher {(index + seed / 5) % 3}",
                            RatingId = (pattern & 8) == 0 ? null : $"id-{(index + seed / 7) % 6}",
                            DisplayVersion = (pattern & 16) == 0 ? null : $"{version}.0",
                            Comment = $"input-{index}"
                        };
                    }
                    return (Enumerable.Range(0, 12).Select(Entry).ToList(),
                        Enumerable.Range(12, 9).Select(Entry).ToList());
                }

                var expected = Fixture();
                var added = new List<ApplicationUninstallerEntry>();
                foreach (var entry in expected.Incoming)
                {
                    var match = expected.Existing.Select(x => new { Entry = x, Score = ApplicationEntryTools.AreEntriesRelated(x, entry) })
                        .Where(x => x.Score >= 1).OrderByDescending(x => x.Score).Select(x => x.Entry).FirstOrDefault();
                    if (match == null) added.Add(entry);
                    else
                    {
                        ApplicationEntryMerger.CopyMissingInformation(match, entry);
                    }
                }
                expected.Existing.AddRange(added);

                var actual = Fixture();
                ApplicationEntryMerger.MergeResults(actual.Existing, actual.Incoming, null);
                string[] Snapshot(IEnumerable<ApplicationUninstallerEntry> entries) => entries.Select(x =>
                    $"{x.DisplayName}|{x.InstallLocation}|{x.Publisher}|{x.RatingId}|{x.DisplayVersion}|{x.Comment}|{x.UninstallerKind}").ToArray();
                CollectionAssert.AreEqual(Snapshot(expected.Existing), Snapshot(actual.Existing), $"seed {seed}");
                CollectionAssert.AreEqual(Snapshot(expected.Incoming), Snapshot(actual.Incoming), $"incoming, seed {seed}");
            }
        }

        [TestMethod]
        public void EqualScoresMergeIntoTheFirstExistingEntry()
        {
            var first = new ApplicationUninstallerEntry { DisplayName = "First", InstallLocation = @"C:\Shared" };
            var second = new ApplicationUninstallerEntry { DisplayName = "Second", InstallLocation = @"C:\Shared" };
            var incoming = new ApplicationUninstallerEntry { InstallLocation = @"C:\Shared", Comment = "merged here" };
            var existing = new List<ApplicationUninstallerEntry> { first, second };

            ApplicationEntryMerger.MergeResults(existing, new[] { incoming }, null);

            Assert.AreEqual(2, existing.Count);
            Assert.AreEqual("merged here", first.Comment);
            Assert.IsNull(second.Comment);
        }

        [TestMethod]
        public void NewlyAddedEntriesAreNotMatchedAgainstOthersInTheSameBatch()
        {
            var first = new ApplicationUninstallerEntry { InstallLocation = @"C:\Shared" };
            var second = new ApplicationUninstallerEntry { InstallLocation = @"C:\Shared" };
            var existing = new List<ApplicationUninstallerEntry>();

            ApplicationEntryMerger.MergeResults(existing, new[] { first, second }, null);

            CollectionAssert.AreEqual(new[] { first, second }, existing);
        }

        [TestMethod]
        public void NameDerivedMatchIsRecalculatedAfterAnEarlierMergeChangesTheName()
        {
            ApplicationUninstallerEntry BaseEntry() => new()
            {
                DisplayName = "Alpha 1", RatingId = "shared-id", Publisher = "Publisher Ltd", DisplayVersion = "1.2.3.4"
            };
            ApplicationUninstallerEntry FirstIncoming() => new()
            {
                DisplayName = "Alpha Longer 2", RatingId = "shared-id", Publisher = "Publisher Ltd", DisplayVersion = "1.2.3.4"
            };
            ApplicationUninstallerEntry SecondIncoming() => new()
            {
                InstallLocation = @"C:\Alpha Longer", Publisher = "Publisher Ltd", Comment = "matched after name change"
            };

            var reference = BaseEntry();
            var firstReference = FirstIncoming();
            Assert.IsTrue(ApplicationEntryTools.AreEntriesRelated(reference, firstReference) >= 1);
            ApplicationEntryMerger.CopyMissingInformation(reference, firstReference);
            Assert.AreEqual("Alpha Longer 2", reference.DisplayName);
            Assert.IsTrue(ApplicationEntryTools.AreEntriesRelated(reference, SecondIncoming()) >= 1);

            var actual = BaseEntry();
            var entries = new List<ApplicationUninstallerEntry> { actual };
            ApplicationEntryMerger.MergeResults(entries, new[] { FirstIncoming(), SecondIncoming() }, null);

            Assert.AreEqual(1, entries.Count);
            Assert.AreEqual("matched after name change", actual.Comment);
        }

        [TestMethod]
        public void ExplicitNameBeatsALongerRegistryKeyAndCannotBeReplacedByOne()
        {
            var registered = new ApplicationUninstallerEntry { RegistryKeyName = "Example.Product.123456" };
            var source = new ApplicationUninstallerEntry { DisplayName = "Editor" };
            ApplicationEntryMerger.CopyMissingInformation(registered, source);
            Assert.AreEqual("Editor", registered.DisplayName);
            ApplicationEntryMerger.CopyMissingInformation(registered,
                new ApplicationUninstallerEntry { RegistryKeyName = "Even.Longer.Registry.Name" });
            Assert.AreEqual("Editor", registered.DisplayName);
        }

        [TestMethod]
        public void ConflictingUninstallersStayVisibleEvenInTheSameFolder()
        {
            var first = new ApplicationUninstallerEntry { InstallLocation = @"C:\Shared", UninstallString = "remove.exe One" };
            var second = new ApplicationUninstallerEntry { InstallLocation = @"C:\Shared", UninstallString = "remove.exe Two" };
            var entries = new List<ApplicationUninstallerEntry> { first };
            ApplicationEntryMerger.MergeResults(entries, [second], null);
            CollectionAssert.AreEqual(new[] { first, second }, entries);
            Assert.AreEqual("remove.exe One", first.UninstallString);
        }

        [TestMethod]
        public void AConflictingFirstMatchDoesNotHideTheRightProduct()
        {
            var first = new ApplicationUninstallerEntry { InstallLocation = @"C:\Shared", BundleProviderKey = Guid.NewGuid() };
            var other = new ApplicationUninstallerEntry { InstallLocation = @"C:\Shared", BundleProviderKey = Guid.NewGuid() };
            var incoming = new ApplicationUninstallerEntry
            {
                InstallLocation = first.InstallLocation, BundleProviderKey = other.BundleProviderKey, Publisher = "Found"
            };
            var entries = new List<ApplicationUninstallerEntry> { first, other };
            ApplicationEntryMerger.MergeResults(entries, [incoming], null);
            Assert.HasCount(2, entries);
            Assert.IsNull(first.Publisher);
            Assert.AreEqual("Found", other.Publisher);
        }

        [TestMethod]
        public void SimilarNamesCannotSupplyCommandsToARegisteredEntry()
        {
            var registered = new ApplicationUninstallerEntry
            {
                DisplayName = "App", Publisher = "Example", DisplayVersion = "1.2", IsRegistered = true
            };
            var incoming = new ApplicationUninstallerEntry
            {
                DisplayName = "App", Publisher = "Example", DisplayVersion = "1.2",
                UninstallerKind = UninstallerType.Nsis, UninstallString = @"C:\Other\remove.exe"
            };
            var entries = new List<ApplicationUninstallerEntry> { registered };
            ApplicationEntryMerger.MergeResults(entries, [incoming], null);
            Assert.HasCount(2, entries);
            Assert.IsFalse(registered.UninstallPossible);
            Assert.AreEqual(UninstallerType.Nsis, incoming.UninstallerKind);
        }

        [TestMethod]
        public void ReplacingAFolderFallbackCannotLeaveItsQuietCommandBehind()
        {
            var target = new ApplicationUninstallerEntry
            {
                UninstallerKind = UninstallerType.SimpleDelete,
                UninstallString = "fallback", QuietUninstallString = "fallback /Q"
            };
            var source = new ApplicationUninstallerEntry { UninstallString = @"C:\App\remove.exe", UninstallerKind = UninstallerType.Nsis };
            ApplicationEntryMerger.CopyMissingInformation(target, source);
            Assert.AreEqual(source.UninstallString, target.UninstallString);
            Assert.IsNull(target.QuietUninstallString);
            Assert.AreEqual(UninstallerType.Nsis, target.UninstallerKind);
        }

        [TestMethod]
        public void ExistingUninstallerKeepsItsKindAndCommandsWhenAnotherEntryIsMerged()
        {
            var target = new ApplicationUninstallerEntry
            {
                UninstallerKind = UninstallerType.Msiexec,
                UninstallString = @"C:\First\uninstall.exe",
                QuietUninstallString = @"C:\First\uninstall.exe /quiet"
            };
            var source = new ApplicationUninstallerEntry
            {
                UninstallerKind = UninstallerType.Nsis,
                UninstallString = @"C:\Other\uninstall.exe",
                QuietUninstallString = @"C:\Other\uninstall.exe /S",
                Publisher = "Publisher"
            };

            ApplicationEntryMerger.CopyMissingInformation(target, source);

            Assert.AreEqual(UninstallerType.Msiexec, target.UninstallerKind);
            Assert.AreEqual(@"C:\First\uninstall.exe", target.UninstallString);
            Assert.AreEqual(@"C:\First\uninstall.exe /quiet", target.QuietUninstallString);
            Assert.AreEqual(@"C:\First\uninstall.exe", target.UninstallerFullFilename);
            Assert.AreEqual(@"C:\First", target.UninstallerLocation);
            Assert.AreEqual("Publisher", target.Publisher);
        }

        [TestMethod]
        public void MissingUninstallerAdoptsKindAndCommandsTogether()
        {
            var target = new ApplicationUninstallerEntry();
            var source = new ApplicationUninstallerEntry
            {
                UninstallerKind = UninstallerType.Nsis,
                UninstallString = @"C:\Other\uninstall.exe",
                QuietUninstallString = @"C:\Other\uninstall.exe /S"
            };

            ApplicationEntryMerger.CopyMissingInformation(target, source);

            Assert.AreEqual(source.UninstallerKind, target.UninstallerKind);
            Assert.AreEqual(source.UninstallString, target.UninstallString);
            Assert.AreEqual(source.QuietUninstallString, target.QuietUninstallString);
            Assert.AreEqual(source.UninstallerFullFilename, target.UninstallerFullFilename);
            Assert.AreEqual(source.UninstallerLocation, target.UninstallerLocation);
        }
    }
}
