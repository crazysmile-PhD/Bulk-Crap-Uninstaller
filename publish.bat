@echo off
setlocal
cd /d "%~dp0"

set "msbuild="
set "vswhere=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if exist "%vswhere%" for /f "delims=" %%I in ('"%vswhere%" -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\amd64\MSBuild.exe') do if not defined msbuild set "msbuild=%%~fI"
if not defined msbuild for /f "delims=" %%I in ('where msbuild 2^>nul') do if not defined msbuild set "msbuild=%%~fI"
if not defined msbuild (
  echo MSBuild not found. Install Visual Studio Build Tools with .NET desktop support.
  exit /b 1
)

rem Use a clean, framework-dependent AnyCPU output. .NET Desktop Runtime 11 is required.
set "target=%CD%\bin\publish-AnyCPU-net11.0"
if exist "%target%" rmdir /s /q "%target%"
if exist "%target%" exit /b 1

for %%P in (BCU.Wpf BCU-console StoreAppHelper SteamHelper OculusHelper ScriptHelper) do (
  call :publish "%%P"
  if errorlevel 1 exit /b 1
)
copy /y "%CD%\PORTABLE_README.txt" "%target%\README.txt" >nul
if errorlevel 1 exit /b 1
set "bcuArchive=%CD%\bin\BCUninstaller.zip"
powershell -NoProfile -NonInteractive -Command "Compress-Archive -Path (Join-Path $env:target '*') -DestinationPath $env:bcuArchive -Force"
if errorlevel 1 exit /b 1
echo Published to %target%
echo Packaged as %bcuArchive%
exit /b 0

:publish
"%msbuild%" "source\%~1\%~1.csproj" /restore /t:Publish /m /p:Configuration=Release /p:Platform=AnyCPU /p:SelfContained=false /p:PublishSingleFile=false /p:PublishTrimmed=false /p:PublishDir="%target%" /verbosity:minimal
exit /b %errorlevel%
