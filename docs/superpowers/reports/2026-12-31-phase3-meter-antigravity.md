# P3-METER — Antigravity report

- Task: `P3-METER` (`feat/telegram-ai`, base `1e8850e`)
- Session: `29b5821d-9313-4875-adf2-2350d67b964f`, claim sequence `1556`
- `tests_final`: `true`
- Commands/writes stopped: yes (before `RESULT` publication; no commits made)

## Deliverables

- `server/src/BrewBotApp.Application/Communication/Turns/IInventoryTokenMeter.cs` — `InventoryTokenAdmissionStatus`, `InventoryTokenSettlementStatus`, immutable `InventoryTokenAdmission` (validating factories + `IsGranted`, internal `UsageDay` kept off model/turn results), and `IInventoryTokenMeter`.
- `server/src/BrewBotApp.Application/Communication/Turns/InventoryTextTurnHandler.cs` — preserved 5-arg and 6-arg offline constructors; added 7-arg constructor requiring non-null `IInventoryDomainDiscoveryModel` and `IInventoryTokenMeter`; unified admission, cancellation, model call, `TurnTokenLedger` usage/overspend validation, and pre-content settlement in `ExecuteModelStepAsync<TResult>` shared by both discovery and concrete steps.
- `server/src/BrewBotApp.Infrastructure/Telegram/TelegramInventoryTokenMeter.cs` — `internal sealed class` implementing `IInventoryTokenMeter` via `IAiQuotaReservationStore` on a fresh `AsyncServiceScope` per operation (`ReserveAsync` and `SettleAsync`), trusted positive `dailyTokenLimit`, fresh `Guid.NewGuid()` attempt ID per call, `AiQuotaResource.Tokens` only, strict grant/exhaustion/settlement validation (no UTC re-evaluation on settle), and cancellation propagation.
- `server/tests/BrewBotApp.Application.Tests/Communication/Turns/InventoryMeteredTurnTests.cs` — scripted handler tests covering both stages, exhaustion, capped grants (remaining 20 / grant 5 / usage 6), mixed actual/estimated, huge `long` usage, malformed replies, exact-last-token success, invalid/failed grants, failed settlement, model failure/invalid usage, cancellations (pre, during, late after await), zero-token re-reserve, prechecks/`/stock` bypass, step limit, and multi-actor/multi-turn isolation.
- `server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramInventoryTokenMeterTests.cs` — fake-store tests covering ctor/arg validation, scope isolation & disposal, fresh attempt IDs, `Tokens` resource & trusted args, `DeniedExhausted` vs invalid/conflict/owner-not-found/bounds mapping, `Settled`/`AlreadySettled` matching amount & admission day, exception mapping, and cancellation propagation.

## Verification

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, `PS_VERSION=5.1.26100.9168`. No live DB or provider calls.

1. Initial RED attempt (compile error only — fixture typo `InventoryToolDefinitions` accessibility and `InventoryDetailedPage.NextOffset`, fixed before behavioral RED):
   `./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3meter/red -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryMetered' -SkipFull` -> exit `1` (`build` warnings=0 errors=18, `summary.json`: `.artifacts/p3meter/red/summary.json`)
2. Behavioral RED (scaffold only, metering not enforced):
   `./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3meter/red-2 -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryMetered' -SkipFull` -> exit `1`
   - build: PASS, warnings=0 errors=0, `12.95s`, exit `0`
   - focused (`app`, `InventoryMetered`): FAIL (behavioral RED), passed=4 failed=36 skipped=0 (executed=40), `3.3s`, exit `1`, TRX: `.artifacts/p3meter/red-2/trx-focused/focused.trx`
   - first failure: `MalformedDiscovery_UnofferedDomain_SettlesBeforeModelFailed` (log: `.artifacts/p3meter/red-2/focused.log`)
3. Final attempts 1 & 2 failed at compile only (`CS8619` on `Task<TResult?>` in `.artifacts/p3meter/final/build.log`; `CS0051`/`CS0053` on internal quota types in `[Theory]` signatures in `.artifacts/p3meter/final-2/build.log`). Fixed before final-3.
4. Final GREEN (unchanged inputs):
   `./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3meter/final-3 -FocusedProject app -FocusedFilter 'FullyQualifiedName~Communication'` -> exit `0` (`ALL_PASSED=True`, `.artifacts/p3meter/final-3/summary.json`, `env.txt`: `.artifacts/p3meter/final-3/env.txt`)
   - diff-check / diff-check-staged / git-status: PASS, exit `0` (`0.25s`/`0.21s`/`0.22s`)
   - build: PASS, warnings=0 errors=0, `24.44s`, exit `0`
   - focused (`app`, `Communication`): PASS, passed=586 failed=0 skipped=0 (executed=586), `3.48s`, exit `0`, TRX: `.artifacts/p3meter/final-3/trx-focused/focused.trx`
   - app (`Application.Tests`): PASS, passed=2041 failed=0 skipped=0 (executed=2041), `4.71s`, exit `0`, TRX: `.artifacts/p3meter/final-3/trx-app/app.trx`
   - infra (`Infrastructure.Tests`): PASS, passed=4819 failed=0 skipped=0 (executed=4819), `66.52s`, exit `0`, TRX: `.artifacts/p3meter/final-3/trx-infra/infra.trx`
   - concurrent wall: `66.52s` (`workerCpu=not recorded` in TRX)

## Limitations, pending checks & cleanup

- No PostgreSQL/integration tests run (none selected: no schema/DB/query changes; `IAiQuotaReservationStore` verified via fake store per plan).
- No DI registration, provider wiring, host activation, or CSharpier formatting (runs at pre-commit).
- Note: `UsageDay` is a public `DateOnly?` property on `InventoryTokenAdmission` because `TelegramInventoryTokenMeter` resides in `BrewBotApp.Infrastructure` (no `InternalsVisibleTo` from Application); it is never passed to model payloads or `InventoryTextTurnResult`.
- Cleanup: only allowlisted files created/edited; retained `.artifacts/p3meter/*` evidence; no temp DBs or background processes left running. All writes and commands stopped.
