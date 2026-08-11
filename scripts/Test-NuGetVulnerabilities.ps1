param(
    [string]$SolutionPath = (Join-Path $PSScriptRoot '..\Jellyfin.Subscription.slnx'),

    [ValidateSet('10.9', '10.10', '10.11')]
    [string]$JellyfinAbi = '10.11'
)

$ErrorActionPreference = 'Stop'

$resolvedSolution = (Resolve-Path -LiteralPath $SolutionPath).Path
$previousJellyfinAbi = $env:JellyfinAbi
try
{
    # `dotnet list package` does not consistently forward arbitrary MSBuild
    # properties. The environment property keeps it on the same assets file that
    # restore produced for this ABI.
    $env:JellyfinAbi = $JellyfinAbi
    $restoreOutput = & dotnet restore $resolvedSolution
    if ($LASTEXITCODE -ne 0)
    {
        throw "NuGet restore for Jellyfin $JellyfinAbi failed with exit code $LASTEXITCODE."
    }

    $auditOutput = & dotnet list $resolvedSolution package --vulnerable --include-transitive --format json
    if ($LASTEXITCODE -ne 0)
    {
        throw "NuGet vulnerability audit failed with exit code $LASTEXITCODE."
    }
}
finally
{
    $env:JellyfinAbi = $previousJellyfinAbi
}

$report = $auditOutput | ConvertFrom-Json
$findings = [System.Collections.Generic.List[object]]::new()
foreach ($project in $report.projects)
{
    foreach ($framework in $project.frameworks)
    {
        foreach ($collectionName in @('topLevelPackages', 'transitivePackages'))
        {
            foreach ($package in $framework.$collectionName)
            {
                foreach ($vulnerability in $package.vulnerabilities)
                {
                    $findings.Add([pscustomobject]@{
                        Project = $project.path
                        Framework = $framework.framework
                        Package = $package.id
                        Version = $package.resolvedVersion
                        Severity = $vulnerability.severity
                        Advisory = $vulnerability.advisoryurl
                        DependencyKind = $collectionName
                    })
                }
            }
        }
    }
}

$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$allowlistPath = Join-Path $repositoryRoot 'build.host-vulnerabilities.json'
$allowlist = Get-Content -LiteralPath $allowlistPath -Raw | ConvertFrom-Json
$allowedForAbi = @($allowlist.$JellyfinAbi)
$unexpectedFindings = @(
    $findings | Where-Object {
        $finding = $_
        $finding.DependencyKind -ne 'transitivePackages' -or -not ($allowedForAbi | Where-Object {
            $_.package -eq $finding.Package -and
            $_.version -eq $finding.Version -and
            $_.advisory -eq $finding.Advisory
        })
    }
)

if ($unexpectedFindings.Count -gt 0)
{
    $unexpectedFindings | Sort-Object Project, Package, Advisory | Format-Table -AutoSize | Out-String | Write-Error
    throw "NuGet vulnerability audit found $($unexpectedFindings.Count) unexpected affected dependency entries."
}

if ($findings.Count -gt 0)
{
    $uniqueHostFindings = @($findings | Sort-Object Package, Version, Advisory -Unique)
    foreach ($finding in $uniqueHostFindings)
    {
        Write-Warning "Accepted Jellyfin $JellyfinAbi host risk: $($finding.Package) $($finding.Version) $($finding.Advisory). The release ZIP does not contain this dependency."
    }
}
else
{
    Write-Output "NuGet vulnerability audit: no affected packages in the Jellyfin $JellyfinAbi solution graph."
}
