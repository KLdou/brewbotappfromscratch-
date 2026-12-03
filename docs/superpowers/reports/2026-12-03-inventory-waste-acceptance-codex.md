# Standalone inventory write-off acceptance

Codex accepted `APP-INV-WASTE-01` on 2026-12-03. With 100 g on hand and 60 g reserved, a report that 50 g were already discarded commits a 50 g balance and a −50 g `Waste` entry and returns a 10 g shortage for the affected plan. A request to discard the same 50 g returns `ConfirmationRequired` with the projected impact and leaves stock and history intact. The current slice returns the assessment. A later confirmation operation is outside this contract. [Implementation plan](../plans/2026-12-02-inventory-waste.md) · [Executor report](2026-12-02-inventory-waste-antigravity.md) · [Tool contract](../../agent-tools/inventory/waste.md)

Review checked the trusted owner, intent validation and hash, physical-shortage precedence, shared locks and reserve quantities, exact signed ledger and audit facts, and immutable owner-scoped replay. The shared reservation query and alert codec preserve receipt and correction behavior. Codex removed a helper that only the decision tests used and kept those tests on the stock checks and reserve calculation used by the repositories. The review also corrected the deferred PostgreSQL rollback scenario to count the attempted write by its exact operation key, verify the earlier write remains, and check the single ledger and audit records in a fresh scope after retry.

| Independent check | Result |
| --- | --- |
| `dotnet tool restore` | Exit 0 in 0.359 s. SDK `10.0.401`, CSharpier `1.3.0` and EF tool `10.0.12`. |
| Solution formatting and style verification for `IDE0011 IDE0009 IDE1006` | Exit 0 in 23.161 s and 22.231 s. |
| Server CSharpier format and check | Exit 0 in 1.746 s and 3.431 s. 776 server files checked. |
| `scripts/check-code-style.ps1` | Exit 1 in 31.236 s. All 160 findings are in the pre-existing, independent `Calculators/` directory. |
| `dotnet build server/BrewBotApp.slnx -c Release -m` | Exit 0 in 5.709 s, zero warnings and errors. |
| Targeted Application unit tests from the plan | Exit 0 in 6.285 s. 141 passed, 0 failed or skipped. |
| Targeted Infrastructure unit tests from the plan | Exit 0. 44 passed, 0 failed or skipped. The test host reported 6 s. |
| Worktree and staged `git diff --check` | Exit 0. Only reviewed task paths were staged. |

The final test projects ran concurrently on 16 logical processors with `-c Release -f net10.0 --no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. No persistent GET scenario changed. The owned PostgreSQL specs compiled with the solution. Their runtime verification, including rollback and concurrency, remains deferred under the targeted integration policy. No PostgreSQL database lease or connection was used for this step.

Codex inspected executor RED/GREEN logs and confirmed Application RED 45 failed and 96 passed, Infrastructure RED 30 failed and 14 passed, and GREEN 141 and 44 passed. RED failures were behavioral calls to the pre-implementation stubs. All six verified task-owned logs were removed after review. No task-owned evidence directory or cleanup failure remains. [Integration policy](../../decisions/2026-10-11-targeted-integration-tests.md)

| Removed evidence file | SHA-256 |
| --- | --- |
| `red-application.txt` | `ad908d1ea69ddbb3d570aca069db060635cd954dda0f3a2179405b766ee017e6` |
| `red-infrastructure.txt` | `9fdef99bcfcf1a082b7837c29bb7da819a2204133a393870211227db489cc419` |
| `green-application.txt` | `c457eefcb85fe5fea44af6e6ae774174e831704498f94d7bb119b92e1896cf91` |
| `green-infrastructure.txt` | `f56e9336e45970e092fcf94c4ab3704f43fe492f97f0d4ab3d3d789acc5272a5` |
| `build-release.txt` | `56f90061a374e762f3bb6a591b8fef6208513dc73ec16b119e5e06f0446022a0` |
| `root-style-check.txt` | `2f22987cffb29fded2049ace302ab374b936310db9fefab8886e4b6bc3baaa3a` |
