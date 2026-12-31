# PowerShell 7. Builds from the same clean archive that users will download.
[CmdletBinding()]
param([string]$ModelDir,[string]$VpkPath,[string]$Output,[switch]$SourceOnly,[ValidatePattern("^[0-9A-Fa-f]{40}$")][string]$CertificateThumbprint)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$version=([xml](Get-Content "$root/src/VoxH.csproj" -Raw)).Project.PropertyGroup[0].Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid release version' }
$name="VoxH-$version"
if (!$Output) { $Output=Join-Path $root "release/public-v$version" }
$Output=[IO.Path]::GetFullPath($Output)
if (Test-Path -LiteralPath $Output) { throw 'Use a new output directory. Existing releases are never overwritten.' }
if (!$SourceOnly) {
    if (!$ModelDir) { throw 'Select the tested Balanced model folder with -ModelDir.' }
    $ModelDir=(Resolve-Path -LiteralPath $ModelDir).Path
    foreach ($row in Get-Content "$root/tools/Balanced.sha256") {
        $digest,$file=$row -split '  '
        if ((Get-FileHash -LiteralPath "$ModelDir/$file").Hash -ne $digest) { throw "Unreviewed model file $file" }
    }
    if ($VpkPath) { $VpkPath=(Resolve-Path -LiteralPath $VpkPath).Path }
}
$work=Join-Path $root ("lab/release-"+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
$dist=Join-Path $work 'dist'
[void][IO.Directory]::CreateDirectory($dist)
Push-Location $root
try {
    # A throwaway index lists the actual publishable worktree even before git init.
    git init --bare --quiet "$work/catalog.git"
    if ($LASTEXITCODE) { throw 'Git is required.' }
    $paths=git -c core.quotepath=false -c core.excludesFile=NUL --git-dir="$work/catalog.git" --work-tree="$root" ls-files --others --exclude-standard
    if ($LASTEXITCODE) { throw 'Cannot enumerate sources' }
    foreach ($required in 'src/Live.cs','LICENSE','README.md','README.en.md','validation/fixture.pcm','tools/Install-VoxH.ps1','docs/brand/cover.png','.github/workflows/windows.yml') {
        if ($required -notin $paths) { throw "Missing $required" }
    }
    if ((Get-FileHash validation/fixture.pcm).Hash -ne 'cbbe8b0eeb88f46c5e8be9f95e4defc90d8b028ca7e75a768b2a08823b5a86c9') { throw 'Unexpected test recording' }
    $source="$dist/$name-source.zip"
    $zip=[IO.Compression.ZipFile]::Open($source,'Create')
    try {
        foreach ($path in $paths) {
            if ($path -notmatch '^((README(\.en)?|SECURITY|CHANGELOG|CONTRIBUTING|AGENTS)\.md|LICENSE|\.gitignore|\.gitattributes|build\.ps1|\.github/[\w./-]+\.(yml|md)|Notices/[\w.-]+\.txt|src/(Control/|Offline/)?[\w.-]+\.(cs|csproj|css|html|js|md|conf|ico|txt)|src/(start|end)\.wav|validation/([\w.-]+\.(cs|csproj)|fixture\.pcm)|tools/(Icon/)?[\w.-]+\.(cs|csproj|py|svg|ps1|sha256|csv)|docs/[\w.-]+\.md|docs/record\.html|docs/(brand|assets)/[\w.-]+\.png|docs/assets/voxh-mixed\.gif)$') {
                throw "Unexpected file, review before publishing: $path"
            }
            $item=Get-Item -LiteralPath $path -Force
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Link: $path" }
            if ($item.Extension -notin '.ico','.png','.gif','.pcm','.wav') {
                $content=[IO.File]::ReadAllText($item.FullName)
                if ($content -match '(?i)[a-z]:[\\/]Users[\\/]|[a-z]:[\\/]Codex[\\/]|sk-[a-zA-Z0-9_-]{19,}|-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----|github_pat_[a-z0-9_]{20,}|ghp_[a-z0-9]{22,}|AKIA[A-Z0-9]{16}') { throw "Review sensitive content in $path" }
            }
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$item.FullName,"$name/$path")
        }
    } finally { $zip.Dispose() }
    Write-Host "Source files: $($paths.Count)"
    [IO.Compression.ZipFile]::ExtractToDirectory($source,$work)
    Set-Location -LiteralPath "$work/$name"
    & ./tools/Check-Project.ps1
    if (!$SourceOnly) {
        $sign=@{}
        if($CertificateThumbprint){$sign.CertificateThumbprint=$CertificateThumbprint}
        & ./build.ps1 -Lite -Package -Test @sign
        & ./build.ps1 -Package -Test -ModelDir $ModelDir -VpkPath $VpkPath @sign
        $channel="./release/channel-$version"
        Copy-Item -LiteralPath "$channel/VoxH-win-Setup.exe" -Destination "$dist/$name-Setup.exe"
        Copy-Item -LiteralPath "$channel/VoxH-win-Portable.zip" -Destination "$dist/$name-win-x64.zip"
        Copy-Item -LiteralPath "./release/$name-Lite-win-x64.zip","./tools/Install-VoxH.ps1" -Destination $dist
        Get-ChildItem $dist -File | Sort-Object Name | ForEach-Object {
            (Get-FileHash $_.FullName).Hash.ToLowerInvariant()+'  '+$_.Name
        } | Set-Content -Encoding ascii "$dist/$name-SHA256SUMS.txt"
        & ./tools/Test-Install.ps1 -SourceDirectory $dist
    }
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Output))
    [IO.Directory]::Move($dist,$Output)
    Write-Host "Ready at $Output"
    Write-Host "Local test evidence at $work"
} finally { Pop-Location }
