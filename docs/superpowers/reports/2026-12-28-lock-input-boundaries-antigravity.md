# P2-LOCK-BOUNDARIES-63 — Implementer Report (Antigravity)

- **Branch / Base:** `feat/application` at `54c1757` (no live DB, settings, migrations, staging, commits, or P3)
- **Plan:** `docs/superpowers/plans/2026-12-28-lock-input-boundaries.md`
- **CPU / Concurrency:** `16` logical CPUs; `run-task-gates.ps1` (`-m`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, concurrent `Application.Tests` + `Infrastructure.Tests`)
- **Final status:** `outcome=completed`, `tests_final=true`, `commands_stopped=true`

## Independent Audit & Verdicts

### 1. `6.3 SEC-03` (`ExternalReview/brewbotapp_feat_application.md:57`) — Partially confirmed; targeted validation fix applied

- **Shared idempotency key namespace (disproved as a bug; preserved intentionally):**
  - `uq_domain_operation_idempotency` enforces uniqueness on `(user_id, idempotency_key)` across all domains, so sharing `brewbot:inv-receipt:v1:{ownerId:N}:{idempotencyKey}` across write repositories is required to serialize cross-domain collisions on the same key. Preserved valid keys byte-for-byte (no trimming or prefix change) and documented why at `InventoryWriteLocks.cs`.
- **Missing fail-fast input validation (confirmed & fixed):**
  - Unlike the other 6 `*WriteLocks` helpers, `InventoryWriteLocks` previously lacked `ArgumentNullException.ThrowIfNull(dbContext)`, `ownerId == Guid.Empty`, and `ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey)` before hashing.
  - Added fail-fast validation in `InventoryWriteLocks.cs` (`AcquireIdempotencyLockAsync`, `AcquireOwnerStockLockAsync`, `ComputeIdempotencyLockKey`, `ComputeOwnerStockLockKey`) before hashing and before `AdvisoryTransactionLock.AcquireAsync`.
  - Extended `AdvisoryTransactionLockTests.cs`: included `InventoryIdempotency` and `InventoryStock` in `Owner_validated_locks_keep_empty_owner_validation_even_without_transaction` (`MemberData(nameof(AllAcquisitionMethods))`), added `Inventory_idempotency_lock_rejects_null_empty_or_whitespace_key_before_connection_open_or_sql` (`null`, `""`, `"   "`, `"\t\r\n"`), and added `Inventory_write_locks_valid_inputs_preserve_exact_lock_key_and_continue_to_transaction_guard`.
- **Cross-domain lock ordering audit (no concrete reverse path found):**
  - Audited every `WriteLocks.Acquire*` call across all 17 write repository files. Every multi-lock chain follows a strict acyclic partial order:
    - `AccountWriteRepository.cs:235,241,296`, `MeasurementDeviceWriteRepository.cs:337,397,404`: `Idempotency -> Account -> Equipment`
    - `BrewMeasurementWriteRepository.cs:396,458,467,474`: `Idempotency -> Account -> Equipment -> BrewSession`
    - `BrewPlanLifecycleWriteRepository.cs:253,309,314`, `982,1037,1042`: `Idempotency -> Stock -> Plan`
    - `BrewSessionUsageWriteRepository.Helpers.cs:60,107,116,123`: `Idempotency -> Stock -> Plan -> BrewSession`
    - `BrewSessionPostBrewWriteRepository.cs:1326,1400,1409,1418,1427`: `Idempotency -> Stock -> Plan -> Equipment -> BrewSession`
    - `BrewSessionWriteRepository.cs:96,194,199`: `Idempotency -> Plan -> BrewSession`
    - All other write paths take `Idempotency` followed by a single domain lock. No reverse path exists; no speculative lock redesign performed.

### 2. `6.15 PLAN-04` (`ExternalReview/brewbotapp_feat_application.md:182`) — Audit only; no reachable UoW gate/poison bypass

- **Actual direct SQL footprint:** `AdvisoryTransactionLock.cs:22` (`dbContext.Database.ExecuteSqlInterpolatedAsync`) is the **only** direct SQL call in `server/src/BrewBotApp.Infrastructure/Repositories/`; all `35` transaction openings use `this.unitOfWork.BeginTransactionAsync` (`0` direct `Database.BeginTransaction*` calls).
- **UoW lifecycle & query-fault alignment:**
  - Every repository begins via `unitOfWork.BeginTransactionAsync`, which holds `gate` and calls `ThrowIfUnavailable()` (rejecting `disposed`, `poisoned`, `HasQueryFault`, `busy`, `callbackActive`, or active transaction).
  - `AdvisoryTransactionLock.AcquireAsync` rejects `null` `dbContext` and `dbContext.Database.CurrentTransaction is null` before any connection open or SQL execution (covered by `AdvisoryTransactionLockTests`, including active-transaction-on-other-context).
  - Because `ExecuteSqlInterpolatedAsync` runs on the same DI-scoped `BrewBotDbContext`, `QueryFaultCommandInterceptor` and `QueryFaultDbContextLogger` still record DB/transport faults into `QueryFaultState`, so `EfUnitOfWork` blocks any subsequent `SaveChangesAsync`, `CommitAsync`, or `RollbackCleanAsync`.
  - Sequential execution inside the repository's UoW transaction matches `unitOfWork.GetTable<T>()` (`docs/architecture/2026-10-08-unit-of-work.md:30-32`).
- **Residual architectural nuance (separate optional proposal, not a reachable bypass):** `AdvisoryTransactionLock.AcquireAsync` checks `CurrentTransaction is not null` without checking `dbContext.QueryFaultState.IsFaulted` or UoW `poisoned`/`busy`. If a future caller caught a mid-transaction query fault and still called a lock helper before exiting the transaction, the lock SQL could run on the already-faulted transaction (still unable to bypass `SaveChangesAsync`/`CommitAsync` rejection). If desired later, an optional guard on `dbContext.QueryFaultState.IsFaulted` inside `AdvisoryTransactionLock.AcquireAsync` would close that edge without rewriting `EfUnitOfWork`.

## Verification Evidence

- **RED (pre-fix):**
  - `./scripts/run-task-gates.ps1 -OutDir .artifacts/lock63/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~AdvisoryTransactionLockTests'`
  - Exit `1`, `build` `0W/0E` `39.68s`, `focused` `46/53` passed, `7` behavioral RED failures `9.54s` (`.artifacts/lock63/red/summary.json`, `.artifacts/lock63/red/trx-focused/focused.trx`).
- **Formatting (touched files only):**
  - `dotnet csharpier format server/src/BrewBotApp.Infrastructure/Repositories/InventoryWriteLocks.cs server/tests/BrewBotApp.Infrastructure.Tests/Repositories/AdvisoryTransactionLockTests.cs` -> exit `0` (`Formatted 2 files in 717ms`).
- **Final (post-fix, no subsequent edits):**
  - `./scripts/run-task-gates.ps1 -OutDir .artifacts/lock63/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~AdvisoryTransactionLockTests|FullyQualifiedName~WriteLockTests|FullyQualifiedName~ReplayUnitOfWorkNonPoisoningTests'`
  - Exit `0`, `ALL_PASSED=True`: `diff-check` `0.07s`, `git-status` `0.07s`, `build` `0W/0E` `14.96s`, `focused` `73/73` `9.59s`, `app` `1309/1309` `4.31s`, `infra` `3564/3564` `55.02s`, `CONCURRENT_WALL=57.06s`.
  - Retained evidence: `.artifacts/lock63/final/summary.json`, `.artifacts/lock63/final/trx-focused/focused.trx`, `.artifacts/lock63/final/trx-app/app.trx`, `.artifacts/lock63/final/trx-infra/infra.trx`.

## Cleanup & Stop Confirmation

- **Diff:** 2 allowlisted files modified (`+104/-6`), `git diff --check` exit `0`; no live DB runs, no staging/commits, no out-of-scope edits.
- **Stop confirmation:** All task writes and verification commands have stopped before `RESULT` publication.
