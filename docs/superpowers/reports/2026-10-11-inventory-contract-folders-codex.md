# Codex acceptance: APP-INV-STRUCT-01

Date: 2026-10-11. Root: `D:\Projects\brewbotappfromscratch`. Ordinary feature branch: `feat/application`.
Baseline: `e510ffcc522f868f30cab7110ed2888fa3fc2021`. Executor: Antigravity/Gemini, existing file-mode session `8de39634-c182-4c3c-9a46-e1d5dfe3d8ff`.

## Scope and ownership

The user requested separate subfolders for inventory models, query inputs and results. The [bounded plan](../plans/2026-10-11-inventory-contract-folders.md) maps thirteen records into `Inventory/Models/Filters`, `Models/Queries` and `Models/Results` with matching namespaces. The three handler groups and root repository interface retain their names, locations and behavior.

Gemini claimed READY sequence 11 as RUNNING sequence 12 and published RESULT sequence 13 with `commands_stopped=true`. Codex claimed REVIEWING sequence 14 before inspecting implementation. Full implementation evidence is described in the [implementer report](2026-10-11-inventory-contract-folders-antigravity.md). No replacement executor, agent launcher or linked worktree was used.

## Independent review

- All thirteen moves match the plan; old paths are absent and new namespaces match directories.
- Automated comparison against baseline after removing imports, file-scoped namespace declarations and blank lines found identical bodies in all thirteen relocated records and all nineteen modified existing C# files. Manual diff review confirmed existing namespace declarations are unchanged and consumer changes are imports only.
- Record fields, defaults, generic page shapes, handler methods, authentication, actor ownership, cancellation, repository predicates, SQL, scoped DI and test assertions are preserved. `DependencyInjection.cs` is unchanged.
- Both current inventory tool cards link to the relocated models. Tool names, arguments, routing and result semantics are unchanged; the adapters remain future work. Thirty-four relative file links across the catalog, cards, inventory README and plan resolve. The README's synchronization anchor matches the catalog heading.
- The inventory README records the folder tree and organization rule for future contracts. No compatibility types, wrappers or global usings were introduced.
- Existing unrelated AGENTS.md edits, infrastructure review and canonical search drafts are preserved and excluded from the task commit. Historical reports and requirements are unchanged.

No acceptance findings remain. No new behavioral tests were necessary for this namespace-only refactor.

## Fresh Codex verification

All commands ran from the primary root after Gemini stopped. Exit codes were 0:

```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
powershell -NoProfile -ExecutionPolicy Bypass -File artifacts/reusable/verify-inventory-queries.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env
git diff --check
```

CSharpier processed 282 files. The maintained runner completed code-style checks and one Release solution build with bare `-m` (0 warnings, 0 errors), followed by three concurrent net10.0 test projects with `--no-build --no-restore`, `RunConfiguration.MaxCpuCount=0` and `xUnit.MaxParallelThreads=0`. Actual host and test worker logical processor counts were both 16. Runner elapsed time was 74.366 seconds; final build elapsed time was 3.29 seconds.

| Project | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: |
| Application | 116 | 0 | 0 |
| Infrastructure | 156 | 0 | 0 |
| PostgreSQL integration | 6 | 0 | 0 |
| Total | 278 | 0 | 0 |

Codex parsed actual TRX counters for both executor run `bf4d5a5f5d3741948dae5cc5119030e7` and independent run `3e0f1a1631e14567ac91616354a3c1fe`; both match the table. Real PostgreSQL integration was exercised without an in-memory substitute. Both owned-resource cleanup reports contain `Findings: []` and `HasFailures: false`; independent cleanup exit was 0. No credentials or connection strings were included in evidence output or this report.

## Cleanup and disposition

Owned database cleanup passed in both runs. Task raw evidence directories were retained until independent review, TRX parsing and durable reporting completed; final filesystem cleanup is recorded below. Previous tasks' retained evidence and migration recovery archives are outside this task's cleanup scope.

Automatic execution review rejected the exact PowerShell filesystem cleanup command before it ran, reporting `blocked by policy`. The command targeted only the two task run directories after absolute-path, reparse-point and cleanup-report checks. No alternative deletion route was attempted. Both ignored `.artifacts/application-inventory/bf4d5a5f5d3741948dae5cc5119030e7/` and `.artifacts/application-inventory/3e0f1a1631e14567ac91616354a3c1fe/` remain as retained raw logs/TRX; this is a filesystem cleanup limitation, not an unresolved database resource. The user was informed separately.

Codex accepts the folder refactor. The focused commit hash is recorded in the ignored acceptance ledger and mailbox before any next assignment. No main merge, remote change, publication or runtime tool registration is included. Final user acceptance of the broader Application feature remains pending.
