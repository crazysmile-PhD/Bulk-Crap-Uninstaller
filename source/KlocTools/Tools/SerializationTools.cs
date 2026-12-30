#nullable enable
using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Serialization;

namespace Klocman.Tools
{
    internal static class SerializationTools
    {
        [return: NotNullIfNotNull(nameof(input))]
        public static string? SanitizeInvalidXmlCharacters(string? input)
        {
            if (string.IsNullOrEmpty(input))
                return input;

            StringBuilder? output = null;
            var copyFrom = 0;
            for (var i = 0; i < input.Length; i++)
            {
                if (XmlConvert.IsXmlChar(input[i]))
                    continue;
                if (char.IsSurrogatePair(input, i))
                {
                    i++;
                    continue;
                }

                output ??= new StringBuilder(input.Length);
                output.Append(input, copyFrom, i - copyFrom);
                copyFrom = i + 1;
            }

            return output == null ? input : output.Append(input, copyFrom, input.Length - copyFrom).ToString();
        }

        public static T DeserializeFromXml<T>(string fullFilename)
        {
            using var stream = new FileStream(fullFilename, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            return new XmlSerializer(typeof(T)).Deserialize(reader) is T value
                ? value : throw new InvalidDataException("The XML document is empty.");
        }

        public static void SerializeToXml<T>(string fullFilename, T input, CancellationToken cancellationToken = default) =>
            LocalFile.Replace(fullFilename, stream =>
            {
                new XmlSerializer(typeof(T)).Serialize(stream, input);
                cancellationToken.ThrowIfCancellationRequested();
            });
    }
}
