# ER-BOIL · Implementer Report (Antigravity)

- **Task ID:** `ER-BOIL`
- **Plan:** `docs/superpowers/plans/2026-12-23-boil-integrity.md`
- **Branch / Base HEAD:** `feat/application` / `406cd18d34bfbcc21fd501c188a20d6b489084af`
- **Host / Concurrency:** `16` logical processors (`[Environment]::ProcessorCount`); `dotnet build -m`; `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Targeted Integration Policy:** No GET read paths or DB schema/migrations were touched; no PostgreSQL integration suites were selected or run (`docs/decisions/2026-10-11-targeted-integration-tests.md`).

---

## 1. Summary of Changes (Allowlist Only)

1. **Reject Stored `Guid.Empty` `CurrentCalculationId` Before Preview/Flush (`BrewSessionBoilStepWriteRepository.cs`):**
   - Added guard in `LoadOwnedSessionForBoilStepChangeAsync` (after owner `NotFound`, status/archive `Conflict`, `PlanRevisionId`, and `ConcurrencyVersion` checks) rejecting `session.CurrentCalculationId == Guid.Empty` with `InvalidData("CurrentCalculationId")` on fresh intent before preview, step lookup, or mutation/flush.
   - Valid `null` and non-empty `CurrentCalculationId` paths and historical replay (which does not read live `BrewSessionRow`) remain unaffected.
2. **Historical Confirmation Time Bounds on Replay (`BrewSessionBoilStepWriteRepository.Replay.cs`):**
   - Added `|| committedUtc >= previewExpiresAtUtc.Value` in `ValidateReplayConfirmationEvidenceAsync`, enforcing `IssuedAtUtc <= ConfirmedAtUtc <= CommittedAt < ExpiresAtUtc` strictly on historical UTC evidence from `DomainOperation` and `DomainAudit` without comparing retry wall clock.
   - Last-microsecond (`ExpiresAtUtc - 1 µs`) commits and delayed retries after expiry continue to replay cleanly; legacy confirmed replays and initial no-confirmation `Set` remain unaffected.
3. **Dangling `BoilStepId` on `Clear` (`BrewSessionBoilStepWriteRepository.cs`):**
   - When `Action == "Clear"` and `stepsById.TryGetValue(command.Command.StepId, out var targetStep)` fails while `session.BoilStepId == command.Command.StepId`, returns `InvalidData("BoilStepId")` instead of `NotFound("StepId")`, without exposing whether the step exists in another session or account.
   - Arbitrary missing/foreign targets on `Clear` and missing/foreign targets on `Set` still return `NotFound("StepId")`; incompatible `Set` (e.g., non-`Timed` step) still returns `Conflict("StepId")`. No global validation reorder was performed.
4. **Transactional Regression Coverage (`BrewSessionBoilStepTestSession.cs`, `BrewSessionBoilStepIntegrityTests.cs`):**
   - Instrumented `BrewSessionBoilStepTestSession` to separate staged vs durable committed state (capturing durable snapshots at `BeginAsync`/`CommitAsync`, restoring durable state on `RollbackAsync`, and supporting `CommitFailure` injection + `CommitAttemptCount` + `OnTableAccess`).
   - Added `BrewSessionBoilStepIntegrityTests.cs` covering defects 1, 2, 4 and transactional rollback/commit regressions (before-commit failure after real Phase 1 flush leaves durable session/selection/calculation/input/operation/event/audit state unchanged; successful control advances durable state; `CommitAsync` exception through real `EfUnitOfWork` throws `CommitOutcomeUnknownException` with no retry and `RollbackCount == 0`).
5. **Tool Catalog (`docs/agent-tools/sessions/boil-step.md`):**
   - Documented `InvalidData("CurrentCalculationId")` precedence, historical UTC replay timing bounds `IssuedAtUtc <= ConfirmedAtUtc <= CommittedAt < ExpiresAtUtc` without retry wall-clock comparison, and `InvalidData("BoilStepId")` vs `NotFound("StepId")` error precedence for dangling `Clear` vs missing/foreign `StepId`.

### Changed Paths
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionBoilStepWriteRepository.cs` (modified)
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionBoilStepWriteRepository.Replay.cs` (modified)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepTestSession.cs` (modified)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepIntegrityTests.cs` (added)
- `docs/agent-tools/sessions/boil-step.md` (modified)
- `docs/superpowers/reports/2026-12-23-boil-integrity-antigravity.md` (added)

---

## 2. TDD RED → GREEN & Gate Results

### Behavioral RED (Before Production Edits)
- Command: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter "FullyQualifiedName~BrewSessionBoilStep" --logger trx --results-directory .artifacts/er-boil-456/red -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- Result: `ER-BOIL RED | outcome=Failed total=32 executed=32 passed=29 failed=3 skipped=0 | elapsed=43.79s | exit=1 | trx=Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_15_20_28_net10.0.trx`
- **Recorded RED causes (defects 1, 2, 4; item 3 coverage-only started green with no fake RED):**
  1. `ChangeBoilStepAsync_rejects_empty_CurrentCalculationId_before_preview_or_flush_...`: `FlushCount` was `1` instead of `0` (Phase 1 flushed before `BrewActualResultWriter` rejected `Guid.Empty`).
  2. `ChangeBoilStepAsync_replay_enforces_historical_confirmation_time_bounds_...`: replay returned `IsSuccess = true` for internally consistent `committed == expiry`.
  3. `ChangeBoilStepAsync_dangling_BoilStepId_on_Clear_...`: `Clear` of stored dangling `BoilStepId` returned `NotFound` instead of `InvalidData`.

### Focused GREEN
- Command: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter "FullyQualifiedName~BrewSessionBoilStep" --logger trx --results-directory .artifacts/er-boil-456/green -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- Result: `ER-BOIL GREEN | outcome=Completed total=32 executed=32 passed=32 failed=0 skipped=0 | elapsed=26.77s | exit=0 | trx=Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_15_22_22_net10.0.trx`

### Formatting, Style, Diff, Final Build & Full Infrastructure Suite

| Gate | Command | Exit | Elapsed | Evidence |
| --- | --- | --- | --- | --- |
| Tool restore | `dotnet tool restore` | `0` | `0.47s` | `.artifacts/er-boil-456/gates/tool-restore.log` |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | `0` | `31.66s` | `.artifacts/er-boil-456/gates/format-style.log` |
| CSharpier | `dotnet csharpier format .` | `0` | `1.37s` | `.artifacts/er-boil-456/gates/csharpier.log` |
| Style check | `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | `0` | `38.94s` | `.artifacts/er-boil-456/gates/style-check.log` |
| Diff check | `git diff --check` | `0` | `0.06s` | `.artifacts/er-boil-456/gates/diff-check.log` |
| Final build | `dotnet build server/BrewBotApp.slnx -c Release -m` | `0` | `26.90s` | `.artifacts/er-boil-456/final/build.log` |
| Full Infra tests | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/er-boil-456/final -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `0` | `158.07s` | `outcome=Completed total=2978 executed=2978 passed=2978 failed=0 skipped=0` (`Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_15_24_25_net10.0.trx`) |

---

## 3. Limitations, Cleanup & Stop Confirmation

- **Limitations:** Transactional regression coverage runs in-process against instrumented `BrewSessionBoilStepTestSession` + real `EfUnitOfWork` (no live PostgreSQL server or mutating DB integration run; no PostgreSQL durability claims made).
- **Cleanup & Retained Evidence:** All `.artifacts/er-boil-456/{red,green,gates,final}` logs and TRX files are retained under ignored `.artifacts/` for Codex acceptance review.
- **Stop Confirmation:** No `git add`, `commit`, `push`, or `merge` was performed. All task commands and writes have stopped before publishing `RESULT`.
