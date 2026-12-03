using System;

namespace Klocman.Tools
{
    /// <summary>An expected error that should not be sent to the error-reporting service.</summary>
    public class NotSendableException(string message) : Exception(message);
}
