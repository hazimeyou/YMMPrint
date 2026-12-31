param(
    [Parameter(Mandatory)][string]$OutputDir,
    [string]$CacheDir = (Join-Path $PSScriptRoot '../artifacts/sdk-cache'),
    [switch]$Offline
)
$ErrorActionPreference = 'Stop'
# Official Lite archive, fixed version and GitHub release asset digest. Never execute its contents.
$name = 'YukkuriMovieMaker_v4.57.0.1_Lite.zip'
$uri = 'https://github.com/manju-summoner/YukkuriMovieMaker4/releases/download/v4.57.0.1/' + $name
$expected = '47837e0aa514533bdeb3d018ff28fbac8d2a57e8d6a5665ddfb72e9329ec0553'
if (!$Offline) { New-Item -ItemType Directory -Path $CacheDir -Force | Out-Null }
$archive = Join-Path $CacheDir $name
if (!(Test-Path -LiteralPath $archive)) {
    if ($Offline) { throw 'Offline rehearsal requires the cached official Lite SDK archive' }
    $partial = Join-Path $CacheDir ([guid]::NewGuid().ToString('N') + '.download')
    try {
        Invoke-WebRequest -Uri $uri -OutFile $partial
        if ((Get-FileHash -LiteralPath $partial).Hash -ine $expected) { throw 'SDK archive SHA256 mismatch' }
        [IO.File]::Move($partial, $archive, $false)
    } finally { if (Test-Path -LiteralPath $partial) { Remove-Item -LiteralPath $partial } }
}
if ((Get-FileHash -LiteralPath $archive).Hash -ine $expected) { throw 'Cached SDK archive SHA256 mismatch' }
if (Test-Path -LiteralPath $OutputDir) { throw 'SDK output must be a new directory' }
New-Item -ItemType Directory -Path $OutputDir | Out-Null
$zip = [IO.Compression.ZipFile]::OpenRead($archive)
try {
    foreach ($name in 'YukkuriMovieMaker.Plugin.dll','YukkuriMovieMaker.Controls.dll','YukkuriMovieMaker.dll') {
        $entries = @($zip.Entries | Where-Object { $_.Name -eq $name })
        if ($entries.Count -ne 1) { throw "Expected exactly one SDK reference: $name" }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entries[0], (Join-Path $OutputDir $name), $false)
    }
} finally { $zip.Dispose() }
& (Join-Path $PSScriptRoot 'check-sdk.ps1') -Directory $OutputDir -Version '4.57.0.1'
Write-Host 'PASS official SDK 4.57.0.1 references extracted after SHA256 verification (build only, not redistributed)'
