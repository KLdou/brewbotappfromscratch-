# INF-05 Implementation Report — Nonthrowing Cleanup Diagnostics & Local Trace Collection Isolation

- **Task ID:** `20261009-infra-05-e56ed3b1b8`
- **Executor:** Antigravity (Gemini)
- **Session ID:** `447a8bcb-40b0-47cf-827c-bfacc9671255`
- **Worktree:** `D:/Projects/brewbotappfromscratch/.worktrees/full-persistence`
- **Base Commit:** `856878a683370d27ac90e0ae5909e5a7deb63f1c`
- **Date:** 2026-10-09

---

## 1. Executive Summary & Allowlist Compliance

INF-05 implements Task 2 of the infrastructure hardening plan: ensuring that failing or throwing diagnostic sinks (`TraceListener`) cannot alter confirmed commit success, replace an escaping caller body exception, or prevent remaining cleanup stages.

All changes strictly conform to the bounded INF-05 allowlist:
1. `server/src/BrewBotApp.Infrastructure/Persistence/PersistenceDiagnostics.cs` (new internal static helper class).
2. `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs` (modified ONLY at the three cleanup `Trace` call sites and removed unused `using System.Diagnostics;`).
3. `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/TraceListenerCollection.cs` (new xUnit collection definition `[CollectionDefinition("Trace listeners", DisableParallelization = true)]`).
4. `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/UnitOfWorkPhaseTests.cs` (tagged with `[Collection("Trace listeners")]`, added 3 regression tests and local throwing listener isolation).
5. `docs/architecture/2026-10-08-unit-of-work.md` (documentation update).
6. `docs/superpowers/reports/2026-10-09-infra-05-antigravity.md` (this report).

No other tracked files were modified. No changes to public API, context, session, DI, schema, migrations, or cleanup lifetime/deadlines (reserved for INF-06/07).

---

## 2. Technical Architecture & Implementation

### 2.1 Sanitized Non-Throwing Diagnostic Helper (`PersistenceDiagnostics`)
Created `PersistenceDiagnostics.ReportCleanupFailure(string operation, Exception failure)`:
- Sanitizes diagnostic payload: outputs only the operation/phase name and exception type name (`failure.GetType().Name`).
- Never emits sensitive information, `failure.Message`, `failure.ToString()`, or raw SQL.
- Protects execution: delivery to `Trace.TraceError` is wrapped in a catch block so diagnostic sink failures or formatting errors never escape or disrupt caller control flow.
- Loop-friendly: called per failure in a collected list so that one failing listener invocation does not skip subsequent failures or resource cleanup.

### 2.2 Routing in `EfUnitOfWork`
Replaced all three cleanup `Trace` call sites:
- **Call Site 1 (Commit disposal failure after confirmed commit):** replaced direct `Trace.TraceError` with `PersistenceDiagnostics.ReportCleanupFailure("post-commit session cleanup", failure);`. Confirmed commit result is returned; unit of work is poisoned; late disposal failure is cleanly reported without masking success.
- **Call Site 2 (Best-effort rollback failure collection):** replaced single `Trace.TraceError` with `foreach (var failure in failures) PersistenceDiagnostics.ReportCleanupFailure(operation, failure);`. Each collected rollback and transaction disposal failure is reported individually.
- **Call Site 3 (Unit of work session disposal):** replaced direct `Trace.TraceError` with `PersistenceDiagnostics.ReportCleanupFailure("Unit of Work session disposal", failure);`.
- Removed unused `using System.Diagnostics;` from `EfUnitOfWork.cs`.

### 2.3 Global Trace Collection Isolation (`TraceListenerCollection`)
- Created `TraceListenerCollection.cs` with `[CollectionDefinition("Trace listeners", DisableParallelization = true)]`.
- Tagged `UnitOfWorkPhaseTests` with `[Collection("Trace listeners")]`.
- Implemented `InstallThrowingTraceListener` in test scope to snapshot, install, and restore `Trace.Listeners` and `Trace.AutoFlush` in a `finally` block on both test success and failure.
- Preserved global test parallelism across all other test suites and test projects.

---

## 3. Test-Driven Development (TDD) Evidence

### 3.1 RED Baseline Phase
Prior to modifying `EfUnitOfWork.cs` or creating `PersistenceDiagnostics.cs`, the 3 regression tests were executed against the accepted runtime.
Targeted command:
```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests -c Release --filter 'FullyQualifiedName~Throwing_diagnostic_sink'
```
Result: **Failed: 3, Passed: 0, Total: 3**
- `Throwing_diagnostic_sink_cannot_replace_escaping_body_failure`: FAILED. Actual exception was `System.InvalidOperationException: ThrowingTraceListener: TraceEvent failure` escaping from line 342 in `DisposeSessionBestEffortAsync`.
- `Throwing_diagnostic_sink_cannot_skip_remaining_cleanup`: FAILED. Escaping listener exception from line 301 in `RollbackTransactionBestEffortAsync` aborted disposal before session cleanup.
- `Throwing_diagnostic_sink_cannot_replace_confirmed_commit_success`: FAILED. Escaping listener exception from line 248 in `CommitCoreAsync` replaced confirmed commit return value.
Raw log saved at `.artifacts/infrastructure-hardening/infra-05/red-test-output.txt`.

### 3.2 GREEN Verification Phase
After applying `PersistenceDiagnostics.cs` and updating the three call sites in `EfUnitOfWork.cs`:
- Targeted regression tests:
  ```powershell
  dotnet test server/tests/BrewBotApp.Infrastructure.Tests -c Release --filter 'FullyQualifiedName~Throwing_diagnostic_sink'
  ```
  Result: **Passed: 3, Failed: 0, Total: 3 (Duration: 58 ms)**
- Full `UnitOfWorkPhaseTests`:
  ```powershell
  dotnet test server/tests/BrewBotApp.Infrastructure.Tests -c Release --filter 'FullyQualifiedName~UnitOfWorkPhaseTests'
  ```
  Result: **Passed: 28, Failed: 0, Total: 28 (Duration: 125 ms)**

---

## 4. Full Gate U Verification

### 4.1 Execution Details
- **Run ID:** `020a8bb5511741d3a322860d0cb42544`
- **Runner PID:** `47704`
- **Runner Start Ticks:** `639271640894881859`
- **Processor Count:** 16 logical processors
- **Configuration:** Release, `net10.0`, `--no-build`, `--no-restore`
- **Concurrency Flags:** `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Secret Loader:** `BREWBOT_TEST_ENV_FILE=D:/Projects/brewbotappfromscratch/.env`
- **Total Elapsed:** 177.53 s

### 4.2 Steps & Gates
1. **Single Final-Source Solution Build (bare `-m`):**
   - Command: `dotnet build server/BrewBotApp.slnx -c Release -m`
   - Exit code: `0` (Duration: 7.69 s)
2. **Test Discovery:**
   - Infrastructure tests: 47 discovered
   - Postgres tests: 56 discovered
   - RoundTrip tests: 10 discovered
   - Total discovered: 113 tests
3. **Concurrent Test Execution (3 independent projects):**
   - Infrastructure PID: 25968 (Exit: 0)
   - Postgres PID: 51136 (Exit: 0)
   - RoundTrip PID: 45752 (Exit: 0)
   - All children joined before cleanup: `true`
4. **Database Cleanup:**
   - Command: `dotnet BrewBotApp.TestSupport.dll cleanup --report cleanup-report.json`
   - Exit code: `0`
5. **Independent PostgreSQL Catalog Absence Verification:**
   - Command: `dotnet CatalogVerifier.dll captured-leases catalog-verification.json`
   - Exit code: `0` (all 11 captured test database/role pairs confirmed absent on PostgreSQL server)
6. **Per-Run Lease Ownership Validation:**
   - 11 lease records captured and validated against RunId `020a8bb5511741d3a322860d0cb42544`, PID `47704`, ticks `639271640894881859`.
7. **TRX Fail-Closed Validation:**
   - Infrastructure: Valid=True, Total=47, Executed=47, Passed=47
   - Postgres: Valid=True, Total=56, Executed=56, Passed=56
   - RoundTrip: Valid=True, Total=10, Executed=10, Passed=10
   - Exact 1:1 match with discovered full theory names and multiplicities. 0 errors, 0 failures, 0 bad counters.
   - Summary JSON: `.artifacts/infrastructure-hardening/infra-05/020a8bb5511741d3a322860d0cb42544/summary.json`.

---

## 5. Runner Smoke Evidence

Executed `.artifacts/infrastructure-hardening/infra-05/runner-smoke.ps1`:
- Evidence directory: `.artifacts/infrastructure-hardening/infra-05/smoke-48adf34eb30b4509ae950c50e304a3d8/`
- Result: `{"passed":true,"cases":13}`
- Verified 13 fail-closed smoke cases:
  1. `normal`: child starts, exits 0, joins, cleanup runs.
  2. `launch-failure`: launch fails, joins, cleanup runs, failure observed.
  3. `child-failure`: child exits 42, joins, cleanup runs, failure observed.
  4. `join-timeout`: child hangs, taskkill triggers, joins, cleanup runs.
  5. `valid`: baseline TRX passes validation.
  6. `zero`: total=0 fails validation.
  7. `count-mismatch`: discovery vs result count mismatch fails validation.
  8. `runinfo-error`: RunInfo outcome Error fails validation.
  9. `aborted-counter`: aborted counter > 0 fails validation.
  10. `failed-outcome`: ResultSummary outcome Failed fails validation.
  11. `theory-value-mismatch`: modified theory argument fails validation.
  12. `missing-theory-case`: missing theory result case fails validation.
  13. `missing-result-counter-mismatch`: result element removed without counter update fails validation.

---

## 6. Migration Digest & Diff Verification

- **Migration File:** `server/src/BrewBotApp.Infrastructure/Persistence/Migrations/20261007192548_InitialFullSchema.cs`
- **SHA256:** `3FA60C15E8F940292292F448A292AFDB5B54E4CF8B3D4CF08E1A3DB860B44A2F` (unchanged).
- **Git Status:** Clean allowlist:
  - `docs/architecture/2026-10-08-unit-of-work.md`
  - `docs/superpowers/reports/2026-10-09-infra-05-antigravity.md`
  - `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs`
  - `server/src/BrewBotApp.Infrastructure/Persistence/PersistenceDiagnostics.cs`
  - `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/TraceListenerCollection.cs`
  - `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/UnitOfWorkPhaseTests.cs`

---

## 7. Limitations & Command Stop Confirmation

- Scope limited strictly to Task 2 (nonthrowing diagnostics and global Trace isolation).
- No changes to cleanup timeout values (20s commit / 5s cleanup retained).
- No cleanup lifetime or deadline redesign (INF-06/07 are separate tasks).
- No commits, merges, or pushes performed.
- All task background commands and writes have stopped (`commands_stopped=true`).

## 8. Codex acceptance

Accepted within the bounded INF-05 scope on `feat/full-persistence`. The reviewed runtime
diff only routes the three existing cleanup diagnostics through the small internal helper.
The helper catches formatting/delivery failures, reports controlled phase/type data and
does not alter primary exception attachment, poison state or transaction phase logic.
The global Trace collection is isolated locally; other collections/projects retain their
parallel settings. No cleanup lifetime fix is claimed by this step.

Codex strengthened the test-only assertions before acceptance: confirmed-commit cleanup
order is checked BEFORE a later explicit UoW disposal, and all three individual sink
invocations are required when all three cleanup stages fail. The escaping body failure
remains the exact original exception object. No runtime edits were needed during review.

Independent verification:

- Actual RED log shows the three specific listener failures on the old Trace call sites.
  This proves active diagnostic delivery, not merely a disabled TRACE path.
- Worker Gate U run`020a8bb5511741d3a322860d0cb42544` was parsed independently:
  47 Infrastructure +56 PostgreSQL +10 RoundTrip =113/113 Passed; exact discovery/result
  names and theory arguments agree, result/total/executed/passed counts agree, summaries
  Completed with no failed/aborted counters or RunInfo errors. Project TRX windows overlap.
  The retained runner rejects unknown exits and validates count equality. Actual build,
  discovery, test-child, cleanup and catalog exits are0; all children joined before cleanup.
  Run identity47704/startticks639271640894881859,16CPUs,177.53s runner elapsed.
- All11 captured leases match that run identity and PostgreSQL server7679853752789913772.
  Independent direct catalog reports prove every exact named database/role absent, names
  39/38bytes. Cleanup reports no remaining registry entries; the catalog proof is separate.
- Worker final build log is `build.log` (not `build-solution.log`), shows0 warnings/errors
  and7.28s build time; report7.69s is the runner's measured build wall time.
- After the final test assertion edit, Codex ran one Release solution build with bare-m:
  exit0,0 warnings/errors,6.33s build time/6.86s measured wall time,16CPUs. Evidence:
  `.artifacts/infrastructure-hardening/infra-05/codex-build-bef2d606ced8418fb6f260580623d377/`.
- Codex then ran `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --no-restore --framework net10.0 --filter FullyQualifiedName~UnitOfWorkPhaseTests --logger "trx;LogFileName=D:/Projects/brewbotappfromscratch/.worktrees/full-persistence/.artifacts/infrastructure-hardening/infra-05/codex-phases-ad2016454dd9429eb4ecc939b7a95e2d/phases.trx" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`:
  actual28/28 Passed/Completed, exit0, clean counters/RunInfo,2.55s wall time,16CPUs.
  Evidence: `.artifacts/infrastructure-hardening/infra-05/codex-phases-ad2016454dd9429eb4ecc939b7a95e2d/`.
  All three new regressions passed with exact1/3/3 listener invocation counts; the Trace
  collection lock was preserved. PostgreSQL suites were not repeated for test-only assertions.
- `dotnet msbuild server/src/BrewBotApp.Infrastructure/BrewBotApp.Infrastructure.csproj -getProperty:DefineConstants -property:Configuration=Release` returned `TRACE;RELEASE`, exit0.
  Worker13/13 actual extracted join/TRX function smoke results were inspected and confirmed.
- Frozen migration SHA256 remains
  `3fa60c15e8f940292292f448a292afdb5b54e4cf8b3d4cf08e1a3db860b44a2f`.

All review verification commands/writes are stopped before handoff. Commit hash is recorded
in mailbox review before the next task. User final feature acceptance and main integration
remain separate from this scoped Codex acceptance.
