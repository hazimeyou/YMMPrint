$ErrorActionPreference = 'Stop'
# The same owner/repository is used by IPlugin.Updater, the package guide, and release checks.
$matchesFound = @(Select-String -LiteralPath (Join-Path $PSScriptRoot '../ToolProbe/Distribution.cs') -CaseSensitive -Pattern '^\s*internal const string Repository = "(YMMPrint(?:-Public)?)";\s*$')
if ($matchesFound.Count -ne 1) { throw 'Expected one reviewed repository in Distribution.cs' }
$name = $matchesFound[0].Matches[0].Groups[1].Value
if ($env:GITHUB_ACTIONS -eq 'true' -and $env:GITHUB_REPOSITORY -cne "hazimeyou/$name") {
    throw 'Repository mismatch. Select the correct distribution channel before building.'
}
$name
