# P2-PG-RECIPE-WATER — Antigravity Report

- **Task:** `P2-PG-RECIPE-WATER` (MAJOR-17: recipe and water command persistence)
- **Branch:** `feat/application`
- **Outcome:** `completed` (`tests_final: true`, `commands_stopped: true`)

## Files Changed (within allowlist)

- Added `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/RecipeWaterDatabaseTests.cs`
- Added `docs/superpowers/reports/2026-12-29-pg-recipe-water-antigravity.md`

No shared production, test-harness, or draft files were modified. No staging or commits were performed.

## Proof Coverage

All 4 independent tests run against real disposable owned PostgreSQL databases via `OwnedPersistenceFixture`, `CreateCommandTestSession`, real actor context, and `ControlledTimeProvider`, asserting committed state through fresh `BrewBotDbContext` instances after each command boundary:

1. `Recipe_commands_persist_step_hierarchy_immutable_revisions_metadata_and_archive_on_postgresql` — verifies `CreateRecipeAsync` (3-level step hierarchy with child/grandchild preceding parent in input order, ingredient-step links, normalization/precision), `CreateRecipeRevisionAsync` (immutable v1 history vs new v2 head), `UpdateRecipeMetadataAsync` (metadata patch without new revision), and `ArchiveRecipeAsync` (`ArchivedAt` + version bump).
2. `Recipe_commands_enforce_replay_cross_owner_isolation_and_stale_version_conflict_on_postgresql` — verifies idempotent replay (`WasReplayed=true`, same `OperationId`, no duplicate rows), cross-owner isolation (`NotFound`), and stale-version conflict (`Conflict`) across revise/update/archive with persisted state intact.
3. `Water_profile_commands_persist_normalization_patch_semantics_and_archive_on_postgresql` — verifies `CreateProfileAsync` (6-decimal ion normalization, pH/text normalization), `UpdateProfileAsync` (`Set`/`Clear`/`Unchanged` patch semantics preserving unrelated fields), and `ArchiveProfileAsync` (`ArchivedAt` + version bump).
4. `Water_profile_commands_enforce_replay_cross_owner_isolation_and_stale_version_conflict_on_postgresql` — verifies idempotent replay (including equivalent normalized precision), cross-owner isolation (`NotFound`), and stale-version conflict (`Conflict`) with persisted state intact.

## Verification & Evidence (Final Run)

- **Run ID:** `8722d317900644568d6de181e3f2c9d2`
- **Artifact dir:** `.artifacts/p2rw/8722d317900644568d6de181e3f2c9d2/`
- **CPU / Concurrency:** 16 logical processors; `dotnet build server/BrewBotApp.slnx -c Release -m`; `dotnet test` with `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Commands & Results (unchanged final inputs):**
  - `scripts/check-code-style.ps1` → exit `0` (`46679ms`), log: `.artifacts/p2rw/8722d317900644568d6de181e3f2c9d2/code-style.log`
  - `dotnet build server/BrewBotApp.slnx -c Release -m` → exit `0` (`3470ms`), log: `.artifacts/p2rw/8722d317900644568d6de181e3f2c9d2/build.log`
  - `dotnet test server/tests/BrewBotApp.Postgres.IntegrationTests/BrewBotApp.Postgres.IntegrationTests.csproj --filter FullyQualifiedName~RecipeWater --framework net10.0 -c Release --no-build --no-restore --logger trx;LogFileName=postgres-recipe-water.trx --results-directory .artifacts/p2rw/8722d317900644568d6de181e3f2c9d2/results -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` → exit `0` (`14464ms`), TRX: `.artifacts/p2rw/8722d317900644568d6de181e3f2c9d2/results/postgres-recipe-water.trx` (`total=4 executed=4 passed=4 failed=0 error=0 outcome=Completed`)
  - `dotnet server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll cleanup --report .artifacts/p2rw/8722d317900644568d6de181e3f2c9d2/cleanup-report.json` → exit `0` (`161ms`), `HasFailures=false`, `Findings=0`, log: `.artifacts/p2rw/8722d317900644568d6de181e3f2c9d2/cleanup.log`

## Cleanup, Limitations & Stop Confirmation

- Owned disposable PostgreSQL test database for this run (and prior attempt runs `c901f9d66f1a4a80b696ac7abdbe7e0f` and `e995524dfa144054b6f430a54d409d8c`) cleaned up with `HasFailures=false`, `Findings=0`.
- Unselected checks: unfiltered Postgres suite, RoundTrip, GET, Application.Tests, and Infrastructure.Tests were intentionally not run per task scope.
- All task writes and commands have stopped prior to `RESULT` publication.
