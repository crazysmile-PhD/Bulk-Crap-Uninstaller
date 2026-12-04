// --------------------------------------------------------------------------------------------------------------------
// <copyright file="Dispatcher.cs" company="NBug Project">
//   Copyright (c) 2011 - 2013 Teoman Soygul. Licensed under MIT license.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

using System;
using System.IO;
using System.Threading;
using System.Xml.Serialization;
using NBug.Core.Reporting.Info;
using NBug.Core.Util.Logging;
using NBug.Core.Util.Serialization;
using NBug.Core.Util.Storage;

namespace NBug.Core.Submission
{


    internal class Dispatcher
    {






        internal Dispatcher(bool isAsynchronous)
        {


            if (Settings.StopReportingAfter < 0
                ||
                File.GetLastWriteTime(Settings.EntryAssembly.Location)
                    .AddDays(Settings.StopReportingAfter)
                    .CompareTo(DateTime.Now) > 0)
            {
                if (isAsynchronous)
                {

                    new Thread(Dispatch).Start();





                }
                else
                {
                    try
                    {
                        Dispatch();
                    }
                    catch (Exception exception)
                    {
                        Logger.Error(
                            "An exception occurred while dispatching bug report. Check the inner exception for details.",
                            exception);
                    }
                }
            }
        }

        private void Dispatch()
        {

            if (!Settings.RemoveThreadSleep)
            {
                Thread.Sleep(Settings.SleepBeforeSend*1000);
            }


            Storer.TruncateReportFiles();


            for (var hasReport = true; hasReport;)
            {
                using (var storer = new Storer())
                using (var stream = storer.GetFirstReportFile())
                {
                    if (stream != null)
                    {

                        ExceptionData exceptionData;
                        try
                        {
                            exceptionData = GetDataFromZip(stream);
                        }
                        catch (Exception exception)
                        {
                            storer.DeleteCurrentReportFile();
                            Logger.Error(
                                "An exception occurred while extraction report data from zip file. Check the inner exception for details.",
                                exception);
                            return;
                        }


                        if (EnumerateDestinations(stream, exceptionData) == false)
                        {
                            break;
                        }


                        storer.DeleteCurrentReportFile();
                    }
                    else
                    {
                        hasReport = false;
                    }
                }
            }
        }










        private bool EnumerateDestinations(Stream reportFile, ExceptionData exceptionData)
        {
            var sentSuccessfullyAtLeastOnce = false;
            var fileName = Path.GetFileName(((FileStream) reportFile).Name);
            foreach (var destination in Settings.Destinations)
            {
                try
                {
                    Logger.Trace(string.Format("Submitting bug report via {0}.", destination.GetType().Name));
                    if (destination.Send(fileName, reportFile, exceptionData.Report, exceptionData.Exception))
                    {
                        sentSuccessfullyAtLeastOnce = true;
                    }
                }
                catch (Exception exception)
                {
                    Logger.Error(
                        string.Format(
                            "An exception occurred while submitting bug report with {0}. Check the inner exception for details.",
                            destination.GetType().Name),
                        exception);
                }
            }

            return sentSuccessfullyAtLeastOnce;
        }

        private ExceptionData GetDataFromZip(Stream stream)
        {
            var results = new ExceptionData();
            var zipStorer = ZipStorer.Open(stream, FileAccess.Read);
            using (Stream zipItemStream = new MemoryStream())
            {
                var zipDirectory = zipStorer.ReadCentralDir();
                foreach (var entry in zipDirectory)
                {
                    if (Path.GetFileName(entry.FilenameInZip) == StoredItemFile.Exception)
                    {
                        zipItemStream.SetLength(0);
                        zipStorer.ExtractFile(entry, zipItemStream);
                        zipItemStream.Position = 0;
                        var deserializer = XmlSerializer.FromTypes(new[] {typeof (SerializableException)})[0];

                        results.Exception = (SerializableException) deserializer.Deserialize(zipItemStream);
                        zipItemStream.Position = 0;
                    }
                    else if (Path.GetFileName(entry.FilenameInZip) == StoredItemFile.Report)
                    {
                        zipItemStream.SetLength(0);
                        zipStorer.ExtractFile(entry, zipItemStream);
                        zipItemStream.Position = 0;
                        var deserializer = XmlSerializer.FromTypes(new[] {typeof (Report)})[0];

                        results.Report = (Report) deserializer.Deserialize(zipItemStream);
                        zipItemStream.Position = 0;
                    }
                }
            }

            return results;
        }

        private class ExceptionData
        {
            public SerializableException Exception { get; set; }
            public Report Report { get; set; }
        }
    }
}