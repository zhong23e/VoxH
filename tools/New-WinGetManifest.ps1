# Build a local manifest only. No repository submission.
[CmdletBinding()]
param([string]$Directory,[string]$OutDir,[switch]$Validate)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$version=([xml](Get-Content "$root/src/VoxH.csproj" -Raw)).Project.PropertyGroup[0].Version
if (!$Directory) { $Directory="$root/release/public-v$version" }
if (!$OutDir) { $OutDir="$root/release/winget-v$version" }
$asset="VoxH-$version-win-x64.zip"
$sha=(Get-FileHash -LiteralPath "$Directory/$asset" -Algorithm SHA256).Hash
if ("$sha  $asset" -notin (Get-Content -LiteralPath "$Directory/VoxH-$version-SHA256SUMS.txt")) { throw 'Unverified archive' }
$zip=[IO.Compression.ZipFile]::OpenRead("$Directory/$asset")
try {
    foreach ($entry in 'VoxH.exe','current/VoxH.Settings.exe','current/VoxH.exe') {
        if ($entry -cnotin $zip.Entries.FullName) { throw "Missing $entry" }
    }
} finally { $zip.Dispose() }
$manifest=@"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.singleton.1.9.0.schema.json

PackageIdentifier: zhong23e.VoxH
PackageVersion: $version
PackageLocale: en-US
Publisher: VoxH contributors
PublisherUrl: https://github.com/zhong23e
PackageName: VoxH
PackageUrl: https://github.com/zhong23e/VoxH
License: MIT
LicenseUrl: https://github.com/zhong23e/VoxH/blob/v$version/LICENSE
ShortDescription: Real-time bilingual dictation for Windows with a local speech model and optional cloud services.
ReleaseNotesUrl: https://github.com/zhong23e/VoxH/releases/tag/v$version
InstallerType: zip
NestedInstallerType: portable
NestedInstallerFiles:
- RelativeFilePath: VoxH.exe
  PortableCommandAlias: voxh
Installers:
- Architecture: x64
  InstallerUrl: https://github.com/zhong23e/VoxH/releases/download/v$version/$asset
  InstallerSha256: $sha
ManifestType: singleton
ManifestVersion: 1.9.0
"@
[void][IO.Directory]::CreateDirectory($OutDir)
$file=Join-Path $OutDir 'zhong23e.VoxH.yaml'
[IO.File]::WriteAllText($file,$manifest+[Environment]::NewLine,[Text.UTF8Encoding]::new($false))
Write-Output $file
if ($Validate) {
    & winget validate --manifest $file
    if ($LASTEXITCODE) { throw 'Manifest validation failed' }
}
