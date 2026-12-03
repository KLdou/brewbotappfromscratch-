# Inventory history profile data plan

**Task** `PREP-INV-HISTORY-01B` on `feat/application` at `f350e569b5574d87aee0d616b653a89f57f49db1` in `D:\Projects\brewbotappfromscratch`.

**Goal** Prepare the manifest composition and Npgsql SELECT projection for a future `inventory-history-v1` fixture profile. The executor owns behavioral tests and RED/GREEN. Codex owns independent acceptance and the commit.

**Sources** [Accepted fixture data](2026-12-03-inventory-history-fixtures.md), [predecessor composition](2026-12-01-brew-measurement-profile-data.md), [transaction schema](../../architecture/schema/modules/05-inventory.md#inventory_transaction), [targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md), and committed `brew-measurement-fixtures.manifest.json`.

## Contract

1. Add public static `InventoryHistoryFixtureEncoder.EncodeTransaction(InventoryTransactionRow row)` returning `string`. Reject null with `ArgumentNullException`. Use `DeterministicRowEncoder.EncodeRow` on the exact eleven physical fields in schema order (`Id`, `UserId`, `InventoryItemId`, `OperationId`, `LineNumber`, `Kind`, `AmountDelta`, `CorrectionOfId`, `OccurredAt`, `Reason`, `CreatedAt`). Preserve signed decimal values, nulls, UTC-normalized timestamps and verbatim reasons. Use `BrewSessionDetailFixtureEncoder.EncodeOperation` unchanged for operation rows.
2. Add public static `InventoryHistoryFixtureQueries.Transactions(BrewBotDbContext context)` returning `IQueryable<InventoryTransactionRow>`. Reject null context. Use `AsNoTracking()` and explicit scalar projection of all eleven fields into the persisted row shape. This is whole-table fixture preflight, including every owner's rows, with no filters, ordering, navigation loads, or joins. Do not materialize it or open a connection here. The later profile reuses the existing full-table `BrewSessionDetailFixtureQueries.Operations(context)` projection.
3. Add public static `InventoryHistoryFixtureProfileData` with `ComputeTableManifests()` and `Compose(IReadOnlyList<ReadTableManifest> predecessor, IEnumerable<DomainOperationRow> operations, IEnumerable<InventoryTransactionRow> transactions)`, both returning `IReadOnlyList<ReadTableManifest>`. Use the predecessor's `BrewMeasurementFixtureProfileData.ComputeTableManifests()`. For the expected case concatenate `ReadFixtureData.CreateOperations()`, `BrewSessionDetailFixtureData.CreateOperations()`, `BrewMeasurementFixtureData.CreateOperations()` and `InventoryHistoryFixtureData.CreateOperations()`. Use `InventoryHistoryFixtureData.CreateTransactions()` for the new ledger table. Do not change a predecessor or maintenance path to share logic in this slice.
4. Reject null arguments and a malformed predecessor as in `BrewMeasurementFixtureProfileData`. The predecessor must have 29 entries with nonblank distinct ordinal table names including `domain_operation` and excluding `inventory_transaction`. A null entry, duplicate, wrong count, missing operation table or collision is `ArgumentException` on `predecessor`. Preserve the other 28 entries exactly, including observed drift. Replace `domain_operation` and add `inventory_transaction`, returning all 30 entries ordinally sorted by table name. Encode the supplied rows, sort encodings ordinally, join with LF and no trailing LF, and hash UTF-8 with lowercase SHA-256. Use actual counts and retain duplicate supplied rows. Use only supplied observations in `Compose` even when empty, altered or extended.
5. For the fixed dataset expect 28 `domain_operation` rows and six `inventory_transaction` rows. The independently derived six-row ledger content SHA-256 is `6b4f06cffcfc6069fc35a66ddb5b33c26764aa0f049afcd2f91203031ca62af1`. Confirm the operation digest by framing each of the predecessor's 22 full operation encodings and the six reviewed additions independently of `Compose`. Check the predecessor subset against its committed digest `e7db69f57dcce625d50e8fc53df6b6121776663dcd52494ebdc28ae3b472376b` before recording the combined digest in the handoff. This establishes the exact expected input to the later profile registration.

## Test-first acceptance

- [ ] Write tests first. Derive expected ledger encoding from the eleven schema columns. Cover independent distinct values, typed nulls, signed decimals, omitted physical time, and a timestamp with a nonzero offset. Test 30 sorted table names and 28 exact pass-through manifests against the committed predecessor asset, both row counts and digests, input order independence, null guards and malformed predecessor cases. Verify exact table counts and changed hash on altered rows and empty, removed and duplicate supplies. Test that drift in untouched tables survives. For disconnected SQL translation, use Npgsql against a closed connection. Check complete table and column identity, no filters or joins, no tracking and a still-closed connection. Use compiling incomplete scaffolds that give behavioral assertion RED across all three components. Record actual failures before implementing each component.
- [ ] Implement the three components, then run the final format, build and offline tests below. Preserve RED and GREEN logs for acceptance in ignored `.artifacts/inventory-history-profile-data/`. Record exact commands, test counts, exits, run times, processor count, checked scope, gaps and cleanup. No integration checks are selected because the new query is disconnected and has no registered caller. Report the distinction between SQL translation and live database evidence.

```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format server
powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1
dotnet csharpier check server
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore
dotnet build server/BrewBotApp.slnx -c Release -m
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~InventoryHistoryFixture|FullyQualifiedName~BrewMeasurementFixtureProfileDataTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
git diff --check
```

## Exact write scope

- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/InventoryHistoryFixtureEncoder.cs`
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/InventoryHistoryFixtureProfileData.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/InventoryHistoryFixtureQueries.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/InventoryHistoryFixtureProfileDataTests.cs`
- `docs/superpowers/reports/2026-12-03-inventory-history-profile-data-antigravity.md`

Read `AGENTS.md`, `GEMINI.md` and both collaboration documents, and use Context7 first for library questions. Keep existing root `Calculators/` findings out of scope. Preserve all existing source and manifests. Profile registration, CLI changes, GET preflight wiring, seed batches, database access and fixture refresh, Application, UI, and Git staging or commits are outside this assignment. Stop all commands and repository writes before publishing `RESULT` with the exact assigned report path and `commands_stopped=true`. Continue with shared scripted wait.

## Codex acceptance

Accepted the stopped [executor result](../reports/2026-12-03-inventory-history-profile-data-antigravity.md). Checked the eleven-column encoder and projection against the physical row and the owner-independent fixture purpose. Confirmed the 28 unchanged entries, the replaced operation count and digest and the added six ledger rows. The operation content SHA-256 is `803ebf825ed6ef4dc51056184291d54ace712050a35462dea832d1956faa5279`. Independently framing the 30 table facts yielded aggregate fixture SHA-256 `164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df`.

- Observed RED evidence for 7 assertion failures and 27 passes, then GREEN with all 34 passed. Independent Release build with bare `-m` took 2.663 s with zero warnings and errors. Independent filtered verification took 7.520 s and passed 34 tests with no failures or skips, on 16 logical processors using `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Server CSharpier and solution style diagnostics passed in 24.940 s combined. The executor reported the existing root findings in `Calculators/`. No GET caller or database was involved.
- Verified and removed this step's `red-infrastructure.txt` (`50175d222de981a992904d66c4bc17edc114d503a7b17f1c357888d9dea26a2b`) and `green-infrastructure.txt` (`e6bf16adcd6b77bc2d66a4b8cf57c42401e2dc9ee3efd3264795bd589f62d779`). Direct, separately verified operations also removed the two logs retained from `PREP-INV-HISTORY-01A` after its earlier compound cleanup command was rejected. Both empty task directories were removed and verified absent.
