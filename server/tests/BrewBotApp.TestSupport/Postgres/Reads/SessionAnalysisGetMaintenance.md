# Session-Analysis Persistent GET Database Preparation (`session-analysis-v1`)

This procedure provisions a **separate** persistent read-only PostgreSQL generation for the
`session-analysis-v1` profile without activating it, modifying the active `actual-results-v1`
reader, or touching any existing database, backup, or prior registry record.

## Fixed paths (checkout-local, Git-ignored)

- **A (active reader, read-only preflight):** `.env.get-tests.local` (`actual-results-v1`)
- **B (separate `session-analysis-v1` reader):** `.artifacts/persistent-get-databases/session-analysis-v1/.env.get-tests.local`
- **Shared registry & lock:** `.artifacts/persistent-get-databases/` (`registry.json`, `*.stage.json`, `lifecycle.lock`)
- **Operation marker (scoped to B):** `.artifacts/persistent-get-databases/session-analysis-v1/operation-state.json`
- **Predecessor recovery marker (checked read-only):** `.artifacts/persistent-get-databases/actual-results-v1/operation-state.json`
- **Admin source (prepare only):** `./.env` (loaded strictly via `TestDatabaseSettings.FromSources(null, null, path)`)

## Pinned manifests

| Role | Profile | Tables | Migrations | Schema SHA-256 | Fixture SHA-256 |
| --- | --- | --- | --- | --- | --- |
| A (unchanged) | `actual-results-v1` | 33 | `20261007192548_InitialFullSchema`, `20261215090725_ActualResultInputs` | `3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8` | `7d4e8badfb5d3c5b3c045c8ee4709c8efc5d6660975c9a7d21685da463a2a8f7` |
| B (separate) | `session-analysis-v1` | 36 | `20261007192548_InitialFullSchema`, `20261215090725_ActualResultInputs` | `3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8` | `755b9574feb8e94c649e9f5e96be7d4b5546a184fca9a205e6608543fd57911c` |

## Commands (run from repository root)

### 1. Provision separate `session-analysis-v1` generation (no switch)

```powershell
$dll = 'server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll'
dotnet $dll prepare-session-analysis-get --env-file ./.env
```

- Only accepts `prepare-session-analysis-get --env-file ./.env`. No custom target path, refresh,
  activate, or rollback flags exist.
- Fails closed on conflicting environment overrides, off-root/reparse/tracked paths, unexpected
  files in `session-analysis-v1/`, unfinished registry stages, pending predecessor recovery, or
  existing `operation-state.json`.
- Verifies A (`actual-results-v1`, Ready in registry, explicit/effective reader match, SELECT-only
  live preflight) and pins B's 36-table manifest (including empty `usage_ledger_allocation`).
- Re-running when B already exists and passes every byte, identity, registry, same-server, and
  live SELECT check reuses B without reprovisioning.
- For entries matching both target hashes, each central and per-generation record must have a cleanup timestamp for `Failed` or `CleanedUp`, and none for `Ready`. Isolated creation also refuses unknown central fields and any reconciliation that would rewrite prior values, including OIDs. Inspect the original files rather than editing them to force provisioning.
- When B is absent and no `Ready` `session-analysis-v1` generation exists in the registry, creates
  one new generation using `ReadTestDatabaseProvisioner` with `expectedServerIdentity` matching A,
  `skipBroadRecovery: true`, `acquireLifecycleLock: false`, `PrepareAsync(refresh: true)`, and
  `SessionAnalysisGetSeed`.
- Verifies returned provisioned identity vs published B vs registry vs live B, revalidates A, and
  clears only B's own `operation-state.json` marker on success.

### 2. Child-only GET verification against B (without switching active A)

Pass `BREWBOT_TEST_READ_ENV_FILE` **only** to the child process (never persist in user/machine
environment or modify root `.env.get-tests.local`):

```powershell
$reader = '.artifacts/persistent-get-databases/session-analysis-v1/.env.get-tests.local'
powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1 -ReadEnvFile $reader -Configuration Release -NoBuild -Scenarios fixture.profile
```

## Stale / interrupted state recovery & limitations

- Before transitioning a new generation to `Ready`, `operation-state.json` records
  `PrepareReadyUnpublished`. On interruption or verification failure, no database is dropped, no
  registry entry is removed, and `operation-state.json` is retained to block duplicate creation.
- Even without a marker, `ExistingReadyTargetWithoutSettings` blocks provisioning a second
  `session-analysis-v1` database when a `Ready` entry already exists in `registry.json`.
  Reuse and post-publication checks also reject a second unlinked Ready generation.
- Manual inspection steps: do not delete A, B, `registry.json`, or `operation-state.json`; inspect
  the marker metadata (no secrets are stored), verify live state with SELECT-only checks, reconcile
  the published file explicitly, and remove `operation-state.json` only after confirming consistency.
- `usage_ledger_allocation` is intentionally empty (`rowCount=0`, SHA-256
  `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855`); populated allocation rows
  remain a documented coverage gap for a future profile.
- Success and failure output never print database names, role names, generation IDs, passwords,
  connection strings, nonces, or raw exception messages.
