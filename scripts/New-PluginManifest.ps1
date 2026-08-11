[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^https://')]
    [string]$SourceUrl,

    [Parameter(Mandatory = $true)]
    [ValidateNotNullOrEmpty()]
    [ValidatePattern('^[A-Za-z0-9](?:[A-Za-z0-9-]{0,37}[A-Za-z0-9])?$')]
    [string]$Owner,

    [string]$PackagePath = (Join-Path $PSScriptRoot '..\artifacts\Jellyfin.SubNotify_0.2.0.1.zip'),

    [string]$OutputPath = (Join-Path $PSScriptRoot '..\manifest.json')
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$templatePath = Join-Path $repositoryRoot 'manifest.template.json'
$resolvedPackage = (Resolve-Path -LiteralPath $PackagePath).Path
$expectedPackageName = 'Jellyfin.SubNotify_0.2.0.1.zip'
if ([System.IO.Path]::GetFileName($resolvedPackage) -ne $expectedPackageName)
{
    throw "Manifest package must be named $expectedPackageName."
}

$sourceUri = [Uri]$SourceUrl
$sourceSegments = @($sourceUri.AbsolutePath.Trim('/').Split('/'))
if ($sourceUri.Scheme -ne 'https' -or
    $sourceUri.Host -ne 'github.com' -or
    -not [string]::IsNullOrEmpty($sourceUri.UserInfo) -or
    -not [string]::IsNullOrEmpty($sourceUri.Query) -or
    -not [string]::IsNullOrEmpty($sourceUri.Fragment) -or
    $sourceSegments.Count -ne 6 -or
    $sourceSegments[0] -ne $Owner -or
    $sourceSegments[2] -ne 'releases' -or
    $sourceSegments[3] -ne 'download' -or
    $sourceSegments[4] -ne 'v0.2.0-beta.1' -or
    [Uri]::UnescapeDataString($sourceSegments[5]) -ne $expectedPackageName)
{
    throw 'SourceUrl must be the final HTTPS GitHub Release asset URL for the selected owner and Beta package.'
}

& (Join-Path $PSScriptRoot 'Test-PluginPackage.ps1') -PackagePath $resolvedPackage -ManifestPath (Join-Path $repositoryRoot 'build.yaml')

$template = Get-Content -LiteralPath $templatePath -Raw | ConvertFrom-Json
$plugin = $template[0]
$version = $plugin.versions[0]

$plugin.owner = $Owner
$version.sourceUrl = $SourceUrl
$version.checksum = (Get-FileHash -LiteralPath $resolvedPackage -Algorithm MD5).Hash
$version.timestamp = [DateTimeOffset]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')

$resolvedOutput = [System.IO.Path]::GetFullPath($OutputPath, $repositoryRoot)
if (Test-Path -LiteralPath $resolvedOutput -PathType Leaf)
{
    $existing = Get-Content -LiteralPath $resolvedOutput -Raw | ConvertFrom-Json
    if ($existing.Count -ne 1 -or $existing[0].guid -ne $plugin.guid)
    {
        throw 'Existing manifest does not describe the Jellyfin SubNotify plugin GUID.'
    }

    $history = @($existing[0].versions | Where-Object { $_.version -ne $version.version })
    $plugin.versions = @($version) + $history
}

$json = ConvertTo-Json -InputObject @($plugin) -Depth 10
if ($json.Contains('__GITHUB_OWNER__', [StringComparison]::Ordinal) -or
    $json.Contains('__SOURCE_URL__', [StringComparison]::Ordinal) -or
    $json.Contains('__CHECKSUM__', [StringComparison]::Ordinal) -or
    $json.Contains('__TIMESTAMP__', [StringComparison]::Ordinal))
{
    throw 'Generated manifest still contains release placeholders.'
}

Set-Content -LiteralPath $resolvedOutput -Value $json -Encoding utf8NoBOM
Write-Output "Manifest: $resolvedOutput"
Write-Output "Version: $($version.version)"
Write-Output "MD5: $($version.checksum)"
