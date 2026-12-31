param([Parameter(Mandatory)][string]$Tag, [switch]$ReleaseTag)
# Supported subset of SemVer: vX.Y.Z and optional dot-separated prerelease identifiers.
$number = '(?:0|[1-9][0-9]*)'
$identifier = "(?:$number|[0-9]*[A-Za-z-][0-9A-Za-z-]*)"
if ($Tag -cnotmatch "\Av$number\.$number\.$number(?:-$identifier(?:\.$identifier)*)?\z") {
    throw 'Expected vX.Y.Z or vX.Y.Z-prerelease (no build metadata)'
}
if ($ReleaseTag -and $Tag -eq 'v0.0.0-rehearsal') { throw 'Reserved rehearsal version' }
$Tag.Substring(1)
