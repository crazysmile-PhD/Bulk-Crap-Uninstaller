// --------------------------------------------------------------------------------------------------------------------
// <copyright file="IProtocol.cs" company="NBug Project">
//   Copyright (c) 2011 - 2013 Teoman Soygul. Licensed under MIT license.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

using System.IO;
using NBug.Core.Reporting.Info;
using NBug.Core.Util.Serialization;

namespace NBug.Core.Submission
{




    public interface IProtocol
    {



        string ConnectionString { get; }









        bool Send(string fileName, Stream file, Report report, SerializableException exception);
    }
}