# Bulk Crap Uninstaller

Bulk Crap Uninstaller is a Windows application for finding installed programs and running their uninstallers in batches. This branch uses a native WPF interface and the existing discovery and uninstall engine.

## Using the application

Download and extract the entire ZIP to a folder, then run `BCUninstaller.exe` from that folder. Keep the accompanying DLLs and helper executables together. No installer is required.

The application scans installed software on startup. Search by name or publisher, select one or more rows, and choose **Uninstall selected**. Review the selection and confirm before the uninstallers start. They run one at a time. **Stop after current** skips the remaining queue without terminating an uninstaller already running. After a batch, a dialog shows the results and the list refreshes automatically. When the refreshed inventory is complete and nonempty, the application offers to scan completed items for leftovers.

Normal uninstall skips protected, invalid, and folder-deletion entries. Scan warnings mean that the list may be incomplete. Steam and Oculus requests are handed to their official clients and can remain unconfirmed; check those clients to verify removal.

The WPF tools menu includes a reviewable leftover and orphan scan, startup-item management, application registry backup/editing and MSI repair or modification. **Force uninstall** scans selected applications for candidate files, registry entries and other traces without running their uninstallers. Protected and system entries are skipped; Steam, Oculus and Store applications should first be removed through their official client. The list menu provides advanced filters, BCU list import/export, JSON/XML reports and a size map. Settings support Simplified Chinese and English and a default quiet-uninstall preference. Existing settings from the former WinForms application are not imported. The command-line application remains available separately; run `BCU-console help` for its supported operations.

Quiet uninstall uses an application's available silent command, with interactive fallback. Automatic clicking of third-party uninstall dialogs is not implemented. Scan results are candidates and require review; the cleanup tool does not delete anything without selection and confirmation. After manual processing, the application refreshes the list and offers a further leftover scan for applications with successfully processed candidates when a complete, nonempty inventory is available. Unverified command results are not counted as completed removals.

## Requirements and build

Windows 10 version 1903 or later on x64 and the .NET 11 Windows Desktop runtime are required for the framework-dependent distribution. Building requires the .NET 11 SDK and Visual Studio Build Tools with full MSBuild; the discovery engine uses a COM reference that `dotnet build` cannot resolve.

```powershell
& 'C:\Program Files (x86)\Microsoft Visual Studio\18\BuildTools\MSBuild\Current\Bin\MSBuild.exe' source\BCU.Wpf\BCU.Wpf.csproj /restore /p:Configuration=Release
```

The MSBuild path depends on the Visual Studio installation. `publish.bat` produces the application and required helpers in a common output directory and packages them as `bin\BCUninstaller.zip`. See [the WPF project notes](source/BCU.Wpf/README.md) for development details.

Originally created by [Marcin Szeniak and contributors](https://github.com/Klocman/Bulk-Crap-Uninstaller). Licensed under the [Apache License 2.0](Licence.txt); see [NOTICE](NOTICE).
