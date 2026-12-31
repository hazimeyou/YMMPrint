#requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{40}$')][string]$SourceSha,
    [Parameter(Mandatory)][string]$ToolchainReport
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:PYTHONDONTWRITEBYTECODE = '1'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$Version = & (Join-Path $PSScriptRoot 'get-release-version.ps1') -Tag "v$Version" -ReleaseTag:($env:GITHUB_EVENT_NAME -ceq 'push')
if (!$IsWindows -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted' -or $env:GITHUB_ACTIONS -cne 'true') {
    throw 'Use the GitHub-hosted Windows release workflow'
}
if ($env:GITHUB_EVENT_NAME -ceq 'workflow_dispatch') {
    if ($Version -cne '0.0.0-rehearsal') { throw 'Manual build must use the rehearsal version' }
} elseif ($env:GITHUB_EVENT_NAME -cne 'push' -or $env:GITHUB_REF_TYPE -cne 'tag' -or $env:GITHUB_REF -cne "refs/tags/v$Version") {
    throw 'Release event/version mismatch'
}
if ($SourceSha -cne $env:GITHUB_SHA -or $SourceSha -cne (git -C $root rev-parse HEAD)) {
    throw 'Release source mismatch'
}
if (![IO.Path]::IsPathFullyQualified($OutputDirectory) -or ![IO.Path]::IsPathFullyQualified($ToolchainReport) -or
    !(Test-Path -LiteralPath $OutputDirectory -PathType Container) -or
    ([IO.File]::GetAttributes($OutputDirectory) -band [IO.FileAttributes]::ReparsePoint) -or
    (Get-ChildItem -LiteralPath $OutputDirectory -Force) -or (Test-Path -LiteralPath $ToolchainReport)) {
    throw 'Expected an empty bundle and a new toolchain report'
}

# Shared runners provide Python. Select the exact SDK even after a runner-image update.
# SHA-512 from https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/10.0/releases.json
function Select-ReleaseSdk {
    $sdk = (Get-Content -LiteralPath 'global.json' -Raw | ConvertFrom-Json).sdk
    if ($sdk.version -cne '10.0.404' -or $sdk.rollForward -cne 'disable' -or $sdk.allowPrerelease -ne $false) { throw 'Review SDK lock and digest' }
    if (!(Get-Command dotnet -ErrorAction SilentlyContinue) -or !(dotnet --list-sdks | Where-Object { $_.StartsWith('10.0.404 [') })) {
        $archive = Join-Path $env:RUNNER_TEMP 'ymmprint-sdk-win-x64.zip'
        $install = Join-Path $env:RUNNER_TEMP 'ymmprint-dotnet'
        if ((Test-Path -LiteralPath $archive) -or (Test-Path -LiteralPath $install)) { throw 'SDK staging already exists' }
        $uri = 'https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.404/dotnet-sdk-10.0.404-win-x64.zip'
        $expected = '330ddd2665b43cd2e428216a0d8ea1ac7bb19b5434fdc530e62010dc3b52823a620bf95489d628e1ed6f5122401793ee4887cca4a019122361a1231497f632ee'
        Invoke-WebRequest -Uri $uri -OutFile $archive
        if ((Get-FileHash -LiteralPath $archive -Algorithm SHA512).Hash -ine $expected) { throw '.NET SDK digest mismatch' }
        [IO.Compression.ZipFile]::ExtractToDirectory($archive, $install)
        $env:DOTNET_ROOT = $install
        $env:PATH = $install + [IO.Path]::PathSeparator + $env:PATH
    }
    if ((dotnet --version) -cne $sdk.version) { throw 'Wrong .NET SDK' }
}

# Keep SDK selection, build and provenance on the same pinned CLI.
Push-Location $PSScriptRoot
try {
    Select-ReleaseSdk
    $python = python -c 'import platform; print(platform.python_version())'
    if ($python -cne '3.13.5') { throw 'Unexpected Python version for the pinned shared workflow' }
    python -m pip install -r ../tools/PrintQuality/requirements-ci.txt
    ./build-package.ps1 -OutputDir (Join-Path $root 'artifacts') -Version $Version
    $package = Join-Path $root 'artifacts/package'

    # Only the shared workflow writes BUILD-PROVENANCE.json and SHA256SUMS.txt.
    foreach ($name in 'YMMPrint.zip', 'YMMPrint.ymme') {
        [IO.File]::Copy((Join-Path $package $name), (Join-Path $OutputDirectory $name), $false)
    }
    $tools = @("dotnet:$(dotnet --version)", "python:$python", "pwsh:$($PSVersionTable.PSVersion)", 'YMM4Lite:4.57.0.1')
    ConvertTo-Json -InputObject $tools -Compress | Out-File -LiteralPath $ToolchainReport -Encoding utf8NoBOM -NoClobber
} finally {
    Pop-Location
}
