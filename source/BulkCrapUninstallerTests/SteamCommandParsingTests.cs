using System;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SteamHelper;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public sealed class SteamCommandParsingTests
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
            var quoted = ProcessStartCommand.Parse("\"C:\\Program Files\\Steam\\steam.exe\" -applaunch 42");
            Assert.AreEqual(@"C:\Program Files\Steam\steam.exe", quoted.FileName);
            Assert.AreEqual("-applaunch 42", quoted.Arguments);

            var unquoted = ProcessStartCommand.Parse(@"C:\Steam\steam.exe,-applaunch 42");
            Assert.AreEqual(@"C:\Steam\steam.exe", unquoted.FileName);
            Assert.AreEqual(",-applaunch 42", unquoted.Arguments);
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
            var parsed = ProcessStartCommand.Parse(executable + suffix);
            Assert.AreEqual(executable, parsed.FileName);
            Assert.AreEqual(arguments, parsed.Arguments);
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
        [DataRow(@"C:\Demo 2.0 Beta\Uninstall.exe /S", @"C:\Demo 2.0 Beta\Uninstall.exe", "/S")]
        [DataRow(@"C:\Steam.Library,SSD\steam.exe -flag test", @"C:\Steam.Library,SSD\steam.exe", "-flag test")]
        [DataRow(@"rundll32.exe ""C:\My App\setup.dll"",EntryPoint", "rundll32.exe", @"""C:\My App\setup.dll"",EntryPoint")]
        [DataRow(@"""C:\Files\Demo.dll"",-10", @"C:\Files\Demo.dll", ",-10")]
        [DataRow(@"C:\Files\Demo.exe,0", @"C:\Files\Demo.exe", ",0")]
        [DataRow(@"msiexec /x {product}", "msiexec", "/x {product}")]
        public void SharedParserKeepsProgramAndArgumentsSeparate(string command, string file, string arguments)
        {
            var result = ProcessStartCommand.Parse(command);
            Assert.AreEqual(file, result.FileName);
            Assert.AreEqual(arguments, result.Arguments);
        }

        [TestMethod]
        [DataRow(null)]
        [DataRow("  ")]
        [DataRow("\"unterminated.exe")]
        [DataRow("\"\" --flag")]
        [DataRow("\"file.exe\"second.exe")]
        [DataRow("file.exe\0other.exe")]
        [DataRow("file.exe\nother.exe")]
        public void MalformedCommandsCannotBeLaunched(string? command)
        {
            Assert.IsFalse(ProcessStartCommand.TryParse(command, out var result));
            Assert.IsNull(result);
        }
    }
}
