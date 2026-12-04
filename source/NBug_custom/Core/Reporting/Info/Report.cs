// --------------------------------------------------------------------------------------------------------------------
// <copyright file="Report.cs" company="NBug Project">
//   Copyright (c) 2011 - 2013 Teoman Soygul. Licensed under MIT license.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

using System;
using System.IO;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Serialization;
using NBug.Core.Util.Serialization;

namespace NBug.Core.Reporting.Info
{
    [Serializable]
    public class Report
    {



        public Report()
        {
        }

        internal Report(SerializableException serializableException)
        {
            GeneralInfo = new GeneralInfo(serializableException);
        }





        public object CustomInfo { get; set; }




        public GeneralInfo GeneralInfo { get; set; }







        public override string ToString()
        {
            var serializer = CustomInfo != null
                ? new XmlSerializer(typeof (Report), new[] {CustomInfo.GetType()})
                : new XmlSerializer(typeof (Report));
            using (var stream = new MemoryStream())
            {
                stream.SetLength(0);
                serializer.Serialize(stream, this);
                stream.Position = 0;
                var doc = XDocument.Load(XmlReader.Create(stream));
                return doc.Root.ToString();
            }
        }
    }
}