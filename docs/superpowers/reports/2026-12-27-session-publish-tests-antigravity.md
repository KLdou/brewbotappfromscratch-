# P2-SESSION-PUBLISH-TESTS — Antigravity Report

- Task: `P2-SESSION-PUBLISH-TESTS` (`seq=769 -> 770 -> RESULT`, baseline `2277f82`, branch `feat/application`)
- Session: `cc8ffed1-c995-4960-a96a-1085f478f736`
- Status: completed (offline test-only extension; no production edits, DB, integration, provisioning, Git index edits, or commits)
- `tests_final`: `true`

## Changes (allowlist only)

- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetMaintenanceTests.cs` (`+492/-175`):
  - **Callback order matches real `ReadTestDatabaseProvisioner`**: added `PublishReadyEntryB` helper and updated every simulation (including interrupted publication) to persist `AclConfigured`, invoke `request.OnReadyBeforePublish(entryB)` with the `Ready` candidate while asserting `AclConfigured` is still persisted, then save `Ready`, then publish `TargetSettingsPathB`.
  - **Interrupted publication split at both gaps**: replaced single test with theory `Interrupted_publication_retains_recovery_marker_and_blocks_retry` covering `(false, "AclConfigured")` and `(true, "Ready")`; verified `provision` / `ProvisionFailed`, recovery marker fields (`Operation`, `PhasePrepareReadyUnpublished`, `OldGeneration`, `NewGeneration`), `TargetSettingsPathB` absent, prior `A` record and bytes preserved, retry refused with `recovery` / `UnresolvedRecoveryState`, marker/registry unchanged, and no repeat provisioning (`provisionCalls == 1`).
  - **Independent `FakeReader`**: removed `registryDirectory` dependency and all `ReadDatabaseRegistry.FindEntry` calls; injected live identities explicitly and recorded `(Generation, FixtureProfileId, SchemaSha256, FixtureSha256)` calls, asserting exact `A/B/A` sequence on provision and `A/B` on reuse.
  - **Live-identity mismatch tests**: added tests varying only live identity returned by `FakeReader` with matching registry/settings for A (`validate-a` / `LiveIdentityMismatch` on `DatabaseOid`, `OwnershipNonce`, `FixtureSha256`), existing B reuse (`validate-existing-b` / `LiveIdentityMismatch` on `ReaderRoleOid`, `ServerIdentity`, `SchemaSha256`), provisioned B (`verify-published-b` / `LiveIdentityMismatch`, marker retained), and revalidated A (`revalidate-a` / `LiveIdentityMismatch`, marker retained).
  - **Server vs OID collision split**: split into `Refuses_existing_b_on_different_server` (`validate-existing-b` / `ServerIdentityMismatch`) and `Refuses_existing_b_on_same_server_oid_collision` theory for database OID and reader role OID separately (`validate-existing-b` / `GenerationIdentityCollision`), preserving A, B, and registry.

## Verification

- Logical CPUs: `16`; build: `Release -m`; tests: `--no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` (`Start-Job` concurrent runners for full suites, explicit `.exit` files).
- Test-only task (no artificial RED; no production defect found).
- Evidence root: `.artifacts/session-publish-tests-769/final/`
- Style/format (`dotnet tool restore`, `dotnet format style ... --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`, `dotnet csharpier format .`, `./scripts/check-code-style.ps1`): Passed, `80.8s`, exit `0` (`style.log`, `style.exit`).
- `git diff --check`: Passed, exit `0` (`diff-check.log`, `diff-check.exit`).
- Build `Release -m`: Passed (`0` warnings, `0` errors), `15.35s`, exit `0` (`build.log`, `build.exit`).
- `SessionAnalysisGet` (focused): Passed, `73/0/0` (73 executed), `16.64s`, exit `0` (`focused.log`, `focused.exit`, `trx-focused/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_21_45_04_net10.0.trx`).
- `Application.Tests`: Passed, `1303/0/0` (1303 executed), `4.77s`, exit `0` (`app.log`, `app.exit`, `trx-app/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_21_45_22_net10.0.trx`).
- `Infrastructure.Tests`: Passed, `3222/0/0` (3222 executed), `214.96s`, exit `0` (`infra.log`, `infra.exit`, `trx-infra/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_21_45_23_net10.0.trx`). Concurrent wall: `216.87s`.

## Gaps, cleanup, and stop confirmation

- Unselected/deferred: live PostgreSQL/integration tests and real `.env` checks (offline test-only scope).
- Evidence retained under `.artifacts/session-publish-tests-769/` through review.
- Temporary test directories disposed via `IDisposable`. Pre-existing untracked files untouched.
- No code/test/build/config edits occurred after the final build and test runs.
- All writes and commands for this task have stopped.

## Codex acceptance 772
Reviewed marker-first ordering at both crash points, persisted stage and retry assertions, OID collisions, independent live identities and manifest calls. Gemini tests_final=true, style, Release build and runners exit 0; TRX App 1303/0/0, Infra 3222/0/0, focused 73/0/0. Offline tests only; no Codex rerun.
Removed scoped session-publish-tests-769 evidence after review.
