// --------------------------------------------------------------------------------------------------------------------
// <copyright file="IProtocolFactory.cs" company="NBug Project">
//   Copyright (c) 2011 - 2013 Teoman Soygul. Licensed under MIT license.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

namespace NBug.Core.Submission
{










    public interface IProtocolFactory
    {
        string SupportedType { get; }
        IProtocol FromConnectionString(string connectionString);
    }
}