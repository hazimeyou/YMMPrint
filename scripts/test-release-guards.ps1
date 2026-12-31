param([Parameter(Mandatory)][string]$BuildDir, [Parameter(Mandatory)][string]$Commit)
$ErrorActionPreference = 'Stop'
$check = Join-Path $PSScriptRoot 'assert-plugin-build.ps1'
$parse = Join-Path $PSScriptRoot 'get-release-version.ps1'
$plugin = Join-Path $BuildDir 'ToolProbe.dll'

function Assert-Rejected([scriptblock]$Action, [string]$Reason) {
    try { & $Action }
    catch {
        if (!$_.Exception.Message.StartsWith($Reason, [StringComparison]::Ordinal)) { throw }
        return
    }
    throw "Expected rejection: $Reason"
}

# No tag, release or file creation. Use the actual build and an unrelated managed DLL.
& $check -PluginPath $plugin -Commit $commit
$other = $commit.Substring(0, $commit.Length - 1) + $(if ($commit.EndsWith('0')) { '1' } else { '0' })
Assert-Rejected { & $check -PluginPath $plugin -Commit $other } 'Plugin/source mismatch'
Assert-Rejected { & $check -PluginPath (Join-Path $BuildDir 'PdfSharp.dll') -Commit $commit } 'Expected a Release build'
Assert-Rejected { & $parse -Tag 'v0.0.0-rehearsal' -ReleaseTag } 'Reserved rehearsal version'
if ((& $parse -Tag 'v0.0.0-rehearsal') -cne '0.0.0-rehearsal') { throw 'Invalid local rehearsal' }
foreach ($tag in 'v0.0.0','v0.1.0','v0.1.1','v1.2.3','v1.2.3-rc.1') {
    if ((& $parse -Tag $tag -ReleaseTag) -cne $tag.Substring(1)) { throw 'Incorrect version label' }
}
foreach ($tag in '1.2.3','V1.2.3','v01.2.3','v1.2','v1.2.3-rc.01','v1.2.3+build','v1.2.3-',"v1.2.3`n") {
    Assert-Rejected { & $parse -Tag $tag } 'Expected vX.Y.Z'
}
Write-Host 'PASS plugin source, stale revision and wrong assembly rejection, 13 tag strings and 2 rehearsal checks'
