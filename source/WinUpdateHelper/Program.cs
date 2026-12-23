/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Runtime.InteropServices;
using Klocman;
using Microsoft.Win32.Interop;

namespace WinUpdateHelper;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            HelperTools.SetupEncoding();
            return Run(args, UpdateManager.WriteUpdateList, UpdateManager.UninstallUpdate);
        }
        catch (OperationCanceledException)
        {
            return (int)ResultWin32.ERROR_CANCELLED;
        }
        catch (Exception ex)
        {
            LogWriter.WriteMessageToLog(ex.ToString());
            Console.WriteLine("Error: {0}", ex is COMException com ? Hresult.ConvertHresultToDetails(com.ErrorCode) : ex.Message);
            return (int)ResultWin32.ERROR_UNEXP_NET_ERR;
        }
    }

    internal static int Run(string[] args, Action list, Action<string> uninstall) =>
        ListCommands.Run(args, list, uninstall, windowsUpdate: true);
}
