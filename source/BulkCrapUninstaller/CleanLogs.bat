title Removing BCU log files...
@echo off
cls

if not exist %LOCALAPPDATA% (

set APPDATASAFE=%APPDATA%
) else (
set APPDATASAFE=%LOCALAPPDATA%
)


echo Waiting for BCUninstaller to exit...
:loop
tasklist | find "BCUninstaller.exe " >nul
if not errorlevel 1 (

    ping -n 2 127.0.0.1 >nul
    goto :loop
)


ping -n 2 127.0.0.1 >nul



cd /d "%APPDATASAFE%\Microsoft"

echo Deleting Assembly Usage Logs...
del /f /s BCUninstaller.exe.log SteamHelper.exe.log StoreAppHelper.exe.log UninstallerAutomatizer.exe.log UpdateHelper.exe.log

echo Deleting .NET generated drectories...
REM Settings directory automatically created by .NET
set SETTINGSDIR=%APPDATASAFE%\Marcin_Szeniak

if not exist %SETTINGSDIR% (
exit
)


for /d %%G in ("%SETTINGSDIR%\BCUninstaller*") do rd /s /q "%%~G"


for /d %%i in ("%SETTINGSDIR%\*") do exit


rd "%SETTINGSDIR%"

exit