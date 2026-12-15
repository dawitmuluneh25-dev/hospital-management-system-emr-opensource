<#
.SYNOPSIS
    Publish the repository-level skills (.agents/skills/<name>) into a local Accio agent's
    skills directory.

.DESCRIPTION
    Accio has no repository/workspace skill discovery: a SKILL.md committed in the repo is not
    picked up automatically (agent-level, account-level and built-in are the only documented
    tiers). The agent loader also rejects symlinks/junctions inside the agent skills directory
    ("Skill file escapes its physical Agent directory"), so a physical copy is required.

    The repo copy under .agents/skills/<name> is the canonical source. This script mirrors the
    whole skill directory (SKILL.md plus references/ or any other supporting files) into the
    agent skills directory and verifies every published file by SHA256, so the agent always runs
    the committed version.

.PARAMETER AgentSkillsDir
    Agent skills directory, e.g. ...\agents\<agentId>\agent-core\skills. When omitted, the script
    discovers the agent whose registry (skills.jsonc) declares the skill.

.PARAMETER SkillName
    Skill folder name under .agents/skills. Default: every skill directory found there.

.PARAMETER All
    Publish every skill directory under .agents/skills. Also the default when -SkillName is
    omitted.

.EXAMPLE
    pwsh -File tools\sync-agent-skill.ps1

.EXAMPLE
    pwsh -File tools\sync-agent-skill.ps1 -SkillName danphe-radiology-interop
#>
[CmdletBinding()]
param(
    [string]$AgentSkillsDir,
    [string[]]$SkillName,
    [switch]$All
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$skillsRoot = Join-Path $repoRoot '.agents\skills'

if (-not (Test-Path $skillsRoot)) {
    throw "Repository skills directory not found: $skillsRoot"
}

if ($All -or -not $SkillName -or $SkillName.Count -eq 0) {
    $SkillName = Get-ChildItem $skillsRoot -Directory | Select-Object -ExpandProperty Name
}

if (-not $SkillName) {
    throw "No skill directories found under $skillsRoot"
}

function Resolve-AgentSkillsDir([string]$skill) {
    $candidates = Get-ChildItem (Join-Path $HOME '.accio\accounts') -Directory -ErrorAction SilentlyContinue |
        ForEach-Object { Join-Path $_.FullName 'agents' } |
        Where-Object { Test-Path $_ } |
        ForEach-Object { Get-ChildItem $_ -Directory } |
        ForEach-Object { Join-Path $_.FullName 'agent-core\skills' } |
        Where-Object { Test-Path (Join-Path $_ 'skills.jsonc') } |
        Where-Object { (Get-Content -Raw (Join-Path $_ 'skills.jsonc')) -match [regex]::Escape($skill) }

    if (-not $candidates) {
        throw "No Accio agent registry declares '$skill'. Register it first, or pass -AgentSkillsDir."
    }
    if (@($candidates).Count -gt 1) {
        throw "Multiple agents declare '$skill'; pass -AgentSkillsDir. Candidates:`n$($candidates -join "`n")"
    }
    return @($candidates)[0]
}

$failures = @()

foreach ($skill in $SkillName) {
    try {
        $sourceDir = Join-Path $skillsRoot $skill
        $sourceFile = Join-Path $sourceDir 'SKILL.md'
        if (-not (Test-Path $sourceFile)) {
            throw "Canonical repo skill not found: $sourceFile"
        }

        $targetRoot = if ($AgentSkillsDir) { $AgentSkillsDir } else { Resolve-AgentSkillsDir $skill }
        $targetDir = Join-Path $targetRoot $skill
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
        Copy-Item (Join-Path $sourceDir '*') $targetDir -Recurse -Force

        $checked = 0
        Get-ChildItem $sourceDir -Recurse -File | ForEach-Object {
            $relative = $_.FullName.Substring($sourceDir.Length).TrimStart('\')
            $mirror = Join-Path $targetDir $relative
            if (-not (Test-Path $mirror)) {
                throw "Missing after copy: $mirror"
            }
            $srcHash = (Get-FileHash $_.FullName -Algorithm SHA256).Hash
            $dstHash = (Get-FileHash $mirror -Algorithm SHA256).Hash
            if ($srcHash -ne $dstHash) {
                throw "Hash mismatch for $relative`: $srcHash vs $dstHash"
            }
            $checked++
        }

        Write-Host "Skill '$skill' synced ($checked file(s))."
        Write-Host "  source: $sourceDir"
        Write-Host "  target: $targetFile"
        Write-Host "  sha256: $((Get-FileHash $sourceFile -Algorithm SHA256).Hash)"
    }
    catch {
        $failures += "$skill : $($_.Exception.Message)"
        Write-Warning "Skill '$skill' was not synced: $($_.Exception.Message)"
    }
}

if ($failures.Count -gt 0) {
    Write-Error ("Sync incomplete:`n" + ($failures -join "`n"))
    exit 1
}
