/*
    Copyright (c) 2018 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Klocman;
using Microsoft.Win32;
using Microsoft.Win32.Interop;

namespace OculusHelper
{
    internal static class Program
    {
        internal const int ClientUninstallUnconfirmed = 0x40002001;

        [STAThread]
        internal static int Main(string[] args)
        {
            if (args.Length == 0) return (int)ResultWin32.ERROR_BAD_ARGUMENTS;
            HelperTools.SetupEncoding();

            if (args.Length == 1 && string.Equals(args[0], "/query", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    foreach (var app in OculusManager.QueryOculusApps())
                        Console.WriteLine(HelperTools.ObjectToConsoleOutput(app, CultureInfo.InvariantCulture));
                    return (int)ResultWin32.ERROR_SUCCESS;
                }
                catch (IOException ex)
                {
                    LogWriter.WriteExceptionToLog(ex);
                    return (int)HelperTools.ExtractHrefCode(ex);
                }
                catch (Exception ex)
                {
                    LogWriter.WriteExceptionToLog(ex);
                    return (int)ResultWin32.ERROR_FUNCTION_FAILED;
                }
            }

            if ((args.Length == 3 || args.Length == 4) && string.Equals(args[0], "/uninstall", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var clientPath = FindClientPath();
                    return OpenClientForUninstall(args[1], args[2], clientPath,
                        start => { using var launched = Process.Start(start); },
                        message => MessageBox.Show(message, "Meta Quest Link / Oculus", MessageBoxButtons.OK, MessageBoxIcon.Information),
                        args.Length == 4 ? args[3] : null);
                }
                catch (Exception ex)
                {
                    LogWriter.WriteExceptionToLog(ex);
                    MessageBox.Show(ex.Message, "Meta Quest Link / Oculus", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return (int)ResultWin32.ERROR_FUNCTION_FAILED;
                }
            }

            return (int)ResultWin32.ERROR_BAD_ARGUMENTS;
        }

#nullable enable annotations
        internal static int OpenClientForUninstall(string name, string library, string clientPath,
            Action<ProcessStartInfo> launch, Action<string> showInstructions, string? displayName = null)
        {
            if (!OculusManager.IsSingleDirectoryName(name) || string.IsNullOrWhiteSpace(library) || !Path.IsPathFullyQualified(library))
                throw new ArgumentException("A game name and an absolute Oculus library path are required.");
            if (string.IsNullOrWhiteSpace(clientPath) || !Path.IsPathFullyQualified(clientPath) || !File.Exists(clientPath))
                throw new FileNotFoundException("Meta Quest Link / Oculus client could not be located.", clientPath);
            if (launch == null) throw new ArgumentNullException(nameof(launch));
            if (showInstructions == null) throw new ArgumentNullException(nameof(showInstructions));

            var installPath = Path.Combine(Path.GetFullPath(library), "Software", name);
            launch(new ProcessStartInfo(clientPath) { UseShellExecute = true });
            showInstructions(FormatInstructions(name, installPath, displayName));
            // Opening the client does not establish that the user removed the game.
            return ClientUninstallUnconfirmed;
        }

        private static string FormatInstructions(string name, string path, string? displayName)
        {
            // The display name comes from game metadata; avoid control characters in a dialog.
            var label = new string((displayName ?? string.Empty).Where(c => !char.IsControl(c) &&
                CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.Format).Take(256).ToArray()).Trim();
            if (label.Length == 0) label = name;
            var language = CultureInfo.CurrentUICulture.Name;
            if (language.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
            {
                if (language.Contains("Hant", StringComparison.OrdinalIgnoreCase) ||
                    language.StartsWith("zh-TW", StringComparison.OrdinalIgnoreCase) || language.StartsWith("zh-HK", StringComparison.OrdinalIgnoreCase))
                    return "請在 Meta Quest Link / Oculus 的應用程式庫中找到並解除安裝此遊戲：\n\n" + label +
                        "\n內部識別名稱：" + name + "\n\n安裝位置：\n" + path + "\n\nBCU 無法確認遊戲是否已解除安裝。";
                return "请在 Meta Quest Link / Oculus 的应用库中找到并卸载此游戏：\n\n" + label +
                    "\n内部标识名称：" + name + "\n\n安装位置：\n" + path + "\n\nBCU 无法确认游戏是否已卸载。";
            }
            return "In Meta Quest Link / Oculus, find and uninstall this game from the library:\n\n" + label +
                "\nInternal identifier: " + name + "\n\nInstallation path:\n" + path +
                "\n\nBCU cannot confirm whether the game was uninstalled.";
        }

#nullable restore annotations
        private static string FindClientPath()
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var key = machine.OpenSubKey(@"SOFTWARE\Oculus VR, LLC\Oculus");
                if (key?.GetValue("Base") is not string root || !Path.IsPathFullyQualified(root)) continue;
                var candidate = Path.Combine(root, "Support", "oculus-client", "OculusClient.exe");
                if (File.Exists(candidate)) return candidate;
            }
            throw new FileNotFoundException("Meta Quest Link / Oculus client could not be located. Open it manually to uninstall the game.");
        }
    }
}
