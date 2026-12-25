#nullable enable
namespace UninstallTools.Startup.Normal;

// The Run value (or shortcut) and its StartupApproved value always move as a pair.
internal sealed record StartupPointData(bool AllUsers, bool IsRegKey, bool IsRunOnce, bool IsWow,
    string Name, string Path, string ApprovalPath)
{
    internal static StartupPointData Registry(bool allUsers, bool once = false, bool wow = false)
    {
        var hive = allUsers ? "HKEY_LOCAL_MACHINE" : "HKEY_CURRENT_USER";
        var key = once ? "RunOnce" : "Run";
        var display = (allUsers ? "HKLM" : "HKCU") + (wow ? @"\Wow\" : @"\") + key;
        var path = hive + @"\Software\" + (wow ? @"Wow6432Node\" : "") + @"Microsoft\Windows\CurrentVersion\" + key;
        return new(allUsers, true, once, wow, display, path, Approval(hive) + key + (wow ? "32" : ""));
    }

    internal static StartupPointData Folder(bool allUsers, string path) =>
        new(allUsers, false, false, false, allUsers ? @"Common\Startup" : @"User\Startup", path,
            Approval(allUsers ? "HKEY_LOCAL_MACHINE" : "HKEY_CURRENT_USER") + "StartupFolder");

    private static string Approval(string hive) => hive + @"\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
}
