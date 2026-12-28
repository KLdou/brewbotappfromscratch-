# P2 Measurement Races 8.7 — Luna

## Review and coverage

- Reviewed `ExternalReview/brewbot-review-9ce6e3405665.md:67–73` against the Slice 8A PostgreSQL tests and repository locks. The existing different-key race still expects one success and one conflict. The same-key test covered response replay identity, but did not verify persisted event/audit/revision counts or session version. The settings/calibration case held the account then equipment advisory locks and committed both changes atomically; separate known-order commits had no intermediate-state test.
- Updated only `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/BrewMeasurementSlice8ADatabaseTests.cs`.
- The atomic settings/device transaction case now sets up and checks the old valid pair, uses account-then-equipment lock order, forces Record to contend using bounded `TaskCompletionSource` coordination (no sleeps), and checks its post-commit observation and persisted after-state.
- Added a real command sequence that commits settings first, records the intermediate UTC + old calibration pair, commits device calibration second, then records UTC + new calibration. This accepts the actual ordered intermediate, not a reversed pairing.
- Strengthened concurrent identical owner/key Record coverage: two successes, exactly one replay, identical operation/measurement/revision IDs, version advanced from 1 to 2 in both results and persisted session, and one persisted operation, revision, event, and audit row. The operation is located by `(ownerId, idempotencyKey)` and its persisted ID is checked against the returned ID; revision/event counts are scoped to session + measurement. The different-key conflict test remains unchanged.
- C1 correction: confirmed `SeedSessionAsync` creates settings at concurrency version 1 and `AccountWriteRepository` returns `Conflict(ExpectedConcurrencyVersion)` when an existing settings row is updated with a null version. The settings-first command now passes version `1L`. The sequence relies on seeded valid Europe/Minsk + SG/Hydrometer settings and an owned hydrometer at offset `-0.002`; settings selects that device and valid UTC before the intermediate Record; calibration then updates device version 1 to `-0.004`; the two Record commands use distinct keys and session versions 1 then 2.

## Verification and limitations

- C1 rebuild: `dotnet build server/tests/BrewBotApp.Postgres.IntegrationTests/BrewBotApp.Postgres.IntegrationTests.csproj -c Release` — passed, 0 warnings/errors.
- C1 discovery: `dotnet test server/tests/BrewBotApp.Postgres.IntegrationTests/BrewBotApp.Postgres.IntegrationTests.csproj --no-build -c Release --list-tests` — exited 0. Confirmed discovery of the same-key, separate-commit, and atomic settings/calibration Slice 8A tests. No PostgreSQL integration test was executed; database behavior remains pending a separately authorized owned-database run.
- No production code, configuration, or database was changed. No staging or commit. All commands and writes stopped.
