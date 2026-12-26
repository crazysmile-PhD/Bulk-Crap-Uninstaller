#requires -Version 7.2
[CmdletBinding()]
param(
    [string] $Tag,
    [Parameter(Mandatory)] [string] $Destination
)

$ErrorActionPreference = 'Stop'
$repo = 'crazysmile-PhD/Bulk-Crap-Uninstaller'
$id = 'crazysmile-PhD.BulkCrapUninstaller'
$project = "https://github.com/$repo"
$schema = '1.28.0'
$stable = '^v[0-9]+\.[0-9]+(?:\.[0-9]+){0,2}$'
if ($Tag -and $Tag -cnotmatch $stable) { throw 'Expected a stable version tag like v6.4.' }
$ref = if ($Tag) { "tags/$Tag" } else { 'latest' }
$release = gh api "repos/$repo/releases/$ref" | ConvertFrom-Json
if ($LASTEXITCODE -ne 0 -or !$release -or $release.draft -or $release.prerelease -or
    $release.tag_name -cnotmatch $stable -or ($Tag -and $release.tag_name -cne $Tag)) {
    throw 'A published stable release of this fork is required.'
}
$Tag = $release.tag_name
$version = ($Tag.Substring(1).Split('.') + @('0','0') | Select-Object -First 4) -join '.'
$date = ([DateTimeOffset]$release.published_at).UtcDateTime.ToString('yyyy-MM-dd')
$path = Join-Path $Destination "manifests/c/crazysmile-PhD/BulkCrapUninstaller/$version"

# WinGet owns the extracted directory and registers the two aliases. Never
# correlate with the upstream Inno setup, its product code or its install path.
$installers = foreach ($arch in 'x64','arm64') {
    $name = "BCUninstaller_$($version)_$($arch)_portable.zip"
    $assets = @($release.assets | Where-Object name -CEQ $name)
    $url = "$project/releases/download/$Tag/$name"
    if ($assets.Count -ne 1 -or $assets[0].browser_download_url -cne $url -or
        $assets[0].state -ne 'uploaded' -or $assets[0].digest -cnotmatch '^sha256:[a-f0-9]{64}$') {
        throw "Missing or unexpected release asset $name"
    }
    $hash = $assets[0].digest.Substring(7).ToUpperInvariant()
    @"
- Architecture: $arch
  InstallerUrl: $url
  InstallerSha256: $hash
"@
}

function Write-ManifestFile([string]$Type, [string]$Suffix, [string]$Fields) {
    $content = @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.$Type.$schema.schema.json

PackageIdentifier: $id
PackageVersion: $version
$Fields
ManifestType: $Type
ManifestVersion: $schema
"@
    Set-Content -LiteralPath (Join-Path $path "$id$Suffix.yaml") -Value $content -Encoding utf8NoBOM
}

[void][IO.Directory]::CreateDirectory($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($path))
Write-ManifestFile 'version' '' 'DefaultLocale: en-US'
Write-ManifestFile 'defaultLocale' '.locale.en-US' @"
PackageLocale: en-US
Publisher: crazysmile-PhD
PublisherUrl: https://github.com/crazysmile-PhD
PublisherSupportUrl: $project/issues
PrivacyUrl: $project/blob/$Tag/PrivacyPolicy.txt
PackageName: Bulk Crap Uninstaller (crazysmile-PhD fork)
PackageUrl: $project
License: Apache-2.0
LicenseUrl: $project/blob/$Tag/Licence.txt
ShortDescription: Uninstall Windows applications in batches and review leftover files and registry keys.
Description: |-
  This independent fork of Bulk Crap Uninstaller targets Windows 11 24H2 and later. It scans for leftovers after uninstalling applications and lets you review scored suggestions before removal.
  WinGet installs the portable build. Run bcu-crazysmile for the desktop app or bcu-crazysmile-console for the command line.
Moniker: bcu-crazysmile
Tags:
- bcu
- cleanup
- uninstaller
ReleaseNotesUrl: $project/releases/tag/$Tag
"@
Write-ManifestFile 'installer' '.installer' @"
MinimumOSVersion: 10.0.26100.0
InstallerType: zip
NestedInstallerType: portable
ArchiveBinariesDependOnPath: true
NestedInstallerFiles:
- RelativeFilePath: BCUninstaller.exe
  PortableCommandAlias: bcu-crazysmile
- RelativeFilePath: BCU-console.exe
  PortableCommandAlias: bcu-crazysmile-console
Commands:
- bcu-crazysmile
- bcu-crazysmile-console
ReleaseDate: $date
Installers:
$($installers -join [Environment]::NewLine)
"@
(Resolve-Path -LiteralPath $path).Path
