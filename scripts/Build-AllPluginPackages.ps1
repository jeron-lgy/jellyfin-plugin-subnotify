[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [string]$OutputRoot = (Join-Path $PSScriptRoot '..\artifacts'),

    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$abis = @('10.9', '10.10', '10.11')
for ($index = 0; $index -lt $abis.Count; $index++) {
    $arguments = @{
        Configuration = $Configuration
        JellyfinAbi = $abis[$index]
        OutputRoot = $OutputRoot
    }
    if ($SkipTests) {
        $arguments.SkipTests = $true
    }

    if ($index -gt 0) {
        $arguments.SkipFrontendCheck = $true
    }

    & (Join-Path $PSScriptRoot 'Build-PluginPackage.ps1') @arguments
    if ($LASTEXITCODE -ne 0) {
        throw "Jellyfin $($abis[$index]) package build failed with exit code $LASTEXITCODE."
    }
}
