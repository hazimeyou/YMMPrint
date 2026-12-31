param(
    [Parameter(Mandatory)][string]$Directory,
    [Parameter(Mandatory)][ValidateSet('4.57.0.1','4.58.0.0')][string]$Version
)
$ErrorActionPreference = 'Stop'
# Public references from the official x64 Lite distributions. Read only these files.
$hashes = if ($Version -eq '4.57.0.1') {
    @{
        'YukkuriMovieMaker.Plugin.dll' = '4B64AE98A97F8FC11C374DD3409CEF368B9B3D15059DF031DBD450C2BDEBC3C0'
        'YukkuriMovieMaker.Controls.dll' = '720F1B1D9BE22233B582CDBEE8CEDC5378B6FCEA45D3367922FDB516F9C2AD6B'
        'YukkuriMovieMaker.dll' = '20485A97F2C5717446F0834CE35131DA13BD2F2135E7F51EA63385A211CA5C2A'
    }
} else {
    @{
        'YukkuriMovieMaker.Plugin.dll' = 'E4CFE084189DA33D0065EA123728C5A233BC281FEC21A4946E53043494ABC66C'
        'YukkuriMovieMaker.Controls.dll' = 'CA5570F4657DDDB40D5834A1EC9C0C31396786529FF373D2CF86F1232799D3E4'
        'YukkuriMovieMaker.dll' = 'C0AC9910D12A43E42CE354ED78233000D2C9005DE7A62B0088AFE3BE0F42FDF0'
    }
}
foreach ($file in $hashes.Keys) {
    if ((Get-FileHash -LiteralPath (Join-Path $Directory $file) -Algorithm SHA256).Hash -cne $hashes[$file]) {
        throw "Unrecognized Lite $Version reference: $file"
    }
}
Write-Host "PASS three Lite $Version SDK reference hashes"
