// --------------------------------------------------------------------------------------------------------------------
// <copyright file="Http.cs" company="NBug Project">
//   Copyright (c) 2011 - 2013 Teoman Soygul. Licensed under MIT license.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

using System.IO;
using NBug.Core.Reporting.Info;
using NBug.Core.Util.Logging;
using NBug.Core.Util.Serialization;
using NBug.Core.Util.Web;

namespace NBug.Core.Submission.Web
{
    public class HttpFactory : IProtocolFactory
    {
        public string SupportedType
        {
            get { return "Http"; }
        }

        public IProtocol FromConnectionString(string connectionString)
        {
            return new Http(connectionString);
        }
    }

    public class Http : ProtocolBase
    {
        public Http(string connectionString)
            : base(connectionString)
        {
        }

        public Http()
        {
        }








        public string Url { get; set; }

        public override bool Send(string fileName, Stream file, Report report, SerializableException exception)
        {



























            file.Position = 0;

            var response = StreamUpload.Create().Add(file, "file", fileName, "application/zip").Upload(Url).Response();

            Logger.Info("Response from HTTP server: " + response);
            file.Position = 0;

            return true;
        }
    }
}