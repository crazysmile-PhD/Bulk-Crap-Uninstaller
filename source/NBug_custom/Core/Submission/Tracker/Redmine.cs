// --------------------------------------------------------------------------------------------------------------------
// <copyright file="Redmine.cs" company="NBug Project">
//   Copyright (c) 2011 - 2013 Teoman Soygul. Licensed under MIT license.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

using System;
using System.IO;
using System.Net;
using System.Text;
using System.Xml.Linq;
using NBug.Core.Reporting.Info;
using NBug.Core.Util.Logging;
using NBug.Core.Util.Serialization;

namespace NBug.Core.Submission.Tracker
{
    public class RedmineFactory : IProtocolFactory
    {
        public string SupportedType
        {
            get { return "Redmine"; }
        }

        public IProtocol FromConnectionString(string connectionString)
        {
            return new Redmine(connectionString);
        }
    }

    public class Redmine : ProtocolBase
    {
        public Redmine(string connectionString)
            : base(connectionString)
        {
        }

        public Redmine()
        {
        }

        public string ApiKey { get; set; }
        public string AssignedToId { get; set; }
        public string AuthorId { get; set; }


















        public string CategoryId { get; set; }
        public string CustomSubject { get; set; }
        public string FixedVersionId { get; set; }
        public string ParentId { get; set; }
        public string PriorityId { get; set; }
        public string ProjectId { get; set; }
        public string StatusId { get; set; }
        public string TrackerId { get; set; }
        public string Url { get; set; }

        public override bool Send(string fileName, Stream file, Report report, SerializableException exception)
        {
            HttpWebRequest request;

            if (string.IsNullOrEmpty(ApiKey))
            {
                request = (HttpWebRequest) WebRequest.Create(new Uri(Url + "issues.xml"));
            }
            else
            {
                request = (HttpWebRequest) WebRequest.Create(new Uri(Url + "issues.xml?key=" + ApiKey));
            }


            request.Method = "POST";
            request.ContentType = "application/xml";
            request.Accept = "application/xml";
            request.ServicePoint.Expect100Continue = false;


























            var subject = "NBug: " + report.GeneralInfo.HostApplication + " (" +
                          report.GeneralInfo.HostApplicationVersion + "): "
                          + report.GeneralInfo.ExceptionType + " @ " + report.GeneralInfo.TargetSite;

            var description = "<pre>" + report + Environment.NewLine + Environment.NewLine + exception + "</pre>";

            var redmineRequestXml = new XElement("issue", new XElement("project_id", ProjectId));

            if (!string.IsNullOrEmpty(TrackerId))
            {
                redmineRequestXml.Add(new XElement("tracker_id", TrackerId));
            }

            if (!string.IsNullOrEmpty(PriorityId))
            {
                redmineRequestXml.Add(new XElement("priority_id", PriorityId));
            }

            if (!string.IsNullOrEmpty(CategoryId))
            {
                redmineRequestXml.Add(new XElement("category_id", CategoryId));
            }


            if (!string.IsNullOrEmpty(CustomSubject))
            {
                var sbj = CustomSubject + " : " + subject;
                redmineRequestXml.Add(sbj.Length > 254
                    ? new XElement("subject", sbj.Substring(0, 254))
                    : new XElement("subject", sbj));
            }
            else
            {
                redmineRequestXml.Add(subject.Length > 254
                    ? new XElement("subject", subject.Substring(0, 254))
                    : new XElement("subject", subject));
            }

            if (!string.IsNullOrEmpty(description))
            {
                redmineRequestXml.Add(new XElement("description", description));
            }

            if (!string.IsNullOrEmpty(FixedVersionId))
            {
                redmineRequestXml.Add(new XElement("fixed_version_id", FixedVersionId));
            }

            if (!string.IsNullOrEmpty(AssignedToId))
            {
                redmineRequestXml.Add(new XElement("assigned_to_id", AssignedToId));
            }

            if (!string.IsNullOrEmpty(ParentId))
            {
                redmineRequestXml.Add(new XElement("parent_id", ParentId));
            }

            if (!string.IsNullOrEmpty(StatusId))
            {
                redmineRequestXml.Add(new XElement("status_id", StatusId));
            }

            if (!string.IsNullOrEmpty(AuthorId))
            {
                redmineRequestXml.Add(new XElement("author_id", AuthorId));
            }

            var bytes = Encoding.UTF8.GetBytes(redmineRequestXml.ToString());

            request.ContentLength = bytes.Length;

            using (var putStream = request.GetRequestStream())
            {
                putStream.Write(bytes, 0, bytes.Length);
            }


            using (var response = (HttpWebResponse) request.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream()))
            {
                Logger.Info("Response from Redmine Issue Tracker: " + reader.ReadToEnd());
            }

            return true;
        }
    }
}