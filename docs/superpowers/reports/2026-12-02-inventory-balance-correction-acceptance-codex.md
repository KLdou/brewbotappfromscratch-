# Standalone inventory balance correction acceptance

Codex accepted `APP-INV-BALANCE-CORRECT-01` after correction `APP-INV-BALANCE-CORRECT-01-C1`. A valid recount updates the owned physical package, records its signed `ManualAdjustment`, and returns new or increased reservation shortages. For 173 g recounted to 73 g with 100 g pinned to one brew plan, the expected adjustment is −100 g and the resulting shortage is 27 g. The package and ledger update atomically with the operation and its audit snapshot. The same intent replays with the original result after subsequent stock or reservation changes. [Plan](../plans/2026-12-02-inventory-balance-correction.md) · [Original report](2026-12-02-inventory-balance-correction-antigravity.md) · [Correction plan](../plans/2026-12-02-inventory-balance-correction-c1.md) · [Correction report](2026-12-02-inventory-balance-correction-c1-antigravity.md)

Review checked the trusted actor, exact ownership predicates, normalized input and hash, transaction lock order shared with receipt, concurrency token, package and pool shortage arithmetic, immutable replay and linked tool documentation. C1 corrected duplicate fixture keys, reuse of a rolled-back unit of work, and the assumptions about SQL statement batching. It added persisted concurrency assertions and replay corruption tests. During final acceptance, Codex caught one further replay regression. A valid aggregate shortage may exceed the per-row `numeric(18,6)` limit because it combines several reservations. The added offline test replayed a 1,200,000,000,000 g aggregate, observed the expected RED `InvalidData(IdempotencyKey)` failure, then passed after removing that ceiling from alert parsing. The ledger and reconstructed package amount checks retain their original bounds.

| Independent verification | Result |
| --- | --- |
| `dotnet --version` and `dotnet tool restore` | Exit 0. SDK `10.0.401`, CSharpier `1.3.0`, EF tool `10.0.12`. |
| Solution diagnostic format and verification (`IDE0011 IDE0009 IDE1006`) | Exit 0 in 22.216 s and 22.081 s. |
| `dotnet csharpier format server` and `dotnet csharpier check server` | Exit 0 in 1.230 s and 2.810 s. 757 server files checked. |
| `scripts/check-code-style.ps1` | Exit 1 in 28.191 s. All 160 findings were in the independent, pre-existing `Calculators/` directory. |
| `dotnet build server/BrewBotApp.slnx -c Release -m` | Exit 0 in 6.314 s, zero warnings or errors. |
| Targeted Application unit tests from the plan | Exit 0 in 3.242 s. 96 passed, 0 failed or skipped. |
| Targeted Infrastructure unit tests from the plan plus `InventoryBalanceReplayTests` | Exit 0 in 8.471 s. 13 passed, 0 failed or skipped. |
| `git diff --check` and staged whitespace check | Exit 0. |

The final unit projects ran concurrently with `-c Release -f net10.0 --no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` on 16 logical processors. The offline replay tests use intercepted SQL and in-memory rows. Their result covers the validation behavior. There were zero affected persistent GET scenarios. The new mutating `InventoryBalanceDatabaseTests` compiled, and its PostgreSQL execution remains deferred under the targeted integration policy. No task-owned database lease or temporary evidence directory was created. The accepted phase and commit hash are recorded in the file exchange before the next handoff.
