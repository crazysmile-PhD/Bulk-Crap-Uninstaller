# WPF application

`BCU.Wpf` is the desktop entry point. The window binds the existing discovery results to a virtualized WPF `DataGrid`; discovery runs off the UI thread and search updates are debounced. Uninstall requests go through the shared `UninstallTools` engine sequentially, after confirmation. Folder-deletion fallbacks are not supported.

The engine and helper executables are retained for discovery and vendor handoff. The application reports incomplete scans and unconfirmed vendor handoffs. Stop-after-current does not terminate a running uninstaller. Cleanup and orphan scans present selectable candidates; registry changes require backup and confirmation. The tools menu also exposes startup management and application maintenance. After a batch, the list is refreshed automatically and the results remain visible for review.

Build the project with Visual Studio's full MSBuild and the .NET 11 SDK. COM reference resolution in `UninstallTools` is not supported by `dotnet build`. The repository's `publish.bat` packages a framework-dependent application and its helper executables as a ZIP; keep the extracted files together. See the [repository README](../../README.md) for requirements and the intentionally reduced feature set.
