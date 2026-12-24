# Build a single-file, per-user MSI on a disposable Windows runner. No custom actions,
# network sources, elevated installs, or references to installed third-party products.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'This native smoke test requires a disposable GitHub-hosted Windows runner.'
}
$id = [guid]::NewGuid()
$code = $id.ToString('B').ToUpperInvariant()
$component = [guid]::NewGuid().ToString('B').ToUpperInvariant()
$name = 'BCU-Fixture-' + $id.ToString('N')
$dir = Join-Path $env:RUNNER_TEMP $name
$path = Join-Path $dir 'test.msi'
$msiexec = Join-Path $env:SystemRoot 'System32\msiexec.exe'
New-Item -Type Directory -Path $dir | Out-Null
$installed = $false

function New-InstallerFixture {
    $installer = New-Object -ComObject WindowsInstaller.Installer
    $db = $installer.GetType().InvokeMember('OpenDatabase', 'InvokeMethod', $null, $installer, @($path, 3))
    $summary = $db.GetType().InvokeMember('SummaryInformation', 'GetProperty', $null, $db, @(10))
    $properties = @{2='Installation Database';3=$name;4='BCU Tests';7='Intel;1033';
        9=[guid]::NewGuid().ToString('B').ToUpperInvariant();14=200;15=0}
    foreach ($key in $properties.Keys) {
        $summary.GetType().InvokeMember('Property', 'SetProperty', $null, $summary, @($key, $properties[$key]))
    }
    $summary.GetType().InvokeMember('Persist', 'InvokeMethod', $null, $summary, $null)

    function Invoke-InstallerSql([string] $sql) {
        $view = $db.GetType().InvokeMember('OpenView', 'InvokeMethod', $null, $db, @($sql))
        $view.GetType().InvokeMember('Execute', 'InvokeMethod', $null, $view, $null)
        $view.GetType().InvokeMember('Close', 'InvokeMethod', $null, $view, $null)
    }

    Invoke-InstallerSql 'CREATE TABLE `Property` (`Property` CHAR(72) NOT NULL, `Value` CHAR(0) NOT NULL PRIMARY KEY `Property`)'
    $values = @{ProductCode=$code;ProductName=$name;ProductVersion='1.2.3';ProductLanguage='1033';Manufacturer='BCU Tests'}
    foreach ($key in $values.Keys) {
        Invoke-InstallerSql "INSERT INTO ``Property`` (``Property``,``Value``) VALUES ('$key','$($values[$key])')"
    }
    Invoke-InstallerSql 'CREATE TABLE `Directory` (`Directory` CHAR(72) NOT NULL, `Directory_Parent` CHAR(72), `DefaultDir` CHAR(255) NOT NULL PRIMARY KEY `Directory`)'
    Invoke-InstallerSql "INSERT INTO ``Directory`` (``Directory``,``DefaultDir``) VALUES ('TARGETDIR','SourceDir')"
    Invoke-InstallerSql "INSERT INTO ``Directory`` (``Directory``,``Directory_Parent``,``DefaultDir``) VALUES ('LocalAppDataFolder','TARGETDIR','.')"
    Invoke-InstallerSql "INSERT INTO ``Directory`` (``Directory``,``Directory_Parent``,``DefaultDir``) VALUES ('INSTALLDIR','LocalAppDataFolder','BCUTEST|$($name):.')"
    Invoke-InstallerSql 'CREATE TABLE `Feature` (`Feature` CHAR(38) NOT NULL, `Feature_Parent` CHAR(38), `Title` CHAR(64), `Description` CHAR(255), `Display` SHORT, `Level` SHORT NOT NULL, `Directory_` CHAR(72), `Attributes` SHORT NOT NULL PRIMARY KEY `Feature`)'
    Invoke-InstallerSql "INSERT INTO ``Feature`` (``Feature``,``Level``,``Attributes``) VALUES ('Main',1,0)"
    Invoke-InstallerSql 'CREATE TABLE `Component` (`Component` CHAR(72) NOT NULL, `ComponentId` CHAR(38), `Directory_` CHAR(72) NOT NULL, `Attributes` SHORT NOT NULL, `Condition` CHAR(255), `KeyPath` CHAR(72) PRIMARY KEY `Component`)'
    Invoke-InstallerSql "INSERT INTO ``Component`` (``Component``,``ComponentId``,``Directory_``,``Attributes``,``KeyPath``) VALUES ('TestFile','$component','INSTALLDIR',0,'Proof')"
    Invoke-InstallerSql 'CREATE TABLE `FeatureComponents` (`Feature_` CHAR(38) NOT NULL, `Component_` CHAR(72) NOT NULL PRIMARY KEY `Feature_`,`Component_`)'
    Invoke-InstallerSql "INSERT INTO ``FeatureComponents`` (``Feature_``,``Component_``) VALUES ('Main','TestFile')"
    Invoke-InstallerSql 'CREATE TABLE `File` (`File` CHAR(72) NOT NULL, `Component_` CHAR(72) NOT NULL, `FileName` CHAR(255) NOT NULL, `FileSize` LONG NOT NULL, `Version` CHAR(72), `Language` CHAR(20), `Attributes` SHORT, `Sequence` SHORT NOT NULL PRIMARY KEY `File`)'
    Invoke-InstallerSql "INSERT INTO ``File`` (``File``,``Component_``,``FileName``,``FileSize``,``Attributes``,``Sequence``) VALUES ('Proof','TestFile','proof.txt',36,8192,1)"
    Invoke-InstallerSql 'CREATE TABLE `Media` (`DiskId` SHORT NOT NULL, `LastSequence` SHORT NOT NULL, `DiskPrompt` CHAR(64), `Cabinet` CHAR(255), `VolumeLabel` CHAR(32), `Source` CHAR(72) PRIMARY KEY `DiskId`)'
    Invoke-InstallerSql 'INSERT INTO `Media` (`DiskId`,`LastSequence`) VALUES (1,1)'
    Invoke-InstallerSql 'CREATE TABLE `InstallExecuteSequence` (`Action` CHAR(72) NOT NULL, `Condition` CHAR(255), `Sequence` SHORT PRIMARY KEY `Action`)'
    $actions = @{CostInitialize=800;FileCost=900;CostFinalize=1000;InstallValidate=1400;InstallInitialize=1500;
        ProcessComponents=1600;UnpublishFeatures=1800;RemoveFiles=3500;InstallFiles=4000;RegisterProduct=6100;
        PublishFeatures=6300;PublishProduct=6400;InstallFinalize=6600}
    foreach ($action in $actions.Keys) {
        Invoke-InstallerSql "INSERT INTO ``InstallExecuteSequence`` (``Action``,``Sequence``) VALUES ('$action',$($actions[$action]))"
    }
    $db.GetType().InvokeMember('Commit', 'InvokeMethod', $null, $db, $null)
}

try {
    [IO.File]::WriteAllText((Join-Path $dir 'proof.txt'), $id.ToString('D'))
    New-InstallerFixture
    [GC]::Collect()
    [GC]::WaitForPendingFinalizers()
    $log = Join-Path $dir 'install.log'
    $install = Start-Process $msiexec -ArgumentList "/i `"$path`" /qn /norestart /L*v `"$log`"" -Wait -PassThru
    if ($install.ExitCode -ne 0) {
        if (Test-Path $log) { Select-String -Path $log -Pattern 'Return value 3|Error [0-9]+' -Context 3 }
        throw "Fixture install exited with $($install.ExitCode)"
    }
    $installed = $true
    dotnet source\BulkCrapUninstallerTests\bin\BulkCrapUninstallerTests.dll msi-fixture $id
    if ($LASTEXITCODE -ne 0) { throw "Native MSI probe exited with $LASTEXITCODE" }
    $installed = $false
    Write-Host 'Verified per-user product registration, file identity, BCU uninstall and fresh removal state.'
}
finally {
    if ($installed) { Start-Process $msiexec -ArgumentList "/x $code /qn /norestart" -Wait }
    Remove-Item -LiteralPath $dir -Recurse -Force
}
