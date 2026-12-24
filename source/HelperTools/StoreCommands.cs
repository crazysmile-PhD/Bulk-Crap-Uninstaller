using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32.Interop;

#nullable enable

namespace Klocman;

internal static class StoreCommands
{
    internal static int Run<T>(string[] args, Func<IEnumerable<T>> queryApps, Func<int> uninstall,
        TextWriter output, Action<Exception> logException, bool oculus, Action<string>? showError = null) where T : IHelperRecord
    {
        var query = args.Length == 1 && string.Equals(args[0], "/query", StringComparison.OrdinalIgnoreCase);
        var validUninstallLength = oculus ? args.Length is 3 or 4 : args.Length == 2;
        if (!query && !(validUninstallLength && string.Equals(args[0], "/uninstall", StringComparison.OrdinalIgnoreCase)))
            return (int)ResultWin32.ERROR_BAD_ARGUMENTS;

        try
        {
            if (!query) return uninstall();
            HelperRecordWriter.WriteAll(output, queryApps());
            return (int)ResultWin32.ERROR_SUCCESS;
        }
        catch (IOException ex) when (query || !oculus)
        {
            // Store deployment errors are already reported by the deployment operation.
            if (query) logException(ex);
            return (int)HelperTools.ExtractHrefCode(ex);
        }
        catch (OperationCanceledException)
        {
            return (int)ResultWin32.ERROR_CANCELLED;
        }
        catch (Exception ex) when (ExternalFailure.Deployment(ex) || ex is InvalidDataException)
        {
            logException(ex);
            if (!query) showError?.Invoke(ex.Message);
            return (int)ResultWin32.ERROR_FUNCTION_FAILED;
        }
    }
}
