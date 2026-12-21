# Validates local assets by default. -Upload creates an unpublished prerelease.
[CmdletBinding()]
param([string]$Directory,[switch]$Upload)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$version=([xml](Get-Content "$root/src/VoxH.csproj" -Raw)).Project.PropertyGroup[0].Version
if (!$Directory) { $Directory=Join-Path $root "release/public-v$version" }
$Directory=(Resolve-Path -LiteralPath $Directory).Path
$prefix="VoxH-$version"
$names=@("$prefix-Setup.exe","$prefix-win-x64.zip","$prefix-Lite-win-x64.zip","$prefix-source.zip","Install-VoxH.ps1")
$manifest="$Directory/$prefix-SHA256SUMS.txt"
$entries=Get-Content -LiteralPath $manifest
if ($entries.Count -ne $names.Count) { throw 'Unexpected manifest entries' }
$assets=@($manifest)
foreach ($name in $names) {
    $path=Join-Path $Directory $name
    $hash=(Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant()
    if ("$hash  $name" -cnotin $entries) { throw "Invalid digest for $name" }
    $assets+=$path
}
$assets | ForEach-Object { Write-Host $_ }
if (!$Upload) { Write-Host 'Local review only. No upload.'; return }
Push-Location $root
try {
    $tag="v$version"
    $repo='zhong23e/VoxH'
    $head=git rev-parse HEAD
    if ($LASTEXITCODE -or !$head) {throw 'A tagged Git checkout is required.'}
    $tagged=git rev-parse "$tag^{commit}"
    if ($LASTEXITCODE -or $tagged -ne $head -or (git status --porcelain)) {throw 'Use the clean tagged commit.'}
    $remote=gh api "repos/$repo/commits/$tag" --jq .sha
    if ($LASTEXITCODE -or $remote -ne $head) {throw 'Remote tag mismatch.'}
    $zip=[IO.Compression.ZipFile]::OpenRead("$Directory/$prefix-source.zip")
    try {
        $tracked=@(git -c core.quotepath=false ls-files)
        if ($tracked.Count -ne $zip.Entries.Count) {throw 'Source archive file count mismatch'}
        foreach ($e in $zip.Entries) {
            if (!$e.FullName.StartsWith("$prefix/")) {throw 'Unexpected archive root'}
            $f=$e.FullName.Substring($prefix.Length+1)
            if ($f -cnotin $tracked) {throw "Untracked source $f"}
            $stream=$e.Open()
            try { $hash=(Get-FileHash -InputStream $stream).Hash } finally { $stream.Dispose() }
            if ($hash -ne (Get-FileHash -LiteralPath $f).Hash) {
                if ($f -match '\.(png|gif|wav|pcm|ico)$') {throw "Binary mismatch: $f"}
                # Git can normalize CRLF to LF on first import.
                $reader=[IO.StreamReader]::new($e.Open())
                try { $original=$reader.ReadToEnd().Replace([string][char]13+[char]10,[string][char]10) }
                finally { $reader.Dispose() }
                $current=[IO.File]::ReadAllText((Resolve-Path -LiteralPath $f).Path).Replace([string][char]13+[char]10,[string][char]10)
                if (!$original.Equals($current,[StringComparison]::Ordinal)) {throw "Source mismatch: $f"}
            }
        }
    } finally { $zip.Dispose() }
    gh release create $tag @assets --repo $repo --verify-tag --draft --prerelease --title "VoxH $version" --notes-file docs/RELEASE-NOTES.md
    if ($LASTEXITCODE) { throw 'Inspect the draft and uploaded assets before retrying.' }
} finally { Pop-Location }
