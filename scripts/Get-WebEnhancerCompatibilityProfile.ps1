[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateScript({ Test-Path -LiteralPath $_ -PathType Leaf })]
    [string]$IndexPath,

    [Parameter(Mandatory = $true)]
    [ValidateNotNullOrEmpty()]
    [string]$JellyfinWebVersion
)

$ErrorActionPreference = 'Stop'
$resolvedIndex = (Resolve-Path -LiteralPath $IndexPath).Path
$index = [System.IO.File]::ReadAllText($resolvedIndex)
$marker = 'data-jellyfin-subscriptions-enhancer="0.1.0.0"'
$scriptTag = '<script defer="defer" src="../Subscriptions/Enhancer.js?v=0.1.0.0" ' + $marker + '></script>'
if ($index.Contains($marker, [StringComparison]::Ordinal)) {
    throw 'IndexPath already contains the Jellyfin SubNotify enhancer marker; an original distribution file is required.'
}

$closingBody = '</body>'
$insertionPoint = $index.LastIndexOf($closingBody, [StringComparison]::OrdinalIgnoreCase)
if ($insertionPoint -lt 0) {
    throw 'IndexPath does not contain a closing body tag.'
}

$utf8 = [System.Text.UTF8Encoding]::new($false)
$sha256 = [System.Security.Cryptography.SHA256]::Create()
try {
    $originalHash = [Convert]::ToHexString($sha256.ComputeHash($utf8.GetBytes($index))).ToLowerInvariant()
    $patched = $index.Insert($insertionPoint, $scriptTag)
    $patchedHash = [Convert]::ToHexString($sha256.ComputeHash($utf8.GetBytes($patched))).ToLowerInvariant()
}
finally {
    $sha256.Dispose()
}

[pscustomobject]@{
    jellyfinWebVersion = $JellyfinWebVersion
    originalIndexSha256 = $originalHash
    patchedIndexSha256 = $patchedHash
    indexPath = $resolvedIndex
} | ConvertTo-Json
