param(
    [string]$SolutionPath = (Join-Path $PSScriptRoot '..\Jellyfin.Subscription.slnx')
)

$ErrorActionPreference = 'Stop'

$resolvedSolution = (Resolve-Path -LiteralPath $SolutionPath).Path
$auditOutput = & dotnet list $resolvedSolution package --vulnerable --include-transitive --format json
if ($LASTEXITCODE -ne 0)
{
    throw "NuGet vulnerability audit failed with exit code $LASTEXITCODE."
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
                    })
                }
            }
        }
    }
}

if ($findings.Count -gt 0)
{
    $findings | Sort-Object Project, Package, Advisory | Format-Table -AutoSize | Out-String | Write-Error
    throw "NuGet vulnerability audit found $($findings.Count) affected dependency entries."
}

Write-Output 'NuGet vulnerability audit: no affected packages in the solution graph.'
