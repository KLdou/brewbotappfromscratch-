# P2-ARCHIVE-FILL-1-6 — Implementer Report (Antigravity / Gemini)

- **Branch / Base:** `feat/application` (`fb32895`)
- **Plan:** `docs/superpowers/plans/2026-12-28-archive-fill.md`
- **Outcome:** `completed` (`tests_final: true`, `commands_stopped: true`)

## Finding Verification & Changes
Confirmed `ExternalReview/brewbot-review-997868254e11.md:66` against both `997868254e11` and `HEAD` (`fb32895`), `docs/agent-tools/equipment/commands.md:167`, and the 7C spec:
- `EquipmentWriteRepository.ArchiveEquipmentAsync` acquired `Idempotency -> OwnerEquipment`, whereas `BrewSessionPostBrewWriteRepository.TransitionStageAsync` (with `FillEquipmentId`) and `RecordEquipmentTransferAsync` (with `TargetEquipmentId`) acquired only `Idempotency -> OwnerSession` with no shared row/advisory lock serializing target active checks against archive occupancy reads.
- **Production fix (`server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionPostBrewWriteRepository.cs`):**
  - Added optional `bool acquireEquipmentLock = false` parameter to `TryBeginOperationAsync` (no unrelated caller changes in `Packaging.cs`/`Terminal.cs`).
  - Acquired `EquipmentWriteLocks.AcquireOwnerEquipmentLockAsync` after the idempotency replay check and stock/plan locks, and **before** `OwnerSession` (matching `BrewMeasurementWriteRepository` global order `Idempotency -> OwnerStock -> OwnerPlan -> OwnerEquipment -> OwnerSession`).
  - Enabled `acquireEquipmentLock` only for new `TransitionStageAsync` with `FillEquipmentId.HasValue` and `RecordEquipmentTransferAsync` with `TargetEquipmentId.HasValue` (`Fill`, `FullTransfer`, `PartialTransfer`).
  - Confirmed `LoadOwnedActiveEquipmentAsync` and `AppendEquipmentWarningsAsync` run after lock acquisition with `AsNoTracking()` inside a clean transaction (`BeginCleanTransactionAsync`).
  - Preserved idempotent replays (only `Idempotency`), non-fill transitions, `Release` of previously archived equipment, packaging, and terminal stock/plan/session order.
- **Spec update (`docs/superpowers/specs/2026-12-14-brew-session-fermentation-packaging-completion-design.md`):** Updated 7C lock order section. (`docs/agent-tools/sessions/fermentation-packaging-completion.md` does not document internal lock order; unchanged.)
- **Tests:**
  - `BrewSessionPostBrewWriteReplayTests.cs`: Extended `SuppressLockInterceptor` to capture actual `pg_advisory_xact_lock` `long` parameters; verified exact runtime keys against `EquipmentWriteLocks` and `BrewSessionWriteLocks` for `Fill`/`FullTransfer`/`PartialTransfer`, `TransitionStageAsync` with/without fill, replays, `Release` of archived equipment, packaging, completion, and archive-first rejection.
  - `EquipmentWriteReplayTests.cs`: Verified `ArchiveEquipmentAsync` acquires `[Idempotency, OwnerEquipment]` matching `EquipmentWriteLocks`, reports open use from fill-first order without closing `EndedAt`, and replays with only `[Idempotency]`.
  - `BrewSessionSlice7CDatabaseTests.cs`: Added two `[Theory]` deterministic two-scope barrier PostgreSQL tests (`CommitBarrierInterceptor` + `EquipmentLockAttemptObserverInterceptor` matching `OwnerEquipment` lock key, bounded 15s waits, `finally` barrier release) covering both `RecordEquipmentTransferAsync("Fill")` and `TransitionStageAsync(FillEquipmentId)` in both orders plus release of archived equipment.

## Verification Evidence
- **Behavioral RED (before production edits):**
  - `.artifacts/archive16/red`: compile error on 5 test record constructor arguments (`red` failed build); fixed test constructors only.
  - `.artifacts/archive16/red-2`: `./scripts/run-task-gates.ps1 -OutDir .artifacts/archive16/red-2 -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrew|FullyQualifiedName~EquipmentWriteReplay'` — build `0W/0E` (`9.03s`), focused `84/86` passed, `2` failed (`RecordEquipmentTransfer_with_target_acquires_owner_equipment_lock_before_owner_session_lock` and `TransitionStage_with_fill_acquires_owner_equipment_lock_before_owner_session_lock_and_non_fill_skips_it` both missing `OwnerEquipment` key `1034883402400155952` before `OwnerSession` `-790033319410429180`).
- **Final offline gates (unchanged final inputs):**
  - Command: `./scripts/run-task-gates.ps1 -OutDir .artifacts/archive16/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrew|FullyQualifiedName~EquipmentWriteReplay'`
  - CPU/concurrency: `cpu_count=16`, `Release`, `max_cpu_count=0`, `max_parallel_threads=0`, `skip_style=true` (style runs at Codex pre-commit only per `a254ea7`).
  - `diff-check`: exit `0` (`0.11s`); `git-status`: exit `0` (`0.06s`); `build`: exit `0`, `0W/0E` (`11.03s`, includes `BrewBotApp.Postgres.IntegrationTests`).
  - `focused`: `86/86` passed (`10.28s`), TRX `.artifacts/archive16/final/trx-focused/focused.trx`.
  - `app`: `1304/1304` passed (`4.49s`), TRX `.artifacts/archive16/final/trx-app/app.trx`.
  - `infra`: `3318/3318` passed (`58.87s`), TRX `.artifacts/archive16/final/trx-infra/infra.trx`.
  - Concurrent wall: `60.93s`; `all_passed=true`; `tests_final_candidate=true`; summary `.artifacts/archive16/final/summary.json`.

## Limitations, Pending Checks & Cleanup
- **Offline vs live DB distinction:** Offline repository tests prove exact advisory lock key parity with `EquipmentWriteLocks`, lock ordering (`Idempotency -> OwnerEquipment -> OwnerSession`), replay/non-fill preservation, and serial outcomes. The new two-scope barrier PostgreSQL tests in `BrewSessionSlice7CDatabaseTests.cs` are **build-verified only** (`0W/0E`); live PostgreSQL execution was not authorized and remains pending.
- Style/formatting checks are deferred to Codex pre-commit per plan (`a254ea7`).
- No staging, commits, pushes, schema changes, or out-of-scope edits. Evidence retained in `.artifacts/archive16/{red,red-2,final}`.
- **Confirmation:** All task writes and verification commands have stopped.
