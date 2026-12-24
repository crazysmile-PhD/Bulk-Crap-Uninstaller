using Klocman.Tools;
using UninstallTools.Properties;

namespace UninstallTools.Uninstaller;

internal sealed class NoWayToUninstallException() : NotSendableException(Localisation.UninstallError_Nowaytouninstall);
