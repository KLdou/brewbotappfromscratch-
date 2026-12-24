# Report: `P2-USAGE-RECORD-IMPACT` (Antigravity / Gemini)

## Metadata

- **Task ID:** `P2-USAGE-RECORD-IMPACT` (round `0`)
- **Base commit / branch:** `4f05b70e47c87a887b17dece018d1609e7893dcd` on `feat/application`
- **Session ID:** `a9529df5-9dba-4400-ba0a-c3a8398527b3`
- **Mailbox sequence claimed:** `READY #537` -> `RUNNING #538` -> `RESULT #539`
- **Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-23-usage-record-impact.md`
- **Author:** Gemini (Antigravity), resumed on `2026-12-24` to audit pre-resume work, clean empty temp directories, write this report, and publish `RESULT`
- **Date:** `2026-12-23` (resumed/reported `2026-12-24`)
- **Logical CPUs:** `16` (`[Environment]::ProcessorCount`)

## Scope and Changed Files

All task edits stay strictly inside the plan allowlist. No changes were made to correction or association behavior, GET endpoints, database schema, runtime adapters, measurements, calculations, or Git commits.

### New files (7)

- `server/src/BrewBotApp.Application/BrewSessions/BrewSessionUsageConfirmation.cs` (13 lines)
- `server/src/BrewBotApp.Application/BrewSessions/IBrewSessionUsageConfirmationContext.cs` (5 lines)
- `server/src/BrewBotApp.Application/BrewSessions/UnavailableBrewSessionUsageConfirmationContext.cs` (6 lines)
- `server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewUsageReservationPreview.cs` (48 lines)
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Confirmation.cs` (201 lines)
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Preview.cs` (156 lines)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageRecordImpactTests.cs` (720 lines, 3 `[Fact]` tests, 113 assertions)

### Modified files (12 — `1012 insertions(+), 78 deletions(-)`)

- `docs/agent-tools/sessions/usage-and-analysis.md` (+26/-?) — documented RECORD contract, new optional fields, separate consent flags, preview/clarification results, v1/v2/v3 idempotency hashes, proof rules, 100g examples (30g / 70g), and explicit slice boundary (no runtime adapter; correction/association unchanged)
- `server/src/BrewBotApp.Application/BrewSessions/Commands/BrewSessionUsageCommands.cs` — validates optional `ExplicitAffectedPlanChoices` (null entries, `Enum.IsDefined`, non-empty UUIDs, unit validation, duplicates keyed by `(Scope, TargetId, Unit, BrewPlanId)`, mixed legacy `TargetAffectedPlanId` + non-empty `ExplicitAffectedPlanChoices`), defensive read-only copy (`Array.AsReadOnly`), `ConfirmedPreviewHash` (lower-hex 64 via `BrewSessionBoilStepValidation.IsLowerHex64`, rejecting whitespace/NUL), and threads options into hash + `PreparedRecordBrewIngredientUsage`
- `server/src/BrewBotApp.Application/BrewSessions/Commands/BrewSessionUsageRecordRequestHash.cs` — keeps `v1` (default) and `v2` (`outsidePlan = true` without new options); adds `v3` when `confirmSiblingReservationImpact = true` or `explicitAffectedPlanChoices` is non-empty (excluding `confirmedPreviewHash` from identity); adds `ComputeImpactPreviewIntentHash` (neutralizing consent flags while retaining `TargetAffectedPlanId` and `ExplicitAffectedPlanChoices`) and `ComputeImpactPreviewHash`
- `server/src/BrewBotApp.Application/BrewSessions/Models/Commands/RecordBrewIngredientUsageCommand.cs` — optional `ConfirmSiblingReservationImpact`, `ExplicitAffectedPlanChoices`, `ConfirmedPreviewHash`
- `server/src/BrewBotApp.Application/BrewSessions/Models/Commands/PreparedRecordBrewIngredientUsage.cs` — matching optional fields
- `server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewIngredientUsageOperationResult.cs` — optional `RequiresSiblingConfirmation`, `ReservationImpactPreview`, `TargetPlanClarification`
- `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs` — registers scoped default `UnavailableBrewSessionUsageConfirmationContext` for `IBrewSessionUsageConfirmationContext` via `TryAddScoped` in both registration methods
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.cs` — replaces Record's old impact calculation/application with `BuildUsageProjectionAsync` and `ApplyProjectedReservationEffectsAsync`; keeps replay check, ambiguous-line-first gate, terminal gate, physical shortage gate, stale root checks (`VerifySessionNotStaleAsync`, `VerifyPackageNotStaleAsync`), legacy single `TargetAffectedPlanId` resolution/validation, clarification return without hash/changes, separate cross-plan & sibling flags + preview hash gate, trusted confirmation verification, refreshed preview on changed facts, `Conflict` when submitted hash has no cuts or on `AssumedAvailable`, evidence storage on `DomainOperation`, and post-flush expiry recheck before commit
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Helpers.cs` — `confirmationExpiresAtUtc` post-save/pre-commit recheck in `CommitTwoPhaseUsageRevisionAsync` (disposes transaction and returns `Conflict("ConfirmedPreviewHash")` if `commitNow >= expiresAt`); optional preview/clarification parameters on `CreateGateResult`; `VerifySessionNotStaleAsync` and `VerifyPackageNotStaleAsync`
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionUsageCommandsTests.cs` — added `Record_validates_scoped_choices_preview_hash_defensive_copy_and_v3_hashes` (+205 lines)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsagePlanLineTests.cs` — retained explicit contradictory active-own-reservation case on terminal session asserting `InvalidData` and zero writes; switched terminal success fixture to `Released` history (+51 lines)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageWriteReplayTests.cs` — updated cross-plan test to pass trusted `IBrewSessionUsageConfirmationContext` and `ConfirmedPreviewHash` (+33 lines)

### Deliverable report

- `docs/superpowers/reports/2026-12-23-usage-record-impact-antigravity.md` (this file)

## Resume Audit Summary (`2026-12-24`)

Before writing this report, the resumed session verified:

- `.agent-exchange/mailbox.json` is `RUNNING #538` for `P2-USAGE-RECORD-IMPACT`, `session_id = a9529df5-9dba-4400-ba0a-c3a8398527b3`, `worktree = D:\Projects\brewbotappfromscratch`.
- No `.agent-exchange/STOP` and no `.agent-exchange/writer.lock` exist.
- All 19 changed/new task files have `LastWriteTime <= 2026-12-23 20:05:29`, strictly **before** the final gate runs (`2026-12-23 20:05:38` – `20:09:43`). No source or test files were modified after the final green build and tests, so builds and tests were **not** redundantly re-run.
- `BrewSessionUsageWriteRepository.cs` calls only `BuildUsageProjectionAsync` and `ApplyProjectedReservationEffectsAsync` (the legacy `ComputeDeductionImpactPlanAsync` / `ApplyReservationImpactPlanAsync` remain strictly in `Corrections.cs` and `Helpers.cs`, out of scope for this slice).
- `git diff --check` exited `0` during the resume audit.

## Verification Gates and Evidence

All gate outputs were captured under `.artifacts/usage-537/gates/` from the pre-resume session (`2026-12-23`, 16 logical CPUs).

| Step | Command / Evidence | Result / Time |
| --- | --- | --- |
| Tool restore | `dotnet tool restore` (`.artifacts/usage-537/gates/01-tool-restore.log`, `20:05:38`) | Restored `dotnet-ef 10.0.12`, `csharpier 1.3.0` (log confirms success) |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` (`02-format-style.log`, `20:05:38`) | 0 bytes (no diagnostics reported) |
| CSharpier format | `dotnet csharpier format .` (`03-csharpier.log`, `20:06:10`) | `Formatted 1647 files in 1025ms.` |
| Style check | `./scripts/check-code-style.ps1` (`04-check-style.log`, `20:06:49`) | `Checked 1647 files in 6490ms.` |
| Diff check | `git diff --check` (`05-diff-check.log`, `20:06:49`; re-verified `2026-12-24`) | 0 bytes, exit `0` |
| Build | `dotnet build server/BrewBotApp.slnx -c Release -m` (`06-build.log`, `20:06:55`) | `Build succeeded. 0 Warning(s) 0 Error(s)` (`5.59s`) |
| App tests | `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/usage-537/gates/trx-app-20261223-170538 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `Completed`: 1220 passed, 0 failed, 0 skipped, `573 ms` (`20:06:58.839`–`20:07:00.850`), log: `07-app-tests.log` |
| Infra tests | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/usage-537/gates/trx-infra-20261223-170538 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `Completed`: 3041 passed, 0 failed, 0 skipped, `2 m 41 s` (`20:06:59.244`–`20:09:42.976`), log: `08-infra-tests.log` |

One-line test batch summaries (final run `20261223-170538`):

- `BrewBotApp.Application.Tests`: PASS — 1220 passed / 0 failed / 0 skipped, 573 ms, exit=? (log/TRX show `Passed!` / `outcome=Completed`; shell exit code was not saved separately in log files)
- `BrewBotApp.Infrastructure.Tests`: PASS — 3041 passed / 0 failed / 0 skipped, 2m 41s, exit=? (log/TRX show `Passed!` / `outcome=Completed`; shell exit code was not saved separately in log files)

Parallelism: both test assemblies ran concurrently (`app` `20:06:58.839`–`20:07:00.850`, `infra` `20:06:59.244`–`20:09:42.976`) with `RunConfiguration.MaxCpuCount=0` and `xUnit.MaxParallelThreads=0` on 16 logical CPUs.

## RED / Intermediate Failure Evidence

- No separate pre-implementation RED log file was retained under `.artifacts/usage-537/` from the pre-resume session; this resumed session does not fabricate one.
- Retained intermediate failure TRX `.artifacts/usage-537/gates/trx-infra-20261223-170128/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_20_02_53_net10.0.trx` shows:
  - `BrewBotApp.Infrastructure.Tests` (prior run `170128`): FAIL — 3040 passed / 1 failed / 0 skipped
  - `Record_impact_handles_ties_unknown_dates_ordered_choices_legacy_target_and_two_lines_same_plan`: `clarRes failed: CommandError { Kind = InvalidRequest, Field = OutsidePlan }`
- `BrewSessionUsageRecordImpactTests.cs` was subsequently updated at `2026-12-23 20:05:29` (passing `PlanIngredientId = null, OutsidePlan = true`), followed by the clean build and passing `170538` runs above.

## Cleanup and Retained Evidence

- **Cleaned up (`2026-12-24`):** removed 6 empty leftover directories under `.artifacts/usage-537/gates/`:
  - `trx-app-20261223-165603`, `trx-app-20261223-165757`, `trx-app-20261223-165949`
  - `trx-infra-20261223-165603`, `trx-infra-20261223-165757`, `trx-infra-20261223-165949`
- **Retained for Codex acceptance:**
  - `.artifacts/usage-537/gates/01-tool-restore.log` .. `08-infra-tests.log`
  - `.artifacts/usage-537/gates/trx-app-20261223-170538/` and `trx-infra-20261223-170538/` (final green TRX evidence)
  - `.artifacts/usage-537/gates/trx-app-20261223-170128/` and `trx-infra-20261223-170128/` (intermediate failure evidence)
- **Cleanup failures:** none.

## Limitations and Remaining Work

- **Scope boundary:** `brew_session_correct_usage` and `brew_session_associate_transaction` still use the legacy impact calculation/application (`ComputeDeductionImpactPlanAsync` / `ApplyReservationImpactPlanAsync`) and remain for subsequent tasks.
- **No runtime adapter / API:** no MCP/HTTP adapter exists yet; `docs/agent-tools/sessions/usage-and-analysis.md` documents the contract only.
- **No database/integration runs:** per the plan and targeted integration policy, no affected GET, schema, PostgreSQL, or round-trip integration suites were run. In-memory/unit test results do not verify PostgreSQL locking or provider SQL translation.
- **Shell exit codes in pre-resume logs:** the pre-resume logs under `.artifacts/usage-537/gates/` did not append numeric `$LASTEXITCODE` lines; TRX `outcome=Completed` and `Passed!` / `Build succeeded` / `Checked 1647 files` / `0 bytes` diff-check are recorded directly from the files.
- **Pre-implementation RED logs:** no standalone pre-implementation RED logs exist under `.artifacts/usage-537/`. Codex should verify tests and diff independently during acceptance.
- **No commit performed** by Gemini; no next task started.

## Stop Confirmation

All task commands and file writes for `P2-USAGE-RECORD-IMPACT` are stopped before publishing `RESULT #539`. No background commands or watchers were left running. Per user instruction not to start the next task, scripted wait / auto-claim was not started.
