// --------------------------------------------------------------------------------------------------------------------
// <copyright file="Trac.cs" company="NBug Project">
//   Copyright (c) 2011 - 2013 Teoman Soygul. Licensed under MIT license.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

using System.IO;
using NBug.Core.Reporting.Info;
using NBug.Core.Util.Serialization;

namespace NBug.Core.Submission.Tracker
{
    internal class Trac : ProtocolBase
    {
        protected Trac(string connectionString)
            : base(connectionString)
        {
        }












        public override bool Send(string fileName, Stream file, Report report, SerializableException exception)
        {
            return true;
        }
    }
}