# P2-POSTBREW-REPLAY-81 — Antigravity Report

- **Task:** `P2-POSTBREW-REPLAY-81` (`feat/application` @ `bbac450`, reviewed SHA `5b4c98271391`)
- **Outcome:** `completed` | **`tests_final`:** `true` | **`commands_stopped`:** `true`

## Per-ID Verification & Findings (`5b4c98271391` vs `HEAD` `bbac450`)

Only unrelated commit `599a19c` (step cascade preflight) touched `BrewSessionPostBrewWriteRepository.cs` since `5b4c98271391`; all five replay gaps persisted identically in `HEAD` and were independently reproduced as isolated behavioral RED failures before fixing:

- **81.1 (P1, confirmed & fixed):** `BrewSessionPostBrewValidation` and `RecordEquipmentTransferAsync` allow `"Fill"`, but `IsValidTransferReplay` omitted `"Fill"`. Added `"Fill"` and per-kind `EndedEquipmentUse`/`StartedEquipmentUse` checks; verified first-write + replay and independent historical v1 Fill replay, plus `FullTransfer`/`PartialTransfer`/`Release` and unknown-kind rejection.
- **81.2 (P2, confirmed & fixed):** All five post-brew writers have set `opRow.TargetSessionId = session.Id` and `opRow.TargetPlanId = session.BrewPlanId` since initial commit `9978682`, while `InventoryOperationPersistence.LookupExistingOperationAsync` dropped them. Projected nullable `TargetSessionId` and `TargetPlanId` on `ExistingOperation` (no global `ValidateReplayHeader` policy change), rejected missing/mismatched `TargetSessionId` in `TryBeginOperationAsync` across all five paths after `ValidateReplayHeader`, and rejected missing/mismatched `TargetPlanId` vs `result.BrewPlanId` in `IsValidCompleteReplay`/`IsValidCancelReplay`. Key conflict (`Conflict/IdempotencyKey`) and owner isolation preserved.
- **81.3 (P2, confirmed & fixed):** `Release` writer requires `SourceEquipmentUseId`, closes it (`EndedAt`, `EndEventId`, `ConcurrencyVersion >= 2`), and starts none. `IsValidTransferReplay` now enforces ended-use ID, `EndedAt == RecordedEvent.OccurredAt` (UTC microseconds), `EndEventId == EventId`, `ConcurrencyVersion >= 2`, and `StartedEquipmentUse is null`. Repaired demonstrably impossible positive fixture `validTerminalRelease` (`EndedEquipmentUse` was `null`) and synthetic `DomainOperationRow` fixtures missing writer-always-set `TargetSessionId`/`TargetPlanId`.
- **81.4 (P2, confirmed & fixed):** `IsValidPackagingReplay` checked only `AddedEntries.All(e => e.OperationId == operationId)`, permitting empty or substituted lists. Added ordered element-by-element validation against `command.Entries` (`Count > 0`, `ContainerKind`, `FilledCount`, `NominalVolumeMl`, `LineTotalVolumeMl`, `OperationId`) without equating cumulative totals with additions.
- **81.5 (P2, confirmed & fixed):** `IsValidCompleteReplay` and `IsValidCancelReplay` now verify `CompletedAt`/`CancelledAt` and `RecordedEvent.OccurredAt` (non-null) against `TruncateToUtcMicroseconds(command.CompletedAt/CancelledAt ?? committedAt)` without consulting current clock.

## Changed Files

- `server/src/BrewBotApp.Infrastructure/Repositories/InventoryOperationPersistence.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionPostBrewWriteRepository.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionPostBrewWriteRepository.Terminal.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionPostBrewWriteReplayTests.cs`

## Verification Evidence

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `MaxCpuCount=0`, `MaxParallelThreads=0`, `CONCURRENT_WALL=65.5s`.

- **RED (initial, fixture `JsonDocument` disposal issue on 2 first-write+replay tests):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/postbrew81/red -Phase red -SkipStyle -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrew'` -> build exit 0 (45.9s, 0W/0E); focused exit 1 (13.64s, 21 passed / 28 failed / 0 skipped). Cloned `DomainAuditRow.Details` in `PostBrewCapturingUnitOfWork.Add` and re-ran cleanly:
- **RED (clean behavioral, unchanged production):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/postbrew81/red-2 -Phase red -SkipStyle -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrew'` -> build exit 0 (27.17s, 0W/0E); focused exit 1 (9.51s, 23 passed / 26 failed / 0 skipped; all 26 failures are isolated 81.1–81.5 behavioral assertions; TRX: `.artifacts/postbrew81/red-2/trx-focused/focused.trx`).
- **Final gates:** `./scripts/run-task-gates.ps1 -OutDir .artifacts/postbrew81/final -Phase final -Format -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrew'` -> exit 0, `ALL_PASSED=True`, `tests_final_candidate=True` (summary: `.artifacts/postbrew81/final/summary.json`, env: `.artifacts/postbrew81/final/env.txt`).
  - Style & build: `tool-restore` 0 (0.43s), `dotnet-format` 0 (35.61s), `csharpier` 0 (1.75s), `check-style` 0 (43.68s), `diff-check` 0 (0.07s), `build` 0 (37.03s, 0W/0E).
  - `focused` (`BrewSessionPostBrew`): Completed, 49/49 passed, 0 failed, 0 skipped, 9.67s, exit 0 (`.artifacts/postbrew81/final/trx-focused/focused.trx`).
  - `app` (`Application.Tests`): Completed, 1304/1304 passed, 0 failed, 0 skipped, 8.75s, exit 0 (`.artifacts/postbrew81/final/trx-app/app.trx`).
  - `infra` (`Infrastructure.Tests`): Completed, 3277/3277 passed, 0 failed, 0 skipped, 63.27s, exit 0 (`.artifacts/postbrew81/final/trx-infra/infra.trx`).

## Cleanup, Limitations & Stop Confirmation

- Retained `.artifacts/postbrew81/{red,red-2,final}` (logs, exit codes, TRX, `summary.json`, `env.txt`) for Codex review. No staging, commit, push, or DB operations performed; unrelated files preserved.
- `docs/agent-tools/sessions/fermentation-packaging-completion.md` unchanged (no client-facing Application contract change). Live PostgreSQL / integration tests not run per plan and targeted integration policy (no DB read endpoint changed).
- Confirmed: all task writes and commands have stopped prior to publishing `RESULT`.

## Codex acceptance
Reviewed changes, writer invariants, ordered packaging request hash, operation FK restrictions,
final runner exits and TRX counters above; no duplicate runs. The separate v1 Fill example
uses a synthetic result serialized by the v1 helper, not a production database export.
Verified 26 pre-fix assertions failed in red-2. No live integration requested. Raw runner
outputs retained in ignored storage; cleanup was blocked by the command policy.
