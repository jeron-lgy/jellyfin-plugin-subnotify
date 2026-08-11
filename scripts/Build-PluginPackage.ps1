[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [string]$OutputRoot = (Join-Path $PSScriptRoot '..\artifacts'),

    [switch]$SkipRestore,

    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$solutionPath = Join-Path $repositoryRoot 'Jellyfin.Subscription.slnx'
$manifestPath = Join-Path $repositoryRoot 'build.yaml'
$webEnhancerPath = Join-Path $repositoryRoot 'src\WebEnhancer'
$projectOutput = Join-Path $repositoryRoot "src\Jellyfin.Plugin.Subscriptions\bin\$Configuration\net9.0"

$dotnetCommand = if (-not [string]::IsNullOrWhiteSpace($env:JELLYFIN_SUBSCRIPTION_DOTNET)) {
    $env:JELLYFIN_SUBSCRIPTION_DOTNET
}
else {
    (Get-Command dotnet -ErrorAction Stop).Source
}

$npmCommand = if (-not [string]::IsNullOrWhiteSpace($env:JELLYFIN_SUBSCRIPTION_NPM)) {
    $env:JELLYFIN_SUBSCRIPTION_NPM
}
else {
    (Get-Command npm -ErrorAction Stop).Source
}

Push-Location $webEnhancerPath
try {
    & $npmCommand run typecheck
    if ($LASTEXITCODE -ne 0) {
        throw "WebEnhancer typecheck failed with exit code $LASTEXITCODE."
    }
}
finally {
    Pop-Location
}

$manifestLines = Get-Content -LiteralPath $manifestPath
$versionLine = $manifestLines | Where-Object { $_ -match '^version:\s*"([^"]+)"\s*$' } | Select-Object -First 1
if ($null -eq $versionLine -or $versionLine -notmatch '^version:\s*"([^"]+)"\s*$') {
    throw 'build.yaml does not contain a quoted version.'
}

$version = $Matches[1]
$declaredArtifacts = @(
    $manifestLines |
        ForEach-Object {
            if ($_ -match '^\s*-\s*"([^"]+)"\s*$') {
                $Matches[1]
            }
        }
)
if ($declaredArtifacts.Count -eq 0) {
    throw 'build.yaml does not declare any artifacts.'
}

if (-not $SkipRestore) {
    & $dotnetCommand restore $solutionPath
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet restore failed with exit code $LASTEXITCODE."
    }
}

& $dotnetCommand build $solutionPath --configuration $Configuration --no-restore
if ($LASTEXITCODE -ne 0) {
    throw "dotnet build failed with exit code $LASTEXITCODE."
}

if (-not $SkipTests) {
    & $dotnetCommand test $solutionPath --configuration $Configuration --no-build --no-restore
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet test failed with exit code $LASTEXITCODE."
    }
}

$resolvedOutputRoot = [System.IO.Path]::GetFullPath($OutputRoot, $repositoryRoot)
$stagingRoot = Join-Path $resolvedOutputRoot '.staging'
$stagingDirectory = Join-Path $stagingRoot ([Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $stagingDirectory -Force | Out-Null

try {
    foreach ($artifact in $declaredArtifacts) {
        $source = Join-Path $projectOutput $artifact
        if (-not (Test-Path -LiteralPath $source -PathType Leaf)) {
            throw "Declared artifact was not produced by the build: $source"
        }

        Copy-Item -LiteralPath $source -Destination (Join-Path $stagingDirectory $artifact)
    }

    $mainAssemblyPath = Join-Path $stagingDirectory 'Jellyfin.Plugin.Subscriptions.dll'
    $assemblyName = [System.Reflection.AssemblyName]::GetAssemblyName($mainAssemblyPath)
    if ($assemblyName.Version.ToString() -ne $version) {
        throw "Assembly version $($assemblyName.Version) does not match build.yaml version $version."
    }

    New-Item -ItemType Directory -Path $resolvedOutputRoot -Force | Out-Null
    $packagePath = Join-Path $resolvedOutputRoot "Jellyfin.SubNotify_$version.zip"
    Compress-Archive -Path (Join-Path $stagingDirectory '*') -DestinationPath $packagePath -CompressionLevel Optimal -Force

    # Keep the convenient loose artifact in sync with the verified package. This prevents
    # development deployments from accidentally copying a DLL left by an older build.
    Copy-Item -LiteralPath $mainAssemblyPath -Destination (Join-Path $resolvedOutputRoot 'Jellyfin.Plugin.Subscriptions.dll') -Force

    & (Join-Path $PSScriptRoot 'Test-PluginPackage.ps1') -PackagePath $packagePath -ManifestPath $manifestPath
    if ($LASTEXITCODE -ne 0) {
        throw "Package verification failed with exit code $LASTEXITCODE."
    }

    $hash = Get-FileHash -LiteralPath $packagePath -Algorithm SHA256
    $hashPath = "$packagePath.sha256"
    Set-Content -LiteralPath $hashPath -Value "$($hash.Hash.ToLowerInvariant())  $([System.IO.Path]::GetFileName($packagePath))" -Encoding utf8NoBOM

    Write-Output "Package: $packagePath"
    Write-Output "SHA256: $hashPath"
}
finally {
    if (Test-Path -LiteralPath $stagingDirectory) {
        Remove-Item -LiteralPath $stagingDirectory -Recurse -Force
    }
}
