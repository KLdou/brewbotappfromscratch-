# P3-TEXT-DISPATCH — Antigravity report

- Branch: `feat/telegram-ai` (base `0c39390`)
- Session: `29b5821d-9313-4875-adf2-2350d67b964f`, task `P3-TEXT-DISPATCH`, claim sequence `1564`
- Outcome: `incomplete` (`tests_final: false`) — all assigned behavior implemented and passing; 1 out-of-allowlist pre-existing reflection test failed because it expects a single `AddTelegramRuntime` overload name without `.Distinct()`.
- All writes and commands stopped before `RESULT`. No commits, pushes, schema changes, network calls, or host activation.

## Changes (allowlist only)

- `server/src/BrewBotApp.Infrastructure/Telegram/ITelegramOrdinaryTextCandidateReader.cs`: new internal scoped ordinary candidate port (`ReadOrdinaryInboxCandidatesAsync`).
- `server/src/BrewBotApp.Infrastructure/Repositories/TelegramDispatchCandidateReader.cs`: implements `ITelegramOrdinaryTextCandidateReader`; extracts `ReadInboxCandidatesCoreAsync` sharing keyset projection, cutoff, limit, cursor, bot, `Received`/expired `Claimed`, and argument guards with parameterized `requireSlashPrefix` boolean (`ltrim(raw_update ->> 'text', DotNetWhitespaceChars) <> ''` and `starts_with(..., '/') = {requireSlashPrefix}`). Slash lane semantics preserved.
- `server/src/BrewBotApp.Infrastructure/Telegram/ITelegramOrdinaryTextRuntime.cs`: new public interface with `DispatchOnceAsync(CancellationToken)`.
- `server/src/BrewBotApp.Infrastructure/Telegram/TelegramOrdinaryTextSettings.cs`: new public immutable settings record validating all 4 positive budgets; no credentials; safe `ToString()`.
- `server/src/BrewBotApp.Infrastructure/Telegram/TelegramOrdinaryTextRuntime.cs`: internal sealed independent singleton, single-flight (`Busy` on overlap, always released in `finally`), UTC clock & lease-bound validation, max 1 candidate per call, read scope disposed before calling `TelegramPrivateOrdinaryTextProcessor` with `inventoryGroupEnabled: true`, no direct send, strict `QueueId == WorkId` / nonempty / UTC non-`MinValue` validation, cursor advances on valid candidate (including unavailable/item failure), resets on empty, preserved on read/page/cancellation failure, sanitized `Healthy`/`Busy`/`Degraded` outcomes, requested cancellation propagated, redacted `ToString()`.
- `server/src/BrewBotApp.Infrastructure/Telegram/TelegramRuntimeServiceCollectionExtensions.cs`: 2-arg `AddTelegramRuntime` remains opt-out; 3-arg overload validates token, secret, positive budgets, core conflicts, ordinary conflicts, and both pre-registered model ports before modifying `IServiceCollection`, derives `botKey` once, wires scoped `AiQuotaReservationStore`, scoped `ITelegramOrdinaryTextCandidateReader`, singleton `TelegramPrivateOrdinaryTextProcessor`, and singleton `ITelegramOrdinaryTextRuntime` with no `IHostedService` or mutation authority.
- `server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramOrdinaryDispatchTests.cs`: 18 offline deterministic tests covering surface/redaction, settings validation, opt-out/opt-in DI with `ValidateScopes`/`ValidateOnBuild`, misconfiguration/conflicts, isolated read scope + real metered staging with zero send calls, single-flight + slash/reply independence while model waits, cancellation, duplicate/lost/stale claims, failure isolation/bad pages/cursor progress & reset, clock/lease bounds, and reader argument guards.
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramDispatchDatabaseTests.cs`: added 2 owned PG tests (ordinary vs slash filtering, Unicode whitespace, tied cursor pagination, wrong bot/lease, and real staged ordinary reply + fake send + single `Assistant` + no duplicate quota usage on webhook replay). Compiled only; execution deferred per plan.

## Gates and evidence

Environment (`env.txt`): `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, PS `5.1.26100.9168`.

- Behavioral RED: `./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3textdispatch/red3 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramOrdinaryDispatch' -SkipFull` -> `diff-check=0`, `diff-check-staged=0`, `build=0` (`warnings=0 errors=0`, `26.47s`), `focused=1` (`4.29s`). TRX `.artifacts/p3textdispatch/red3/trx-focused/focused.trx`: `total=18 executed=18 passed=0 failed=18 skipped=0`. Summary: `.artifacts/p3textdispatch/red3/summary.json`. (Prior compile-fix attempts retained at `.artifacts/p3textdispatch/red` and `red2`.)
- Initial final attempt: `./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3textdispatch/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'` -> `build=0` (`warnings=0 errors=0`, `40.27s`), `focused=1` (`11.68s`, `1048/1053 passed`: 4 test-harness `ConcurrencyVersion` bugs fixed + 1 out-of-allowlist `TelegramRuntimeTests` reflection assertion). Summary: `.artifacts/p3textdispatch/final/summary.json`.
- Final gate (unchanged final inputs): `./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3textdispatch/final2 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramOrdinaryDispatch'` -> `diff-check=0`, `diff-check-staged=0`, `build=0` (`warnings=0 errors=0`, `26.21s`, includes `BrewBotApp.Postgres.IntegrationTests.dll`), `focused=0` (`3.93s`, `18/18 passed`), `app=0` (`5.33s`, `2041/2041 passed`), `infra=1` (`63.05s`, `4878/4879 passed`, `1 failed`, `0 skipped`). Concurrent wall `63.05s`.
  - TRX: `.artifacts/p3textdispatch/final2/trx-focused/focused.trx`, `.artifacts/p3textdispatch/final2/trx-app/app.trx`, `.artifacts/p3textdispatch/final2/trx-infra/infra.trx`.
  - Summary: `.artifacts/p3textdispatch/final2/summary.json`. Logs: `.artifacts/p3textdispatch/final2/{build,focused,app,infra}.log`.

## Limitation / out-of-allowlist blocker

- Failing test in `infra.trx`: `BrewBotApp.Infrastructure.Tests.Telegram.TelegramRuntimeTests.Public_surface_is_minimal_and_work_types_are_internal` (`server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramRuntimeTests.cs:63`): expects `["AddTelegramRuntime"]` from `GetMethods(...).Select(m => m.Name)` without `.Distinct()`, so adding the assigned `AddTelegramRuntime` overload produces `["AddTelegramRuntime", "AddTelegramRuntime"]`. `TelegramRuntimeTests.cs` is outside the allowlist and was left untouched.

## Pending / unselected checks & cleanup

- Deferred: live PostgreSQL execution of `TelegramDispatchDatabaseTests` (no schema change or explicit DB integration run authorized in this task).
- Out-of-scope untouched pre-existing untracked files remain in the workspace; no temp files outside `.artifacts/p3textdispatch/` were created. Formatting runs at pre-commit, not in task gates.
- `tests_final: false`. All task writes and commands have stopped.
