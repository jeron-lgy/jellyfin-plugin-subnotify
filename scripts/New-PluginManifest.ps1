[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateNotNullOrEmpty()]
    [ValidatePattern('^[A-Za-z0-9](?:[A-Za-z0-9-]{0,37}[A-Za-z0-9])?$')]
    [string]$Owner,

    [string]$Repository = 'jellyfin-plugin-subnotify',

    [string]$ReleaseTag,

    [string]$PackageRoot = (Join-Path $PSScriptRoot '..\artifacts'),

    [string]$OutputPath = (Join-Path $PSScriptRoot '..\manifest.json')
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$templatePath = Join-Path $repositoryRoot 'manifest.template.json'
$targetsPath = Join-Path $repositoryRoot 'build.targets.json'
$targets = Get-Content -LiteralPath $targetsPath -Raw | ConvertFrom-Json
if ([string]::IsNullOrWhiteSpace($ReleaseTag)) {
    $ReleaseTag = [string]$targets.releaseTag
}

if ($ReleaseTag -ne [string]$targets.releaseTag) {
    throw "ReleaseTag must match build.targets.json: $($targets.releaseTag)."
}

if ($Repository -notmatch '^[A-Za-z0-9_.-]+$') {
    throw 'Repository contains unsupported characters.'
}

$resolvedPackageRoot = [System.IO.Path]::GetFullPath($PackageRoot, $repositoryRoot)
$timestamp = [DateTimeOffset]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
$newVersions = [System.Collections.Generic.List[object]]::new()
foreach ($target in $targets.targets) {
    $packagePath = Join-Path $resolvedPackageRoot ([string]$target.packageFile)
    $resolvedPackage = (Resolve-Path -LiteralPath $packagePath).Path
    & (Join-Path $PSScriptRoot 'Test-PluginPackage.ps1') `
        -PackagePath $resolvedPackage `
        -ManifestPath (Join-Path $repositoryRoot 'build.yaml') `
        -JellyfinAbi ([string]$target.jellyfinAbi)

    $escapedPackageName = [Uri]::EscapeDataString([string]$target.packageFile)
    $sourceUrl = "https://github.com/$Owner/$Repository/releases/download/$ReleaseTag/$escapedPackageName"
    $newVersions.Add([pscustomobject]@{
        version = [string]$target.pluginVersion
        changelog = "Beta 2：适配 Jellyfin $($target.serverVersion) / $($target.jellyfinAbi).x ABI；共用订阅、持久事件、六种通知渠道、加密密钥环与安全 Web 恢复流程。"
        targetAbi = [string]$target.targetAbi
        sourceUrl = $sourceUrl
        checksum = (Get-FileHash -LiteralPath $resolvedPackage -Algorithm MD5).Hash
        timestamp = $timestamp
    })
}

$template = Get-Content -LiteralPath $templatePath -Raw | ConvertFrom-Json
$plugin = $template[0]
$plugin.owner = $Owner
$history = @()
$resolvedOutput = [System.IO.Path]::GetFullPath($OutputPath, $repositoryRoot)
if (Test-Path -LiteralPath $resolvedOutput -PathType Leaf) {
    $existing = Get-Content -LiteralPath $resolvedOutput -Raw | ConvertFrom-Json
    if ($existing.Count -ne 1 -or $existing[0].guid -ne $plugin.guid) {
        throw 'Existing manifest does not describe the Jellyfin SubNotify plugin GUID.'
    }

    $newVersionNumbers = @($newVersions | ForEach-Object { $_.version })
    $history = @($existing[0].versions | Where-Object { $_.version -notin $newVersionNumbers })
}

$plugin.versions = @($newVersions) + $history
$plugin.versions = @($plugin.versions | Sort-Object { [Version]$_.version } -Descending)
$json = ConvertTo-Json -InputObject @($plugin) -Depth 10
if ($json.Contains('__', [StringComparison]::Ordinal)) {
    throw 'Generated manifest still contains release placeholders.'
}

Set-Content -LiteralPath $resolvedOutput -Value $json -Encoding utf8NoBOM
Write-Output "Manifest: $resolvedOutput"
foreach ($version in $newVersions) {
    Write-Output "Version: $($version.version) / targetAbi $($version.targetAbi) / MD5 $($version.checksum)"
}
