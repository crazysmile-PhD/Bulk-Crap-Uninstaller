using Klocman.Tools;
using UninstallTools.Properties;

namespace UninstallTools.Uninstaller;





public sealed class NoWayToUninstallException() : NotSendableException(Localisation.UninstallError_Nowaytouninstall);
