#requires -Version 7.0
<#
.SYNOPSIS
    Starts the three processes the radiology integration needs on a developer machine, and says whether
    they came up.

.DESCRIPTION
    The lab shape is: the EMR web application, the gateway that fronts the archive, and — because no PACS
    is installed yet — a stand-in DICOMweb archive. Starting them by hand means retyping a dozen
    environment variables, which is how a lab ends up running with the wrong signing key and an
    "Failed to fetch" that looks like a code defect.

    Configuration is read from the EMR's own `appsettings.Development.json` (untracked, holds the lab
    signing key) and handed to the gateway, so the two sides cannot disagree about the key or the origin.
    Nothing here is used in production: a deployed site sets these in its service configuration.

.PARAMETER Force
    Stop whatever already owns the ports and start again. Without it, a service that is already
    listening is left alone.

.EXAMPLE
    pwsh -File Code\Utilities\RigLab\Start-RigLab.ps1 -Force
#>
param(
    [switch]$Force,
    [int]$EmrPort = 5099,
    [int]$GatewayPort = 8081,
    [int]$ArchivePort = 8099,
    # The EMR is a net461 application with a large EF model: on this machine /Account/Login can take well
    # over two minutes to answer once the process is up, and a wait that expires first reports NOT READY for
    # a stack that is fine.
    [int]$TimeoutSeconds = 300
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$emrProject = Join-Path $repoRoot 'Code\Websites\DanpheEMR'
$gatewayProject = Join-Path $repoRoot 'Code\RadiologyGateway\src\Danphe.RadiologyGateway'
$emrExe = Join-Path $emrProject 'bin\Debug\net461\DanpheEMR.exe'
$gatewayExe = Join-Path $gatewayProject 'bin\Debug\net8.0\Danphe.RadiologyGateway.exe'
$stubScript = Join-Path $repoRoot 'Code\Utilities\ViewerStubArchive\stub_qido.py'
$emrSettingsPath = Join-Path $emrProject 'appsettings.Development.json'
$logRoot = Join-Path $env:TEMP 'rig-lab'

foreach ($required in @($emrExe, $gatewayExe, $stubScript, $emrSettingsPath)) {
    if (-not (Test-Path $required)) {
        throw "Missing $required. Build the solution and create appsettings.Development.json first (see 11-configuration-guide.md 3.14)."
    }
}

$settings = Get-Content $emrSettingsPath -Raw | ConvertFrom-Json
$signingKey = $settings.IntegrationTokenConfig.SigningKey
$issuer = $settings.IntegrationTokenConfig.Issuer
$audience = $settings.IntegrationTokenConfig.Audience
$emrBaseUrl = "http://127.0.0.1:$EmrPort"
$gatewayBaseUrl = ($settings.RadiologyViewer.GatewayUrl).TrimEnd('/')

if ([string]::IsNullOrWhiteSpace($signingKey) -or $signingKey.Length -lt 32) {
    throw "IntegrationTokenConfig:SigningKey in appsettings.Development.json must be at least 32 characters."
}

New-Item -ItemType Directory -Force -Path $logRoot | Out-Null

function Test-Port([int]$port) {
    [bool](Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue)
}

function Stop-Port([int]$port) {
    foreach ($connection in Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue) {
        "  stopping pid $($connection.OwningProcess) on port $port"
        Stop-Process -Id $connection.OwningProcess -Force -ErrorAction SilentlyContinue
    }
    Start-Sleep -Seconds 2
}

function Start-Hidden([string]$file, [string]$arguments, [string]$workingDirectory, [string]$logName) {
    Start-Process -FilePath $file -ArgumentList $arguments -WorkingDirectory $workingDirectory `
        -WindowStyle Hidden `
        -RedirectStandardOutput (Join-Path $logRoot "$logName.out.log") `
        -RedirectStandardError (Join-Path $logRoot "$logName.err.log") | Out-Null
}

'--- 1/3 stand-in archive (DICOMweb) ---'
if ((Test-Port $ArchivePort) -and -not $Force) {
    "  already listening on $ArchivePort, left alone"
}
else {
    if (Test-Port $ArchivePort) { Stop-Port $ArchivePort }
    Start-Hidden 'python' "$stubScript $ArchivePort" $repoRoot 'archive'
    "  started on $ArchivePort"
}

'--- 2/3 gateway (viewer proxy in front of the archive) ---'
if ((Test-Port $GatewayPort) -and -not $Force) {
    "  already listening on $GatewayPort, left alone"
}
else {
    if (Test-Port $GatewayPort) { Stop-Port $GatewayPort }

    # Everything the gateway needs, from the one file that also configures the EMR side.
    $env:Gateway__Admin__Url = "http://127.0.0.1:$GatewayPort"
    $env:Gateway__Emr__BaseUrl = $emrBaseUrl
    $env:Gateway__Emr__AllowInsecureHttp = 'true'
    $env:Gateway__IntegrationToken__Issuer = $issuer
    $env:Gateway__IntegrationToken__Audience = $audience
    $env:Gateway__IntegrationToken__SigningKey = $signingKey
    $env:Gateway__Viewer__Enabled = 'true'
    $env:Gateway__Viewer__PacsDicomWebBaseUrl = "http://127.0.0.1:$ArchivePort/rs"
    $env:Gateway__Viewer__AllowCleartext = 'true'
    $env:Gateway__Viewer__AllowedOrigins__0 = $emrBaseUrl
    # The page reads with a viewer token, but ViewerOptions still requires an operator token when the proxy
    # is on, and it is right to: the setting is what stops an unauthenticated proxy to patient images from
    # being a configuration away. Left unset, /health reports the problem on every start.
    $env:Gateway__Viewer__ApiToken = 'RIG-LAB-OPERATOR-TOKEN-0123456789ABCDEF'
    $env:Gateway__Dicom__Enabled = 'false'
    $env:Gateway__Pacs__Enabled = 'false'
    $env:Gateway__Mwl__Enabled = 'false'
    $env:Gateway__Hl7__Enabled = 'false'
    $env:Gateway__Hl7Outbound__Enabled = 'false'
    $env:Gateway__DicomWeb__Enabled = 'false'
    $env:Gateway__Reconciliation__Enabled = 'false'

    Start-Hidden $gatewayExe '' $gatewayProject 'gateway'
    "  started on $GatewayPort"
}

'--- 3/3 EMR web application ---'
if ((Test-Port $EmrPort) -and -not $Force) {
    "  already listening on $EmrPort, left alone"
}
else {
    if (Test-Port $EmrPort) { Stop-Port $EmrPort }

    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $env:ASPNETCORE_URLS = $emrBaseUrl
    # Content root is the working directory: views and wwwroot live here, not beside the binary.
    Start-Hidden $emrExe '' $emrProject 'emr'
    "  started on $EmrPort"
}

'--- waiting for health ---'
$deadline = (Get-Date).AddSeconds($TimeoutSeconds)
$gatewayReady = $false
$emrReady = $false

while ((Get-Date) -lt $deadline -and -not ($gatewayReady -and $emrReady)) {
    Start-Sleep -Seconds 3

    if (-not $gatewayReady) {
        try {
            $health = (Invoke-WebRequest "$gatewayBaseUrl/health" -UseBasicParsing -TimeoutSec 5).Content | ConvertFrom-Json
            $gatewayReady = $true
            "  gateway: status=$($health.status) viewer.enabled=$($health.viewer.enabled) problems=[$($health.configProblems -join '; ')]"
        }
        catch { }
    }

    if (-not $emrReady) {
        try {
            $login = Invoke-WebRequest "$emrBaseUrl/Account/Login" -UseBasicParsing -TimeoutSec 20
            $emrReady = $login.StatusCode -eq 200
            "  emr: /Account/Login $($login.StatusCode), $($login.RawContentLength) bytes"
        }
        catch { }
    }
}

''
if ($gatewayReady -and $emrReady) {
    "READY  EMR     $emrBaseUrl       (login: admin / the lab password)"
    "READY  studies $emrBaseUrl/radiology/studies"
    "READY  viewer  $emrBaseUrl/radiology/viewer"
    "Logs: $logRoot"
    exit 0
}

"NOT READY  gateway=$gatewayReady emr=$emrReady — see $logRoot"
exit 1
