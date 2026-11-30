# APP-PLAN-GET-02 — independent acceptance

2026-11-30 Europe/Minsk. Primary checkout `D:\Projects\brewbotappfromscratch`, branch
`feat/application`, baseline `609b5650fa578ae1fd79ddcf995f3a0689227e8b`.
[Plan](../plans/2026-11-30-brew-plan-resource-queries.md) · [Antigravity report](2026-11-30-brew-plan-resource-queries-antigravity.md) · [Initial RED](2026-11-30-brew-plan-resource-queries-red-codex.md)

Codex reviewed the source after the stopped Antigravity result and verified all 18 frozen paths.
The new scoped service checks cancellation, the trusted actor and the three request fields
before delegating. The repository scopes every read and linked ingredient by the trusted owner
and relevant plan/revision keys, validates current and frozen pointers before serving a prior
revision, and preserves separate root and selected recipe provenance. The projections use saved
equipment, water and treatment ingredient data and preserve nullable values, partial bounds,
known zero values and exact identifier ordering. The new GET tests verify at most five SELECTs,
zero mutation, no tracking and no joins to current resource tables. Existing list/detail query
contracts are unchanged and their 16 cases passed on the same PostgreSQL fixture.

A separate GPT-6.2 Sol review verified the architecture and read boundaries. A prior reviewer
session had reached its usage limit, so it provided no review for this task. Codex corrected a
small predicate in `BrewPlanResourcesReadGuard` after confirming that PostgreSQL `btrim(text)`
trims spaces by default. The original .NET whitespace predicate rejected valid saved values
containing only tabs or a mixture of tabs and spaces. Context7 was unavailable. The official
PostgreSQL 18 reference was used for this database function.
[PostgreSQL string functions](https://www.postgresql.org/docs/18/functions-string.html)

Two pure regression cases were added to the executor's guard suite. The targeted infrastructure
project build (`dotnet build server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj
-c Release --no-restore -m`) exited 0 in 8.155 s. Running only
`FullyQualifiedName~Equipment_guard_accepts_saved_text_with_non_space_whitespace` with the final
test command shape below exited 1 in 5.829 s with both expected failures. After matching the
guard to the schema, both cases passed in the full final gate. No frozen file changed. Review
noted overlapping SQL and in-memory ordering, with the latter enforcing the specified ordinal
sort. No consequential issue remained after the correction.

## Final verification

16 logical processors. Release/net10.0. Bare `-m` for the solution build. All three test runs
started concurrently against the same build with VSTest and xUnit max concurrency set to `0`.

| Command or selection | Exit | Wall time | Result |
| --- | ---: | ---: | --- |
| `dotnet tool restore` | 0 | 0.393 s | Pinned tools restored |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 20.948 s | Passed |
| `dotnet csharpier format .` | 0 | 1.266 s | Passed |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 0 | 22.594 s | Style and CSharpier verification passed |
| `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 10.877 s | Zero warnings and errors |
| Application `FullyQualifiedName~BrewPlan` | 0 | 4.729 s | 36 passed |
| Infrastructure guard, mapper and registration | 0 | 4.009 s | 37 passed |
| PostgreSQL GET `plans.resources`, `plans.list`, `plans.detail` | 0 | 18.348 s | 24 passed |

The test commands used `dotnet test <project.csproj> -c Release -f net10.0 --no-build
--no-restore --filter <filter> --logger 'trx;LogFileName=<name>' --results-directory
.artifacts/brew-plan-resource-queries-final -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

| Project | Filter | Result file |
| --- | --- | --- |
| `BrewBotApp.Application.Tests` | `FullyQualifiedName~BrewPlan` | `application.trx` |
| `BrewBotApp.Infrastructure.Tests` | `FullyQualifiedName~BrewPlanResourcesRegistrationTests\|FullyQualifiedName~BrewPlanResourcesReadGuardTests\|FullyQualifiedName~BrewPlanQueriesRegistrationTests\|FullyQualifiedName~BrewPlanIngredientIdentityMapperTests` | `infrastructure.trx` |
| `BrewBotApp.Get.IntegrationTests` | `GetScenario=plans.resources\|GetScenario=plans.list\|GetScenario=plans.detail` | `get.trx` |

TRX confirms **97 passed, zero failed or skipped**. All 24 GET methods matched the named catalogue
including the eight new resource cases. Their fixtures validated the persistent PostgreSQL
`brew-plan-resources-v1` store with the three 14-step SELECT-only preflights in 7511–7512 ms.
The GET process used the two explicit reader file selectors without conflicting overrides.
Selected GET coverage matches the new plan query and coexistence of the existing plan services.
There were no maintenance commands, admin connections or mutating/round-trip integration runs.

## Scope, cleanup and checkpoint

The future `brew_plan_get_resources` tool is documented in the catalogue. The deliverable is an
Application query. [Tool card](../../agent-tools/plans/resources.md)

Codex verified the exact ownership of all evidence and removed 44 step-owned files and the six
empty directories. Cleanup had zero failures. The existing read store, shared build outputs,
older retained evidence and unrelated local changes were preserved. All commands and source
writes finished. `git diff --check` passed. The acceptance commit hash is recorded in the mailbox.
