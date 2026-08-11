[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^https://[^\s]+$')]
    [string]$PackageUrl,

    [Parameter(Mandatory = $true)]
    [ValidateRange(1, [long]::MaxValue)]
    [long]$ExpectedLength,

    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[a-fA-F0-9]{32}$')]
    [string]$ExpectedMd5,

    [Parameter(Mandatory = $true)]
    [ValidateNotNullOrEmpty()]
    [string]$JellyfinWebVersion,

    [ValidateRange(1, 32)]
    [int]$PartCount = 16,

    [string]$WorkingRoot = (Join-Path ([System.IO.Path]::GetTempPath()) ('subnotify-web-' + [Guid]::NewGuid().ToString('N')))
)

$ErrorActionPreference = 'Stop'
$resolvedRoot = [System.IO.Path]::GetFullPath($WorkingRoot)
New-Item -ItemType Directory -Path $resolvedRoot -Force | Out-Null
$partSize = [long][Math]::Ceiling($ExpectedLength / [double]$PartCount)
$downloads = [System.Collections.Generic.List[object]]::new()

for ($index = 0; $index -lt $PartCount; $index++) {
    $start = $index * $partSize
    $end = [Math]::Min($ExpectedLength - 1, (($index + 1) * $partSize) - 1)
    $partPath = Join-Path $resolvedRoot ('part-{0:D2}' -f $index)
    $arguments = @(
        '-L', '--fail', '--silent', '--show-error', '--max-time', '300',
        '--range', "$start-$end", '-o', $partPath, $PackageUrl
    )
    $process = Start-Process -FilePath 'curl.exe' -ArgumentList $arguments -PassThru -WindowStyle Hidden
    $downloads.Add([pscustomobject]@{
        Index = $index
        Start = $start
        End = $end
        Path = $partPath
        Process = $process
    })
}

$downloads.Process | Wait-Process
foreach ($download in $downloads) {
    if ($download.Process.ExitCode -ne 0) {
        throw "Range download $($download.Index) failed with exit code $($download.Process.ExitCode)."
    }

    $expectedPartLength = $download.End - $download.Start + 1
    if ((Get-Item -LiteralPath $download.Path).Length -ne $expectedPartLength) {
        throw "Range download $($download.Index) has an unexpected length."
    }
}

$packagePath = Join-Path $resolvedRoot 'jellyfin-web.deb'
$output = [System.IO.File]::Open(
    $packagePath,
    [System.IO.FileMode]::CreateNew,
    [System.IO.FileAccess]::Write,
    [System.IO.FileShare]::None)
try {
    foreach ($download in $downloads | Sort-Object Index) {
        $input = [System.IO.File]::OpenRead($download.Path)
        try {
            $input.CopyTo($output)
        }
        finally {
            $input.Dispose()
        }
    }
}
finally {
    $output.Dispose()
}

$actualMd5 = (Get-FileHash -LiteralPath $packagePath -Algorithm MD5).Hash
if (-not $actualMd5.Equals($ExpectedMd5, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Official package MD5 mismatch: $actualMd5."
}

& tar -xf $packagePath -C $resolvedRoot
if ($LASTEXITCODE -ne 0) {
    throw 'Could not extract the Debian package container.'
}

$dataArchive = Join-Path $resolvedRoot 'data.tar.xz'
& tar -xf $dataArchive -C $resolvedRoot
if ($LASTEXITCODE -ne 0) {
    throw 'Could not extract the Debian package data archive.'
}

$indexPath = Join-Path $resolvedRoot 'usr\share\jellyfin\web\index.html'
& (Join-Path $PSScriptRoot 'Get-WebEnhancerCompatibilityProfile.ps1') `
    -IndexPath $indexPath `
    -JellyfinWebVersion $JellyfinWebVersion

Write-Output "Verified package workspace: $resolvedRoot"
