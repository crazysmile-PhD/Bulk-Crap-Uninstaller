using System;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Win32.Interop;

#nullable enable annotations

namespace Klocman
{
    internal static class HelperTools
    {
        public static void SetupEncoding()
        {
            try
            {
                Console.OutputEncoding = Encoding.Unicode;
            }
            catch (IOException)
            {

            }
        }

        internal static int RunCommand(Func<int> execute)
        {
            try
            {
                SetupEncoding();
                return execute();
            }
            catch (OperationCanceledException)
            {
                return (int)ResultWin32.ERROR_CANCELLED;
            }
            catch (FormatException ex)
            {
                LogWriter.WriteExceptionToLog(ex);
                return (int)ResultWin32.ERROR_BAD_ARGUMENTS;
            }
            catch (Exception ex) when (ExternalFailure.Windows(ex) || ex is ArgumentException or InvalidDataException or NotSupportedException)
            {
                LogWriter.WriteExceptionToLog(ex);
                return (int)ResultWin32.ERROR_UNEXP_NET_ERR;
            }
        }

        internal static ResultWin32 ExtractHrefCode(Exception error)
        {
            ArgumentNullException.ThrowIfNull(error);
            var code = ExtractHrefCode(error.Message);
            if (code is not (ResultWin32.INVALID_ERROR_CODE or ResultWin32.ERROR_SUCCESS)) return code;
            return error.HResult == 0 ? ResultWin32.ERROR_FUNCTION_FAILED : (ResultWin32)error.HResult;
        }

        internal static ResultWin32 ExtractHrefCode(ReadOnlySpan<char> message)
        {
            int index;
            while ((index = message.IndexOf("0x", StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                message = message[(index + 2)..];
                if (message.Length < 8) break;
                if (message.Length > 8 && char.IsAsciiHexDigit(message[8])) continue;
                if (int.TryParse(message[..8], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var number)
                    && Enum.IsDefined((ResultWin32)number))
                    return (ResultWin32)number;
            }
            return ResultWin32.INVALID_ERROR_CODE;
        }
    }
}
