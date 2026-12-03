# Inventory history persistent GET rollout

On 2026-12-03 Europe/Minsk, the user explicitly authorized updating the current owned GET generation with recovery, following the prior measurement update. Codex ran the reviewed maintenance from commit `af5238cffe33e062d74f37c0ab8b407f3efbb19a` in the primary checkout after the executor stopped. [Maintenance acceptance](../plans/2026-12-03-inventory-history-fixture-maintenance.md) · [Runbook](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/InventoryHistoryMaintenance.md)

## Verified update

The selected source was the Ready `brew-measurement-v1` generation recorded in settings, its journal and one of the 20 registry entries. The check found no competing recovery marker or ambient profile/connection overrides. Database OID `22994392` and reader role OID `22994391` matched the predecessor rollout. The command used `.env` and `.env.get-tests.local` without displaying any credentials.

```powershell
dotnet exec server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll `
    update-inventory-history-get-fixtures --settings-file .env.get-tests.local --env-file .env `
    --evidence-directory .artifacts/brew-plan-fixtures-01/20261203-codex-inventory-history-maintenance
```

The command exited 0 in 11.272 s and reported `recovered=False`. The scoped transition loaded six operations and six ledger rows, and granted the existing reader SELECT on the ledger table. Its 14-step source and candidate SELECT-only preflights took 7022 ms and 490 ms. The verified candidate fixture hash was `164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df`.

Independent settings, journal and registry checks verified exact matches with the operation's after images, only the profile change in settings, only the target fixture hash change in journal and registry, unchanged database and reader OIDs, and no recovery marker. The updated `inventory-history-v1` reader passed all 116 expected methods across 17 GET scenarios. Discovered method names and outcomes matched the catalog and TRX. Release/net10.0 used the existing no-build artifacts, 16 logical processors and `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Runner discovery took 2.321 s, tests took 16.956 s and wall time took 21.119 s. The TRX SHA-256 was `30a9868f5bbc504ce183a54ee8b5cf446a8f07311b9b049984fe2c9adf1d0006`. The rollout did not exercise fault injection or other mutating suites. The Application history query remains the next work item.

## Cleanup evidence

Codex removed the six verified maintenance images and four GET runner files and verified both dedicated directories absent. The checked published reader settings, Ready journal and registry were retained for continuous use. All commands finished. `git diff --check` passed.

| Removed image | SHA-256 |
| --- | --- |
| `journal.before.json` | `70e2f452b0e22496afb25579e3213c03080d3c876d24b27778e5da530f51fe4a` |
| `journal.after.json` | `269ef4d4ff9b5dfb9fb7ebdf776b1d5a16bd5972f52739b2690bee5c7dc92c6b` |
| `registry.before.json` | `9e7955adbbc2b9f8121bcb2d24d9e4e6aa39966d2b66e0d25af46376912f4ecc` |
| `registry.after.json` | `2cf639490d7b98a66389979d2adbb433df9dfb51819c25c5eee543142a978477` |
| `settings.before.env` | `0ebb44c5a0075625df84666f0de40c064ffee2603844a3e564f321017d8fd15c` |
| `settings.after.env` | `f9ee16cdd22bba71b74b846da2e65fed9c9685264c4446d1dd14c580a4aa61ea` |
