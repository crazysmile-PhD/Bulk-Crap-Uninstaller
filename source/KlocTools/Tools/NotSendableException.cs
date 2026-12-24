using System;

namespace Klocman.Tools;

// A condition the user can resolve locally, such as an application without an uninstall command.
public abstract class NotSendableException : Exception
{
    protected NotSendableException() { }
    protected NotSendableException(string message) : base(message) { }
    protected NotSendableException(string message, Exception innerException) : base(message, innerException) { }
}
