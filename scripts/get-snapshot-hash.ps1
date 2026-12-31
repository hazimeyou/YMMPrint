# A local rehearsal has no Git identity. Hash the relative paths and exact file bytes.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$files = [Collections.Generic.SortedDictionary[string,string]]::new([StringComparer]::Ordinal)
foreach ($file in (Get-ChildItem -LiteralPath $root -Force -Recurse)) {
    if (($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'Snapshot must not contain links' }
    $path = [IO.Path]::GetRelativePath($root,$file.FullName).Replace('\','/')
    if ($path -match '(^|/)(\.git|bin|obj|artifacts|\.vs|__pycache__)(/|$)|\.(dll|pdb|zip|ymme|exe|pdf|ymmp|ymmpx|log)$') {
        throw 'Local rehearsal requires a clean source-only snapshot outside a Git tree'
    }
    if (!$file.PSIsContainer) { $files.Add($path, (Get-FileHash -LiteralPath $file.FullName).Hash) }
}
$lines = foreach ($path in $files.Keys) { "$($files[$path])  $path" }
$bytes = [Text.Encoding]::UTF8.GetBytes(($lines -join [char]10) + [char]10)
[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant()
