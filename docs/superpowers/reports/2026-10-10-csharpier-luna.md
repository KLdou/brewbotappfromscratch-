# TOOL-FMT-01 CSharpier and C# style enforcement

## Assignment and scope

Implemented the user-authorized CSharpier 1.3.0 setup and formatting in the
`application-inventory` worktree, then incorporated the user’s in-session requirements for braces,
private field naming, and `this.` qualification. Worktree baseline was
`b594420090d81309254bbf08efe1e76cdfce6734` on `feat/application-inventory`; plan amendments were
committed separately by Codex at `e193055ef58ba833625ea5b3fc0b4c6c083204ae`.

Changed the pinned local tool manifest, `.editorconfig`, `Directory.Build.props`, repository
`AGENTS.md`, `docs/development/csharpier.md`, `scripts/check-code-style.ps1`, and the two authorized
verification runners. CSharpier formatted 270 files. Roslyn’s automated fixes added braces and
instance field qualification; its naming fixer reported that IDE1006 does not support Fix All in
Solution. A temporary helper using SDK-bundled Roslyn Workspaces performed 85 semantic private-field
renames across 31 files, including private static and const fields. Public APIs, locals, parameters,
primary-constructor parameters, and domain behavior were not edited.

The task-source/configuration/runner SHA-256 manifest is retained at
`.artifacts/csharpier/source-hashes.json` (257 path/hash entries). It was captured after the final
source/configuration edits and build, before the final test runs. No source changes followed that
build or the successful retry.

## Documentation and formatting commands

Context7 resolved and queried `/belav/csharpier` for the local manifest workflow, format/check
commands, defaults, and generated-file exclusions. Earlier in this task Codex queried the current
NuGet package index and NuGet package page and verified CSharpier 1.3.0 as latest stable on
2026-10-10. The in-session amendment used Context7 `/dotnet/docs` for EditorConfig and analyzer
behavior. The repository pins CSharpier 1.3.0 and retains dotnet-ef 10.0.12.

Commands and results from the worktree root:

| Command | Result |
| --- | --- |
| `dotnet tool restore` | Exit 0; CSharpier 1.3.0 and existing dotnet-ef 10.0.12 restored |
| `dotnet csharpier --version` | Exit 0; `1.3.0` |
| `dotnet csharpier format .` | Exit 0; `Formatted 270 files` |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | Exit 0 after semantic renames; analyzer fixes were limited to the requested diagnostics |
| `dotnet csharpier check .` | Exit 0; `Checked 270 files` |
| `scripts/check-code-style.ps1` | Exit 0; restores tools, checks IDE0011/IDE0009/IDE1006 without mutation, then checks CSharpier |
| `git diff --check` | Exit 0 |

CSharpier syntax validation remained enabled. Its defaults were kept without overrides. `.editorconfig`
sets braces on control-flow bodies, `this.` field qualification, and lower camelCase private field
names without an underscore. `Directory.Build.props` enables `EnforceCodeStyleInBuild`. Both
maintained runners call `scripts/check-code-style.ps1` before their build. The documentation
records `dotnet restore server/BrewBotApp.slnx` as the fresh-clone prerequisite before `--no-restore`
style checks.

## Rule probes

Temporary probes inherited repository configuration and were removed before final gates. Each
negative case was verified by its expected diagnostic and nonzero command result; the corrected
sample passed:

| Rule | Invalid probe result | Corrected probe result |
| --- | --- | --- |
| IDE0011 | Probe build failed with `error IDE0011` (exit 1) | Shared corrected probe build passed (exit 0) |
| IDE0009 | `dotnet format style ... --verify-no-changes` failed with `error IDE0009` | Shared corrected probe style check passed (exit 0) |
| IDE1006 | `dotnet format style ... --verify-no-changes` failed with `error IDE1006` | Shared corrected probe style check passed (exit 0) |

This confirms IDE1006 is enforced by the required command check even though its code fix does not
support solution-wide Fix All. Logs are retained as `.artifacts/csharpier/probe-*.log` and
`.artifacts/csharpier/probe-IDE*-*.log`.

## Final build and test verification

The final checks ran after all source and configuration edits. The single final build command was
`dotnet build server/BrewBotApp.slnx -c Release -m`; it exited 0 in 9.741 seconds with zero warnings
and zero errors. The machine exposed 16 logical processors.

All four Release/net10.0 projects ran concurrently using `--no-build --no-restore`, with
`RunConfiguration.MaxCpuCount=0` and `xUnit.MaxParallelThreads=0`. The first post-build run
completed in 361.743 seconds. Application passed 34/34 and Infrastructure passed 139/139. One test
in each PostgreSQL-heavy project timed out after the configured 300-second shared maintenance-gate
queue budget: PostgreSQL passed 84/85, and RoundTrip passed 9/10. The failing tests were
`InventoryBalanceDatabaseTests.Aggregate_and_application_common_queries_translate_on_postgresql`
and `DictionaryRoundTripTests.Canonical_and_reference_graph_round_trips`; both stack traces ended
at `OwnedDatabaseMaintenanceGate.AcquireCoreAsync`. The run’s independent cleanup exited 0 with
`Findings=[]` and `HasFailures=false`.

I compared `OwnedDatabaseMaintenanceGate.cs` with the worktree baseline. The gate retains the same
exclusive file lock, server identity hash, 300-second queue budget, 100 ms retry interval, and
contention handling; differences are only formatting, required braces, `this.` qualification, and
private field/constant names. No test processes remained after cleanup. With no source or
configuration changes, the full four-project run was repeated concurrently without rebuilding.
The retry completed in 369.136 seconds and all projects passed:

| Project | Result | Exit |
| --- | ---: | ---: |
| Application.Tests | 34/34 passed | 0 |
| Infrastructure.Tests | 139/139 passed | 0 |
| Postgres.IntegrationTests | 85/85 passed | 0 |
| RoundTrip.IntegrationTests | 10/10 passed | 0 |

Retry cleanup exited 0 with `Findings=[]` and `HasFailures=false`. The first-run and retry logs,
TRX results, metadata, and cleanup reports remain separately under `.artifacts/csharpier/` for
independent acceptance. No third run was performed.

## Cleanup and handoff

Removed the temporary Roslyn helper, its build output, the three probe projects, and both temporary
test-runner scripts. Retained verification logs, TRX files, cleanup reports, probe diagnostic logs,
and the SHA-256 source manifest for Codex acceptance. No cleanup failures or owned PostgreSQL
resources remain. No production packages were added, and no commit was created.

All task commands and writes have stopped. The implementer is stopped and ready for independent
review.
