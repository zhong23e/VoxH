[CmdletBinding()]
param([Parameter(Mandatory)][string]$SourceDirectory)
$ErrorActionPreference='Stop'
$version=([xml](Get-Content "$PSScriptRoot/../src/VoxH.csproj" -Raw)).Project.PropertyGroup[0].Version
$testRoot=Join-Path $PSScriptRoot ("../lab/install-test-"+[guid]::NewGuid().ToString('N'))
$script=Join-Path $PSScriptRoot 'Install-VoxH.ps1'
$source=(Resolve-Path -LiteralPath $SourceDirectory).Path
foreach ($kind in 'Portable','Lite','Setup') {
    $path=Join-Path $testRoot $kind
    & $script -SourceDirectory $source -Edition $kind -Destination $path
    if ($kind -eq 'Setup') {
        if (!(Test-Path -LiteralPath "$path/VoxH-$version-Setup.exe")) { throw 'Setup missing' }
        continue
    }
    $dir=if ($kind -eq 'Portable') { "$path/current" } else { $path }
    if ((Get-Item "$dir/VoxH.exe").VersionInfo.FileVersion -ne "$version.0") {throw 'Incorrect engine'}
    if ((Get-FileHash "$dir/LICENSE").Hash -ne (Get-FileHash "$PSScriptRoot/../LICENSE").Hash) {throw 'Incorrect license'}
    if ($kind -eq 'Lite' -and (Test-Path "$dir/Offline")) { throw 'Lite contains offline worker' }
}
try {
    & $script -SourceDirectory $source -Edition Lite -Destination "$testRoot/Lite"
    throw 'Overwrote existing directory'
} catch { if ($_.Exception.Message -notlike 'Target already exists*') { throw } }
Copy-Item -LiteralPath "$source/VoxH-$version-SHA256SUMS.txt" -Destination $testRoot
Set-Content -LiteralPath "$testRoot/VoxH-$version-Lite-win-x64.zip" -Value 'bad test fixture'
try {
    & $script -SourceDirectory $testRoot -Edition Lite -Destination "$testRoot/bad"
    throw 'Accepted damaged download'
} catch { if ($_.Exception.Message -notlike 'Invalid or missing SHA-256*') { throw } }
if (Test-Path "$testRoot/bad") { throw 'Partial install left behind' }
Write-Host 'PASS three packages, duplicate target and invalid digest. No programs launched.'
