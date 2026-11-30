# APP-PLAN-GET-02 — Antigravity implementation report

- **Date:** 2026-11-30 (Europe/Minsk)
- **Task ID:** `APP-PLAN-GET-02` (Separate saved BrewPlan resource query)
- **Executor:** Antigravity / Gemini
- **Repository / Branch:** `D:\Projects\brewbotappfromscratch`, `feat/application`
- **Baseline Commit:** `609b5650fa578ae1fd79ddcf995f3a0689227e8b`
- **Plan:** [2026-11-30-brew-plan-resource-queries.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/plans/2026-11-30-brew-plan-resource-queries.md)
- **Design Spec:** [2026-10-15-brew-plan-resources-design.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/specs/2026-10-15-brew-plan-resources-design.md)
- **RED Report:** [2026-11-30-brew-plan-resource-queries-red-codex.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/reports/2026-11-30-brew-plan-resource-queries-red-codex.md)

## Implemented changes

1. **[BrewPlanResourcesQueries.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Application/BrewPlans/Queries/BrewPlanResourcesQueries.cs)**
   - Injected `IBrewPlanResourcesRepository` and `IQueryAccessService`.
   - Enforced cancellation (`OperationCanceledException`), trusted actor check (`IQueryAccessService.CheckAccess`), and ordered input validation (`query`, `BrewPlanId`, `RevisionId`) before forwarding `(access.UserId, query, cancellationToken)` to the repository and preserving repository `QueryResult<BrewPlanResources>` errors.
2. **[BrewPlanResourcesReadGuard.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Repositories/BrewPlanResourcesReadGuard.cs)**
   - Added pure static projection guards for selected revision identity (`RevisionId`), equipment snapshot context (`Equipment`), water group context (`WaterGroups`), water addition/ingredient provenance & uniqueness (`WaterAdditions`), and deterministic water group kind ordering (`Mash`, then `Sparge`).
3. **[BrewPlanResourcesRepository.cs](file:///d:/Projects/brewbotappfromscratch/server/src/BrewBotApp.Infrastructure/Repositories/BrewPlanResourcesRepository.cs)**
   - Guarded cancellation, empty `ownerId`, null `query`, empty `BrewPlanId`, and empty `RevisionId` before database access.
   - Executed at most 5 `AsNoTracking()` SQL SELECTs scoped by `(ownerId, planId, revisionId)`:
     1. Root `BrewPlanRow` (respecting `IncludeArchived`) with `CurrentRevisionRow` context validated via `BrewPlanReadGuard.ValidateRoot` (always preserving root vs selected `SourceRecipeVersionId` and ID-based `IsCurrent`/`IsFrozen`).
     2. Explicit non-current `BrewPlanRevisionRow` when `query.RevisionId` differs from `CurrentRevisionId` (identical `NotFound` when missing/foreign/wrong-plan).
     3. Saved `BrewPlanEquipmentRow` snapshots sorted ordinally by `Role` then `LinkId`.
     4. Saved `BrewPlanWaterRow` groups sorted `Mash` -> `Sparge` -> `WaterGroupId`, preserving zero vs `null` and partial `MinPpm`/`MaxPpm` bounds.
     5. Saved `BrewPlanWaterAdditionRow` items left-joined (`FirstOrDefault()`) to `BrewPlanIngredientRow` and `CanonicalIngredient` (reusing `BrewPlanIngredientIdentityMapper.Create`), failing closed with `InvalidData` / `WaterAdditions` on missing/mismatched/duplicate links or `SourceRecipeVersionId` mismatch, and sorting additions per group by `Position`, `IngredientId`, `AdditionId`.
   - Zero joins or queries against live `equipment`, `equipment_power`, `water_profile`, `inventory_item`, `brew_session`, or `brew_plan_step`.
4. **[BrewPlanResourcesReadGuardTests.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.Infrastructure.Tests/BrewPlanResourcesReadGuardTests.cs)**
   - Added 27 pure unit tests covering valid projections, selected revision mismatches, corrupt equipment/water-group contexts, missing/mismatched addition links and source recipe provenance, and duplicate ingredient additions across groups.
5. **Agent tool catalog:** Updated [README.md](file:///d:/Projects/brewbotappfromscratch/docs/agent-tools/README.md) and created [resources.md](file:///d:/Projects/brewbotappfromscratch/docs/agent-tools/plans/resources.md) for future `brew_plan_get_resources` (future tool documentation only; no runtime adapter implemented).

## Frozen test and contract integrity

All 18 frozen paths in `.agent-exchange/mailbox.json` (`frozen_test_and_contract_sha256`) were verified untouched (`Mismatches=0`) after formatting and build, including:

- `server/tests/BrewBotApp.Application.Tests/BrewPlans/BrewPlanResourcesQueriesTests.cs`: `0949e1146ad3b5f7b419f7ccb0062b4c8bf66172485bc80f4a9aeb9e169773a0`
- `server/tests/BrewBotApp.Infrastructure.Tests/BrewPlanResourcesRegistrationTests.cs`: `307cd2757679bef77338ff780e747b592d8c37b9eea39b2665bc8147a81ae8a8`
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewPlanResourcesReadTests.cs`: `ddd72ec1c325b526db306aba0d9b7b39c67e6a48574f6e728655ff3763c44e40`

## Verification commands and results

- **Logical CPUs:** `16`
- **Build / Test concurrency:** `dotnet build` with bare `-m`; all three test projects executed **concurrently** after the build with `--no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` (Release / `net10.0`).
- **Context7 MCP:** Not attached/available in this session; no new EF Core or Npgsql library patterns outside existing `BrewPlanRepository` / `IUnitOfWork` contracts were needed.
- **GET process environment check:** Verified zero pre-existing process or user overrides for `BREWBOT_TEST_READ_*` / `BREWBOT_TEST_GET_*` (`EnvOverrideCheck=Clean`). Set `BREWBOT_TEST_READ_ENV_FILE` and `BREWBOT_TEST_GET_ENV_FILE` exclusively on the `Get.IntegrationTests` child process to `D:\Projects\brewbotappfromscratch\.env.get-tests.local` (file unmodified; credentials redacted/unprinted).

| Step / Command | Exit | Wall Time | Result |
| --- | ---: | ---: | --- |
| `dotnet tool restore` | 0 | 0.412 s | Restored `dotnet-ef` `10.0.12`, `csharpier` `1.3.0` |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 17.135 s | Clean |
| `dotnet csharpier format .` | 0 | 1.211 s | Formatted 498 files |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 0 | 21.565 s | Checked 498 files |
| `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 11.997 s | 0 warnings, 0 errors |
| Concurrent `BrewBotApp.Application.Tests` (`FullyQualifiedName~BrewPlan`) | 0 | 2.881 s | 36 passed, 0 failed, 0 skipped |
| Concurrent `BrewBotApp.Infrastructure.Tests` (filtered) | 0 | 3.530 s | 35 passed, 0 failed, 0 skipped |
| Concurrent `BrewBotApp.Get.IntegrationTests` (`plans.resources\|plans.list\|plans.detail`) | 0 | 15.267 s | 24 passed, 0 failed, 0 skipped |
| Combined concurrent 3-project test wall time | — | 17.979 s | All 3 suites passed concurrently |
| `git diff --check` | 0 | <1 s | Clean |

- **PostgreSQL reader preflight (`get.trx`):** Completed 14-step SELECT-only preflight on the `brew-plan-resources-v1` persistent read store across the three GET test classes in `6885ms`, `6886ms`, and `6886ms` (`DOTNET_WORKER_PROCESSOR_COUNT=16`).

Per-class test breakdown:

| Project / Test Class | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: |
| `BrewBotApp.Application.Tests` / `BrewPlanQueriesTests` | 28 | 0 | 0 |
| `BrewBotApp.Application.Tests` / `BrewPlanResourcesQueriesTests` | 8 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanIngredientIdentityMapperTests` | 4 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanQueriesRegistrationTests` | 3 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanResourcesReadGuardTests` | 27 | 0 | 0 |
| `BrewBotApp.Infrastructure.Tests` / `BrewPlanResourcesRegistrationTests` | 1 | 0 | 0 |
| `BrewBotApp.Get.IntegrationTests` / `BrewPlanDetailReadTests` | 10 | 0 | 0 |
| `BrewBotApp.Get.IntegrationTests` / `BrewPlanListReadTests` | 6 | 0 | 0 |
| `BrewBotApp.Get.IntegrationTests` / `BrewPlanResourcesReadTests` | 8 | 0 | 0 |
| **Total** | **95** | **0** | **0** |

## Targeted integration policy and limitations

- **Selected integration tests:** Only `GetScenario=plans.resources|GetScenario=plans.list|GetScenario=plans.detail` (24 cases, SELECT-only against the verified `brew-plan-resources-v1` persistent read store). No unrelated GET, mutating, PostgreSQL persistence, or round-trip suites were run.
- **Limitations:** `docs/agent-tools/plans/resources.md` documents the future `brew_plan_get_resources` tool card; no AI runtime adapter or API endpoint was added or claimed. Corrupt-data `InvalidData` branches (`Equipment`, `WaterGroups`, `WaterAdditions`) are tested via pure unit tests in `BrewPlanResourcesReadGuardTests` rather than injecting invalid rows into the persistent fixture database.

## Cleanup and completion confirmation

- **Removed:** None required (no temporary synthetic directories were created by these tests).
- **Retained:** `.artifacts/brew-plan-resource-queries-antigravity/d85956b6d9484cf0910ca0a831d211a7/` (`build.log`, `application.log`, `application.trx`, `infrastructure.log`, `infrastructure.trx`, `get.log`, `get.trx`) for independent Codex acceptance; Codex RED evidence directories remain untouched.
- **Cleanup failures:** None.
- **Stop confirmation:** All task builds, test commands, and source/report writes have stopped before publishing `RESULT`.
