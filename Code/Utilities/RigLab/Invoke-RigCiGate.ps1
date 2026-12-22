<#
.SYNOPSIS
    Runs the EMR-side gates for the radiology integration: the net461 web project, the legacy-contract
    harness, and the SQL-backed smoke harness.

.DESCRIPTION
    The GitHub workflow .github/workflows/radiology-gateway.yml compiles only the .NET 8 gateway
    solution, because a hosted runner has no .NET Framework 4.6.1 reference assemblies. Everything on
    the legacy side is therefore unverified by CI unless a runner can build it — which is what this
    script makes possible, and what .github/workflows/radiology-emr.yml calls.

    It is deliberately one script rather than a pile of workflow steps: the same commands then run on
    a developer machine, in the workflow, and by hand during an incident, so "it passed locally" and
    "it passed in CI" cannot mean different things.

    Order matters. The web project is built first because both harnesses reference the integration
    assembly and would otherwise compile against a stale binary.

.PARAMETER RepoRoot
    Repository root. Defaults to three levels up from this script.

.PARAMETER ConnectionString
    SQL Server connection string for the smoke harness. Its database is created and shaped by the
    harness itself, but it must be a scratch database: the harness switches feature flags in
    CORE_CFG_Parameters and deletes rows whose study UIDs start 9.9.9. When omitted, $env:RIG_SMOKE_CONNECTION_STRING
    is used, and if that is also empty the smoke harness is skipped loudly rather than silently.

.PARAMETER SkipSmoke
    Skip the SQL-backed harness. Use when no database is reachable; the summary says so.

.PARAMETER SkipEmrBuild
    Skip the net461 build. Only useful when the web project was built immediately before this call.

.EXAMPLE
    .\Invoke-RigCiGate.ps1

.EXAMPLE
    .\Invoke-RigCiGate.ps1 -ConnectionString "Server=.\SQLEXPRESS;Database=DampheRadIntTest;Integrated Security=True;TrustServerCertificate=True"
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path,
    [string]$ConnectionString = $env:RIG_SMOKE_CONNECTION_STRING,
    [switch]$SkipSmoke,
    [switch]$SkipEmrBuild
)

$ErrorActionPreference = 'Stop'

$results = New-Object System.Collections.ArrayList

function Add-Result {
    param([string]$Step, [string]$Outcome, [string]$Detail)
    [void]$results.Add([pscustomobject]@{ Step = $Step; Outcome = $Outcome; Detail = $Detail })
    $line = '[{0}] {1} - {2}' -f $Outcome, $Step, $Detail
    if ($Outcome -eq 'FAIL') { Write-Host $line -ForegroundColor Red }
    elseif ($Outcome -eq 'SKIP') { Write-Host $line -ForegroundColor Yellow }
    else { Write-Host $line -ForegroundColor Green }
}

function Invoke-Step {
    <# Runs a native command, keeps its output, and returns the exit code rather than throwing. #>
    param([string]$FilePath, [string[]]$Arguments, [string]$WorkingDirectory)

    $output = & $FilePath @Arguments 2>&1
    $code = $LASTEXITCODE
    if (-not $code) { $code = 0 }
    return [pscustomobject]@{ ExitCode = $code; Output = $output }
}

Write-Host ''
Write-Host 'Radiology integration - EMR-side gate' -ForegroundColor Cyan
Write-Host ("Repo:  " + $RepoRoot)
Write-Host ("Host:  " + $env:COMPUTERNAME + " / PowerShell " + $PSVersionTable.PSVersion)
Write-Host ''

# ---------------------------------------------------------------------------------------------
# 1. Preconditions. A missing targeting pack is the one failure that looks like a code error and
#    is not, so it is checked first and named.
# ---------------------------------------------------------------------------------------------
$net461 = Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.6.1'
$net461Marker = Join-Path $net461 'mscorlib.dll'

if (-not (Test-Path $net461Marker)) {
    Add-Result 'net461 targeting pack' 'FAIL' "not found at $net461 - install the .NET Framework 4.6.1 targeting pack (or the 4.6.1 Developer Pack) on this machine"
    Write-Host ''
    Write-Host 'Stopping: the EMR project cannot be built without it, and building it is the point.' -ForegroundColor Red
    exit 1
}
Add-Result 'net461 targeting pack' 'PASS' $net461

# ---------------------------------------------------------------------------------------------
# 2. The web project. This is the expensive step (minutes, not seconds) and the one that catches a
#    missing using, a bad Razor helper or a broken reference.
# ---------------------------------------------------------------------------------------------
$emrProject = Join-Path $RepoRoot 'Code\Websites\DanpheEMR\DanpheEMR.csproj'

# A running DanpheEMR holds bin\Debug\net461\*.dll open, and MSBuild cannot replace a loaded assembly. The
# build then fails with eight MSB3021/MSB3027 lines that read like a code error and are not, which is a
# twenty-minute detour for whoever hits it. Name the cause before spending the minutes.
$runningApp = @(Get-Process -Name 'DanpheEMR' -ErrorAction SilentlyContinue)
if ($runningApp.Count -gt 0 -and -not $SkipEmrBuild) {
    $who = ($runningApp | ForEach-Object { "$($_.ProcessName) ($($_.Id))" }) -join ', '
    Add-Result 'EMR build' 'FAIL' "the web application is running ($who) and holds the assemblies the build must replace. Stop it, run the gate, then start it again - or pass -SkipEmrBuild if the build result is not what you are checking."
    Write-Host ''
    Write-Host 'Stopping before the build: it cannot succeed while the application has its output loaded.' -ForegroundColor Red
    exit 1
}

if ($SkipEmrBuild) {
    Add-Result 'EMR build' 'SKIP' 'requested with -SkipEmrBuild'
} else {
    Write-Host 'Building the net461 web project (this takes minutes)...' -ForegroundColor DarkGray
    $build = Invoke-Step 'dotnet' @('build', $emrProject, '--nologo', '-v', 'm') $RepoRoot

    # The count of pre-existing warnings is large and stable; only errors and the exit code matter.
    $errorLines = @($build.Output | Where-Object { $_ -match ':\s+error\s' })
    if ($build.ExitCode -ne 0 -or $errorLines.Count -gt 0) {
        foreach ($line in ($errorLines | Select-Object -First 15)) { Write-Host $line -ForegroundColor Red }

        # A lock can appear between the pre-flight check and the copy, so the same diagnosis is repeated here
        # rather than leaving the reader with MSB3021 and a file name.
        $lockLines = @($build.Output | Where-Object { $_ -match 'MSB3021|MSB3027|being used by another process' })
        if ($lockLines.Count -gt 0) {
            Add-Result 'EMR build' 'FAIL' ("$($lockLines.Count) line(s) are file locks, not compile errors: something has bin\Debug\net461\*.dll open. Stop the web application (and any debugger attached to it) and run the gate again.")
        } else {
            Add-Result 'EMR build' 'FAIL' ("exit code $($build.ExitCode), $($errorLines.Count) error line(s)")
        }
    } else {
        $summary = @($build.Output | Where-Object { $_ -match 'Warning\(s\)|Error\(s\)' }) -join ' '
        Add-Result 'EMR build' 'PASS' ("0 errors. " + $summary.Trim())
    }
}

# ---------------------------------------------------------------------------------------------
# 3. The legacy-contract harness. It freezes the payload, the four models and the controller
#    contract of POST /api/Dicom, so the additive-only rule is enforced rather than remembered.
# ---------------------------------------------------------------------------------------------
$contractProject = Join-Path $RepoRoot 'Code\Utilities\LegacyDicomContractTest\LegacyDicomContractTest.csproj'
$contractExe = Join-Path $RepoRoot 'Code\Utilities\LegacyDicomContractTest\bin\Debug\net461\LegacyDicomContractTest.exe'

$contractBuild = Invoke-Step 'dotnet' @('build', $contractProject, '--nologo', '-v', 'q') $RepoRoot
if ($contractBuild.ExitCode -ne 0) {
    Add-Result 'legacy contract: build' 'FAIL' ("exit code " + $contractBuild.ExitCode)
} elseif (-not (Test-Path $contractExe)) {
    Add-Result 'legacy contract: build' 'FAIL' ("built, but no executable at " + $contractExe)
} else {
    Add-Result 'legacy contract: build' 'PASS' 'executable present'
    $contractRun = Invoke-Step $contractExe @($RepoRoot) $RepoRoot
    $tail = @($contractRun.Output | Select-Object -Last 3) -join ' | '
    if ($contractRun.ExitCode -ne 0) {
        Add-Result 'legacy contract: run' 'FAIL' ("exit code $($contractRun.ExitCode): $tail")
    } else {
        Add-Result 'legacy contract: run' 'PASS' $tail
    }
}

# ---------------------------------------------------------------------------------------------
# 4. The smoke harness. It needs a database, so its absence is a skip with a reason, not a pass.
# ---------------------------------------------------------------------------------------------
$smokeProject = Join-Path $RepoRoot 'Code\Utilities\RadiologyIntegrationSmokeTest\RadiologyIntegrationSmokeTest.csproj'
$smokeExe = Join-Path $RepoRoot 'Code\Utilities\RadiologyIntegrationSmokeTest\bin\Debug\net461\RadiologyIntegrationSmokeTest.exe'

if ($SkipSmoke) {
    Add-Result 'smoke harness' 'SKIP' 'requested with -SkipSmoke'
} elseif ([string]::IsNullOrWhiteSpace($ConnectionString)) {
    Add-Result 'smoke harness' 'SKIP' 'no -ConnectionString and no RIG_SMOKE_CONNECTION_STRING; the integration was NOT exercised against SQL'
} else {
    $smokeBuild = Invoke-Step 'dotnet' @('build', $smokeProject, '--nologo', '-v', 'q') $RepoRoot
    if ($smokeBuild.ExitCode -ne 0) {
        Add-Result 'smoke harness: build' 'FAIL' ("exit code " + $smokeBuild.ExitCode)
    } elseif (-not (Test-Path $smokeExe)) {
        Add-Result 'smoke harness: build' 'FAIL' ("built, but no executable at " + $smokeExe)
    } else {
        Add-Result 'smoke harness: build' 'PASS' 'executable present'
        $smokeRun = Invoke-Step $smokeExe @($ConnectionString) $RepoRoot
        $verdict = @($smokeRun.Output | Where-Object { $_ -match '^\s*RESULT:' }) -join ' '
        if ($smokeRun.ExitCode -ne 0) {
            $tail = @($smokeRun.Output | Select-Object -Last 5) -join ' | '
            Add-Result 'smoke harness: run' 'FAIL' ("exit code $($smokeRun.ExitCode): $tail")
        } else {
            if ([string]::IsNullOrWhiteSpace($verdict)) { $verdict = 'no RESULT line (unexpected)' }
            Add-Result 'smoke harness: run' 'PASS' $verdict.Trim()
        }
    }
}

# ---------------------------------------------------------------------------------------------
# 5. Summary. The exit code is what CI reads; the table is what a human reads.
# ---------------------------------------------------------------------------------------------
Write-Host ''
$results | Format-Table -AutoSize | Out-String | Write-Host

$failed = @($results | Where-Object { $_.Outcome -eq 'FAIL' })
$skipped = @($results | Where-Object { $_.Outcome -eq 'SKIP' })

if ($failed.Count -gt 0) {
    Write-Host ("GATE FAILED - " + $failed.Count + " step(s) failed") -ForegroundColor Red
    exit 1
}

if ($skipped.Count -gt 0) {
    Write-Host ("GATE PASSED WITH SKIPS - " + $skipped.Count + " step(s) not run; read the reasons above") -ForegroundColor Yellow
    exit 0
}

Write-Host 'GATE PASSED - every step ran' -ForegroundColor Green
exit 0
