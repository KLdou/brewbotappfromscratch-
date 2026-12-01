# Brew measurement fixture profile registration implementation plan

**Task** — `PREP-MEASURE-GET-01C` on `feat/application`, baseline `4ceb1ebc240353cef07c86d4e957bf376366b692`. Antigravity implements the task in the primary checkout and owns behavioral tests and RED → GREEN. Codex independently accepts and commits the result.

**Goal** — register `brew-measurement-v1` with a reproducible 29-table manifest. Before fixture rollout, the current `brew-session-detail-v1` store must pass its existing GET checks and refuse selection of the measurement profile.

**Architecture** — extend the existing closed fixture registry and SELECT-only verification chain. Reuse the accepted measurement data, encoders, projections and manifest composition. This task operates in TestSupport and verification tooling.

[Accepted measurement profile data](2026-12-01-brew-measurement-profile-data.md) · [Predecessor registration](2026-11-30-brew-session-detail-profile-registration.md) · [Active fixture rollout](../reports/2026-12-01-brew-session-detail-maintenance-execution-codex.md) · [Targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md)

## Registration and manifest

- [ ] Add `ReadFixtureProfiles.BrewMeasurementId` with exact value `brew-measurement-v1`. Resolve only this spelling in the ordinal registry, associate it with `brew-measurement-fixtures.manifest.json`, and dispatch `GenerateExpectedManifest` to its profile. Preserve the baseline default, the earlier registrations and rejection of blank, whitespace-padded, unknown and case-variant IDs. The settings parser and publisher already use this registry.
- [ ] Add internal sealed `BrewMeasurementReadFixtureProfile : IReadFixtureProfile`. Follow the session-detail profile's expected-asset lookup in output and repository paths. `GenerateCurrentExpectedManifest` uses `BrewMeasurementFixtureProfileData.ComputeTableManifests()` and the baseline schema and migrations. `LoadExpectedManifest` uses the fixed asset and compares it with generation from current source. Missing or stale assets must fail closed. `CreateCurrentManifest` checks explicit inputs, preserves the supplied schema and migrations and hashes the supplied observed table facts. The schema SHA-256 is `599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b`. The independent aggregate data SHA-256 is `ea1ea896af7f25f9d47515c43242a37ed977830c007d7d662713ed9ab89ee53a`, derived from the 24 unchanged session-detail entries and the five reviewed count/digest tuples in the accepted measurement plan.
- [ ] In `ComputeLiveTableManifestsAsync`, observe cancellation before the null connection guard. Reuse the open caller-owned Npgsql connection when invoking `BrewSessionDetailReadFixtureProfile.ComputeLiveTableManifestsAsync` and when using `BrewBotDbContext` with `contextOwnsConnection: false`. Await the accepted `Measurements`, `Revisions`, `Corrections`, `Selections` and full `BrewSessionDetailFixtureQueries.Operations` projections sequentially on that connection with the caller token. Pass all observed rows and predecessor manifests to `BrewMeasurementFixtureProfileData.Compose`. Preserve real counts and digests even when they differ from the expected snapshot. This path has SELECT-only access and leaves the connection with its caller.
- [ ] Append the following five exact paths to the existing ordered 18-path session-detail source closure. Keep the baseline source fingerprint and existing ordinal framing algorithm. The write-side fixture batch remains outside expected/observed manifest generation.

  - `Fixtures/Reads/BrewMeasurementFixtureData.cs`
  - `Fixtures/Reads/BrewMeasurementFixtureEncoder.cs`
  - `Fixtures/Reads/BrewMeasurementFixtureProfileData.cs`
  - `Postgres/Reads/BrewMeasurementFixtureQueries.cs`
  - `Postgres/Reads/BrewMeasurementReadFixtureProfile.cs`

- [ ] Before refreshing source hashes, preserve the exact baseline bytes of `brew-session-detail-fixtures.manifest.json` in `brew-session-detail-fixtures.pre-measurement.manifest.json`. The archive SHA-256 must equal `5a003ce9022cc28a4b43a62f651898ae613fc1c264eb90e634597fa4c72b0312`. Extend the existing byte-preservation rules in `.gitattributes` to the new archive and candidate. Copy both new assets to build output with `PreserveNewest`.
- [ ] The shared registry and fingerprint changes affect three existing current manifests. Update only the `fixtureSourceSha256` token of `brew-plan-fixtures.manifest.json`, `brew-plan-resources-fixtures.manifest.json` and `brew-session-detail-fixtures.manifest.json`. Keep their remaining bytes, including table counts, data hashes, schema and migration fields. Preserve the baseline manifest and all earlier archives byte-for-byte. Generate the candidate from final formatted source with `generate-manifest --fixture-profile brew-measurement-v1`. Reproduce it in an isolated output path and compare the bytes with the checked-in candidate.
- [ ] Extend only the protected filename list in `Program.cs`'s `generate-manifest` branch with the candidate and archive names. The candidate can write its exact filename. The baseline and other profiles must refuse either new filename, including case variants. The archive is never a valid output target. Preserve the existing option for a custom baseline filename. Exercise these cases in temporary mirror paths.

## Behavioral tests

- [ ] Write tests first in the allowed test paths. Confirm actual assertion RED for exact registration, manifest asset/closure and protected names. For downstream assertions that need registration to compile or reach an assertion, use minimal scaffolds without the final behavior. Keep preexisting tests and their expectations. Record the RED commands, exit codes, failure reasons and discovery counts. Compilation errors and unavailable infrastructure are insufficient evidence.
- [ ] Assert all 29 names in ordinal order, the unchanged 24 entries against the committed session-detail manifest and the five exact reviewed table counts and digests. Assert the aggregate data digest, bundled bytes and schema/migration provenance. Check byte-for-byte regeneration, exact archive hash and the three predecessor manifests against their baseline bytes after normalizing only the source token. Exercise stale fixture-source rejection through the established disconnected mirror tests, including representative measurement encoder and query changes. Independently frame all 23 source paths to detect an omitted file. Verify observed drift survives `CreateCurrentManifest` and exercise the cancellation/null guards without opening a connection.
- [ ] Add one method to `fixture.profile` that exercises measurement/session-detail noninterchangeability using the existing SELECT-only preflight test helper. On the current store it must resolve the registered measurement profile and reject the store via the privilege or fixture-drift gate. An unsupported profile, missing/stale candidate manifest or invalid configuration cannot count as the expected refusal. Keep the check meaningful after a future measurement rollout by rejecting the session-detail predecessor when the measurement profile is active. Register exactly that method in the scenario catalog and keep the current tests. The shared preflight affects all 15 active GET scenarios, so the run must cover all 104 catalogued methods after the addition. Positive live verification of the 29-table measurement dataset is deferred to the separate rollout.

## Complete executor write scope

- `.gitattributes` (two new manifest paths)
- `server/tests/BrewBotApp.TestSupport/BrewBotApp.TestSupport.csproj` (two new output assets)
- `server/tests/BrewBotApp.TestSupport/Program.cs` (protected manifest filenames)
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewMeasurementReadFixtureProfile.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadFixtureProfiles.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadFixtureProfileSourceFingerprint.cs`
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-measurement-fixtures.manifest.json`
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-session-detail-fixtures.pre-measurement.manifest.json`
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-plan-fixtures.manifest.json` (source token)
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-plan-resources-fixtures.manifest.json` (source token)
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-session-detail-fixtures.manifest.json` (source token)
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewMeasurementReadFixtureProfileTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadFixtureSourceDriftTests.cs` (additional cases)
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/ReadFixtureProfileReadTests.cs` (additional case)
- `artifacts/reusable/get-test-scenarios.json` (one additional case)
- `docs/superpowers/reports/2026-12-01-brew-measurement-profile-registration-antigravity.md`

Fixture writes and rollout, maintenance CLI and recovery implementation, database schema changes, Application queries and tool cards are separate work. Use only the existing persistent GET reader from `.env.get-tests.local`. Refuse process or user connection, generation or profile overrides. Preserve its bytes and validate the expected `brew-session-detail-v1` setting without displaying secrets. Existing local changes belong to the user. Keep all writes in the listed files or the task's ignored evidence directory. The executor leaves staging, committing, merging and pushing to Codex and the user under the repository policy.

## Verification and report

- [ ] After GREEN source edits, run the style sequence below. Build TestSupport as needed to generate the manifests from final formatted source and then perform one final Release solution build after asset changes. Run the selected Infrastructure and GET checks concurrently against that build. Use TRX and redacted logs under `.artifacts/prep-measure-get-01c/` or the runner's ignored output roots. Check that every selected method ran and record actual counts, failures/skips, CPU and parallelism settings and elapsed times. No mutating integration or round-trip suite is selected.

```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1
dotnet build server/BrewBotApp.slnx -c Release -m
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewMeasurement|FullyQualifiedName~BrewSessionDetail|FullyQualifiedName~BrewPlanResourcesFixtureProfileTests|FullyQualifiedName~ReadFixtureProfile|FullyQualifiedName~ReadFixtureSourceDriftTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
powershell -NoProfile -NonInteractive -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'inventory.summary,inventory.detailed,inventory.packages,inventory.reservations,canonical.search,recipes.list,recipes.detail,equipment.list,equipment.detail,fixture.profile,plans.list,plans.resources,sessions.list,sessions.detail,plans.detail' -EnvFile .env.get-tests.local -NoBuild
git diff --check
```

- [ ] Report exact commands and results, RED and GREEN evidence, changed files, the generated data/source hashes and byte checks, limitations and cleanup. Remove verified task-owned temporary output that acceptance does not need and list retained evidence with reasons. Stop all task commands and writes. In manual mode return the task ID, status, absolute report path and confirmation that commands and writes stopped.
