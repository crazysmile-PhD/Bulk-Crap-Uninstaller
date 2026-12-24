/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.IO;
using System.Security;
using System.Buffers.Binary;
using Klocman.Extensions;
using Klocman.Tools;

namespace UninstallTools.Factory.InfoAdders
{
    public class UninstallerTypeAdder : IMissingInfoAdder
    {

        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {
            if (target.UninstallerKind != UninstallerType.Unknown)
                return;

            var uninstallString = !string.IsNullOrEmpty(target.UninstallString)
                ? target.UninstallString
                : target.QuietUninstallString;

            if (!string.IsNullOrEmpty(uninstallString))
            {
                target.UninstallerKind = GetUninstallerType(uninstallString);
            }
            else if (!string.IsNullOrEmpty(target.InstallLocation))
            {

                target.UninstallerKind = UninstallerType.SimpleDelete;
            }
        }

        public string[] RequiredValueNames { get; } = {
            nameof(ApplicationUninstallerEntry.UninstallString),
            nameof(ApplicationUninstallerEntry.QuietUninstallString),
            nameof(ApplicationUninstallerEntry.InstallLocation)
        };
        public bool RequiresAllValues { get; } = false;
        public bool AlwaysRun { get; } = false;

        public string[] CanProduceValueNames { get; } = {
            nameof(ApplicationUninstallerEntry.UninstallerKind)
        };

        public InfoAdderPriority Priority { get; } = InfoAdderPriority.RunLast;

        public static UninstallerType GetUninstallerType(string uninstallString)
        {

            if (ApplicationEntryTools.PathPointsToMsiExec(uninstallString) || uninstallString.ContainsAll(
                new[] { @"\Package Cache\{", @"}\", ".exe" }, StringComparison.OrdinalIgnoreCase))
                return UninstallerType.Msiexec;

            if (uninstallString.Contains("sdbinst", StringComparison.OrdinalIgnoreCase)
                && uninstallString.Contains(".sdb", StringComparison.OrdinalIgnoreCase))
                return UninstallerType.SdbInst;

            if (uninstallString.Contains(@"InstallShield Installation Information\{", StringComparison.OrdinalIgnoreCase))
                return UninstallerType.InstallShield;

            if (uninstallString.Contains("powershell.exe", StringComparison.OrdinalIgnoreCase) ||
                uninstallString.Contains(".ps1", StringComparison.OrdinalIgnoreCase))
                return UninstallerType.PowerShell;

            if (ProcessStartCommand.TryParse(uninstallString, out var ps)
                && Path.IsPathFullyQualified(ps.FileName) && ps.FileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                && File.Exists(ps.FileName))
            {
                try
                {
                    var name = Path.GetFileNameWithoutExtension(ps.FileName.AsSpan());
                    if (name.Length == 8 && name.StartsWith("unins", StringComparison.OrdinalIgnoreCase) &&
                        !name[5..].ContainsAnyExceptInRange('0', '9') && File.Exists(Path.ChangeExtension(ps.FileName, ".dat")))
                        return UninstallerType.InnoSetup;

                    using var input = new FileStream(ps.FileName, FileMode.Open, FileAccess.Read,
                        FileShare.Read | FileShare.Delete, 1, FileOptions.SequentialScan);
                    if (HasNsisUninstallerHeader(input)) return UninstallerType.Nsis;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (SecurityException) { }
            }
            return UninstallerType.Unknown;
        }

        // NSIS writes firstheader at a 512-byte boundary. Search only the stub
        // prefix and distinguish an uninstaller from a setup or plain text.
        internal static bool HasNsisUninstallerHeader(Stream input)
        {
            const int step = 512;
            const int limit = 1024 * 1024;
            const int headerLength = 28;
            Span<byte> block = stackalloc byte[16384];
            var length = input.Length;
            for (var offset = 0; offset < limit; offset += block.Length)
            {
                var count = input.ReadAtLeast(block, block.Length, throwOnEndOfStream: false);
                if (offset == 0 && (count < 2 || !block[..2].SequenceEqual("MZ"u8))) return false;
                for (var i = 0; i <= count - headerLength; i += step)
                {
                    var header = block.Slice(i, headerLength);
                    if (BinaryPrimitives.ReadUInt32LittleEndian(header[4..]) != 0xdeadbeef ||
                        !header[8..20].SequenceEqual("NullsoftInst"u8)) continue;
                    var following = BinaryPrimitives.ReadUInt32LittleEndian(header[24..]);
                    return (header[0] & 1) != 0 && following >= headerLength && following <= length - offset - i;
                }
                if (count < block.Length) break;
            }
            return false;
        }
    }
}
