# Offline only. SAPI writes 16 kHz mono PCM WAV directly to files, never to speakers.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [string]$Cases=(Join-Path $PSScriptRoot 'dictation-cases.csv')
)
$ErrorActionPreference='Stop'
$rows=@(Import-Csv -LiteralPath $Cases -Encoding UTF8)
if (!$rows.Count -or @($rows.id | Select-Object -Unique).Count -ne $rows.Count) {
    throw 'Expected unique case IDs.'
}
$folder=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
foreach ($row in $rows) {
    if ($row.id -notmatch '^[0-9]{3}$' -or [string]::IsNullOrWhiteSpace($row.reference)) {
        throw 'Expected three-digit case IDs and reference text.'
    }
    if (Test-Path -LiteralPath (Join-Path $folder ($row.id+'.wav'))) {
        throw 'Choose an empty destination. This script never overwrites an existing sample.'
    }
}
$voice=New-Object -ComObject SAPI.SpVoice
try {
    $voices=$voice.GetVoices('Language=804')
    if ($voices.Count -lt 1) { throw 'A local SAPI Simplified Chinese voice is required.' }
    $voice.Voice=$voices.Item(0)
    [void][IO.Directory]::CreateDirectory($folder)
    foreach ($row in $rows) {
        $output=Join-Path $folder ($row.id+'.wav')
        $stream=New-Object -ComObject SAPI.SpFileStream
        try {
            $stream.Format.Type=18
            $stream.Open($output,3,$false)
            $voice.AudioOutputStream=$stream
            # SVSFIsNotXML keeps input plain text.
            $null=$voice.Speak($row.reference,16)
        } finally {
            $stream.Close()
            [void][Runtime.InteropServices.Marshal]::ReleaseComObject($stream)
        }
    }
    Write-Output "Generated $($rows.Count) synthetic WAV files."
} finally {
    [void][Runtime.InteropServices.Marshal]::ReleaseComObject($voice)
}
