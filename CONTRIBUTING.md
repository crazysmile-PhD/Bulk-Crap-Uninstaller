## How to file a bug report

Choose **Report a problem on GitHub** in the Help menu or **GitHub** in the error dialog. BCU opens a [new issue](https://github.com/crazysmile-PhD/Bulk-Crap-Uninstaller/issues/new) with the title and description filled in. File Explorer selects your diagnostic ZIP.

1. Drag the selected ZIP into the issue.
2. Click **Submit new issue**.

You can add context if you like. GitHub receives attachments when you drop them. Only share files you are comfortable making public.

## Suggest a feature

Open an issue on this fork. Describe the task you are trying to complete and the outcome you expect.

## Translate BCU

1. Clone this fork or download the source for the branch you want to translate.
2. Open the `source` directory with [ResxTranslator](https://github.com/HakanL/resxtranslator). Select an existing language or add a language under **Languages → Add**.
3. Translate the text in `.resx` resources. Preserve format placeholders, keyboard accelerators and line breaks. Leave embedded binary resources alone.
4. Save the changed resources and check the affected screens in your language. Open a pull request with the changes, or attach the changed resources to an issue on this fork.

## How to contribute code
The best way is to push any changes you wish to make to your fork of this repository and then start a Pull Request.

Try to limit the contents of your PRs to a single bug fix or a single feature (it's best to create a new branch for each bugfix or feature). This makes it much easier to review and verify, and makes merging easier.

### How to set up your environment
Use the .NET 11 SDK on Windows 11. If you use Visual Studio, install the .NET desktop development workload. The SDK builds all projects, including the native .NET app hosts.

Run `dotnet test source/BulkCrapUninstallerTests/BulkCrapUninstallerTests.csproj -c Release`. CI also checks disposable Windows Installer packages, directory links, registry backups and installation on native x64 and ARM64 runners.

Add shared messages and images to the neutral `.resx` file. For resources marked `Accessor="internal"` or `Accessor="public"` in the project, the build generates static properties in `obj`. Use a C# identifier for each key. Dots in image keys become underscores in property names. Keep translations in the language-specific `.resx` files.

Start with the [architecture guide](doc/architecture.md) for shared discovery and the [cleanup rules](doc/cleanup.md) for removal decisions. Keep the desktop and console on the same policy. Use disposable fixtures for tests that change files, applications or registry keys. Follow the [interaction checklist](doc/interaction.md) for UI changes.

## WinGet releases

The [WinGet workflow](https://github.com/crazysmile-PhD/Bulk-Crap-Uninstaller/actions/workflows/winget.yml) prepares `crazysmile-PhD.BulkCrapUninstaller` on stable releases. You can also run it for a published tag. The MSI and upstream installer share an installation path, so WinGet uses dedicated ZIPs. The separate package exposes `bcu-crazysmile` and `bcu-crazysmile-console`. Close the original GUI before opening this fork because the two versions share a single-instance lock.

Before publishing a stable release, run `./.github/scripts/New-WinGetArchive.ps1 -PortableZip <path>` once for each final `*_portable.zip`. Attach both resulting `*_winget.zip` files alongside the original downloads. Only the two executable filenames change. WinGet adds the package directory to the user PATH so the .NET launchers can load their adjacent DLLs. Start a fresh elevated terminal to run the commands.

After the x64 and ARM64 checks pass, download the WinGet artifact. Submit just the generated version directory in a [manifest pull request](https://github.com/microsoft/winget-pkgs/blob/master/doc/FirstContribution.md). The workflow has read-only repository access and does not submit changes to other repositories. Keep the upstream package ID and existing manifests untouched.
