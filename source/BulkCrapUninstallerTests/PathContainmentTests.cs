using System;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools.Junk.Finders;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public sealed class PathContainmentTests
    {
        private static readonly string[] ChildLocation = { @"c:\apps\foo\child" };
        private static readonly string[] SameLocation = { @"C:\Apps\Foo\" };
        private static readonly string[] SiblingLocation = { @"C:\Apps\FooBar" };
        private static readonly string[] RelativeLocation = { @"C:relative" };

        [TestMethod]
        public void PathsMustMatchOnDirectoryBoundaries()
        {
            const string folder = @"C:\Apps\Foo\";
            Assert.IsTrue(PathTools.IsFilesystemPathInsideBasePath(folder, @"c:\apps\foo\bin\app.exe", true));
            Assert.IsTrue(PathTools.IsFilesystemPathInsideBasePath(folder, @"C:\Apps\Foo", true));
            Assert.IsFalse(PathTools.IsFilesystemPathInsideBasePath(folder, @"C:\Apps\Foo", false));
            Assert.IsFalse(PathTools.IsFilesystemPathInsideBasePath(folder, @"C:\Apps\FooBar\app.exe", true));
            Assert.IsFalse(PathTools.IsFilesystemPathInsideBasePath(folder, @"C:\Apps\Foo\..\FooBar\app.exe", true));
            Assert.IsTrue(PathTools.IsFilesystemPathInsideBasePath(@"C:\", @"C:\Apps\Foo", true));
            Assert.IsFalse(PathTools.IsFilesystemPathInsideBasePath(" ", @"C:\Apps\Foo", true));
            Assert.IsFalse(PathTools.IsFilesystemPathInsideBasePath(@"C:Apps\Foo", @"C:\Apps\Foo\app.exe", true));
            Assert.IsFalse(PathTools.IsFilesystemPathInsideBasePath(@"C:\Apps\Foo", @"C:\Apps\Foo\bad" + '\0' + "path", true));
        }

        [TestMethod]
        public void NetworkSharesAndDistinctUnicodeFileNamesRemainDistinct()
        {
            Assert.IsFalse(PathTools.PathsEqual(@"\\server\share\product", @"server\share\product"));
            Assert.IsFalse(PathTools.PathsEqual(@"C:\", @"C:"));
            Assert.IsFalse(PathTools.PathsEqual("C:\\Caf\u00e9", "C:\\Cafe\u0301"));
            Assert.IsTrue(PathTools.PathsEqual(@"\\server\share\product\", @"\\SERVER\share\Product"));
            Assert.IsTrue(PathTools.IsFilesystemPathInsideBasePath(@"\\server\share", @"\\server\share\product", false));
            Assert.IsFalse(PathTools.IsFilesystemPathInsideBasePath(@"\\server\share", @"\\server\share-two\product", false));
            Assert.IsFalse(PathTools.IsFilesystemPathInsideBasePath(@"C:\Apps", @"..\Apps\Product", false));
        }

        [TestMethod]
        [DataRow("..", "_")]
        [DataRow(".. ", "_")]
        [DataRow(@"Beta:\Program\Name", "Beta_Program_Name")]
        [DataRow("Test product", "Test product")]
        public void BackupNamesCannotEscapeTheChosenDirectory(string name, string expected) =>
            Assert.AreEqual(expected, PathTools.SanitizeFileName(name));

        [TestMethod]
        public void SharedDirectoryProtectionIgnoresSiblingPrefixes()
        {
            Assert.IsTrue(JunkCreatorBase.CheckIfDirIsStillUsed(@"C:\Apps\Foo\", ChildLocation));
            Assert.IsTrue(JunkCreatorBase.CheckIfDirIsStillUsed(@"C:\Apps\Foo", SameLocation));
            Assert.IsFalse(JunkCreatorBase.CheckIfDirIsStillUsed(@"C:\Apps\Foo", SiblingLocation));
            Assert.IsFalse(JunkCreatorBase.CheckIfDirIsStillUsed(@"C:\Apps\Foo", Array.Empty<string>()));
            Assert.IsTrue(JunkCreatorBase.CheckIfDirIsStillUsed(@"C:\Apps\Foo", RelativeLocation));
            Assert.IsTrue(JunkCreatorBase.CheckIfDirIsStillUsed(@"C:relative", Array.Empty<string>()));
        }
    }
}
