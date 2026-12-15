# AGENTS.md — Danphe EMR (HIMS)

Repository-level instructions for coding agents working in this checkout. Human setup notes
live in [LOCAL_DEV_SETUP.md](LOCAL_DEV_SETUP.md); product overview in [README.md](README.md).

## Read the project skill first

Before changing C#, Razor, SQL or Angular code, read:

```
.agents/skills/danphe-emr-dotnet-stack/SKILL.md
```

It holds the verified stack facts, hard version constraints, EF6/SQL Server rules, ASP.NET Core
2.x MVC conventions, Angular 7 rules and the build/verify gates for this repository.

That file is the canonical copy and is versioned with the repo. Accio does not scan a repository
for skills — it only loads agent-level, account-level and built-in skills, and its loader rejects
symlinks/junctions inside an agent's skills directory. After editing the skill, publish it to the
local agent with:

```powershell
pwsh -File tools\sync-agent-skill.ps1
```

The script finds the agent whose registry declares the skill, copies the repo copy over the
agent-level one and verifies the SHA256. Other tools that read `AGENTS.md`/`.agents/skills/`
conventions can consume the repo copy directly.

## Stack in one paragraph

ASP.NET Core MVC 2.x hosted on **.NET Framework 4.6.1** (C# 7.3), data access through
**EF 6.2.0** code-first `DbContext`s (`Code/Components/DanpheEMR.DalLayer`), **SQL Server**
databases built from scripts under `Database/`, and an **Angular 7.1** SPA (TypeScript 3.1.6,
RxJS 6.4) served from `Code/Websites/DanpheEMR/wwwroot/DanpheApp`. Solution file:
`Code/Solutions/DanpheEMR.sln`.

## Non-negotiables

- Do not introduce C# 8+ syntax (records, file-scoped namespaces, nullable reference types,
  switch expressions, `using var`) — the toolchain targets C# 7.3 on net461.
- Use EF6 (`System.Data.Entity`), not EF Core. One DbContext per module domain; explicit
  `Include(...)`; `.AsNoTracking()` for reads; parameterized SQL only.
- Controller actions need the policy attribute `[AuthorizationFilter("<policy>")]`; keep the
  `DanpheHTTPResponse<T>` response envelope.
- Stay on Angular 7 idioms: NgModule declarations, RxJS 6 pipeable operators, no signals,
  no standalone components, no `@if`/`@for` template control flow.
- Treat `bin/`, `obj/`, `packages/`, `node_modules/`, `dist/`, `Logs/` as generated output: never
  edit them, and never scan them recursively.

## Verify

```powershell
msbuild "Code\Solutions\DanpheEMR.sln" /t:Build /p:Configuration=Debug /v:m   # needs VS/MSBuild
cd "Code\Websites\DanpheEMR\wwwroot\DanpheApp"; npm run build                  # Angular
npx tslint -c "tslint.json" "<changed-file>.ts"                                # per-file only
```

State plainly when a gate cannot run on this machine; never report an unverified build as passing.

## Layout

| Path | Contents |
|---|---|
| `Code/Websites/DanpheEMR` | Web app: Controllers, Services, Views (Razor), wwwroot (Angular SPA) |
| `Code/Components/*` | `DanpheEMR.ServerModel`, `DanpheEMR.DalLayer`, `DanpheEMR.Security`, `DanpheEMR.Core`, `DanpheEMR.Sync`, `DanpheEMR.Jobs`, `DanpheEMR.AccTransfer` |
| `Database/` | SQL Server build/upgrade scripts (`Admin-Db`, `EMR-Db`) |
| `Docs/`, `Flow_diagrams/`, `Print/` | Documentation, flows, printable forms |
| `.agents/skills/danphe-emr-dotnet-stack/` | Canonical project skill (see above) |
| `tools/sync-agent-skill.ps1` | Publishes the project skill to the local Accio agent |
