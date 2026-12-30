# P3-STAGING-STORE — Antigravity Report

- Task: `P3-STAGING-STORE` (`feat/telegram-ai`, base `b3c9910`)
- Session: `29b5821d-9313-4875-adf2-2350d67b964f` (claimed seq `1512` -> `RUNNING`)
- `tests_final`: `true` (all offline gates passed on unchanged final inputs)
- `commands_stopped`: `true` (no running tasks, writes, or background processes)

## Summary of Changes

- `server/src/BrewBotApp.Infrastructure/Repositories/TelegramInboxLeaseTransitions.cs`: added `TryProcess` requiring live matching fence, bound non-empty `VerifiedUserId`, `Attempts >= 1`, `ErrorCode == null`, and `long.MaxValue - 1` headroom; transitions to `Processed`, clears `LeaseOwner`/`LeaseUntil`, preserves binding and `Attempts`, bumps `ConcurrencyVersion` once, truncates `UpdatedAt` to PostgreSQL microseconds.
- `server/src/BrewBotApp.Infrastructure/Repositories/TelegramReplySourceValidation.cs`: pure validation helper for stage/duplicate receipt pairs (incl. enum + IDs + `TelegramPlainTextSendRequest.IsValidPlainText`), private conversation check (`HasOtherUserHistory == false`), exact ordinal source message match (distinguishing `SameInbox` vs distinct `DuplicateUpdate`), and durable original outcome verification (`Processed` original inbox with matching decoded raw payload + valid `Pending`/`Claimed`/`Sent`/`Suppressed` outbox row).
- `server/src/BrewBotApp.Infrastructure/Repositories/TelegramSlashReplyStagingStore.cs`: scoped `ITelegramSlashReplyStagingStore` using clean UoW, single short transaction, canonical deadlock-free lock order (`telegram_inbox` -> `app_user` -> `user_identity` -> `telegram_access` -> `conversation` -> `conversation_message`), `FOR SHARE` serialization against revocation/archival, `provider = 'Telegram'` and invariant `external_user_id`, resolver re-verification for ambiguity denial, no-lock atomic snapshot read on original inbox+outbox for duplicates (never locking two inboxes out of order), `SuppressConcurrencyVersionAdvance()` + `TryCommitBeforeAsync`, explicit `RollbackCleanAsync` before mutation, and detached entities on exit (no tracking leaks).
- `server/src/BrewBotApp.Infrastructure/Telegram/TelegramSlashServiceCollectionExtensions.cs`: `TryAddScoped<ITelegramSlashReplyStagingStore, TelegramSlashReplyStagingStore>()` in opt-in `AddTelegramSlashReads()` only; no default DI activation, no sender/delivery worker registration.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/TelegramInboxLeaseTransitionsTests.cs`: `TryProcess` lifecycle, cutoff/submicrosecond, headroom boundary, and refusal tests without mutation.
- `server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramPrivateSlashProcessorTests.cs`: updated only the old no-store-registration assertion to verify default DI exclusion + opt-in scoped `TelegramSlashReplyStagingStore` registration.
- `server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramSlashReplyStagingStoreTests.cs`: DI/lifetime/`TryAddScoped`, argument/cancellation/invalid receipt/dirty-scope/tracked-row refusal (no sensitive text/ID leaks), runtime lone-surrogate & NUL rejection, private source message & swapped duplicate checks, and durable outbox state invariants.
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramSlashReplyStagingDatabaseTests.cs`: compiled (not executed) integration tests using shared `TimeProvider` between `BrewBotDbContext` and processor, covering composed `TryProcessAndStageAsync`, retry/re-stage refusal, duplicate before/after `Pending`/`Sent`/`Suppressed`, concurrent contenders, exact cutoff rollback via interceptor, cancellation, headroom boundary, concurrent swapped forged duplicates (no deadlock), revocation wait serialization, and archived/non-private/altered/invalid-text rejection.

## Verification & Evidence

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, `PS_VERSION=5.1.26100.9168`.

- Behavioral RED: `./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3staging/red2 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramInboxLeaseTransitions|FullyQualifiedName~TelegramSlashReplyStaging' -SkipFull`
  - `build`: pass, warnings=0, errors=0, 24.76s, exit 0
  - `focused`: fail (behavioral RED), 93 passed / 14 failed / 0 skipped (107 executed), 4.5s, exit 1 (`.artifacts/p3staging/red2/trx-focused/focused.trx`, `.artifacts/p3staging/red2/focused.log`)
  - Note: earlier `.artifacts/p3staging/red` failed to compile test signature mismatches (fixed before `red2`).
- Final: `./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3staging/final2 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'`
  - `diff-check` / `diff-check-staged` / `git-status`: pass, 0.25s / 0.21s / 0.22s, exit 0
  - `build`: pass, warnings=0, errors=0, 24.11s, exit 0 (includes `BrewBotApp.Postgres.IntegrationTests`)
  - `focused` (`infra`, `FullyQualifiedName~Telegram`): pass, 786/786 passed, 0 failed, 0 skipped, 10.82s, exit 0 (`.artifacts/p3staging/final2/trx-focused/focused.trx`)
  - `app` (`Application.Tests`): pass, 1965/1965 passed, 0 failed, 0 skipped, 5.73s, exit 0 (`.artifacts/p3staging/final2/trx-app/app.trx`)
  - `infra` (`Infrastructure.Tests`): pass, 4595/4595 passed, 0 failed, 0 skipped, 69.85s, exit 0 (`.artifacts/p3staging/final2/trx-infra/infra.trx`)
  - `concurrent_wall_sec`: 69.85s; summary: `.artifacts/p3staging/final2/summary.json`, `.artifacts/p3staging/final2/env.txt`
  - Note: earlier `.artifacts/p3staging/final` had 2 test-only failures because VSTest UTF-8 `[InlineData]` mangled lone surrogates to `U+FFFD`; moved to runtime `[Fact]` in `final2`.

## Deferred Checks, Limitations & Cleanup

- Live PostgreSQL mutating suite (`TelegramSlashReplyStagingDatabaseTests`) is compiled and **deferred** (not run; non-schema step, explicit permission pending). No GET read paths changed.
- No migrations, external calls, sender activation, host activation, or Git commits performed.
- Formatting (CSharpier) not run in task gates (runs at pre-commit).
- `.artifacts/p3-delivery-store.md` untouched (owned by Codex). All prior run artifacts retained under ignored `.artifacts/p3staging/`.
- All commands and task-file writes are stopped.
