#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using Klocman;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("StabilityRegression")]
[TestCategory("BCU-79")]
public sealed class XmlPublicationTests
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("bcu-note-write-");
    private string Target => Path.Combine(_folder.FullName, "notes.xml");
    private const string Original = "previous content";

    [TestInitialize]
    public void Prepare() => File.WriteAllText(Target, Original);

    [TestCleanup]
    public void Cleanup() => _folder.Delete(true);

    private void Save(CancellationToken token = default) =>
        CustomNotesManager.WriteToFile(Target, [new NoteEntry { CacheId = "test", Note = "example" }], token);

    private void AssertUnchanged()
    {
        Assert.AreEqual(Original, File.ReadAllText(Target));
        Assert.HasCount(1, _folder.GetFiles());
    }

    // Release a real Windows reader precisely when the OS first refuses the rename.
    // Scope observation to this synchronous call on this thread. No scheduling delays.
    private static void OnFirstRefusal(Action release, Action write)
    {
        var thread = Environment.CurrentManagedThreadId;
        var triggered = false;
        Exception? callbackError = null;
        void Observe(object? sender, FirstChanceExceptionEventArgs args)
        {
            if (triggered || thread != Environment.CurrentManagedThreadId ||
                args.Exception is not (IOException or UnauthorizedAccessException) ||
                (args.Exception.HResult & 0xffff) is not (5 or 32 or 33)) return;
            triggered = true;
            try { release(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ObjectDisposedException)
            {
                callbackError = error;
            }
        }

        AppDomain.CurrentDomain.FirstChanceException += Observe;
        try
        {
            try { write(); }
            catch (Exception) when (callbackError != null)
            {
                throw new InvalidOperationException("Could not change the fixture.", callbackError);
            }
            Assert.IsNull(callbackError);
        }
        finally { AppDomain.CurrentDomain.FirstChanceException -= Observe; }
    }

    [TestMethod]
    [DataRow(FileShare.Read)]
    [DataRow(FileShare.ReadWrite | FileShare.Delete)]
    public void AShortLivedReaderDoesNotLoseTheXmlSave(FileShare share)
    {
        using var reader = File.Open(Target, FileMode.Open, FileAccess.Read, share);
        OnFirstRefusal(reader.Dispose, () => Save());
        var entry = SerializationTools.DeserializeFromXml<NoteEntry[]>(Target).Single();
        Assert.AreEqual("test", entry.CacheId);
        Assert.AreEqual("example", entry.Note);
        Assert.HasCount(1, _folder.GetFiles());
    }

    [TestMethod]
    public void ABlockedOverwriteDoesNotRepeatTheWriter()
    {
        using var reader = File.OpenRead(Target);
        var calls = 0;
        OnFirstRefusal(reader.Dispose, () => LocalFile.Replace(Target, stream =>
        {
            calls++;
            stream.WriteByte(42);
        }));

        Assert.AreEqual(1, calls);
        CollectionAssert.AreEqual(new byte[] { 42 }, File.ReadAllBytes(Target));
        Assert.HasCount(1, _folder.GetFiles());
    }

    [TestMethod]
    public void CancellationAfterTheFirstRefusalPreservesTheOriginal()
    {
        using var cancel = new CancellationTokenSource();
        using var reader = File.OpenRead(Target);
        Assert.Throws<OperationCanceledException>(() => OnFirstRefusal(() =>
        {
            reader.Dispose();
            cancel.Cancel();
        }, () => Save(cancel.Token)));
        AssertUnchanged();
    }

    [TestMethod]
    public void PersistentReadersCannotBeBypassed()
    {
        using (File.OpenRead(Target))
        {
            try
            {
                Save();
                Assert.Fail("A blocked replacement must report failure.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Assert.IsTrue((error.HResult & 0xffff) is 5 or 32 or 33);
            }
        }
        AssertUnchanged();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ChangesMadeByAnotherWriterDuringContentionArePreserved(bool remove)
    {
        using var reader = File.OpenRead(Target);
        const string newer = "other writer";
        try
        {
            OnFirstRefusal(() =>
            {
                reader.Dispose();
                if (remove) File.Delete(Target);
                else File.WriteAllText(Target, newer);
            }, () => Save());
            Assert.Fail("The pending update must not overwrite a new version.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Assert.IsTrue((error.HResult & 0xffff) is 5 or 32 or 33);
        }
        Assert.HasCount(remove ? 0 : 1, _folder.GetFiles());
        if (!remove) Assert.AreEqual(newer, File.ReadAllText(Target));
    }

    [TestMethod]
    public void AReadOnlyFileIsNotModified()
    {
        var attributes = File.GetAttributes(Target);
        try
        {
            File.SetAttributes(Target, attributes | FileAttributes.ReadOnly);
            Assert.Throws<UnauthorizedAccessException>(() => Save());
            Assert.IsTrue(File.GetAttributes(Target).HasFlag(FileAttributes.ReadOnly));
            AssertUnchanged();
        }
        finally { File.SetAttributes(Target, attributes); }
    }

    [TestMethod]
    public void AWriteFailureIsNotARenameFailure()
    {
        var calls = 0;
        var original = new UnauthorizedAccessException();
        var thrown = Assert.Throws<UnauthorizedAccessException>(() => LocalFile.Replace(Target, stream =>
        {
            calls++;
            stream.WriteByte(42);
            throw original;
        }));
        Assert.AreSame(original, thrown);
        Assert.AreEqual(1, calls);
        AssertUnchanged();
    }
}
