[![Donate](https://img.shields.io/badge/donate-paypal-brightgreen.svg)](http://klocmansoftware.weebly.com/donate.html)
[![GitHub release](https://img.shields.io/github/release/klocman/Bulk-Crap-Uninstaller.svg)](https://github.com/Klocman/Bulk-Crap-Uninstaller/releases)
[![license](https://img.shields.io/github/license/klocman/Bulk-Crap-Uninstaller.svg)](https://github.com/Klocman/Bulk-Crap-Uninstaller/blob/master/Licence.txt)

### [:warning: Looking for maintainers :warning:](https://github.com/Klocman/Bulk-Crap-Uninstaller/discussions/289)

# Bulk Crap Uninstaller
Bulk Crap Uninstaller (or BCUninstaller) is a free (as in speech) program uninstaller. It excels at removing large amounts of applications with minimal user input. It can clean up leftovers, detect orphaned applications, run uninstallers according to premade lists, and much more! Even though BCU was made with IT pros in mind, it can be used by anyone with a basic understanding of how applications are installed/uninstalled in Windows.

BCU is fully compatible with Windows Store Apps, Steam, Windows Features and has special support for many uninstalling systems (NSIS, InnoSetup, Msiexec, and many other). Check below for a full list of functions.

Bulk Crap Uninstaller is licensed under Apache 2.0 open source license, and can be used in both private and commercial settings for free and with no obligations, as long as no conditions of the license are broken.

[Visit the official homepage](https://www.bcuninstaller.com/) to see the full list of quirks and features!

[Read the online documentation](https://htmlpreview.github.io/?https://github.com/Klocman/Bulk-Crap-Uninstaller/blob/master/doc/BCU_manual.html) if you have any questions or issues (the help file included with all releases). If you didn't find an answer to your question, feel free to [open a new issue](https://github.com/crazysmile-PhD/Bulk-Crap-Uninstaller/issues/new).

## Windows 11 builds

Use Windows 11 on x64 or ARM64 (build 26100 or newer). Both packages include the .NET 11 Desktop Runtime. You can still uninstall 32-bit applications.

Open a successful [Windows build](https://github.com/crazysmile-PhD/Bulk-Crap-Uninstaller/actions/workflows/ci.yaml) and download the artifact for your processor.

- **Setup** installs BCU and adds Start menu shortcuts.
- **Portable** runs directly after extraction. Launch `BCUninstaller.exe` in the extracted folder.

## How can I help?
Please check the [contribution](CONTRIBUTING.md) notes!

## Compiling
Use the .NET 11 SDK. Run `publish.bat` on Windows to build both self-contained packages, or `dotnet msbuild publish.proj -p:Architecture=x64` for one architecture. Choose `arm64` for Windows on Arm.
Build the matching installer with Inno Setup 6.7 using `ISCC /DArchitecture=x64 installer\BcuSetup.iss`.

## Screenshots
![preview](../gh-pages/assets/1.png)
![preview](../gh-pages/assets/4.png)
