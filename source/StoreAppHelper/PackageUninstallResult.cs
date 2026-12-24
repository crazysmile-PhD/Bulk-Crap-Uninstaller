#nullable enable
using System;
using System.IO;
using Windows.Foundation;

namespace StoreAppHelper
{
    internal static class PackageUninstallResult
    {
        private const int UnexpectedFailure = unchecked((int)0x80004005);

        internal static void Complete(AsyncStatus status, Action getResult, Func<Exception?> getError, Func<string?> getErrorText)
        {
            switch (status)
            {
                case AsyncStatus.Completed:
                    getResult();
                    return;
                case AsyncStatus.Canceled:
                    throw new OperationCanceledException();
                case AsyncStatus.Error:
                    var error = getError();
                    try
                    {
                        var detail = getErrorText();
                        if (!string.IsNullOrWhiteSpace(detail)) Console.Error.WriteLine(detail);
                    }
                    catch (Exception exception) when (Klocman.ExternalFailure.Deployment(exception))
                    {
                        error ??= exception;
                    }
                    var code = error?.HResult ?? UnexpectedFailure;
                    if (code >= 0) code = UnexpectedFailure;
                    throw new IOException($"Package removal failed (0x{code:X8}).", code);
                default:
                    throw new IOException($"Package removal ended in unexpected status {status}.", UnexpectedFailure);
            }
        }
    }
}
