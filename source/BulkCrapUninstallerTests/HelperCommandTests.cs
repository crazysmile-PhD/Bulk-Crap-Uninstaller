using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Oculus = OculusHelper.Program;
using Script = ScriptHelper.Program;
using Store = StoreAppHelper.Program;
using Updates = WinUpdateHelper.Program;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class HelperCommandTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ListAndUninstallAreIndependentAcrossInvocations(bool updates)
    {
        var calls = new List<string>();
        void List() => calls.Add("list");
        int Run(params string[] args) => updates ? Updates.Run(args, List, calls.Add) : Script.Run(args, List, calls.Add);

        Assert.AreEqual(0, Run("L"));
        Assert.AreEqual(0, Run("UnInstall", "First"));
        foreach (string[] invalid in new string[][] { [], ["u"], ["list", "U"], ["u", "id", "extra"] })
        {
            if (updates) Assert.Throws<ArgumentException>(() => Run(invalid));
            else Assert.Throws<FormatException>(() => Run(invalid));
        }
        Assert.AreEqual(0, Run("u", "Second"));
        Assert.AreEqual(0, Run("LIST"));
        CollectionAssert.AreEqual(new[] { "list", "First", "Second", "list" }, calls);
    }

    [TestMethod]
    public void OnlyScriptsAcceptAnIdBeforeTheVerbOrWithList()
    {
        var calls = new List<string>();
        void List() => calls.Add("list");
        foreach (string[] args in new string[][] { ["ID", "u"], ["l", "ignored"] })
        {
            Assert.Throws<ArgumentException>(() => Updates.Run(args, List, calls.Add));
            Assert.AreEqual(0, Script.Run(args, List, calls.Add));
        }
        CollectionAssert.AreEqual(new[] { "ID", "list" }, calls);
    }

    [TestMethod]
    public void InvalidStoreCommandsNeverReachEitherBackend()
    {
        var calls = 0;
        foreach (string[] args in new string[][] { [], ["/query", "extra"], ["/uninstall"], ["/uninstall", "a", "b"], ["list"] })
            Assert.AreEqual(160, Store.Run(args, () => { calls++; return []; }, _ => calls++, TextWriter.Null, _ => calls++));
        foreach (string[] args in new string[][] { [], ["/query", "extra"], ["/uninstall", "a"], ["/uninstall", "a", "b", "c", "d"] })
            Assert.AreEqual(160, Oculus.Run(args, () => { calls++; return []; }, (_, _, _) => ++calls,
                TextWriter.Null, _ => calls++, _ => calls++));
        Assert.AreEqual(0, calls);
    }

    [TestMethod]
    public void OculusQueryAndUnconfirmedHandoffKeepTheirOwnProtocol()
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        var game = new OculusHelper.OculusApp("game", "1", false, "path", null, "library", "manifest");
        var calls = new List<string>();
        int Run(params string[] args) => Oculus.Run(args, () => [game], (name, library, label) =>
        {
            calls.Add($"{name}/{library}/{label}");
            return 0x40002001;
        }, output, _ => Assert.Fail(), _ => Assert.Fail());

        Assert.AreEqual(0, Run("/QUERY"));
        StringAssert.Contains(output.ToString(), "CanonicalName:", StringComparison.Ordinal);
        Assert.AreEqual(0x40002001, Run("/Uninstall", "game", "lib"));
        Assert.AreEqual(0x40002001, Run("/uninstall", "game", "lib", "Display name"));
        CollectionAssert.AreEqual(new[] { "game/lib/", "game/lib/Display name" }, calls);
    }

    [TestMethod]
    public void OnlyOculusShowsAndLogsAnUninstallIoFailure()
    {
        var failure = new IOException("Synthetic failure", unchecked((int)0x80070005));
        var logged = new List<Exception>();
        var shown = new List<string>();
        Assert.AreEqual(failure.HResult, Store.Run(["/uninstall", "name"], () => [], _ => throw failure,
            TextWriter.Null, logged.Add));
        Assert.HasCount(0, logged);
        Assert.AreEqual(failure.HResult, Oculus.Run(["/query"], () => throw failure, (_, _, _) => 0,
            TextWriter.Null, logged.Add, shown.Add));
        Assert.HasCount(1, logged);
        Assert.HasCount(0, shown);
        Assert.AreEqual(1627, Oculus.Run(["/uninstall", "game", "lib"], () => [], (_, _, _) => throw failure,
            TextWriter.Null, logged.Add, shown.Add));
        CollectionAssert.AreEqual(new[] { failure, failure }, logged);
        CollectionAssert.AreEqual(new[] { failure.Message }, shown);
    }
}
