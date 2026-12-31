param(
    [Parameter(Mandatory)][string]$BuildDir,
    [Parameter(Mandatory)][string]$OutputDir,
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$Source
)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$pluginVersion = (Get-Item -LiteralPath (Join-Path $BuildDir 'ToolProbe.dll')).VersionInfo.ProductVersion.Split('+')[0]
if ($Version -cne $pluginVersion) { throw 'Package version does not match the plugin' }
$Version = & (Join-Path $PSScriptRoot 'get-release-version.ps1') -Tag "v$Version"
if (Test-Path -LiteralPath $OutputDir) { throw 'Package output must be new; existing artifacts are preserved' }
$repository = & (Join-Path $PSScriptRoot 'get-repository.ps1')
if ($env:GITHUB_ACTIONS -eq 'true') {
    if ($Source -cne $env:GITHUB_SHA -or $Source -cne (git -C $root rev-parse HEAD) -or
        $Source -cnotmatch '\A[0-9a-f]{40}\z') { throw 'Wrong release source' }
    if ($env:GITHUB_REF_TYPE -eq 'tag' -and $env:GITHUB_EVENT_NAME -eq 'push' -and
        $env:GITHUB_REF_NAME -cne "v$Version") { throw 'Tag/package version mismatch' }
    $changes = git -C $root status --porcelain
    if ($LASTEXITCODE -or $changes) { throw 'Cannot package modified release inputs' }
} elseif ($Version -cne '0.0.0-rehearsal' -or $Source -cne (& (Join-Path $PSScriptRoot 'get-snapshot-hash.ps1'))) {
    throw 'Local packages require the current snapshot digest and rehearsal version'
}
& (Join-Path $PSScriptRoot 'assert-plugin-build.ps1') -PluginPath (Join-Path $BuildDir 'ToolProbe.dll') -Commit $source
New-Item -ItemType Directory -Path $OutputDir | Out-Null
$OutputDir = (Resolve-Path -LiteralPath $OutputDir).Path
$stage = Join-Path $OutputDir 'YMMPrintToolProbe'
New-Item -ItemType Directory -Path $stage | Out-Null
# Explicit runtime allowlist: no host DLLs, SDK references, test tools or PDBs.
$files = @('ToolProbe.dll','ToolProbe.deps.json','SkiaSharp.dll',
    'PdfSharp.dll','PdfSharp.BarCodes.dll','PdfSharp.Charting.dll','PdfSharp.Cryptography.dll',
    'PdfSharp.Quality.dll','PdfSharp.Shared.dll','PdfSharp.System.dll',
    'Microsoft.Extensions.DependencyInjection.Abstractions.dll','Microsoft.Extensions.DependencyInjection.dll',
    'Microsoft.Extensions.Logging.Abstractions.dll','Microsoft.Extensions.Logging.dll',
    'Microsoft.Extensions.Options.dll','Microsoft.Extensions.Primitives.dll')
foreach ($name in $files) { Copy-Item -LiteralPath (Join-Path $BuildDir $name) -Destination $stage }
New-Item -ItemType Directory -Path (Join-Path $stage 'en') | Out-Null
Copy-Item -LiteralPath (Join-Path $BuildDir 'en/ToolProbe.resources.dll') -Destination (Join-Path $stage 'en')
# PDFsharp includes optional embedded fonts. Only edit the packaged manifest.
$depsPath = Join-Path $stage 'ToolProbe.deps.json'
$deps = Get-Content -LiteralPath $depsPath -Raw | ConvertFrom-Json -AsHashtable
foreach ($target in $deps.targets.Values) {
    foreach ($library in $target.Values) {
        if (!$library.runtime) { continue }
        foreach ($asset in @($library.runtime.Keys)) {
            if ([IO.Path]::GetFileName($asset) -eq 'PdfSharp.WPFonts.dll') {
                $library.runtime.Remove($asset)
            }
        }
    }
}
$deps | ConvertTo-Json -Depth 100 | Set-Content -LiteralPath $depsPath -Encoding utf8NoBOM
$native = Join-Path $BuildDir 'runtimes/win-x64/native/libSkiaSharp.dll'
Copy-Item -LiteralPath $native -Destination (Join-Path $stage 'libSkiaSharp.dll')
$nativeDir = Join-Path $stage 'runtimes/win-x64/native'
New-Item -ItemType Directory -Path $nativeDir | Out-Null
Copy-Item -LiteralPath $native -Destination $nativeDir
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $stage
Copy-Item -LiteralPath (Join-Path $root 'licenses') -Destination $stage -Recurse
$guide = Get-Content -LiteralPath (Join-Path $root 'GUIDE.ja.txt') -Raw -Encoding utf8
@("YMMPrint $Version", "Source: $source", "https://github.com/hazimeyou/$repository", '', $guide) |
    Set-Content -LiteralPath (Join-Path $stage 'README.txt') -Encoding utf8BOM
$manifest = Get-ChildItem -LiteralPath $stage -Recurse -File | Sort-Object FullName | ForEach-Object {
    [pscustomobject]@{Path=[IO.Path]::GetRelativePath($stage,$_.FullName).Replace('\','/');Length=$_.Length;SHA256=(Get-FileHash -LiteralPath $_.FullName).Hash}
}
$manifest | Export-Csv -LiteralPath (Join-Path $stage 'SHA256.csv') -Encoding utf8
$zipPath = Join-Path $OutputDir 'YMMPrint.zip'
[IO.Compression.ZipFile]::CreateFromDirectory($stage, $zipPath, [IO.Compression.CompressionLevel]::Optimal, $true)
Copy-Item -LiteralPath $zipPath -Destination (Join-Path $OutputDir 'YMMPrint.ymme')
Get-ChildItem -LiteralPath $OutputDir -File | ForEach-Object {
    '{0}  {1}' -f (Get-FileHash -LiteralPath $_.FullName).Hash.ToLowerInvariant(), $_.Name
} | Set-Content -LiteralPath (Join-Path $OutputDir 'SHA256SUMS.txt') -Encoding ascii
& (Join-Path $PSScriptRoot 'test-package.ps1') -PackageDir $OutputDir -ExpectedVersion $Version -ExpectedSource $source
