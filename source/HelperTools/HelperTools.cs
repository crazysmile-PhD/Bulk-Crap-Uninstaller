using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.Interop;

#nullable enable annotations

namespace Klocman
{
    internal static partial class HelperTools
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

        // Steam and Script use the same exit codes. Other helpers expose different contracts.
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
            catch (Exception ex)
            {
                LogWriter.WriteExceptionToLog(ex);
                return (int)ResultWin32.ERROR_UNEXP_NET_ERR;
            }
        }

        [GeneratedRegex(@"0x[\d\w]{8}")] private static partial Regex HrefRegex();

        public static ResultWin32 ExtractHrefCode(Exception error)
        {
            if (error == null) throw new ArgumentNullException(nameof(error));
            var code = ExtractHrefCode(error.Message);
            if (code == ResultWin32.INVALID_ERROR_CODE) return (ResultWin32)error.HResult;
            return code;
        }

        public static ResultWin32 ExtractHrefCode(string errorMessage)
        {
            if (errorMessage == null) throw new ArgumentNullException(nameof(errorMessage));
            var errorCode = HrefRegex().Match(errorMessage).Captures.FirstOrDefault()?.Value;

            if (string.IsNullOrEmpty(errorCode) || errorCode.Length < 8)
                return ResultWin32.INVALID_ERROR_CODE;

            int.TryParse(errorCode[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture,
                out var errorNumber);

            var code = (ResultWin32)errorNumber;

            return Enum.IsDefined(code) ? code : ResultWin32.INVALID_ERROR_CODE;
        }

        public static string ObjectToConsoleOutput(object obj, IFormatProvider? provider = null)
        {
            if (obj == null) throw new ArgumentNullException(nameof(obj));
            provider ??= CultureInfo.InvariantCulture;

            var propInfos = obj.GetType()
                .GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Where(prop => prop.CanRead)
                .ToDictionary(prop => prop.Name, prop => prop.GetValue(obj, null));
            return KeyValueListToConsoleOutput(propInfos, provider);
        }

        public static string KeyValueListToConsoleOutput(ICollection<KeyValuePair<string, object?>> propertyKeyValues,
            IFormatProvider? provider = null)
        {
            if (propertyKeyValues == null) throw new ArgumentNullException(nameof(propertyKeyValues));
            provider ??= CultureInfo.InvariantCulture;

            var maxLen = propertyKeyValues.Max(x => x.Key.Length) + 2;

            var sb = new StringBuilder();

            foreach (var prop in propertyKeyValues)
            {
                sb.Append(prop.Key);
                sb.Append(':');
                sb.Append(' ', maxLen - prop.Key.Length);

                if (prop.Value is string s)
                    sb.Append(s.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\n', ' ').Replace('\r', ' '));
                else if (prop.Value is IConvertible convertible)
                    sb.Append(convertible.ToString(provider));
                else
                    sb.Append(prop.Value);

                sb.AppendLine();
            }

            return sb.ToString();
        }
    }
}