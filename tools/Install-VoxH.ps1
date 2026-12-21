# Windows PowerShell 5.1 or PowerShell 7. No admin, no policy changes.
[CmdletBinding()]
param(
    [ValidateSet('Portable','Lite','Setup')][string]$Edition = 'Portable',
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version = '4.4.0',
    [string]$Destination,
    [string]$SourceDirectory,
    [switch]$DesktopShortcut,
    [switch]$Launch,
    [switch]$DownloadOnly
)
$ErrorActionPreference = 'Stop'
# Agent hosts can pass PowerShell 7 module paths into Windows PowerShell 5.1.
if ($PSVersionTable.PSEdition -eq 'Desktop') {
    Import-Module -Name "$PSHOME\Modules\Microsoft.PowerShell.Utility\Microsoft.PowerShell.Utility.psd1" -Scope Local
}
if ($env:OS -ne 'Windows_NT' -or ![Environment]::Is64BitOperatingSystem) { throw 'VoxH requires Windows x64.' }
if ($DownloadOnly -and ($Launch -or $DesktopShortcut)) { throw 'DownloadOnly cannot create a shortcut or launch.' }
if ($Edition -eq 'Setup' -and $DesktopShortcut) { throw 'Setup manages its own shortcuts.' }
$asset = switch ($Edition) {
    'Setup'    { "VoxH-$Version-Setup.exe" }
    'Portable' { "VoxH-$Version-win-x64.zip" }
    'Lite'     { "VoxH-$Version-Lite-win-x64.zip" }
}
$manifest = "VoxH-$Version-SHA256SUMS.txt"
if (!$Destination) {
    $suffix = if ($DownloadOnly -or $Edition -eq 'Setup') { 'Downloads' } else { $Edition }
    $Destination = Join-Path $env:LOCALAPPDATA "Programs\VoxH-$suffix-$Version"
}
$Destination = [IO.Path]::GetFullPath($Destination)
if (Test-Path -LiteralPath $Destination) { throw "Target already exists. Select a new -Destination. $Destination" }
$exe = Join-Path $Destination 'VoxH.exe'
$link = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'VoxH.lnk'
if ($DesktopShortcut -and (Test-Path -LiteralPath $link)) { throw 'Desktop shortcut already exists. Omit -DesktopShortcut.' }
if ($Launch -and (Get-Process -Name VoxH,VoxH.Settings,VoxH.Offline -ErrorAction SilentlyContinue)) {
    throw 'Exit the existing VoxH instance before launching another version.'
}
if (!$DownloadOnly -and $Edition -ne 'Setup') {
    $dotnet = Join-Path $env:ProgramW6432 'dotnet\shared\Microsoft.WindowsDesktop.App'
    $runtime = Get-ChildItem -LiteralPath $dotnet -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -match '^8\.0\.\d+$' }
    if (!$runtime) { Write-Warning 'Check for .NET Desktop Runtime 8 x64 at https://dotnet.microsoft.com/download/dotnet/8.0' }
    $wv = 'Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}'
    $found = @("HKLM:\Software\WOW6432Node\$wv","HKCU:\Software\$wv","HKLM:\Software\$wv") | ForEach-Object {
        Get-ItemPropertyValue -LiteralPath $_ -Name pv -ErrorAction SilentlyContinue
    }
    if (!$found) { Write-Warning 'Check WebView2 at https://developer.microsoft.com/microsoft-edge/webview2/' }
}
$parent = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Destination))
$work = Join-Path $parent.FullName ('.voxh-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
$package = Join-Path $work $asset
$payload = Join-Path $work 'payload'
try {
    foreach ($file in $manifest,$asset) {
        $out = Join-Path $work $file
        if ($SourceDirectory) {
            Copy-Item -LiteralPath (Join-Path $SourceDirectory $file) -Destination $out
        } else {
            $url = "https://github.com/zhong23e/VoxH/releases/download/v$Version/$file"
            $ProgressPreference = 'SilentlyContinue'
            Invoke-WebRequest -Uri $url -UseBasicParsing -OutFile $out
        }
    }
    $rows = @(Get-Content -LiteralPath (Join-Path $work $manifest) | Where-Object {
        $_ -match ('^[A-Fa-f0-9]{64}  ' + [regex]::Escape($asset) + '$')
    })
    if ($rows.Count -ne 1 -or (Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash -ne $rows[0].Substring(0,64)) {
        throw "Invalid or missing SHA-256 for $asset"
    }
    Write-Output "Verified SHA-256 for $asset"
    if ($DownloadOnly -or $Edition -eq 'Setup') {
        [void][IO.Directory]::CreateDirectory($payload)
        Copy-Item -LiteralPath $package -Destination $payload
        Copy-Item -LiteralPath (Join-Path $work $manifest) -Destination $payload
        $exe = Join-Path $Destination $asset
    } else {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        [IO.Compression.ZipFile]::ExtractToDirectory($package,$payload)
        $required = @('VoxH.exe')
        if ($Edition -eq 'Portable') {
            $required += 'current\LICENSE','current\VoxH.exe','current\VoxH.Settings.exe','current\Offline\VoxH.Offline.exe'
            foreach ($modelFile in 'tokens.txt','encoder.onnx','decoder.onnx','joiner.onnx') {
                $required += "current\Offline\Balanced\$modelFile"
            }
        } else { $required += 'LICENSE','VoxH.Settings.exe' }
        foreach ($f in $required) {
            if (!(Test-Path -LiteralPath (Join-Path $payload $f) -PathType Leaf)) { throw "Incomplete archive, missing $f" }
        }
    }
    [IO.Directory]::Move($payload,$Destination)
} finally {
    $check = Get-Item -LiteralPath $work -Force -ErrorAction SilentlyContinue
    if ($check -and $check.FullName -eq $work -and $check.Parent.FullName -eq $parent.FullName -and
        $check.Name -match '^\.voxh-[a-f0-9]{32}$' -and !($check.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $check.FullName -Recurse -Force
    }
}
if ($DesktopShortcut) {
    $shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut($link)
    $shortcut.TargetPath = $exe
    $shortcut.WorkingDirectory = $Destination
    $shortcut.Save()
}
Write-Output "VoxH $Version ($Edition) $exe"
if ($Launch) { Start-Process -FilePath $exe -WorkingDirectory $Destination }
