[CmdletBinding()]
param([switch]$Lite, [string]$ModelDir, [switch]$Test, [string]$TlbImpPath, [string]$UpdateFeed, [switch]$Package, [string]$VpkPath, [ValidatePattern("^[0-9A-Fa-f]{40}$")][string]$CertificateThumbprint)
$ErrorActionPreference = 'Stop'
if ($Lite -and ($ModelDir -or $UpdateFeed)) { throw 'Lite is a portable cloud-only build, without a model or update feed.' }
$dest = Join-Path $PSScriptRoot $(if($Lite){'build-lite'}else{'build'})
if($Lite -and (Test-Path -LiteralPath "$dest\Offline")){throw 'Unexpected offline files in build-lite'}
$worker = Join-Path $dest 'Offline'
if ($UpdateFeed -and ($UpdateFeed -notmatch '^https://[a-zA-Z0-9.-]+(:[0-9]+)?(/[a-zA-Z0-9_./~-]*)?$' -or ![uri]::IsWellFormedUriString($UpdateFeed, [UriKind]::Absolute))) { throw "Use a trusted HTTPS release directory without credentials or query." }
$signing=@()
if ($CertificateThumbprint) {
    $certificate=Get-Item -LiteralPath "Cert:\CurrentUser\My\$CertificateThumbprint"
    if (!$certificate.HasPrivateKey -or $certificate.NotAfter -lt (Get-Date)) { throw 'A valid code signing certificate is required' }
    $signing=@('--signParams',"/sha1 $CertificateThumbprint /fd SHA256 /tr http://timestamp.digicert.com /td SHA256")
}
function Set-VoxHSignature([string]$File) {
    if (!$CertificateThumbprint) { return }
    & signtool.exe sign /sha1 $CertificateThumbprint /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 $File
    if ($LASTEXITCODE) { throw "Signature failed for $File" }
    $signed=Get-AuthenticodeSignature -LiteralPath $File
    if ($signed.Status -ne 'Valid' -or $signed.SignerCertificate.Thumbprint -ne $CertificateThumbprint) { throw 'Unverified signer' }
}
$env:DOTNET_NOLOGO='1'
function Publish-VoxHProject([string]$Project,[string]$OutDir) {
    $opts = @("-p:UpdateFeed=$UpdateFeed")
    if ($TlbImpPath) { $opts += "-p:TlbImpPath=$TlbImpPath" }
    dotnet publish (Join-Path $PSScriptRoot $Project) -c Release -o $OutDir @opts
    if ($LASTEXITCODE -ne 0) { throw "Publish failed for $Project" }
}
Publish-VoxHProject 'src\VoxH.csproj' $dest
Publish-VoxHProject 'src\Control\VoxH.Settings.csproj' $dest
if (!$Lite) {
Publish-VoxHProject 'src\Offline\VoxH.Offline.csproj' $worker
foreach ($dll in 'onnxruntime.dll','sherpa-onnx-c-api.dll') {
    if (!(Test-Path -LiteralPath (Join-Path $worker $dll))) { throw "Missing $dll" }
}
}
Copy-Item -LiteralPath "$PSScriptRoot\LICENSE" -Destination "$dest\LICENSE" -Force
Copy-Item -LiteralPath "$PSScriptRoot\src\README.md" -Destination $dest -Force
Copy-Item -LiteralPath "$PSScriptRoot\src\VoxH.ico" -Destination "$dest\VoxH-Graphite.ico" -Force
Copy-Item -LiteralPath "$PSScriptRoot\src\VoxH-Inverse.ico" -Destination "$dest\VoxH-White.ico" -Force
New-Item -ItemType Directory -Path "$dest\Notices" -Force | Out-Null
Get-ChildItem -LiteralPath "$PSScriptRoot\Notices" -File -Filter *.txt | Copy-Item -Destination "$dest\Notices" -Force
if ($ModelDir) {
    New-Item -ItemType Directory -Path "$worker\Balanced" -Force | Out-Null
    foreach ($file in 'encoder.onnx','decoder.onnx','joiner.onnx','tokens.txt') {
        Copy-Item -LiteralPath (Join-Path $ModelDir $file) -Destination "$worker\Balanced" -Force
    }
}
if ($CertificateThumbprint) {
    Set-VoxHSignature "$dest\VoxH.exe"
    Set-VoxHSignature "$dest\VoxH.Settings.exe"
    if (!$Lite) {Set-VoxHSignature "$worker\VoxH.Offline.exe"}
}
if ($Test) {
    $work = New-Item -ItemType Directory -Path $(if($Lite){"$PSScriptRoot\test-results-lite"}else{"$PSScriptRoot\test-results"}) -Force
    $cases = @('/test','/protocol-test','/providers-test','/interaction-test','/v5-test')
    if ($ModelDir) {
        Copy-Item -LiteralPath "$PSScriptRoot\validation\fixture.pcm" -Destination $work.FullName -Force
        $cases += '/hybrid-test'
    }
    foreach ($case in $cases) {
        $p = Start-Process -FilePath "$dest\VoxH.exe" -ArgumentList $case -WindowStyle Hidden -WorkingDirectory $work.FullName -PassThru
        if (!$p.WaitForExit(120000)) { $p.Kill(); throw "Test timeout $case" }
        if ($p.ExitCode -ne 0) { throw "Test failed $case ($($p.ExitCode))" }
        Write-Output "PASS $case"
    }
}
Write-Output "Built $dest"
if ($Package) {
    $version = ([xml](Get-Content -LiteralPath "$PSScriptRoot\src\VoxH.csproj" -Raw)).Project.PropertyGroup[0].Version
    if ($Lite) {
        $files=@('VoxH.exe','VoxH.Settings.exe','LICENSE','README.md','VoxH-Graphite.ico','VoxH-White.ico')
        Get-ChildItem "$PSScriptRoot\Notices" -File -Filter *.txt | ForEach-Object {$files+="Notices\$($_.Name)"}
        $out=New-Item -ItemType Directory -Path "$PSScriptRoot\release" -Force
        $path=Join-Path $out.FullName "VoxH-$version-Lite-win-x64.zip"
        $zip=[IO.Compression.ZipFile]::Open($path,[IO.Compression.ZipArchiveMode]::Create)
        try{
            foreach($file in $files){
                $item=Get-Item -LiteralPath "$dest\$file"
                if($item.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Link in build: $file"}
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$item.FullName,$file.Replace('\','/'))
            }
        }finally{$zip.Dispose()}
        Write-Output "Built $path"
        return
    }
    if (!$VpkPath) {
        $tool = Join-Path $PSScriptRoot 'obj\vpk-1.2.161'
        $VpkPath = Join-Path $tool 'vpk.exe'
        if (!(Test-Path -LiteralPath $VpkPath)) {
            dotnet tool install vpk --tool-path $tool --version 1.2.161
            if ($LASTEXITCODE) { throw 'Unable to install vpk' }
        }
    }
    $allowed = @('VoxH.exe','VoxH.Settings.exe','LICENSE','README.md','VoxH-Graphite.ico','VoxH-White.ico',
       'Offline\VoxH.Offline.exe','Offline\cpu.conf','Offline\onnxruntime.dll','Offline\sherpa-onnx-c-api.dll')
    if ($ModelDir) {foreach ($f in 'encoder.onnx','decoder.onnx','joiner.onnx','tokens.txt') {$allowed+="Offline\Balanced\$f"}}
    Get-ChildItem "$PSScriptRoot\Notices" -File -Filter *.txt | ForEach-Object {$allowed+="Notices\$($_.Name)"}
    foreach($f in Get-ChildItem -LiteralPath $dest -Recurse -Force){
        if($f.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Link in build: $($f.Name)"}
        if(!$f.PSIsContainer -and $f.FullName.Substring($dest.Length+1) -notin $allowed){throw "Unexpected file in build: $($f.Name)"}
    }
    & $VpkPath pack --packId VoxH --packTitle VoxH --packAuthors Zhong --packVersion $version --packDir $dest --mainExe VoxH.exe --runtime win-x64 --icon "$PSScriptRoot\src\VoxH-Inverse.ico" --framework "net8-x64-desktop,webview2" --outputDir "$PSScriptRoot\release\channel-$version" @signing
    if ($LASTEXITCODE) {throw 'Installer build failed'}
    if ($CertificateThumbprint) {
        $setup=Get-AuthenticodeSignature -LiteralPath "$PSScriptRoot\release\channel-$version\VoxH-win-Setup.exe"
        if ($setup.Status -ne 'Valid' -or $setup.SignerCertificate.Thumbprint -ne $CertificateThumbprint) {throw 'Installer signature mismatch'}
    }
}
