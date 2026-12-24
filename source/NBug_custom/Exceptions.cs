// --------------------------------------------------------------------------------------------------------------------
// <copyright file="Exceptions.cs" company="NBug Project">
//   Copyright (c) 2011 - 2013 Teoman Soygul. Licensed under MIT license.
// </copyright>
// --------------------------------------------------------------------------------------------------------------------

using System;
using NBug.Core.Reporting;
using NBug.Core.Util;

namespace NBug
{
    public static class Exceptions
    {






        public static void Report(Exception exception)
        {

            new BugReport().Report(exception, ExceptionThread.Main);
        }
    }
}