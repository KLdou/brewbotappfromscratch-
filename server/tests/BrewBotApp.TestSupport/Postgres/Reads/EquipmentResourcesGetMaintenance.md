# Equipment-Resources Persistent GET Database Preparation (`equipment-resources-v1`)

This procedure provisions a **separate** persistent read-only PostgreSQL generation for the
`equipment-resources-v1` profile without activating it, modifying the active `actual-results-v1`
reader (A) or `session-analysis-v1` reader (B), or touching any existing database, backup, or prior
registry record.

## Fixed paths (checkout-local, Git-ignored)

- **A (active reader, read-only preflight):** `.env.get-tests.local` (`actual-results-v1`)
- **B (predecessor `session-analysis-v1` reader, preserved read-only if present):**
  `.artifacts/persistent-get-databases/session-analysis-v1/.env.get-tests.local`
- **C (separate `equipment-resources-v1` reader):**
  `.artifacts/persistent-get-databases/equipment-resources-v1/.env.get-tests.local`
- **Shared registry & lock:** `.artifacts/persistent-get-databases/` (`registry.json`, `*.stage.json`, `lifecycle.lock`)
- **Operation marker (scoped to C):**
  `.artifacts/persistent-get-databases/equipment-resources-v1/operation-state.json`
- **Predecessor recovery markers (checked read-only):**
  - `.artifacts/persistent-get-databases/actual-results-v1/operation-state.json`
  - `.artifacts/persistent-get-databases/session-analysis-v1/operation-state.json`
- **Admin source (prepare only):** `./.env` (loaded strictly via `TestDatabaseSettings.FromSources(null, null, path)`)

## Pinned manifests

| Role | Profile | Tables | Migrations | Schema SHA-256 | Fixture SHA-256 |
| --- | --- | --- | --- | --- | --- |
| A (unchanged) | `actual-results-v1` | 33 | `20261007192548_InitialFullSchema`, `20261215090725_ActualResultInputs` | `3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8` | `7d4e8badfb5d3c5b3c045c8ee4709c8efc5d6660975c9a7d21685da463a2a8f7` |
| B (unchanged) | `session-analysis-v1` | 36 | `20261007192548_InitialFullSchema`, `20261215090725_ActualResultInputs` | `3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8` | `755b9574feb8e94c649e9f5e96be7d4b5546a184fca9a205e6608543fd57911c` |
| C (separate) | `equipment-resources-v1` | 39 | `20261007192548_InitialFullSchema`, `20261215090725_ActualResultInputs` | `3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8` | `cbcbad9374a03ed0c619a0712adfaa5d6fd91714bba90a4c2b1b96da0a5e8506` |

## Commands (run from repository root)

### 1. Provision separate `equipment-resources-v1` generation (no switch)

```powershell
$dll = 'server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll'
dotnet $dll prepare-equipment-resources-get --env-file ./.env
```

- Only accepts `prepare-equipment-resources-get --env-file ./.env`. No custom target path, refresh,
  activate, or rollback flags exist.
- Fails closed on conflicting environment overrides, off-root/reparse/tracked paths, unexpected
  files in `equipment-resources-v1/`, unfinished registry stages, pending predecessor recovery
  (A or B), or existing `operation-state.json`.
- Verifies A (`actual-results-v1`, Ready in registry, explicit/effective reader match, SELECT-only
  live preflight), verifies B (`session-analysis-v1`) read-only if present, and pins C's 39-table
  manifest (adding `user_settings`, `brew_equipment_use`, `reservation_event` over `session-analysis-v1`,
  including empty `usage_ledger_allocation`).
- Re-running when C already exists and passes every byte, identity, registry, same-server,
  distinct-generation, and live SELECT check reuses C without reprovisioning.
- When C is absent and no `Ready` `equipment-resources-v1` generation exists in the registry, creates
  one new generation using `ReadTestDatabaseProvisioner` with `expectedServerIdentity` matching A,
  `skipBroadRecovery: true`, `acquireLifecycleLock: false`, `PrepareAsync(refresh: true)`, and
  `EquipmentResourcesGetSeed` (layered over `SessionAnalysisGetSeed`).
- Verifies returned provisioned identity vs published C vs registry vs live C, revalidates A (and B
  if present), verifies A and B files stayed unchanged, and clears only C's own
  `operation-state.json` marker on success.

### 2. Child-only GET verification against C (without switching active A)

Pass `BREWBOT_TEST_READ_ENV_FILE` **only** to the child process (never persist in user/machine
environment or modify root `.env.get-tests.local`):

```powershell
$reader = '.artifacts/persistent-get-databases/equipment-resources-v1/.env.get-tests.local'
powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1 -ReadEnvFile $reader -Configuration Release -NoBuild -Scenarios fixture.profile
```

## Stale / interrupted state recovery & limitations

- Before transitioning a new generation to `Ready`, `operation-state.json` records
  `PrepareReadyUnpublished`. On interruption or verification failure, no database is dropped, no
  registry entry is removed, and `operation-state.json` is retained to block duplicate creation.
- Even without a marker, `ExistingReadyTargetWithoutSettings` blocks provisioning a second
  `equipment-resources-v1` database when a `Ready` entry already exists in `registry.json`.
  Reuse and post-publication checks also reject a second unlinked Ready generation.
- Manual inspection steps: do not delete A, B, C, `registry.json`, or `operation-state.json`;
  inspect the marker metadata (no secrets are stored), verify live state with SELECT-only checks,
  reconcile the published file explicitly, and remove `operation-state.json` only after confirming
  consistency.
- Success and failure output never print database names, role names, generation IDs, passwords,
  connection strings, nonces, or raw exception messages.
