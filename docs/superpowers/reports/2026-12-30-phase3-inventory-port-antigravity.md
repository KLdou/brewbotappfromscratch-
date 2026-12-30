# P3-INVENTORY-PORT — Antigravity Worker Report

- **Task ID:** `P3-INVENTORY-PORT`
- **Branch:** `feat/telegram-ai`
- **Status:** `incomplete` (`tests_final: false`)
- **All writes and commands stopped:** `true`

## Deliverables

- `server/src/BrewBotApp.Application/Communication/Tools/Inventory/InventoryReceiptArguments.cs`: typed receipt arguments mirroring `RecordInventoryReceiptCommand` minus `IdempotencyKey` (no actor/rights/confirmation metadata).
- `server/src/BrewBotApp.Application/Communication/Tools/Inventory/IInventoryToolAdapter.cs`: provider-independent typed port (`GetDetailedAsync`, `ListPackageHistoryAsync`, `RecordReceiptAsync`).
- `server/src/BrewBotApp.Application/Communication/Tools/Inventory/InventoryToolAdapter.cs`: constructor-injected adapter using `IInventoryQueries`, `IInventoryPackageQueries`, `IInventoryReceiptCommands`, and `IApplicationActorContext`; enforces pre-cancelled token, actor authentication/mutation access, non-null inputs, and non-blank `idempotencyKey` before delegating and returning unchanged Application results.
- `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs`: added single scoped registration `services.AddScoped<IInventoryToolAdapter, InventoryToolAdapter>()`.
- `server/tests/BrewBotApp.Application.Tests/Communication/Tools/Inventory/RecordingInventoryServices.cs`: recording interface doubles and stub actor context.
- `server/tests/BrewBotApp.Application.Tests/Communication/Tools/Inventory/InventoryToolAdapterTests.cs`: 13 xUnit tests covering detailed queries, empty filters, two-package selection and not-found propagation, receipt forwarding/replay/optional nulls/punctuation/failure, empty and read-only actor guards, pre-cancelled tokens, missing idempotency key, and constructor DI.

## Verification

- **Environment:** 16 logical CPUs, `Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, no PG.

### Behavioral RED
Command: `./scripts/run-task-gates.ps1 -OutDir .artifacts/p3inventoryport/red -Phase baseline -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryToolAdapterTests'`
- Build (`Release`, `-m`): PASS, 0 warnings, 0 errors, elapsed `46.48s`, exit `0`.
- Focused (`InventoryToolAdapterTests`): FAIL (intended RED), `1 passed / 12 failed / 0 skipped` (`executed=13`), elapsed `3.08s`, exit `1`. Reason: stub adapter methods threw `NotImplementedException`.
- Evidence: `.artifacts/p3inventoryport/red/summary.json`, `.artifacts/p3inventoryport/red/trx-focused/focused.trx`.

### Final Release Gate
Command: `./scripts/run-task-gates.ps1 -OutDir .artifacts/p3inventoryport/final -Phase final -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryToolAdapterTests'`
- Build (`Release`, `-m`): PASS, 0 warnings, 0 errors, elapsed `11.07s`, exit `0`.
- Focused (`InventoryToolAdapterTests`): PASS, `13 passed / 0 failed / 0 skipped` (`executed=13`), elapsed `3.07s`, exit `0`.
- Application (`BrewBotApp.Application.Tests`): PASS, `1431 passed / 0 failed / 0 skipped` (`executed=1431`), elapsed `3.96s`, exit `0`.
- Infrastructure (`BrewBotApp.Infrastructure.Tests`): FAIL, `3389 passed / 364 failed / 0 skipped` (`executed=3753`), elapsed `65.83s` (concurrent wall `65.82s`), exit `1`.
  - First failure: `BrewBotApp.Infrastructure.Tests.Postgres.ReadDatabaseManifestTests.ReadFixtureData_builds_expected_manifest` — `Migration source hash mismatch.` (and cascading `The BrewPlan fixture snapshot is stale.`). Log: `.artifacts/p3inventoryport/final/infra.log`.
- Evidence: `.artifacts/p3inventoryport/final/summary.json`, `.artifacts/p3inventoryport/final/trx-focused/focused.trx`, `.artifacts/p3inventoryport/final/trx-app/app.trx`, `.artifacts/p3inventoryport/final/trx-infra/infra.trx`.

## Limitations, Pending Checks & Cleanup

- **Blocker / Limitation:** The allowed edit to `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs` invalidates the committed read-fixture manifest hash (`read-fixtures.manifest.json`), causing 364 `Infrastructure.Tests` failures. Updating fixture manifests is outside the `P3-INVENTORY-PORT` file allowlist, so `tests_final` is reported as `false`.
- **Unselected checks:** No PostgreSQL/integration suites run (offline task, no DB changes). No formatting hook run (pre-commit only).
- **Cleanup:** No temporary files outside `.artifacts/p3inventoryport/`; no commits, pushes, or external calls made.
- **Stop confirmation:** All task writes and commands have stopped prior to `RESULT` publication.
