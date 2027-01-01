# Bulk Crap Uninstaller for Windows 11

Use BCU to find installed applications, review a batch and run the uninstallers
registered by their publishers. This fork of [Bulk Crap Uninstaller](https://github.com/Klocman/Bulk-Crap-Uninstaller)
targets Windows 11 version 24H2 (build 26100) or later on x64 and ARM64.
Both packages include the .NET 11 Desktop Runtime. BCU can also remove 32-bit applications.

## Get a build

Open the [latest release](https://github.com/crazysmile-PhD/Bulk-Crap-Uninstaller/releases/latest)
and expand **Assets**. Select `x64` for Intel and AMD processors or `arm64`
for Windows on Arm.

- **Setup** — download `BCUninstaller_<version>_<architecture>.msi` and double-click it.
- **Portable** — extract `BCUninstaller_<version>_<architecture>_portable.zip` and open `BCUninstaller.exe`.

Windows handles installation, repair and removal. The MSI installs for all users in
Program Files and adds a Start menu shortcut. If you installed an older version
using an EXE, uninstall it in **Settings → Apps → Installed apps** first. Keep
your settings and personal files. Portable copies need no migration.

For development builds, sign in to GitHub and open **Artifacts** on a successful
[Windows build](https://github.com/crazysmile-PhD/Bulk-Crap-Uninstaller/actions/workflows/ci.yaml).
Builds from a pull request contain the proposed changes. Check the branch
and commit before installing. The included Help file is available offline in
English and Traditional Chinese.

## Uninstall a batch

1. Press **Ctrl+F**, find an application and check its row. Review the checked
   count after changing a filter. Hidden applications lose their checks.
2. Choose **Uninstall**. Review the applications and actions, then start the
   batch. Follow any prompts from Windows or the publisher.
3. If an app or file is in use, save your work and close the listed programs.
   For an unresponsive program, choose **Choose processes to end…**, verify
   the names and process IDs, and check only the processes you intend to end.
   **Force closing can lose unsaved work.** BCU continues when they exit.
4. After a confirmed removal the desktop app runs a [deep scan](doc/cleanup.md)
   by default. Review the results before removal. BCU preselects strong
   matches with direct evidence of ownership. Name-only matches stay
   visible and unchecked. Double-click
   a path to inspect it. The profile option includes recognized settings,
   usage records and extensions in the scan.
   BCU exports each selected registry key to a separate `.reg` file
   under `%LOCALAPPDATA%\BCUninstaller\Registry Backups` before removing it.
   Automatic file recycling and registry cleanup are optional. BCU skips
   review only when every result qualifies for an option you enabled on
   the wizard's Settings tab.
   The toolbar shows the last scan's counts when no apps are selected.

BCU skips folders it cannot fully review or that contain recognized recovery
data. Portable discovery, measuring missing sizes and
generating quiet commands are optional. Windows Update opens in Windows Settings.

### Preview from a terminal

```powershell
.\BCU-console.exe list --format=json
.\BCU-console.exe uninstall .\targets.bcul --dry-run
```

Use a saved BCU uninstall list for the second command. Read `BCU-console help`
for options and exit codes. Cleanup with `/J` needs a separate confirmation.

## Report a problem

Choose **Help → Report a problem on GitHub**. Review the prefilled issue and
the ZIP selected in File Explorer. Drag the ZIP into the issue and submit.
Attachments go to GitHub as soon as you drop them. See the [privacy notice](PrivacyPolicy.txt)
and the [issue tracker for this fork](https://github.com/crazysmile-PhD/Bulk-Crap-Uninstaller/issues).

## Build and contribute

Use the .NET 11 SDK on Windows 11. Run `publish.bat` for both architectures and formats, or
`dotnet msbuild publish.proj -p:Architecture=x64` for one architecture.
Choose `arm64` for Windows on Arm. Add `-t:Installer` to build the matching
MSI in `bin/installer/win-<architecture>`. The build uses Windows Installer
and MakeCab from Windows itself. No separate installer compiler is needed.

See the [contribution guide](CONTRIBUTING.md), [architecture](doc/architecture.md),
[interaction design](doc/interaction.md) and [cleanup rules](doc/cleanup.md).

BCU is distributed under the [Apache License 2.0](Licence.txt).
See [NOTICE](NOTICE) for authorship and [the original project](https://www.bcuninstaller.com/)
for upstream releases.
