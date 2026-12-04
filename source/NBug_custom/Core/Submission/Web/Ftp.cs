// --------------------------------------------------------------------------------------------------------------------
// <copyright file="Ftp.cs" company="NBug Project">
//   Copyright (c) 2011 - 2013 Teoman Soygul. Licensed under MIT license.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

using System;
using System.IO;
using System.Net;
using NBug.Core.Reporting.Info;
using NBug.Core.Util.Logging;
using NBug.Core.Util.Serialization;

namespace NBug.Core.Submission.Web
{
    public static class CompatibilityExtensions
    {

        public static void CopyTo(this Stream input, Stream output)
        {
            var buffer = new byte[16*1024];
            int bytesRead;

            while ((bytesRead = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                output.Write(buffer, 0, bytesRead);
            }
        }
    }

    internal class FtpFactory : IProtocolFactory
    {
        public string SupportedType
        {
            get { return "Ftp"; }
        }

        public IProtocol FromConnectionString(string connectionString)
        {
            return new Ftp(connectionString);
        }
    }

    public class Ftp : ProtocolBase
    {
        public Ftp(string connectionString)
            : base(connectionString)
        {
        }

        public Ftp()
        {
        }

        public string Password { get; set; }











        public string Url { get; set; }
        public string Username { get; set; }
        public string Usessl { get; set; }

        public override bool Send(string fileName, Stream file, Report report, SerializableException exception)
        {
            var request = (FtpWebRequest) WebRequest.Create(new Uri(Url + fileName));

            if (!string.IsNullOrEmpty(Usessl))
            {
                request.EnableSsl = Convert.ToBoolean(Usessl.ToLower());
            }

            if (!string.IsNullOrEmpty(Username))
            {
                request.Credentials = new NetworkCredential(Username, Password);
            }

            request.Method = WebRequestMethods.Ftp.UploadFile;
            request.Proxy = null;


            using (var requestStream = request.GetRequestStream())
            {
                file.Position = 0;
                file.CopyTo(requestStream);
                file.Position = 0;
            }

            using (var response = (FtpWebResponse) request.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream() ?? throw new InvalidOperationException("GetResponseStream null")))
            {
                var responseString = reader.ReadToEnd();
                if (!string.IsNullOrEmpty(responseString))
                {
                    Logger.Info("Response from FTP server: " + responseString);
                }

                Logger.Info("Response from FTP server: " + response.StatusDescription);
            }

            return true;
        }
    }
}