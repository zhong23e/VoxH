# Preview by default. Change only the active release, retaining historical notes.
[CmdletBinding()]
param([Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,[switch]$Apply)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    $old=([xml](Get-Content src/VoxH.csproj -Raw)).Project.PropertyGroup[0].Version
    if ([version]$Version -le [version]$old) { throw 'Choose a higher version' }
    $changes=@{}
    foreach ($path in 'src/VoxH.csproj','src/Control/VoxH.Settings.csproj','src/Offline/VoxH.Offline.csproj','src/Control/ui.html',
        'src/Control/WebSettingsForm.cs','src/TrayMenu.cs','src/Live.cs','src/Main.cs','src/README.md','Notices/NOTICE.txt',
        'README.md','README.en.md','docs/INSTALL.md','tools/Install-VoxH.ps1','CHANGELOG.md') {
        $body=[IO.File]::ReadAllText((Resolve-Path -LiteralPath $path).Path)
        if (!$body.Contains($old)) { throw "Review version in $path" }
        if ($path -eq 'src/README.md') { $body=$body.Replace("# VoxH $old","# VoxH $Version") }
        elseif ($path -eq 'CHANGELOG.md') { $body=$body.Replace('## Unreleased',"## Unreleased"+[char]10+[char]10+"## $Version") }
        else { $body=$body.Replace($old,$Version) }
        $changes[$path]=$body
        Write-Host "$path  $old -> $Version"
    }
    if (!$Apply) { Write-Host 'Preview only. Use -Apply on a clean worktree.'; return }
    foreach ($path in $changes.Keys) { [IO.File]::WriteAllText((Resolve-Path -LiteralPath $path).Path,$changes[$path]) }
    & ./tools/Check-Project.ps1
    Write-Host 'Review CHANGELOG.md, release notes and product claims before tagging.'
} finally { Pop-Location }
