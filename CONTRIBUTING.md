# Contributing

Report a problem with steps to reproduce it and relevant diagnostics. Keep changes focused and describe how they were verified.

Build on Windows with the .NET 11 SDK and Visual Studio Build Tools with .NET desktop support. Use full MSBuild because UninstallTools resolves a COM reference; see the repository README for a build command. Run the test project before submitting changes. Avoid performing real uninstalls in automated tests.

The WPF application lives in `source/BCU.Wpf`, the command-line client in `source/BCU-console`, and discovery and uninstall logic in `source/UninstallTools`. Store, Steam, Oculus and script integrations use helper executables. `publish.bat` produces the ZIP distribution without an installer.
