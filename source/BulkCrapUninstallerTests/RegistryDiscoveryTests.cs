using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using Klocman.Extensions;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Win32;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class RegistryDiscoveryTests
{
    [TestMethod]
    public void EnvironmentExpansionCannotHideAnEmbeddedTerminatorOrChangeALiteral()
    {
        WithTemporaryRoot(root =>
        {
            const string value = @"%SystemRoot%\example.exe";
            root.SetValue("Command", value, RegistryValueKind.String);
            Assert.AreEqual(value, root.GetStringSafe("Command"));
            root.SetValue("Command", value, RegistryValueKind.ExpandString);
            Assert.AreEqual(Environment.ExpandEnvironmentVariables(value), root.GetStringSafe("Command"));
            root.SetValue("Command", value + "\0 /all", RegistryValueKind.ExpandString);
            Assert.Throws<InvalidDataException>(() => root.GetStringSafe("Command"));
        });
    }

    [TestMethod]
    public void RegistryStringsPreserveFileIdentityAndRejectEmbeddedTerminators()
    {
        WithTemporaryRoot(root =>
        {
            const string decomposed = "C:\\Cafe\u0301\\uninstall.exe";
            root.SetValue("Command", decomposed);
            Assert.AreEqual(decomposed, root.GetStringSafe("Command"));
            root.SetValue("Command", "tool.exe\0 /all", RegistryValueKind.String);
            Assert.Throws<InvalidDataException>(() => root.GetStringSafe("Command"));
            root.SetValue("Command", 42);
            Assert.IsNull(root.GetStringSafe("Command"));
            Assert.IsNull(root.GetStringSafe("Missing"));
        });
    }

    [TestMethod]
    [DataRow("bad{f74ca810-bbaa-4e32-9695-718cd62772be)")]
    [DataRow("msiexec /x {f74ca810-bbaa-4e32-9695-718cd62772be")]
    [DataRow("msiexec /x {not-a-guid}")]
    [DataRow("uninstall.exe")]
    public void MalformedProductIdsDoNotBecomeUninstallTargets(string input)
    {
        Assert.IsFalse(GuidTools.TryExtractGuid(input, out var product));
        Assert.AreEqual(Guid.Empty, product);
    }

    [TestMethod]
    [DataRow("f74ca810bbaa4e329695718cd62772be")]
    [DataRow("msiexec /x {f74ca810-bbaa-4e32-9695-718cd62772be} /qn")]
    [DataRow("(f74ca810-bbaa-4e32-9695-718cd62772be)")]
    public void ProductIdExtractionAcceptsCompleteTokens(string input)
    {
        Assert.IsTrue(GuidTools.TryExtractGuid(input, out var product));
        Assert.AreEqual(new Guid("f74ca810-bbaa-4e32-9695-718cd62772be"), product);
    }

    [TestMethod]
    public void ScanOpensEachKeyAtReadTimeAndKeepsRootOrderAndBitness()
    {
        WithTemporaryRoot(root =>
        {
            WriteEntry(root, @"Native\First", "Old");
            WriteEntry(root, @"Removed\Second", "Removed");
            WriteEntry(root, @"Wow\Third", "Third");
            RegistryFactory.RegistryLocation[] roots =
            [
                new(root, "MissingRoot", false),
                new(root, "Native", true),
                new(root, "Removed", false),
                new(root, "Wow", false)
            ];
            var errors = new List<Exception>();
            var reports = new List<ListGenerationProgress>();
            var entries = new RegistryFactory([]).GetUninstallerEntries(roots, progress =>
            {
                reports.Add(progress);
                if (progress.TotalCount == 3 && progress.CurrentCount == 0)
                {
                    root.DeleteSubKey(@"Native\First");
                    WriteEntry(root, @"Native\First", "Replacement");
                    root.DeleteSubKey(@"Removed\Second");
                }
            }, errors.Add);

            Assert.HasCount(0, errors, "Missing optional roots and deleted subkeys do not indicate a read error.");
            CollectionAssert.AreEqual((string[])["Replacement", "Third"], entries.Select(entry => entry.RawDisplayName).ToArray());
            Assert.AreEqual(MachineType.X64, entries[0].Is64Bit);
            Assert.AreEqual(MachineType.X86, entries[1].Is64Bit);
            Assert.AreEqual($@"{root.Name}\Native\First", entries[0].RegistryPath);
            Assert.AreEqual("First", entries[0].RegistryKeyName);
            Assert.IsTrue(entries[0].IsRegistered);
            CollectionAssert.AreEqual(new[] { -1, 3, 3, 3 }, reports.Select(progress => progress.TotalCount).ToArray());
            StringAssert.Contains(reports[1].Message, "First", StringComparison.Ordinal);
        });
    }

    [TestMethod]
    public void NeverGuessCommandsFromBackupValuesOrAnUnrelatedProductId()
    {
        WithTemporaryRoot(root =>
        {
            WriteEntry(root, @"Apps\Example", "Example");
            using var key = root.OpenSubKey(@"Apps\Example", true) ?? throw new InvalidOperationException();
            key.SetValue("UninstallString.backup", "old.exe");
            key.SetValue("QuietUninstallString.old", "obsolete.exe");
            key.SetValue("InstallDate", "20261302");
            RegistryFactory.RegistryLocation[] roots = [new(root, "Apps", false)];
            var factory = new RegistryFactory([]);
            var entry = factory.GetUninstallerEntries(roots, _ => { }).Single();
            Assert.IsFalse(entry.UninstallPossible);
            Assert.IsFalse(entry.QuietUninstallPossible);
            Assert.AreEqual(default, entry.InstallDate);

            key.SetValue("WindowsInstaller", 1, RegistryValueKind.DWord);
            key.SetValue("UninstallString", @"C:\Vendor\remove.exe /product {12345678-9abc-def0-1234-56789abcdef0}");
            entry = factory.GetUninstallerEntries(roots, _ => { }).Single();
            Assert.AreEqual(Guid.Empty, entry.BundleProviderKey);
            Assert.AreNotEqual(UninstallerType.Msiexec, entry.UninstallerKind);
            Assert.IsFalse(entry.QuietUninstallPossible);
        });
    }

    [TestMethod]
    public void ScanReportsUnreadableEntryAndKeepsOtherResults()
    {
        WithTemporaryRoot(root =>
        {
            WriteEntry(root, @"Apps\Good", "Good");
            WriteEntry(root, @"Apps\Broken", "Broken");
            using (var broken = root.OpenSubKey(@"Apps\Broken", true) ?? throw new IOException("Missing fixture key"))
                broken.SetValue(RegistryFactory.RegistryNameSystemComponent, "not a number");
            RegistryFactory.RegistryLocation[] roots = [new(root, "Apps", false)];
            var errors = new List<Exception>();

            var entries = new RegistryFactory([]).GetUninstallerEntries(roots, _ => { }, errors.Add);

            CollectionAssert.AreEqual((string[])["Good"], entries.Select(entry => entry.RawDisplayName).ToArray());
            Assert.HasCount(1, errors);
            StringAssert.Contains(errors[0].Message, @"Apps\Broken", StringComparison.Ordinal);
            Assert.IsInstanceOfType<FormatException>(errors[0].InnerException);
        });
    }

    [TestMethod]
    public void CancellingAtTheFirstItemLeavesQueuedKeysAvailableForReplacement()
    {
        WithTemporaryRoot(root =>
        {
            WriteEntry(root, @"Apps\One", "One");
            WriteEntry(root, @"Apps\Two", "Two");
            RegistryFactory.RegistryLocation[] roots = [new(root, "Apps", false)];
            var factory = new RegistryFactory([]);
            var cancellation = new OperationCanceledException();
            var error = Assert.Throws<OperationCanceledException>(() => factory.GetUninstallerEntries(roots, progress =>
            {
                if (progress.TotalCount == 2) throw cancellation;
            }));
            Assert.AreSame(cancellation, error);

            root.DeleteSubKey(@"Apps\One");
            WriteEntry(root, @"Apps\One", "New one");
            root.DeleteSubKey(@"Apps\Two");
            WriteEntry(root, @"Apps\Two", "New two");
            var entries = factory.GetUninstallerEntries(roots, _ => { });
            CollectionAssert.AreEquivalent((string[])["New one", "New two"], entries.Select(entry => entry.RawDisplayName).ToArray());
        });
    }

    [TestMethod]
    [TestCategory("P1Regression")]
    public void AQuietOnlyRegistrationDoesNotSupplyAnOrdinaryAction()
    {
        WithTemporaryRoot(root =>
        {
            WriteEntry(root, @"Apps\QuietOnly", "Example");
            using var key = root.OpenSubKey(@"Apps\QuietOnly", true) ?? throw new InvalidOperationException();
            const string quiet = @"C:\Example\remove.exe /quiet";
            key.SetValue(RegistryFactory.RegistryNameQuietUninstallString, quiet);
            var factory = new RegistryFactory([]);
            var entry = factory.TryCreateFromRegistry(key, false)!;
            Assert.IsNull(entry.UninstallString);
            Assert.IsFalse(entry.UninstallPossible);
            Assert.IsTrue(entry.QuietUninstallPossible);
            Assert.AreEqual(quiet, entry.QuietUninstallString);
            Assert.AreEqual(@"C:\Example\remove.exe", entry.UninstallerFullFilename);

            var id = Guid.NewGuid();
            key.SetValue(RegistryFactory.RegistryNameQuietUninstallString, $"msiexec.exe /X{id:B} /qn");
            var msi = factory.TryCreateFromRegistry(key, false)!;
            Assert.AreEqual(id, msi.BundleProviderKey);
            Assert.IsTrue(msi.CanGenerateMsiCommand);
            Assert.IsNull(msi.UninstallString);
        });
    }

    private static void WriteEntry(RegistryKey root, string path, string name)
    {
        using var key = root.CreateSubKey(path, true, RegistryOptions.Volatile);
        key.SetValue(RegistryFactory.RegistryNameDisplayName, name);
    }

    private static void WithTemporaryRoot(Action<RegistryKey> test)
    {
        var path = $@"Software\BCUninstaller.RegistryDiscoveryTests.{Guid.NewGuid():N}";
        try
        {
            using var root = Registry.CurrentUser.CreateSubKey(path, true, RegistryOptions.Volatile);
            test(root);
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(path, false);
        }
    }
}
