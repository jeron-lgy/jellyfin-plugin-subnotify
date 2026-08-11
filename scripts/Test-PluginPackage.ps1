[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$PackagePath,

    [string]$ManifestPath = (Join-Path $PSScriptRoot '..\build.yaml')
)

$ErrorActionPreference = 'Stop'

$resolvedPackage = (Resolve-Path -LiteralPath $PackagePath).Path
$resolvedManifest = (Resolve-Path -LiteralPath $ManifestPath).Path
$manifestLines = Get-Content -LiteralPath $resolvedManifest
$nameLine = $manifestLines | Where-Object { $_ -match '^name:\s*"([^"]+)"\s*$' } | Select-Object -First 1
$versionLine = $manifestLines | Where-Object { $_ -match '^version:\s*"([^"]+)"\s*$' } | Select-Object -First 1
if ($null -eq $nameLine -or $nameLine -notmatch '^name:\s*"Jellyfin SubNotify"\s*$') {
    throw 'build.yaml does not declare the public plugin name Jellyfin SubNotify.'
}

if ($null -eq $versionLine -or $versionLine -notmatch '^version:\s*"([^"]+)"\s*$') {
    throw 'build.yaml does not contain a quoted version.'
}

$expectedPackageName = "Jellyfin.SubNotify_$($Matches[1]).zip"
if ([System.IO.Path]::GetFileName($resolvedPackage) -ne $expectedPackageName) {
    throw "Package name must be $expectedPackageName."
}

$expectedArtifacts = @(
    $manifestLines |
        ForEach-Object {
            if ($_ -match '^\s*-\s*"([^"]+)"\s*$') {
                $Matches[1]
            }
        }
)

if ($expectedArtifacts.Count -eq 0) {
    throw "No artifacts were declared in $resolvedManifest."
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::OpenRead($resolvedPackage)
try {
    $entries = @($archive.Entries | Where-Object { -not [string]::IsNullOrEmpty($_.Name) })
    $entryNames = @($entries | ForEach-Object { $_.FullName.Replace('\', '/') })

    foreach ($artifact in $expectedArtifacts) {
        if ($artifact -notin $entryNames) {
            throw "Package is missing declared artifact: $artifact"
        }
    }

    $unexpectedEntries = @($entryNames | Where-Object { $_ -notin $expectedArtifacts })
    if ($unexpectedEntries.Count -gt 0) {
        throw "Package contains undeclared files: $($unexpectedEntries -join ', ')"
    }

    foreach ($entry in $entries) {
        if ($entry.Length -le 0) {
            throw "Package entry is empty: $($entry.FullName)"
        }
    }
}
finally {
    $archive.Dispose()
}

Write-Output "Verified plugin package: $resolvedPackage"
Write-Output "Artifacts: $($expectedArtifacts -join ', ')"
