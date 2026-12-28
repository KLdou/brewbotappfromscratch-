# Actual-Results Persistent GET Database Maintenance (`actual-results-v1`)

This procedure provisions a separate persistent read-only PostgreSQL generation for the
`actual-results-v1` profile while preserving the existing `inventory-history-v1` generation,
its role, its registry record, and a reversible local reader switch.

## Fixed paths (checkout-local, Git-ignored)

- **A (active local reader):** `.env.get-tests.local`
- **B (new `actual-results-v1` reader):** `.artifacts/persistent-get-databases/actual-results-v1/.env.get-tests.local`
- **R (saved `inventory-history-v1` backup reader):** `.artifacts/persistent-get-databases/pre-actual-results/.env.get-tests.local`
- **Shared registry & lock:** `.artifacts/persistent-get-databases/` (`registry.json`, `*.stage.json`, `lifecycle.lock`)
- **Admin source (prepare only):** `./.env` (loaded via `TestDatabaseSettings.FromSources(null, null, path)` only)

## Pinned manifests

| Role | Profile | Tables | Migrations | Schema SHA-256 | Fixture SHA-256 |
| --- | --- | --- | --- | --- | --- |
| A (before) / R | `inventory-history-v1` | 30 | `20261007192548_InitialFullSchema` | `599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b` | `164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df` |
| B / A (after) | `actual-results-v1` | 33 | `20261007192548_InitialFullSchema`, `20261215090725_ActualResultInputs` | `3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8` | `7d4e8badfb5d3c5b3c045c8ee4709c8efc5d6660975c9a7d21685da463a2a8f7` |

## Commands (run from repository root)

### 1. Pre-check existing active reader (SELECT-only)

```powershell
powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1 -ReadEnvFile ./.env.get-tests.local -Configuration Release -NoBuild -Scenarios fixture.profile,plans.detail,inventory.history,inventory.freshness,inventory.matching
```

### 2. Provision separate `actual-results-v1` generation (admin `.env` only, leaves A unchanged)

```powershell
$dll = 'server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll'
dotnet $dll prepare-actual-results-get --env-file ./.env
```

- Verifies A (`inventory-history-v1`, Ready in registry, live SELECT preflight), checks no conflicting R/B or env overrides, and verifies admin server identity before creating any resource.
- Creates a new empty database (`bbget_<gen>`) and non-owner reader role (`bbgetr_<gen>`), applies both pinned migrations, seeds baseline + all 5 extension batches + OwnerC actual-result rows (with `SET CONSTRAINTS ALL IMMEDIATE`), configures least-privilege table-by-table `SELECT` ACLs, runs 14-step reader preflight, marks `Ready`, and publishes B.
- Never mutates A, never drops or modifies prior `Ready` generations, and never runs broad cleanup on other generations.
- Re-running when B is already completely valid and `Ready` reuses B without creating a duplicate.

### 3. Verify B independently before switching (SELECT-only)

```powershell
powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1 -ReadEnvFile ./.artifacts/persistent-get-databases/actual-results-v1/.env.get-tests.local -Configuration Release -NoBuild -Scenarios inventory.summary,inventory.detailed,inventory.packages,inventory.reservations,canonical.search,recipes.list,recipes.detail,equipment.list,equipment.detail,fixture.profile,plans.list,plans.resources,sessions.list,sessions.detail,sessions.progress,plans.detail,measurements.list,measurements.detail,inventory.history,inventory.freshness,inventory.matching
```

### 4. Activate B locally (reader-only, no admin, no DDL/DML)

```powershell
dotnet $dll select-actual-results-get activate
```

- Validates A and B, saves exact bytes of A to R (without overwriting a foreign file), validates R with the same reader, then guarded-replaces A with exact bytes of B, and re-verifies A.
- Repeated activation when A already matches B is idempotent and does not modify R.

### 5. Post-activation verification (both R and A remain SELECT-available)

```powershell
powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1 -ReadEnvFile ./.artifacts/persistent-get-databases/pre-actual-results/.env.get-tests.local -Configuration Release -NoBuild -Scenarios fixture.profile,inventory.history
powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1 -Configuration Release -NoBuild -Scenarios fixture.profile,plans.detail,measurements.detail,sessions.detail,inventory.history
```

### 6. Rollback to R (reader-only, preserves B, never runs migration Down)

```powershell
dotnet $dll select-actual-results-get rollback
```

- Requires valid R (`inventory-history-v1`, Ready in registry, live SELECT preflight). Invalid or missing R always blocks rollback.
- Verifies A matches B (refuses to touch an arbitrary third generation), restores exact bytes of R into A, preserves B, and re-verifies A.
- If B is unreachable/unavailable, rollback is still allowed only when A is byte-identical to B, both B and R are verified `Ready` in the registry, and R passes live validation; output reports `targetBAvailabilityVerified=False`. Only real transport/connectivity failures (such as `SocketException`, `TimeoutException`, or `EndOfStreamException` inside `NpgsqlException`) without server errors or cancellation qualify as unavailability; PostgreSQL server responses (`PostgresException`, including SQLSTATE `42501`/`28P01`/`42P01`), authentication/identity/schema failures, cancellations, and bare non-transport `NpgsqlException`/`IOException` block rollback.

## Recovery boundaries

- Operation phase markers are stored at `.artifacts/persistent-get-databases/actual-results-v1/operation-state.json` (never storing credentials, connection strings, or nonces).
- Before transitioning a new generation to `Ready`, `prepare-actual-results-get` writes `PrepareReadyUnpublished`. Even if interrupted without a marker after `Ready` is recorded in `registry.json` while B is absent, `prepare-actual-results-get` detects the existing `Ready` target generation (`ExistingReadyTargetWithoutSettings`), preserves it, and refuses to create a duplicate or delete any `Ready` database.
- **Manual-only boundary when `Ready` is recorded but B was never published or was lost:** Reader credentials are generated ephemerally in-process and are **not** stored in or recoverable from `registry.json`. If a crash or I/O failure occurs after `Ready` is recorded and before B is durably written (or if B is later lost), treat this as an interrupted manual-only operation requiring explicit operator approval for any remediation: `prepare-actual-results-get` will refuse to create a duplicate, will not delete the `Ready` generation, will not perform automatic repair, and will not introduce any separate credential store.
- Before clearing `PrepareReadyUnpublished`, `prepare-actual-results-get` verifies that the returned provisioned identity matches the published B file, its `Ready` registry entry, and live reader preflight across every identity field, and that paths, reparse-point checks, A, B, and R remained consistent before/after reading, after live validation, and before clearing the marker.
- Both `select-actual-results-get activate` and `select-actual-results-get rollback` compare file bytes and path/reparse-point invariants before and after reading, after live validation, before replacement, and before clearing the marker/returning success (guarded per-file checks without claiming an atomic multi-file filesystem transaction).
- **Replace-and-advance failure classification (`replace-a`):** Replacing A and advancing the recovery marker to `ActivateVerifyingA`/`RollbackVerifyingA` are guarded together. On any error (including post-replace cleanup failures or marker-save failures), paths are revalidated before observing A, external bytes are never overwritten, and the durable `ReplacingA` marker is never cleared:
  - If A is observed unchanged (`A == sourceA`), the specific pre-replace failure is retained (or `ReplaceNotApplied`).
  - If A is observed with the target bytes (`A == targetBytes`), the command reports `failure=ReplacedPendingVerification` so the operator knows A was switched without final verification and must inspect or safely retry without inferring authorship from equal bytes alone.
  - If A is observed with external bytes (`A != sourceA && A != targetBytes`), the command reports `failure=ActiveModifiedExternally` (or `SourceChangedBeforeReplace` when rejected before replacement).
  - If paths fail revalidation or A is missing/unreadable, the command reports `failure=ReplaceOutcomeUnconfirmed`.
- Both `select-actual-results-get activate` and `select-actual-results-get rollback` reject any unfinished (non-`Ready`/`Failed`/`CleanedUp`) registry stage and require strict phase, generation, and SHA-256 alignment before continuing from an interrupted state:
  - Activate phases (`ActivateBackupSaved`, `ActivateReplacingA`, `ActivateVerifyingA`) require `sourceASha256 == backupRSha256`, distinct `backupRSha256 != targetBSha256`, distinct `oldGeneration != newGeneration`, `R == backupRSha256`, `B == targetBSha256`, and phase-consistent `A` (`ActivateBackupSaved`: `A == R`; `ActivateReplacingA`: `A == R` or `A == B`; `ActivateVerifyingA`: `A == B`).
  - Rollback phases (`RollbackReplacingA`, `RollbackVerifyingA`) require `sourceASha256 == targetBSha256`, distinct `backupRSha256 != targetBSha256`, distinct `oldGeneration != newGeneration`, `R == backupRSha256`, `B == targetBSha256`, and phase-consistent `A` (`RollbackReplacingA`: `A == B` or `A == R`; `RollbackVerifyingA`: `A == R`).
- When A already equals verified R and no marker exists, rollback is a no-op even if B is absent. With an interrupted rollback marker, A, B, R, the marker itself and the matching Ready generations must still agree immediately before clearing it. This check does not require a live connection to B. A newly appeared marker blocks completion.
- If final verification fails, is cancelled, or detects loss, modification, or read-access errors (`IOException` / `UnauthorizedAccessException`) on B or R after replacing A, restoration uses an independent `CancellationToken.None` and restores **only A** from the verified in-memory pre-replace snapshot when A still matches the bytes published by this operation and paths pass reparse-point checks. Missing, locked/unreadable, or externally modified B/R files are treated as unverified content and are never read as a restore source, recreated, or overwritten. When B or R was lost, modified, or unreadable during final verification (alone or alongside a reader failure), the original conflict kind (`BackupChangedDuringVerification` for R / `TargetChangedDuringVerification` for B) and the recovery marker are preserved to block automatic retry even after any lock is released until manual inspection; when only a reader failure or cancellation occurred with intact, readable B and R, the marker is cleared after restoring A. Externally modified or unreadable A is never overwritten.
- Before restoration the selector records `ActivateRestoreFailed` or `RollbackRestoreFailed` as a manual-only intent. Either the published or the original A may still be present. Do not retry automatically. A crash before the intent is durable may leave `VerifyingA`; a restored A with this old phase also requires inspection. If writing the intent fails, the selector does not attempt restoration.
- Read `failure` and any `auxiliary` conflict alongside `compensation`: `Restored` confirms the original bytes, `SkippedExternalA` means A changed, `WriteFailed` means the restore did not complete reliably, and `Unconfirmed` means the state could not be verified. For the last three outcomes preserve all files and inspect manually. A failed command alone does not identify the active reader.
- **Manual inspection of ambiguous states (`UnresolvedRecoveryState`, `ActivateRestoreFailed`, `RollbackRestoreFailed`):**
  1. Do not delete or overwrite A, B, R, `registry.json`, or `operation-state.json` until inspected.
  2. Read `operation-state.json` to inspect `operation`, `phase`, `sourceASha256`, `targetBSha256`, `backupRSha256`, `oldGeneration`, and `newGeneration` (none contain secrets).
  3. Compute local SHA-256 hashes of A, B, and R (without printing file contents) and compare against `operation-state.json` to determine which file was externally modified or missing.
  4. Verify active/backup candidates via SELECT-only `verify-get-queries.ps1 -Scenarios fixture.profile` against the intended file, restore or preserve the intended file explicitly, and remove `operation-state.json` only after A, B, and R are confirmed consistent with `registry.json`.
- Temporary settings files are written and cleaned up inside `try/finally`, and creating new B or R uses atomic `File.Move(..., overwrite: false)` so concurrent files are never overwritten.
- Success and failure output never print database names, reader role names, generation IDs, passwords, connection strings, nonces, or file contents.

## Live acceptance boundary (reversible switch)

- Historical live acceptance verified `B` and `select-actual-results-get activate` against PostgreSQL, but did **not** execute a live `select-actual-results-get rollback` cycle; offline selector tests cover `activate -> rollback -> activate` on synthetic temporary files only and do not substitute for live PostgreSQL acceptance.
- When a future live reversible acceptance cycle is explicitly authorized (opt-in, local switching only, no migration `Down`, DDL, or DML):
  1. Run `select-actual-results-get activate`, verify exact bytes `A == B` with stable `B` and `R`, and run default-path GET (`verify-get-queries.ps1` without `-ReadEnvFile`) confirming the `actual-results-v1` identity.
  2. Run `select-actual-results-get rollback`, verify exact bytes `A == R` with stable `B` and `R`, and run default-path GET confirming the `inventory-history-v1` identity.
  3. Run `select-actual-results-get activate` again, verify exact bytes `A == B` with stable `B` and `R`, and run default-path GET confirming the `actual-results-v1` identity.

## Calibration write-path boundary (`actual-results-v1`)

- In the frozen `actual-results-v1` fixture (`ActualResultFixtureData`), OwnerC's hydrometer density revisions (`RevOg1`, `RevFg1`, `RevFg2`, `RevPreBoil1`, `RevOldPreBoil1`, `RevLegacy1`) have `CalibrationTemperatureC = 20` populated manually without an owned `MeasurementDevice` (`DeviceId = null`, `DeviceNameSnapshot = null`).
- Normal application writes (`RecordAsync`) copy `CalibrationTemperatureC` only from an active owned measurement device; an explicit `Method = "Hydrometer"` write without `DeviceId` persists `CalibrationTemperatureC = null` and yields `Unavailable` (`MissingCalibrationTemperature`).
- Therefore, `actual-results-v1` fixture and seed parity verify arithmetic and read/seed parity on the frozen snapshot only — they do **not** prove a reachable deviceless hydrometer write path. The Slice 8B PostgreSQL command test exercises both write paths (compiled only in this review). Offline `BrewMeasurementCorrectionServiceTests` verify the calculation contrast, keeping the frozen `actual-results-v1` identities unchanged.
