# Run in a source tree before packaging or in read-only CI.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    $version=([xml](Get-Content src/VoxH.csproj -Raw)).Project.PropertyGroup[0].Version
    $required=@('src/Control/VoxH.Settings.csproj','src/Offline/VoxH.Offline.csproj','src/Control/ui.html','src/Main.cs',
        'src/TrayMenu.cs','src/Live.cs','src/Control/WebSettingsForm.cs','Notices/NOTICE.txt','README.md','README.en.md',
        'src/README.md','tools/Install-VoxH.ps1','docs/INSTALL.md','CHANGELOG.md')
    foreach ($f in $required) {
        if (!(Get-Content -LiteralPath $f -Raw).Contains($version)) { throw "Version $version missing from $f" }
    }
    foreach ($file in Get-ChildItem -LiteralPath tools -File -Filter '*.ps1') {
        $errors=$null
        $null=[System.Management.Automation.Language.Parser]::ParseFile($file.FullName,[ref]$null,[ref]$errors)
        if ($errors) { throw "$file $errors" }
    }
    foreach ($p in 'src/VoxH.csproj','src/Control/VoxH.Settings.csproj','src/Offline/VoxH.Offline.csproj') {
        if (([xml](Get-Content $p -Raw)).SelectSingleNode("/Project/PropertyGroup/Version").InnerText -ne $version) { throw "Version mismatch in $p" }
    }
    if (!(Get-Content LICENSE -Raw).StartsWith('MIT License')) { throw 'License missing' }
    $count=0
    foreach ($doc in Get-ChildItem -Path '*.md','docs/*.md','src/*.md','.github/*.md' -File) {
        $body=Get-Content -LiteralPath $doc.FullName -Raw
        foreach ($m in [regex]::Matches($body,'(?:\]\(|(?:href|src|srcset)=")([^")\s]+)')) {
            $href=$m.Groups[1].Value.Split('#')[0]
            if (!$href -or $href -match '^(?:https?:|mailto:)') { continue }
            $p=[IO.Path]::GetFullPath((Join-Path $doc.DirectoryName $href))
            if (!$p.StartsWith($root+'\') -or !(Test-Path -LiteralPath $p)) { throw "Broken local link in $doc -> $href" }
            $count++
        }
    }
    foreach ($file in 'README.md','README.en.md') {
        $body=Get-Content $file -Raw
        foreach ($item in 'VoxH.exe','zhong23e/VoxH',"releases/download/v$version/","VoxH-$version-win-x64.zip","VoxH-$version-Lite-win-x64.zip","VoxH-$version-Setup.exe","VoxH-$version-SHA256SUMS.txt") {
            if (!$body.Contains($item)) { throw "$file missing $item" }
        }
    }
    Write-Host "PASS $version, MIT license, scripts and $count local references."
} finally { Pop-Location }
