[CmdletBinding()]
param(
    [string]$ManifestPath = (Join-Path $PSScriptRoot '..\manifest.json')
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$resolvedManifest = (Resolve-Path -LiteralPath $ManifestPath).Path
$manifest = Get-Content -LiteralPath $resolvedManifest -Raw | ConvertFrom-Json
if ($manifest.Count -ne 1 -or $manifest[0].guid -ne 'f171de1e-4bc4-4e12-9f95-4579284c5095') {
    throw 'Manifest must contain exactly the Jellyfin SubNotify plugin identity.'
}

$targets = (Get-Content -LiteralPath (Join-Path $repositoryRoot 'build.targets.json') -Raw | ConvertFrom-Json).targets
$versions = @($manifest[0].versions)
foreach ($target in $targets) {
    $matchingEntry = @($versions | Where-Object {
        $_.version -eq $target.pluginVersion -and $_.targetAbi -eq $target.targetAbi
    })
    if ($matchingEntry.Count -ne 1) {
        throw "Manifest must contain exactly one current entry for Jellyfin $($target.jellyfinAbi)."
    }

    if (-not ([Uri]$matchingEntry[0].sourceUrl).AbsolutePath.EndsWith('/' + $target.packageFile, [StringComparison]::Ordinal)) {
        throw "Jellyfin $($target.jellyfinAbi) manifest entry points to the wrong package file."
    }

    $hostVersion = [Version]$target.targetAbi
    $selected = @(
        $versions |
            Where-Object { [Version]$_.targetAbi -le $hostVersion } |
            Sort-Object { [Version]$_.version } -Descending
    ) | Select-Object -First 1
    if ($null -eq $selected -or $selected.version -ne $target.pluginVersion) {
        throw "Jellyfin $($target.jellyfinAbi) would not select plugin version $($target.pluginVersion)."
    }
}

Write-Output "Verified manifest ABI routing: $resolvedManifest"
foreach ($target in $targets) {
    Write-Output "Jellyfin $($target.jellyfinAbi).x -> $($target.pluginVersion) / $($target.packageFile)"
}
