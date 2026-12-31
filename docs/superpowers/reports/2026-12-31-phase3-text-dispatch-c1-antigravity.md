# P3-TEXT-DISPATCH-C1 — Antigravity report

- Branch: `feat/telegram-ai` (base `0c39390` + stopped `P3-TEXT-DISPATCH` changes; prior report/evidence preserved)
- Session: `29b5821d-9313-4875-adf2-2350d67b964f`, task `P3-TEXT-DISPATCH-C1`, correction round `1`, claim sequence `1568`
- Outcome: `completed` (`tests_final: true`)
- All task writes and commands stopped before `RESULT`. No commits, pushes, schema changes, PG execution, network calls, or host activation.

## C1 changes (allowlist only)

- `server/src/BrewBotApp.Infrastructure/Telegram/TelegramRuntimeServiceCollectionExtensions.cs`: updated `ValidateOrdinaryTextPreconditions` to require unkeyed descriptors (`!d.IsKeyedService`) for both `IInventoryTextTurnModel` and `IInventoryDomainDiscoveryModel`, matching `TelegramPrivateOrdinaryTextProcessor`'s unkeyed `GetRequiredService<T>()` calls (`lines 115, 117`). Two-argument opt-out `AddTelegramRuntime` overload retained unchanged.
- `server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramOrdinaryDispatchTests.cs`: added two independent `[Fact]` tests (`AddTelegramRuntime_overload_rejects_keyed_only_turn_model_without_modifying_services` and `AddTelegramRuntime_overload_rejects_keyed_only_discovery_model_without_modifying_services`), each registering only a keyed instance for one port and a valid unkeyed instance for the other, asserting `InvalidOperationException`, exact unchanged `ServiceDescriptor[]` snapshot (no partial changes), missing interface name in message, and absence of token/secret leakage.
- `server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramRuntimeTests.cs`: updated `Public_surface_is_minimal_and_work_types_are_internal` to assert exactly two declared public static methods named `AddTelegramRuntime`, both returning `typeof(IServiceCollection)`, with exact parameter types `[IServiceCollection, string, string]` and `[IServiceCollection, string, string, TelegramOrdinaryTextSettings]` (not weakened with `.Distinct()`).
- `docs/superpowers/reports/2026-12-31-phase3-text-dispatch-c1-antigravity.md`: this report.

## Gates and evidence

Environment (`env.txt` in both roots): `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, `STEP_TIMEOUT_SECONDS=900`, `POLL_INTERVAL_MS=200`, PS `5.1.26100.9168`.

- Behavioral RED (`2026-12-31T05:31:11.5505499Z`): `./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3textdispatchc1/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramOrdinaryDispatch' -SkipFull`
  - Exit codes: `diff-check=0` (`0.25s`), `diff-check-staged=0` (`0.22s`), `git-status=0` (`0.22s`), `build=0` (`24.22s`, `warnings=0 errors=0`), `focused=1` (`3.89s`).
  - TRX `.artifacts/p3textdispatchc1/red/trx-focused/focused.trx`: `outcome=Failed total=20 executed=20 passedCount=18 failed=2 skipped=0`.
  - Both failures were the two new keyed-only tests (`Assert.Throws() Failure: No exception was thrown`) in `.artifacts/p3textdispatchc1/red/focused.log`.
  - Summary: `.artifacts/p3textdispatchc1/red/summary.json`.
- Final gate on unchanged final inputs (`2026-12-31T05:31:50.5923980Z`): `./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3textdispatchc1/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'`
  - Exit codes: `diff-check=0` (`0.25s`), `diff-check-staged=0` (`0.22s`), `git-status=0` (`0.22s`), `build=0` (`35.29s`, `warnings=0 errors=0`), `focused=0` (`11.27s`), `app=0` (`4.75s`), `infra=0` (`59.48s`). `CONCURRENT_WALL=59.47s`. `ALL_PASSED=True`.
  - TRX:
    - `.artifacts/p3textdispatchc1/final/trx-focused/focused.trx`: `passed=True outcome=Completed total=1055 executed=1055 passedCount=1055 failed=0 skipped=0`
    - `.artifacts/p3textdispatchc1/final/trx-app/app.trx`: `passed=True outcome=Completed total=2041 executed=2041 passedCount=2041 failed=0 skipped=0`
    - `.artifacts/p3textdispatchc1/final/trx-infra/infra.trx`: `passed=True outcome=Completed total=4881 executed=4881 passedCount=4881 failed=0 skipped=0`
  - Summary: `.artifacts/p3textdispatchc1/final/summary.json`. Logs: `.artifacts/p3textdispatchc1/final/{build,focused,app,infra}.log`.

## Prior evidence, pending checks & cleanup

- Prior `P3-TEXT-DISPATCH` report (`docs/superpowers/reports/2026-12-31-phase3-text-dispatch-antigravity.md`) and evidence (`.artifacts/p3textdispatch/final2/summary.json`, etc.) preserved untouched.
- Both C1 evidence roots retained: `.artifacts/p3textdispatchc1/red` and `.artifacts/p3textdispatchc1/final`. No temporary files created outside `.artifacts/p3textdispatchc1/`.
- Deferred/unselected: live PostgreSQL execution of `TelegramDispatchDatabaseTests` (not authorized in this correction); formatting check runs at pre-commit, not in task gates.
- Pre-existing untracked files in the workspace were left untouched. `workerCpu` is not recorded by the gate script (`workerCpu=not recorded`).
- `tests_final: true`. All task writes and commands have stopped.
