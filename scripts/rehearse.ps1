#requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$CacheDir,
    [Parameter(Mandatory)][string]$OutputDir,
    [string]$Ymm11Dir,
    [string]$DotnetRuntimeHost = 'dotnet'
)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS) { throw 'Use the hosted build entry point in Actions' }
if (![IO.Path]::IsPathFullyQualified($OutputDir) -or ![IO.Path]::IsPathFullyQualified($CacheDir)) {
    throw 'Specify absolute cache and output directories'
}
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$work = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($OutputDir))
if ($work -eq $root -or $work.StartsWith($root + '\',[StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $work)) { throw 'Use a new output directory outside the source snapshot' }
if ($Ymm11Dir) { $Ymm11Dir = (Resolve-Path -LiteralPath $Ymm11Dir).Path }
# Keep command line tools and synthetic captures inside this run.
$cache = (Resolve-Path -LiteralPath $CacheDir).Path
$names = @('TMP','TEMP','DOTNET_CLI_HOME','NUGET_PACKAGES','NUGET_HTTP_CACHE_PATH','NUGET_SCRATCH',
           'DOTNET_GENERATE_ASPNET_CERTIFICATE','DOTNET_CLI_TELEMETRY_OPTOUT','DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE',
           'DOTNET_NOLOGO','PYTHONDONTWRITEBYTECODE')
$before = @{}
foreach ($name in $names) { $before[$name] = [Environment]::GetEnvironmentVariable($name) }
try {
    New-Item -ItemType Directory -Path $work | Out-Null
    $env:TEMP = $env:TMP = (New-Item -ItemType Directory (Join-Path $work 'temp')).FullName
    $env:DOTNET_CLI_HOME = Join-Path $work 'cli'
    if (!$env:NUGET_PACKAGES) { $env:NUGET_PACKAGES = Join-Path $HOME '.nuget/packages' }
    $env:NUGET_HTTP_CACHE_PATH = Join-Path $work 'http'
    $env:NUGET_SCRATCH = Join-Path $work 'scratch'
    & "$PSScriptRoot/build-package.ps1" -OutputDir $work -Version '0.0.0-rehearsal' -CacheDir $cache -Ymm11Dir $Ymm11Dir -DotnetRuntimeHost $DotnetRuntimeHost
} finally {
    foreach ($name in $names) { [Environment]::SetEnvironmentVariable($name, $before[$name]) }
}
