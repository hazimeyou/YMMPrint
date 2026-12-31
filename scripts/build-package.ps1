#requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OutputDir,
    [Parameter(Mandatory)][string]$Version,
    [string]$CacheDir,
    [string]$Ymm11Dir,
    [string]$DotnetRuntimeHost = 'dotnet'
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = '1'
$env:DOTNET_NOLOGO = '1'
$env:PYTHONDONTWRITEBYTECODE = '1'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$OutputDir = [IO.Path]::GetFullPath($OutputDir, $PWD.Path)
$Version = & "$PSScriptRoot/get-release-version.ps1" -Tag "v$Version"
$repository = & "$PSScriptRoot/get-repository.ps1"
$offline = $env:GITHUB_ACTIONS -cne 'true'
$restore = @()
$metadata = @()
if (!$IsWindows -or ![Environment]::Is64BitProcess) { throw 'Windows x64 is required' }

# One package is tested, including the English satellite and native images as staged.
function Test-VideoWriter([string]$SdkDir,[string]$RollForward,[string]$Name) {
    $pdf = Join-Path $OutputDir "$Name.pdf"
    $plugin = Join-Path $package 'YMMPrintToolProbe'
    & $DotnetRuntimeHost --roll-forward $RollForward "$tests/VideoOnlyChecks.dll" $SdkDir $plugin $pdf $repository
    python -I -B tools/VideoOnlyChecks/verify.py $pdf
}

Push-Location $root
try {
    if ($offline) {
        if (!$CacheDir -or $Version -cne '0.0.0-rehearsal') { throw 'Run scripts/rehearse.ps1 locally' }
        $source = ./scripts/get-snapshot-hash.ps1
        # Restore from the installed package cache only. Missing packages fail closed.
        $config = Join-Path $OutputDir 'offline.config'
        '<configuration><packageSources><clear/></packageSources></configuration>' |
            Out-File -LiteralPath $config -NoClobber -Encoding utf8NoBOM
        $restore = @('--configfile', $config, '-p:NuGetAudit=false')
        $metadata = @("-p:InformationalVersion=$Version+$source", '-p:IncludeSourceRevisionInInformationalVersion=false')
    } else {
        if ($env:RUNNER_ENVIRONMENT -cne 'github-hosted' -or $CacheDir -or $Ymm11Dir -or $DotnetRuntimeHost -cne 'dotnet') {
            throw 'Unexpected hosted build options'
        }
        $source = git rev-parse HEAD
        if ($source -cne $env:GITHUB_SHA -or $source -cnotmatch '\A[0-9a-f]{40}\z') { throw 'Checkout mismatch' }
        $CacheDir = Join-Path $OutputDir 'sdk-cache'
    }
    if ((dotnet --version) -cne '10.0.404') { throw 'Expected .NET SDK 10.0.404' }
    python -I -B scripts/check-workflows.py
    python -I -B tools/Localization/check.py
    $sdk = Join-Path $OutputDir 'sdk'
    ./scripts/fetch-ymm4-libs.ps1 -OutputDir $sdk -CacheDir $CacheDir -Offline:$offline

    $artifacts = Join-Path $OutputDir 'compiled'
    $build = Join-Path $OutputDir 'build'
    $tests = Join-Path $OutputDir 'tests'
    $package = Join-Path $OutputDir 'package'
    foreach ($path in $artifacts,$build,$tests,$package) {
        if (Test-Path -LiteralPath $path) { throw 'A fresh workspace is required' }
    }
    $argsCommon = @('--artifacts-path',$artifacts,'--nologo',"-p:Version=$Version", "-p:YmmDir=$sdk")
    $compile = @('-c','Release','-warnaserror','--no-restore',"-p:PathMap=$artifacts=/_/build")
    dotnet restore ToolProbe/ToolProbe.csproj @argsCommon @restore
    dotnet build ToolProbe/ToolProbe.csproj @argsCommon @compile @metadata -o $build
    $product = (Get-Item -LiteralPath "$build/ToolProbe.dll").VersionInfo.ProductVersion
    if ($product -cne "$Version+$source") { throw 'Plugin version or source mismatch' }
    ./scripts/test-release-guards.ps1 -BuildDir $build -Commit $source
    ./scripts/package.ps1 -BuildDir $build -OutputDir $package -Version $Version -Source $source

    dotnet restore tools/VideoOnlyChecks/VideoOnlyChecks.csproj @argsCommon @restore
    dotnet build tools/VideoOnlyChecks/VideoOnlyChecks.csproj @argsCommon @compile -o $tests
    Test-VideoWriter $sdk LatestPatch 'net10'
    if ($Ymm11Dir) {
        # Load only the three verified references, never other files in the SDK directory.
        $sdk11 = New-Item -ItemType Directory -Path (Join-Path $OutputDir 'sdk11')
        foreach ($name in 'YukkuriMovieMaker.Plugin.dll','YukkuriMovieMaker.Controls.dll','YukkuriMovieMaker.dll') {
            [IO.File]::Copy((Join-Path $Ymm11Dir $name), (Join-Path $sdk11.FullName $name), $false)
        }
        ./scripts/check-sdk.ps1 -Directory $sdk11.FullName -Version '4.58.0.0'
        Test-VideoWriter $sdk11.FullName LatestMajor 'net11'
    } else {
        Write-Host 'NOT_RUN optional Lite 4.58 / .NET 11 compatibility probe'
    }
    ./scripts/test-package.ps1 -PackageDir $package -ExpectedVersion $Version -ExpectedSource $source
    Write-Host "PASS $repository $Version+$source (synthetic only; host NOT_RUN)"
} finally {
    Pop-Location
}
