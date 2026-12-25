using System;
using Klocman.Tools;
using UninstallTools.Properties;

namespace UninstallTools.Uninstaller;

internal sealed class NoWayToUninstallException : NotSendableException
{
    public NoWayToUninstallException() : this(Localisation.UninstallError_Nowaytouninstall) { }
    public NoWayToUninstallException(string message) : base(message) { }
    public NoWayToUninstallException(string message, Exception innerException) : base(message, innerException) { }
}
