@echo off
setlocal
pushd "%~dp0" || exit /b 1
for %%A in (x64 arm64) do (
    dotnet msbuild publish.proj -t:Installer -p:Architecture=%%A -verbosity:minimal
    if errorlevel 1 (popd & exit /b 1)
)
popd
