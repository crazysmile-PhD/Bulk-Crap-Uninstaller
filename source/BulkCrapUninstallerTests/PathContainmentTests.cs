using System;
using System.Diagnostics.CodeAnalysis;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools.Junk.Finders;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    [SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "MSTest discovers public test classes.")]
    public class PathContainmentTests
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
