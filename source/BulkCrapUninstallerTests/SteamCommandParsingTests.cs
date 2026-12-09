using System;
using System.Diagnostics.CodeAnalysis;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SteamHelper;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    [SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "MSTest discovers public test classes.")]
    public class SteamCommandParsingTests
    {
        private static readonly string[] UninstallArguments = { "UNINSTALL", "/SILENT", "42" };
        private static readonly string[] ListArguments = { "list", "/info" };
        private static readonly string[] InfoArguments = { "info", "123" };
        private static readonly string[] SteamArguments = { "steam" };
        private static readonly string[] WrongOrderArguments = { "/silent", "uninstall", "42" };
        private static readonly string[] MissingIdArguments = { "uninstall" };
        private static readonly string[] MultipleCommandArguments = { "list", "steam" };

        [TestMethod]
        public void ParsesQuotedAndUnquotedPathsWithArguments()
        {
            var quoted = Misc.SeparateArgsFromCommand("\"C:\\Program Files\\Steam\\steam.exe\" -applaunch 42");
            Assert.AreEqual(@"C:\Program Files\Steam\steam.exe", quoted.Key);
            Assert.AreEqual("-applaunch 42", quoted.Value);

            var unquoted = Misc.SeparateArgsFromCommand(@"C:\Steam\steam.exe,-applaunch 42");
            Assert.AreEqual(@"C:\Steam\steam.exe", unquoted.Key);
            Assert.AreEqual(",-applaunch 42", unquoted.Value);
        }

        [TestMethod]
        [DataRow(@"C:\Steam.Library-SSD\steam.exe", " \"%1\"", "\"%1\"")]
        [DataRow(@"C:\Steam.Library=SSD\steam.exe", @",-config=C:\other\settings.cfg", @",-config=C:\other\settings.cfg")]
        [DataRow(@"C:\Steam.Library,SSD\steam.exe", "\t-applaunch 42", "-applaunch 42")]
        [DataRow(@"C:\Steam.Library;SSD\steam.exe", "", "")]
        [DataRow(@"C:\Steam.exe-cache\steam.exe", " -arg", "-arg")]
        [DataRow("C:/Steam.Library-SSD/steam.exe", " \"%1\"", "\"%1\"")]
        [DataRow(@"C:\Steam\steam.exe", @" sub\file.cfg", @"sub\file.cfg")]
        [DataRow(@"C:\Steam\steam.exe", @",-config=relative\file.cfg", @",-config=relative\file.cfg")]
        public void DirectoryPunctuationDoesNotSplitTheExecutable(string executable, string suffix, string arguments)
        {
            var parsed = Misc.SeparateArgsFromCommand(executable + suffix);
            Assert.AreEqual(executable, parsed.Key);
            Assert.AreEqual(arguments, parsed.Value);
            Assert.AreEqual(executable, SteamInstallation.GetExecutableFromCommand(executable + suffix));
        }

        [TestMethod]
        [DataRow("0", "42")]
        [DataRow("-1", "42")]
        [DataRow("42", "43")]
        [DataRow("2147483648", "42")]
        public void InvalidOrDuplicateAppIdsAreRejected(string firstId, string secondId)
        {
            Assert.Throws<FormatException>(() => SteamHelper.Program.ParseCommandlineArguments(new[] { "info", firstId, secondId }));
        }

        [TestMethod]
        [DataRow("0")]
        [DataRow("-1")]
        [DataRow("+42")]
        [DataRow("2147483648")]
        public void AppIdsMustBePositiveDecimalNumbers(string appId)
        {
            Assert.Throws<FormatException>(() => SteamHelper.Program.ParseCommandlineArguments(new[] { "info", appId }));
        }

        [TestMethod]
        public void CommandOptionsAreIndependentAndValidateSwitchOrder()
        {
            var uninstall = SteamHelper.Program.ParseCommandlineArguments(UninstallArguments);
            Assert.AreEqual(SteamHelper.Program.QueryType.Uninstall, uninstall.Query);
            Assert.AreEqual(42, uninstall.AppId);
            Assert.IsTrue(uninstall.Silent);

            var list = SteamHelper.Program.ParseCommandlineArguments(ListArguments);
            Assert.AreEqual(SteamHelper.Program.QueryType.List, list.Query);
            Assert.IsTrue(list.IncludeInfo);
            Assert.IsFalse(list.Silent);
            Assert.AreEqual(0, list.AppId);

            var info = SteamHelper.Program.ParseCommandlineArguments(InfoArguments);
            Assert.AreEqual(SteamHelper.Program.QueryType.GetInfo, info.Query);
            Assert.AreEqual(123, info.AppId);
            Assert.AreEqual(SteamHelper.Program.QueryType.SteamDir,
                SteamHelper.Program.ParseCommandlineArguments(SteamArguments).Query);

            Assert.Throws<FormatException>(() => SteamHelper.Program.ParseCommandlineArguments(WrongOrderArguments));
            Assert.Throws<FormatException>(() => SteamHelper.Program.ParseCommandlineArguments(MissingIdArguments));
            Assert.Throws<FormatException>(() => SteamHelper.Program.ParseCommandlineArguments(MultipleCommandArguments));
        }

        [TestMethod]
        public void FindsTheEarliestDelimiterRegardlessOfCharacterOrder()
        {
            Assert.AreEqual(3, Misc.IndexOfAny("exe,-argument tail", " ,:;?-=", 0));
            Assert.AreEqual(-1, Misc.IndexOfAny("steam", " ,", 0));
            Assert.Throws<ArgumentNullException>(() => Misc.IndexOfAny(null!, " ", 0));
            Assert.Throws<ArgumentNullException>(() => Misc.IndexOfAny("steam", null!, 0));
            Assert.Throws<ArgumentException>(() => Misc.SeparateArgsFromCommand("   "));
        }
    }
}
