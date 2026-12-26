$Profiles['obsidian'] = @{
    Name = 'Obsidian'
    Version = '1.15.1'
    Uri = 'https://github.com/obsidianmd/obsidian-releases/releases/download/v1.15.1/Obsidian-1.15.1.exe'
    Sha256 = '218C7D30ACC065355CE94719DD996D5E2A2347CDE3811EA5DC29380583F02B58'
    Match = '^Obsidian(?: [0-9.]+)?$'
    InstallArgs = @('/S','/currentuser')
    Exe = 'Obsidian.exe'
    LaunchArgs = @()
    UninstallArgs = @('/S','/currentuser')
    Data = @("$env:APPDATA\obsidian","$env:LOCALAPPDATA\obsidian-updater")
    Keys = @('HKCU:\Software\Obsidian','HKCU:\Software\Classes\obsidian')
    DefaultDir = "$env:LOCALAPPDATA\Programs\Obsidian"
}

$Profiles['sharex'] = @{
    Name = 'ShareX'
    Version = '22.5.0'
    Uri = 'https://github.com/ShareX/ShareX/releases/download/v22.5.0/ShareX-22.5.0-setup-x64.exe'
    Sha256 = '0AC699FDE6D29C53EC135864509A7B802FA2E9004484F34165095E5A744D4C0F'
    Match = '^ShareX(?: [0-9.]+)?(?: \(64-bit\))?$'
    InstallArgs = @('/ALLUSERS','/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/SP-','/NORUN')
    Exe = 'ShareX.exe'
    LaunchArgs = @()
    UninstallArgs = @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART')
    Data = @("$env:APPDATA\ShareX","$env:LOCALAPPDATA\ShareX","$env:USERPROFILE\Documents\ShareX")
    Keys = @('HKCU:\Software\ShareX','HKLM:\Software\ShareX','HKCU:\Software\Classes\ShareX')
    DefaultDir = "$env:ProgramFiles\ShareX"
}

$Profiles['vlc'] = @{
    Name = 'VLC media player'
    Version = '3.0.24'
    Uri = 'https://download.videolan.org/pub/videolan/vlc/3.0.24/win64/vlc-3.0.24-win64.exe'
    Sha256 = 'D711E1E1FE52052748C39080C7DCE63F6B7E4C315EFEDF1774A3F1957B782FF3'
    Match = '^VLC media player$'
    DefaultDir = "$env:ProgramFiles\VideoLAN\VLC"
    InstallArgs = @('/S')
    Exe = 'vlc.exe'
    LaunchArgs = @('--no-qt-privacy-ask','--no-qt-updates-notif','--no-media-library','--aout=dummy','--play-and-exit',"$Scratch\demo.wav")
    UninstallArgs = @('/S')
    Data = @("$env:APPDATA\vlc", "$env:LOCALAPPDATA\vlc", "$env:ProgramData\VideoLAN\VLC")
    Keys = @('HKCU:\Software\VideoLAN\VLC','HKLM:\Software\VideoLAN\VLC')
}

$Profiles['notepadplusplus'] = @{
    Name = 'Notepad++'
    Version = '8.9.9.1'
    Uri = 'https://github.com/notepad-plus-plus/notepad-plus-plus/releases/download/v8.9.9.1/npp.8.9.9.1.Installer.x64.exe'
    Sha256 = 'CE3267F5C4E7E42F847E00F4B20234DA6150647203033CDDE34A69593EFC3152'
    Match = '^Notepad\+\+(?: \(64-bit x64\))?$'
    DefaultDir = "$env:ProgramFiles\Notepad++"
    InstallArgs = @('/S')
    Exe = 'notepad++.exe'
    LaunchArgs = @('-multiInst',"$Scratch\demo.txt")
    UninstallArgs = @('/S')
    Data = @("$env:APPDATA\Notepad++", "$env:LOCALAPPDATA\Notepad++", "$env:ProgramData\Notepad++")
    Keys = @('HKCU:\Software\Notepad++','HKLM:\Software\Notepad++')
}


$Profiles['sumatrapdf'] = @{
    Name = 'SumatraPDF'
    Version = '3.6.1'
    Uri = 'https://www.sumatrapdfreader.org/dl/rel/3.6.1/SumatraPDF-3.6.1-64-install.exe'
    Sha256 = '1EEE71CCCD2EA6E94D5BCEA54EE2F759844DA3E1A0EE2F6045035B1D17B94381'
    Match = '^SumatraPDF$'
    InstallArgs = @('-install', '-all-users', '-silent')
    Exe = 'SumatraPDF.exe'
    LaunchArgs = @("$Scratch\demo.pdf")
    UninstallArgs = @('-uninstall', '-all-users', '-silent')
    Data = @("$env:LOCALAPPDATA\SumatraPDF", "$env:APPDATA\SumatraPDF")
    Keys = @('HKCU:\Software\SumatraPDF', 'HKLM:\Software\SumatraPDF')
    DefaultDir = "$env:ProgramFiles\SumatraPDF"
}

$Profiles['audacity'] = @{
    Name = 'Audacity'
    Version = '3.7.9'
    Uri = 'https://github.com/audacity/audacity/releases/download/Audacity-3.7.9/audacity-win-3.7.9-64bit.exe'
    Sha256 = 'E3096847AC4270D304E9B112D153642A72B66B42E13F83A32F06EECFB4CE7E48'
    Match = '^Audacity(?:\s+\d+(?:\.\d+){0,3})?(?:\s+\(64-bit\))?$'
    InstallArgs = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-')
    Exe = 'Audacity.exe'
    LaunchArgs = @("$Scratch\demo.wav")
    UninstallArgs = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART')
    Data = @("$env:APPDATA\audacity", "$env:LOCALAPPDATA\Audacity", "$env:ProgramData\Audacity")
    Keys = @('HKCU:\Software\Audacity', 'HKCU:\Software\Audacity Team\Audacity', 'HKCU:\Software\Classes\Audacity')
    DefaultDir = "$env:ProgramFiles\Audacity"
}

$Profiles['keepass'] = @{
    Name = 'KeePass'
    Version = '2.62'
    Uri = 'https://downloads.sourceforge.net/project/keepass/KeePass%202.x/2.62/KeePass-2.62-Setup.exe'
    Sha256 = '84CD9829FC4DBB04320DB69D7BC78DBE29A70142C16B474D4ACD7463DC45409E'
    Match = '^KeePass(?: Password Safe)? 2(?:\.\d+){0,3}(?:\s+\(64-bit\))?$'
    InstallArgs = @('/ALLUSERS', '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-')
    Exe = 'KeePass.exe'
    LaunchArgs = @()
    UninstallArgs = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART')
    Data = @("$env:APPDATA\KeePass", "$env:LOCALAPPDATA\KeePass")
    Keys = @('HKCU:\Software\KeePass', 'HKCU:\Software\Dominik Reichl\KeePass', 'HKLM:\Software\KeePass')
    DefaultDir = "$env:ProgramFiles\KeePass Password Safe 2"
}
