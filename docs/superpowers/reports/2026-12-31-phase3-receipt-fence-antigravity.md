# P3-RECEIPT-FENCE — Antigravity Report

- Branch / base: `feat/telegram-ai` at `88ab6473ab1e359355d33d88c987a40c3cd12a07` (no commits/pushes)
- Session / task / sequence claim: `29b5821d-9313-4875-adf2-2350d67b964f` / `P3-RECEIPT-FENCE` / claimed `1631 -> 1632`
- `tests_final`: `true` (final Release offline build + focused + concurrent full `Application.Tests` and `Infrastructure.Tests` passed on unchanged final inputs)
- `commands_stopped`: `true`

## Changes (allowlist only)

- `server/src/BrewBotApp.Infrastructure/Repositories/TelegramReceiptMutationPolicy.cs`: added internal `TelegramReceiptMutationAuthorityException` (derives `InvalidOperationException`, fixed non-sensitive messages) and `TelegramReceiptMutationPolicy` (`FormatIdempotencyKey`, `HasValidMutationConfiguration`, `MatchesMutationRequest`, `MatchesRecheckedMutation`, `MatchesPrimaryJournalEntry`, `TryValidateCanonicalCatalog`).
- `server/src/BrewBotApp.Infrastructure/Repositories/TelegramReceiptPreparationFence.cs`: added `ToExpectedIdentity()`, `MatchesRequestedLookup(...)`, and `MatchesPrimaryIdentity(...)` sharing `MatchesVerifiedProjectionParts(...)`; existing predicates preserved.
- `server/src/BrewBotApp.Infrastructure/Repositories/InventoryReceiptRecoveryStore.cs`: added internal `CreateTelegramPrimaryFenced(...)` (same parameters as `CreateTelegramFenced`). Preserves unfenced and `CreateTelegramFenced` alias behavior and public constructor/DI. Primary-fenced lookup and prepare validate fence before scope creation, lock inbox `FOR UPDATE`, check `update`, `message`, `correlation`, and deterministic key collisions (never `NotFound` on collision), require exact owner/bot/private-chat/null-thread/primary-update/message/correlation match, never attach aliases, and recheck fence liveness and actor authorization around rollback.
- `server/src/BrewBotApp.Infrastructure/Repositories/InventoryReceiptRepository.cs`: added internal `CreateTelegramFenced(IUnitOfWork, BrewBotDbContext, TimeProvider, TelegramReceiptPreparationFence, ITelegramIdentityResolver)`. Rejects null/unusable config, requires matching owner and `"telegram-receipt:" + inboxId.ToString("N")`, checks clean scope, locks inbox `FOR UPDATE` before domain locks, verifies full projection/text/identity/lease, re-verifies via `TryReverifyIdentityAndFenceAsync` after lock waits and before staging writes, validates active canonical ID/kind/name (`CanonicalIngredientRow.Name`, ignore case) on new fenced writes only (no catalog re-resolution on replay), commits via `transaction.TryCommitBeforeAsync(verifiedInbox.DeadlineUtc, ...)`, rolls back and throws `TelegramReceiptMutationAuthorityException` on lost authority/expiry/deadline failure, preserves caller cancellation, and disposes `lockedInboxRow` + clears `ChangeTracker` safely in `finally` on fenced calls. Ordinary constructor and behavior unchanged.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/TelegramReceiptMutationTests.cs`: offline policy, configuration, primary-fenced store fail-closed, repository fail-closed, non-sensitive exception, and cancellation tests.
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramReceiptMutationDatabaseTests.cs`: real PG command/recovery tests covering success + replay after catalog change, wrong owner/key/text, post-wait revocation, late deadline rollback, missing/changed catalog, and primary-fenced lookup/prepare collisions (compiled; execution deferred).

## Verification

Environment: logical CPUs `16`, `Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, `StepTimeoutSeconds=900`.

- **RED compile attempt** (`./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3fence/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramReceiptMutation' -SkipFull`): build failed exit `1` (6 errors in new test stub `ThrowingUnitOfWork` vs `IUnitOfWork`). Log: `.artifacts/p3fence/red/build.log`.
- **Behavioral RED** (`./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3fence/red2 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramReceiptMutation' -SkipFull`): build exit `0` (`warnings=0 errors=0`, `9.09s`); focused exit `1` (`5.3s`), `total=85 executed=85 passed=8 failed=77 skipped=0`. TRX: `.artifacts/p3fence/red2/trx-focused/focused.trx`; summary: `.artifacts/p3fence/red2/summary.json`. First failure: `Invalid_fence_fails_mutation_configuration_and_predicates(caseName: "group_chat") [FAIL]`.
- **Final gate** (`./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3fence/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram|FullyQualifiedName~InventoryReceipt'`):
  - `diff-check` / `diff-check-staged` / `git-status`: exit `0` (`0.24s` / `0.22s` / `0.22s`)
  - `build`: exit `0` (`15.14s`, `warnings=0 errors=0`, includes `BrewBotApp.Postgres.IntegrationTests`)
  - `focused` (`infra`, `Telegram|InventoryReceipt`): exit `0`, `1315/1315` passed, `0` failed, `0` skipped, `13.36s`, TRX `.artifacts/p3fence/final/trx-focused/focused.trx`
  - `app` (`Application.Tests`): exit `0`, `2208/2208` passed, `0` failed, `0` skipped, `5.74s`, TRX `.artifacts/p3fence/final/trx-app/app.trx`
  - `infra` (`Infrastructure.Tests`): exit `0`, `5408/5408` passed, `0` failed, `0` skipped, `72.63s` (`CONCURRENT_WALL=72.62s`), TRX `.artifacts/p3fence/final/trx-infra/infra.trx`
  - Summary: `.artifacts/p3fence/final/summary.json` (`all_passed=true`, `tests_final_candidate=true`); env: `.artifacts/p3fence/final/env.txt`

## Deferred / Limitations / Cleanup

- Mutating PostgreSQL integration tests (`TelegramReceiptMutationDatabaseTests` and existing PG suites) were compiled in Release build but **not executed** per plan (deferred until next authorized schema/PG gate; no GET path changed, no live DB commands run).
- Code formatting (CSharpier/IDE0009) runs in pre-commit, not in task gates.
- Retained evidence directories: `.artifacts/p3fence/red`, `.artifacts/p3fence/red2`, `.artifacts/p3fence/final`.
- No temporary files, background tasks, or locks remain; all commands and writes are stopped before publishing `RESULT`.
