# Brew Measurement Queries Implementation Report (`APP-MEASURE-GET-01`)

**Task:** `APP-MEASURE-GET-01`
**Branch / Baseline:** `feat/application` at `9b48ad4739e478932ce2239b2e6e3fa7eec658ee`
**Plan:** [2026-12-02-brew-measurement-queries.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/plans/2026-12-02-brew-measurement-queries.md)
**Executor:** Antigravity (Gemini)

---

## 1. Summary of Implemented Scope

Implemented the owner-scoped Application brew measurement list and detail queries, Infrastructure EF Core/PostgreSQL repository and pure projection assembly seam, DI/fixture registrations, TDD behavioral tests, GET scenario catalog entries, and linked future tool cards:

- **Application Contracts & Queries (`server/src/BrewBotApp.Application/BrewMeasurements/`):**
  - `IBrewMeasurementRepository.cs`, `Queries/IBrewMeasurementQueries.cs`, `Queries/BrewMeasurementQueries.cs`
  - `Models/Queries/BrewMeasurementListQuery.cs`, `Models/Queries/BrewMeasurementDetailsQuery.cs`
  - `Models/Results/BrewMeasurementPage.cs`, `BrewMeasurementSummary.cs`, `BrewMeasurementDetails.cs`, `BrewMeasurementRevision.cs`, `BrewMeasurementCorrection.cs`, `BrewMeasurementSelection.cs`
  - Validation precedence in `BrewMeasurementQueries`: `CancellationToken` -> `IQueryAccessService.CheckAccess` -> `query` -> `BrewSessionId` -> (`MeasurementId` for Detail; `Offset`/`Limit` -> `Kind` -> `Stage` -> `ObservedThrough` for List), with ordinal case-insensitive trim/canonicalization for `Kind` and `Stage` (whitespace treated as `null`) and zero SQL on invalid/unauthenticated/cancelled calls.
- **Infrastructure Repository, Projection & Wiring (`server/src/BrewBotApp.Infrastructure/`):**
  - `Repositories/BrewMeasurementProjection.cs`: pure validation and assembly seam (`BuildPage`, `ValidateDetailRoot`, `BuildDetails`) enforcing owner/session/measurement alignment, broken non-null `CurrentRevisionId` (`InvalidData("CurrentRevisionId")`) before `IsVoid` checks, `NotFound` for unset (`null`) or voided (`IsVoid == true`) current pointers on Detail, `InvalidData("Revisions")` when detail history lacks or mismatches `CurrentRevisionId`, ordinal correction sorting (`CreatedAt`, `FormulaKey`, `FormulaVersion`, `CorrectionId`), ordinal role sorting, and overflow-safe `HasMore`.
  - `Repositories/BrewMeasurementRepository.cs`: `AsNoTracking()` scalar projections using only `brew_session`, `brew_measurement`, `measurement_revision`, `measurement_correction`, and `brew_measurement_selection`.
    - `ListMeasurementsAsync`: 1-SELECT session visibility & session-wide non-null `CurrentRevisionId` integrity gate (allowing unset headers, rejecting broken pointers across filters/offsets), filtered `CountAsync` (returning in 2 SELECTs when empty or `Offset >= TotalRows`), paged 1:1 `brew_measurement` + `measurement_revision` sorted by `ObservedOn DESC`, known `ObservedAt DESC` with nulls last, `MeasurementId ASC`, and 2 batched child queries (`<= 5` SELECTs total).
    - `GetMeasurementAsync`: 1-SELECT scoped root + session visibility + exact `CurrentRevisionId` check (1 SELECT for hidden/unset/void/broken roots), then revisions, batched corrections, and selections (`<= 4` SELECTs total).
  - `DependencyInjection.cs`: added scoped registrations for `IBrewMeasurementQueries`/`BrewMeasurementQueries` and `IBrewMeasurementRepository`/`BrewMeasurementRepository`.
- **Tests & GET Catalog:**
  - `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementQueriesTests.cs` (31 test cases)
  - `server/tests/BrewBotApp.Infrastructure.Tests/BrewMeasurementRegistrationTests.cs` (1 test case)
  - `server/tests/BrewBotApp.Infrastructure.Tests/BrewMeasurementProjectionTests.cs` (30 test cases covering disconnected same-day `DateTimeOffset` offset/null ordering, multi-role selection without row duplication, ordinal correction sorting, broken list/detail pointers before `IsVoid`, unresolved `Revisions`, `BuildPage` overflow-safe `HasMore`, and repository boundary guards)
  - `server/tests/BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs` (registered `IBrewMeasurementRepository`)
  - `server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewMeasurementListReadTests.cs` (6 GET tests for `measurements.list`)
  - `server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewMeasurementDetailReadTests.cs` (5 GET tests for `measurements.detail`)
  - `artifacts/reusable/get-test-scenarios.json` (registered `measurements.list` and `measurements.detail`)
- **Future Agent Tool Cards (`docs/agent-tools/`):**
  - `docs/agent-tools/measurements/list.md` (`brew_measurement_list`)
  - `docs/agent-tools/measurements/detail.md` (`brew_measurement_get`)
  - `docs/agent-tools/README.md` (linked both scenarios)

---

## 2. Changed Files

### Added
- `server/src/BrewBotApp.Application/BrewMeasurements/IBrewMeasurementRepository.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Queries/IBrewMeasurementQueries.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Queries/BrewMeasurementQueries.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Models/Queries/BrewMeasurementListQuery.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Models/Queries/BrewMeasurementDetailsQuery.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewMeasurementPage.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewMeasurementSummary.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewMeasurementDetails.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewMeasurementRevision.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewMeasurementCorrection.cs`
- `server/src/BrewBotApp.Application/BrewMeasurements/Models/Results/BrewMeasurementSelection.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementProjection.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementRepository.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementQueriesTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/BrewMeasurementProjectionTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/BrewMeasurementRegistrationTests.cs`
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewMeasurementListReadTests.cs`
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewMeasurementDetailReadTests.cs`
- `docs/agent-tools/measurements/list.md`
- `docs/agent-tools/measurements/detail.md`
- `docs/superpowers/reports/2026-12-02-brew-measurement-queries-antigravity.md`

### Modified
- `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs`
- `server/tests/BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs`
- `artifacts/reusable/get-test-scenarios.json`
- `docs/agent-tools/README.md`

*(Pre-existing uncommitted/untracked files outside scope were preserved untouched.)*

---

## 3. TDD Evidence (RED -> GREEN)

### RED Phase (Compiling Stubs + Full Test Suites)

| Check | Command | Exit Code | Result & Observed Assertions |
| --- | --- | ---: | --- |
| RED build | `dotnet build server/BrewBotApp.slnx -c Release -m` | 0 | Compiled with 0 warnings, 0 errors in `26.20 s`. |
| RED `Application.Tests` | `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewMeasurementQueriesTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 1 | **Failed: 31, Passed: 0, Skipped: 0, Total: 31** (`269 ms`). Failed expecting `OperationCanceledException`, `AuthenticationRequired`, `InvalidRequest` (`query`, `BrewSessionId`, `MeasurementId`, `Offset`, `Limit`, `Kind`, `Stage`, `ObservedThrough`), and repository forwarding instead of stub `NotFound`. |
| RED `Infrastructure.Tests` | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewMeasurementProjectionTests\|FullyQualifiedName~BrewMeasurementRegistrationTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 1 | **Failed: 27, Passed: 3, Skipped: 0, Total: 30** (`1 s`). Failed expecting `InvalidData("CurrentRevisionId")`, `InvalidData("Revisions")`, `ArgumentException`, and ordered page/detail results instead of stub `NotFound` (`BrewMeasurementRegistrationTests` and 2 unset/void `NotFound` checks passed). |
| RED `Get.IntegrationTests` (runner) | `powershell -NoProfile -NonInteractive -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'measurements.list,measurements.detail' -ReadEnvFile .env.get-tests.local -Configuration Release -NoBuild` | 1 | Aborted on first xUnit `[FAIL]` stderr line due to `$ErrorActionPreference = 'Stop'`; captured full 11-test RED run directly below. |
| RED `Get.IntegrationTests` (full counts) | `$env:BREWBOT_TEST_READ_ENV_FILE = (Resolve-Path .env.get-tests.local).Path; $env:BREWBOT_TEST_GET_ENV_FILE = $env:BREWBOT_TEST_READ_ENV_FILE; dotnet test server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'GetScenario=measurements.list\|GetScenario=measurements.detail' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 1 | **Failed: 11, Passed: 0, Skipped: 0, Total: 11** (`80 ms`). Failed against `brew-measurement-v1` expecting `TotalRows = 6`, `[M3, M2, M4, M5, M1, M6]`, `M1`/`M2` detail assertions, `InvalidRequest` field checks, and `SelectCount == 1` instead of stub `NotFound` / `0` SQL. |

### GREEN Phase (Formatting, Build, Pure Tests, Targeted PostgreSQL GET)

- **Environment / Concurrency:** `.NET SDK 10.0.401`, `16` logical processors (`LOGICAL_PROCESSORS=16`), build `-m`, test runs with `--no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, `Application.Tests` and `Infrastructure.Tests` executed concurrently.

| Check | Command | Exit Code | Result & Timings |
| --- | --- | ---: | --- |
| Tool restore & format | `dotnet tool restore; dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore; dotnet csharpier format server` | 0 | Restored `dotnet-ef 10.0.12` and `csharpier 1.3.0`; formatted `725` server files in `762 ms`. |
| Root style check | `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 1 | `dotnet format style` passed; `dotnet csharpier check .` failed solely on pre-existing unformatted files in standalone `Calculators/` (`888` files checked in `3301 ms`). Zero findings in `server/`. |
| Scoped server style check + build | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore; dotnet csharpier check server; dotnet build server/BrewBotApp.slnx -c Release -m` | 0 | `dotnet format style --verify-no-changes`: exit 0. `dotnet csharpier check server`: `725` files checked in `2329 ms`, exit 0. `dotnet build -c Release -m`: **0 Warning(s), 0 Error(s)** in `21.69 s`. |
| GREEN `Application.Tests` (concurrent) | `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewMeasurementQueriesTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 0 | **Passed: 31, Failed: 0, Skipped: 0, Total: 31** (`68 ms`). |
| GREEN `Infrastructure.Tests` (concurrent) | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewMeasurementProjectionTests\|FullyQualifiedName~BrewMeasurementRegistrationTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 0 | **Passed: 31, Failed: 0, Skipped: 0, Total: 31** (`361 ms`). |
| GREEN PostgreSQL GET (`brew-measurement-v1`) | `powershell -NoProfile -NonInteractive -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'measurements.list,measurements.detail' -ReadEnvFile .env.get-tests.local -Configuration Release -NoBuild` | 0 | Discovery `2.543 s` (exit 0), Test `13.004 s`, Total `15.679 s`, Worker/Logical processors: `16`/`16`, **Tests executed: 11, Passed: 11**. Evidence: `.artifacts/get-verification/bc5771f8306248d6a142bc08ee60d0af`. |
| Diff hygiene | `git diff --check` | 0 | Clean whitespace/EOF check across working tree. |

---

## 4. Targeted Integration Policy, Limitations & Cleanup

- **Targeted GET Selection:** Selected `measurements.list,measurements.detail` against the persistent SELECT-only database (`brew-measurement-v1` via `.env.get-tests.local`). Existing GET scenarios (`sessions.*`, `plans.*`, `equipment.*`, `recipes.*`, `canonical.*`, `inventory.*`, `fixture.profile`) and mutating/round-trip suites were **not selected** under the 2026-10-11 targeted integration policy because no shared schema, fixture, or existing query path was altered.
- **Context7 MCP Disclosure:** Context7 MCP tools were not present in the Gemini IDE session toolset (`run_command`, `read_file`, `write_file`, `edit_file`, etc.). Pinned EF Core (`10.0.12`) and Npgsql (`10.0.3`) behavior was verified against `Directory.Packages.props`, existing repository implementations (`BrewSessionRepository.cs`, `BrewPlanRepository.cs`), and live PostgreSQL execution via `verify-get-queries.ps1`.
- **Pre-existing Root Style Finding:** Root `scripts/check-code-style.ps1` exits 1 due to pre-existing formatting differences in the standalone `Calculators/` folder; all `server/` files pass `dotnet format style --verify-no-changes` and `dotnet csharpier check server`.
- **Cleanup:**
  - Deleted superseded RED failure artifact directory `.artifacts/get-verification/a7046b1f4a78474f9111f921345209e0`.
  - Retained GREEN acceptance evidence directory `.artifacts/get-verification/bc5771f8306248d6a142bc08ee60d0af` (`summary.json`, `tests.log`, `discovery.log`, `get-tests.trx`) for Codex independent acceptance.
- **Stop Confirmation:** All task commands, builds, tests, and file writes have stopped prior to publishing `RESULT`.
