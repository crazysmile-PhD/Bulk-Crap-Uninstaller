using System;

namespace Klocman.Tools
{

    public class NotSendableException(string message) : Exception(message);
}
