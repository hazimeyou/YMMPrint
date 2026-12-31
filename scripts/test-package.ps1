param(
    [Parameter(Mandatory)][string]$PackageDir,
    [string]$ExpectedVersion,
    [string]$ExpectedSource
)
$ErrorActionPreference = 'Stop'
$stage = Join-Path $PackageDir 'YMMPrintToolProbe'
if (Select-String -LiteralPath (Join-Path $stage 'ToolProbe.deps.json') -Pattern 'WPFonts\.dll' -Quiet) {
    throw 'Unexpected WPFonts runtime dependency'
}
$manifest = @(Import-Csv -LiteralPath (Join-Path $stage 'SHA256.csv'))
# The generated manifest alone cannot detect an omitted notice.
$root = Join-Path $PSScriptRoot '..'
$supplement = 'licenses/SkiaSharp-win-x64-3.119.2-additional-notices.txt'
$required = @('LICENSE', 'licenses/Generator-MIT.txt', 'licenses/dotnet-runtime-10.0.0-LICENSE.txt',
    'licenses/PDFsharp-6.2.2-LICENSE.txt', 'licenses/SkiaSharp-LICENSE.txt',
    'licenses/SkiaSharp.NativeAssets.Win32-LICENSE.txt',
    'licenses/SkiaSharp.NativeAssets.Win32-THIRD-PARTY-NOTICES.txt', $supplement)
foreach ($component in 'DependencyInjection','DependencyInjection.Abstractions','Logging','Logging.Abstractions','Options','Primitives') {
    $required += "licenses/Microsoft.Extensions.$component-THIRD-PARTY-NOTICES.txt"
}
# Match the reviewed distribution, independently of the generated CSV.
$dependencies = @(Import-Csv -LiteralPath (Join-Path $root 'dependencies.csv'))
$native = 'runtimes/win-x64/native/libSkiaSharp.dll'
$allowed = $required + $dependencies.File + @($native, 'en/ToolProbe.resources.dll', 'ToolProbe.dll', 'ToolProbe.deps.json', 'README.txt')
if ($dependencies.Count -ne 15 -or $allowed.Count -ne 34 -or
    (Compare-Object $allowed $manifest.Path -CaseSensitive)) {
    throw 'Package file set differs from the reviewed distribution'
}
$satellite = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $stage 'en/ToolProbe.resources.dll'))
if ($satellite.Name -cne 'ToolProbe.resources' -or $satellite.CultureName -cne 'en' -or
    $satellite.Version -ne [Reflection.AssemblyName]::GetAssemblyName((Join-Path $stage 'ToolProbe.dll')).Version) {
    throw 'Invalid English resource assembly'
}
$deps = Get-Content -LiteralPath (Join-Path $stage 'ToolProbe.deps.json') -Raw | ConvertFrom-Json -AsHashtable
$packages = @($deps.libraries.Keys | Where-Object { $deps.libraries[$_].type -eq 'package' })
if ($deps.runtimeTarget.name -cne '.NETCoreApp,Version=v10.0' -or
    (Compare-Object ($dependencies.Package | Sort-Object -Unique) $packages -CaseSensitive)) {
    throw 'Review target framework and package licenses before distribution'
}
foreach ($dependency in $dependencies) {
    $actual = Get-FileHash -LiteralPath (Join-Path $stage $dependency.File)
    if ($actual.Hash -ne $dependency.SHA256) {
        throw "Dependency changed: review $($dependency.File) and its notices"
    }
}
foreach ($name in $required) {
    $original = Get-Item -LiteralPath (Join-Path $root $name)
    if ($name -notin $manifest.Path -or !$original.Length -or
        (Get-FileHash -LiteralPath $original.FullName).Hash -ne (Get-FileHash -LiteralPath (Join-Path $stage $name)).Hash) {
        throw "Missing or changed license: $name"
    }
}
# The PE CodeView entry can disclose a private checkout even without bundling the PDB.
foreach ($item in 'ToolProbe.dll', 'en/ToolProbe.resources.dll') {
    $reader = [Reflection.PortableExecutable.PEReader]::new([IO.File]::OpenRead((Join-Path $stage $item)))
    try {
        foreach ($entry in $reader.ReadDebugDirectory()) {
            if ($entry.Type -eq 'EmbeddedPortablePdb') { throw 'Embedded PDBs must not ship' }
            if ($entry.Type -eq 'CodeView') {
                $path = $reader.ReadCodeViewDebugDirectoryData($entry).Path.Replace('\','/')
                if ($path.Contains('/') -and !$path.StartsWith('/_/')) { throw "Unmapped PDB path in $item" }
            }
        }
    } finally { $reader.Dispose() }
}
$repository = & (Join-Path $PSScriptRoot 'get-repository.ps1')
$guide = Get-Content -LiteralPath (Join-Path $root 'GUIDE.ja.txt') -Raw -Encoding utf8
# Git checkouts may use LF or CRLF. Only normalize the guide for this comparison.
# The CSV and ZIP checks below still cover the exact packaged bytes.
$readme = Get-Content -LiteralPath (Join-Path $stage 'README.txt') -Raw -Encoding utf8
$header = $readme.Replace("`r`n", "`n") -split "`n", 5
if (!$guide.Trim() -or $header.Count -ne 5 -or $header[2] -cne "https://github.com/hazimeyou/$repository" -or
    $header[3] -ne '' -or !$header[4].Equals($guide.Replace("`r`n", "`n") + "`n", [StringComparison]::Ordinal)) {
    throw 'Missing or altered distribution guide'
}
$prefix = 'YMMPrint '
if (!$header[0].StartsWith($prefix, [StringComparison]::Ordinal)) { throw 'Missing package version' }
$version = & (Join-Path $PSScriptRoot 'get-release-version.ps1') -Tag ('v' + $header[0].Substring($prefix.Length))
if ($header[1] -cnotmatch '\ASource: ([0-9a-f]{40}|[0-9a-f]{64})\z') {
    throw 'Missing or malformed source identifier'
}
$commit = $Matches[1]
if ($commit.Length -eq 64 -and $version -cne '0.0.0-rehearsal') {
    throw 'An offline source digest cannot identify a release'
}
& (Join-Path $PSScriptRoot 'assert-plugin-build.ps1') -PluginPath (Join-Path $stage 'ToolProbe.dll') -Commit $commit
foreach ($item in 'ToolProbe.dll', 'en/ToolProbe.resources.dll') {
    if ((Get-Item -LiteralPath (Join-Path $stage $item)).VersionInfo.ProductVersion -cne "$version+$commit") {
        throw "Package version/source mismatch: $item"
    }
}
if (($ExpectedVersion -and $version -cne $ExpectedVersion) -or
    ($ExpectedSource -and $header[1] -cne "Source: $ExpectedSource")) {
    throw 'Package version/source mismatch'
}
if ((Get-FileHash -LiteralPath (Join-Path $stage $native)).Hash -ne
    (Get-FileHash -LiteralPath (Join-Path $stage 'libSkiaSharp.dll')).Hash) {
    throw 'Native libraries differ'
}
foreach ($file in $manifest) {
    $path = Join-Path $stage $file.Path
    if ((Get-Item -LiteralPath $path).Length -ne [long]$file.Length -or (Get-FileHash -LiteralPath $path).Hash -ne $file.SHA256) { throw "Package hash mismatch: $($file.Path)" }
}
$expected = @(@($manifest.Path) + 'SHA256.csv' | ForEach-Object { "YMMPrintToolProbe/$_" })
foreach ($extension in 'zip','ymme') {
    $archive = [IO.Compression.ZipFile]::OpenRead((Join-Path $PackageDir "YMMPrint.$extension"))
    try {
        if ($archive.Entries.Count -ne $expected.Count) { throw 'Archive file count mismatch' }
        $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach ($entry in $archive.Entries) {
            $name = $entry.FullName.Replace('\','/')
            if ($name -match 'WPFonts\.dll$') { throw "Unexpected bundled font library: $name" }
            if (!$seen.Add($name)) { throw "Duplicate archive entry: $name" }
            if ($name -cnotin $expected -or $name -match '(^/|\.\.|YukkuriMovieMaker|\.pdb$|\.exe$)') { throw "Unexpected archive entry: $name" }
            $stream = $entry.Open()
            try { $actual = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
            finally { $stream.Dispose() }
            if ($actual -ne (Get-FileHash -LiteralPath (Join-Path $PackageDir $name)).Hash) { throw "Archive content mismatch: $name" }
        }
    } finally { $archive.Dispose() }
}
if ((Get-FileHash -LiteralPath (Join-Path $PackageDir 'YMMPrint.zip')).Hash -ne (Get-FileHash -LiteralPath (Join-Path $PackageDir 'YMMPrint.ymme')).Hash) { throw 'ZIP/YMMe differ' }
$checksums = @(Get-Content -LiteralPath (Join-Path $PackageDir 'SHA256SUMS.txt'))
$expectedSums = foreach ($name in 'YMMPrint.zip','YMMPrint.ymme') {
    '{0}  {1}' -f (Get-FileHash -LiteralPath (Join-Path $PackageDir $name)).Hash.ToLowerInvariant(), $name
}
if (Compare-Object $expectedSums $checksums -CaseSensitive) { throw 'Missing, extra or incorrect archive checksum' }
Write-Host "PASS package manifests, ZIP/YMMe entries and SHA256 ($($expected.Count) files); host installation NOT_RUN"
