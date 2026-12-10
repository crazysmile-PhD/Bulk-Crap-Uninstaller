# Architecture

The desktop entry point is `BCU.Wpf`. It uses native WPF controls, runs discovery away from the UI thread, and uses a virtualized list. The discovery service reports partial failures and missing helper executables. The uninstall service rejects protected, invalid and folder-deletion entries and runs interactive uninstallers one at a time after user confirmation. Stopping a batch skips queued items; it does not terminate an in-flight process.

`UninstallTools` owns discovery, entry merging, uninstaller dispatch and the CLI's cleanup logic. `KlocTools` contains shared non-UI Windows utilities. Store, Steam, Oculus and script discovery use separate helper executables next to the application. Vendor handoff is not proof of removal. The console remains a separate client of the engine.

The framework-dependent release is published as one AnyCPU output directory containing the WPF executable, console, helpers and dependencies. It requires Windows and the .NET 11 Desktop runtime. See the repository README for build instructions and omitted features.
