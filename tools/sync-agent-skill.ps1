<#
.SYNOPSIS
    Publish the repository-level skill (.agents/skills/<name>) into a local Accio agent's
    skills directory.

.DESCRIPTION
    Accio has no repository/workspace skill discovery: a SKILL.md committed in the repo is not
    picked up automatically (agent-level, account-level and built-in are the only documented
    tiers). The agent loader also rejects symlinks/junctions inside the agent skills directory
    ("Skill file escapes its physical Agent directory"), so a physical copy is required.

    The repo copy under .agents/skills/<name> is the canonical source. This script copies it into
    the agent skills directory and verifies the SHA256, so the agent always runs the committed
    version.

.PARAMETER AgentSkillsDir
    Agent skills directory, e.g. ...\agents\<agentId>\agent-core\skills. When omitted, the script
    discovers the agent whose registry (skills.jsonc) already declares the skill.

.PARAMETER SkillName
    Skill folder name. Default: danphe-emr-dotnet-stack.

.EXAMPLE
    pwsh -File tools\sync-agent-skill.ps1
#>
[CmdletBinding()]
param(
    [string]$AgentSkillsDir,
    [string]$SkillName = 'danphe-emr-dotnet-stack'
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$sourceDir = Join-Path $repoRoot (Join-Path '.agents\skills' $SkillName)
$sourceFile = Join-Path $sourceDir 'SKILL.md'

if (-not (Test-Path $sourceFile)) {
    throw "Canonical repo skill not found: $sourceFile"
}

if (-not $AgentSkillsDir) {
    $candidates = Get-ChildItem (Join-Path $HOME '.accio\accounts') -Directory -ErrorAction SilentlyContinue |
        ForEach-Object { Join-Path $_.FullName 'agents' } |
        Where-Object { Test-Path $_ } |
        ForEach-Object { Get-ChildItem $_ -Directory } |
        ForEach-Object { Join-Path $_.FullName 'agent-core\skills' } |
        Where-Object { Test-Path (Join-Path $_ 'skills.jsonc') } |
        Where-Object { (Get-Content -Raw (Join-Path $_ 'skills.jsonc')) -match [regex]::Escape($SkillName) }

    if (-not $candidates) {
        throw "No Accio agent registry declares '$SkillName'. Pass -AgentSkillsDir explicitly."
    }
    if (@($candidates).Count -gt 1) {
        throw "Multiple agents declare '$SkillName'; pass -AgentSkillsDir. Candidates:`n$($candidates -join "`n")"
    }
    $AgentSkillsDir = @($candidates)[0]
}

$targetDir = Join-Path $AgentSkillsDir $SkillName
$targetFile = Join-Path $targetDir 'SKILL.md'

if (Test-Path $targetDir) {
    $item = Get-Item $targetDir -Force
    if ($item.LinkType) {
        # Remove only the reparse point; the repo copy stays intact.
        [System.IO.Directory]::Delete($targetDir, $false)
        Write-Host "Removed $($item.LinkType) at $targetDir (loader requires a physical directory)."
    }
}

New-Item -ItemType Directory -Force -Path $targetDir | Out-Null
Copy-Item $sourceFile $targetFile -Force

$srcHash = (Get-FileHash $sourceFile -Algorithm SHA256).Hash
$dstHash = (Get-FileHash $targetFile -Algorithm SHA256).Hash
if ($srcHash -ne $dstHash) {
    throw "Hash mismatch after copy: $srcHash vs $dstHash"
}

Write-Host "Skill '$SkillName' synced."
Write-Host "  source: $sourceFile"
Write-Host "  target: $targetFile"
Write-Host "  sha256: $srcHash"
