param(
    [Parameter(Mandatory)][string]$PluginPath,
    [Parameter(Mandatory)][string]$Commit
)
$ErrorActionPreference = 'Stop'
# Read the SDK's informational version without loading or executing the plugin.
$file = Get-Item -LiteralPath $PluginPath
$info = $file.VersionInfo
if ([Reflection.AssemblyName]::GetAssemblyName($file.FullName).Name -cne 'ToolProbe' -or
    $info.OriginalFilename -cne 'ToolProbe.dll' -or $info.IsDebug) {
    throw 'Expected a Release build of ToolProbe.dll'
}
if ($Commit -cnotmatch '\A(?:[0-9a-f]{40}|[0-9a-f]{64})\z' -or
    !$info.ProductVersion.EndsWith("+$Commit", [StringComparison]::Ordinal)) {
    throw "Plugin/source mismatch: expected $Commit, found $($info.ProductVersion). Rebuild ToolProbe in Release."
}
