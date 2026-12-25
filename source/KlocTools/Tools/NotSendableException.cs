using System;

namespace Klocman.Tools;

public abstract class NotSendableException : Exception
{
    protected NotSendableException() { }
    protected NotSendableException(string message) : base(message) { }
    protected NotSendableException(string message, Exception innerException) : base(message, innerException) { }
}
