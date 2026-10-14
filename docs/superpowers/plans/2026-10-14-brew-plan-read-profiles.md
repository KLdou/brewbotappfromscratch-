# PREP-PLAN-GET-01C — select and verify BrewPlan read fixture profiles

> Implementer: Luna/native, `gpt-6-luna`, reasoning `high`, isolated context; one bounded task.
> After stopped implementation and fresh gates, Codex dispatches two independent `gpt-6.1-sol`
> reviewers of code added2026-10-13/14 (Europe/Minsk), per the user's explicit request.

**Goal:** Select a matched expected manifest, source fingerprint and SELECT-only verifier for the
accepted BrewPlan fixture dataset while preserving the existing16-table GET database/default.
**Architecture:** Closed trusted test configuration, interface-based profile composition and five
explicit untracked scalar projections. Profiles are test tooling, not Application feature flags.
**Sources:** original requirements35–39/77, fresh-start/UI decisions/read-models, accepted query
boundaries and fixture core/composition plans/reports. Baseline `eb1a1f9c68ffd071a2fdc9b4c47d88c12fe9219d`,
primary feat/application; working session31577e17-e018-4467-8223-3612192a31a8.

## Exact scope and paths

Create under `server/tests/BrewBotApp.TestSupport/Postgres/Reads/`:
`IReadFixtureProfile.cs`, `ReadFixtureProfiles.cs`, `BaselineReadFixtureProfile.cs`,
`BrewPlanReadFixtureProfile.cs`, `BrewPlanFixtureQueries.cs`, `ReadFixtureProfileSourceFingerprint.cs`,
`ReadFixtureProfiles.md`. Create fixed snapshot
`server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-plan-fixtures.manifest.json`.

Modify only `ReadTestDatabase.cs`, `ReadTestDatabaseSettings.cs`, `ReadSettingsPublisher.cs` in that
directory, TestSupport `Program.cs` (pure generate-manifest branch only) and its csproj (copy asset).
Report `docs/superpowers/reports/2026-10-14-brew-plan-read-profiles-luna.md`.
Codex owns frozen `ReadFixtureProfileTests.cs` / `BrewPlanFixtureProjectionTests.cs` in Infrastructure
Postgres tests and `Queries/ReadFixtureProfileReadTests.cs` in Get.IntegrationTests, plan/RED report.

Do not change accepted baseline/core/composition factories/IDs/encoder, baseline/default/predecessor
manifest bytes, models/mapping/schema/migrations/dependencies, provisioners/registry/updaters,
prepare-get-database admin branch, application scenarios/DI/tool catalog or other existing tests.
No seed/refresh/grants/create/drop/migration/admin connection or any database/role/pool cleanup.
Keep user AGENTS deletions and untracked infrastructure review; preserve actual ignored settings.

## Contracts

```csharp
interface IReadFixtureProfile
{
    string Id { get; }
    ReadDatabaseManifest LoadExpectedManifest();
    ReadDatabaseManifest CreateCurrentManifest(string schemaSha256,
        IEnumerable<string> migrations, IEnumerable<ReadTableManifest> tables);
    Task<IReadOnlyList<ReadTableManifest>> ComputeLiveTableManifestsAsync(
        NpgsqlConnection connection, CancellationToken cancellationToken = default);
}
```

`ReadFixtureProfiles` static composition entry: const `BaselineId="baseline-v1"`,
`BrewPlanId="brew-plan-v1"`; `Resolve(string? id=null)`; `GenerateExpectedManifest(string? id=null)`;
`GetManifestFileName(string? id=null)`. Null means legacy default. Every non-null value must be one
of these exact ordinal strings: empty/whitespace/case variants/unknown fail InvalidOperationException
without echoing the raw supplied value. Filename baseline=`read-fixtures.manifest.json`, candidate=
`brew-plan-fixtures.manifest.json`; loaders fail on missing/stale snapshots, no fallback profile.

Settings expose `FixtureProfileId`, and optional final `string? fixtureProfileId=null` in `Create`
and `FromSources`. `Load` reads process/user `BREWBOT_TEST_READ_FIXTURE_PROFILE`; explicit FromSources
argument overrides file value, absent value defaults baseline. Add recognized file key of the same
name; duplicate/unknown/empty values reject even if an explicit override exists. Validate profile
without DB access. Existing identity/connection validation, environment precedence and redaction stay.

`ReadSettingsPublisher.PublishAsync` adds optional `string? fixtureProfileId=null` AFTER existing
CancellationToken, preserving positional callers. Validate before writes. Baseline publication keeps
the exact historical six-key byte format; candidate adds its recognized seventh key. Target validation
recognizes that key and still rejects unknown/admin keys. Failed/invalid publication preserves bytes.

`ReadTestDatabase` constructor accepts optional third `IReadFixtureProfile? fixtureProfile=null`.
Default selects settings profile; injected profile must have the exact matching closed Id.
Supplied expectedManifest must match that profile's loaded fixed snapshot before any DB opening;
no silent mismatched tuple. Same mismatch exception kind as configuration: InvalidOperationException.
Current14-step identity/role/schema/ACL checks remain. Stage14 calls the chosen interface's live
verifier and CreateCurrentManifest rather than the fixed baseline functions. No admin/disposable path.

Baseline wraps existing live hasher and CreateCurrent; expected snapshot remains unchanged.
BrewPlan live path reuses original16-table SELECT hasher, replaces the three partial Brew table
records with full projections of combined rows, adds steps/session, returns18 ordinal unique records.
This executes21 data SELECTs (16+5), an explicit compatibility tradeoff; preflight is outside client
query budgets. Never say18 SELECTs. No N+1, Include/navigation loads, tracking or implicit lazy loading.

`BrewPlanFixtureQueries` static `Plans`, `Revisions`, `Ingredients`, `Steps`, `Sessions` accept the
caller-owned BrewBotDbContext and return IQueryable of the corresponding row with AsNoTracking and
explicit Select assigning ALL19/19/31/20/17 persisted scalars, no navigation properties. Required facts
remain required; nullable saved facts stay null, no invented default. Use these queries in the live
verifier with the already open NpgsqlConnection and contextOwnsConnection=false; disposing only its
verification context must leave caller connection ownership intact. Cancellation/null args checked.

## Source fingerprint and fixed candidate snapshot

`ReadFixtureProfileSourceFingerprint.Compute(string profileId, string baselineSourceSha256,
IReadOnlyDictionary<string, byte[]> sources)` computes lowercaseSHA256(UTF8(accepted EncodeRow of
profileId,baselineSourceSHA, followed by ordinal path+lowercaseSHA256(bytes) pairs)). Null args/null
file bytes or empty paths reject; profileId must be a closed name and baselineSHA valid64hex.
Source order doesn't change hash; profile/base hash/path/any byte change does. No clocks/JSON/culture.

Actual candidate source closure uses CURRENT baseline7-file fingerprint from CreateCurrent plus
these exact repository-relative slash paths, with bytes loaded from the repository root:
Fixtures/Reads/{BrewPlanFixtureIds,BrewPlanReadFixtureData,BrewPlanFixtureProfileData,DeterministicRowEncoder}.cs
and Postgres/Reads/{ReadFixtureProfiles,BrewPlanReadFixtureProfile,BrewPlanFixtureQueries,
ReadFixtureProfileSourceFingerprint}.cs, all under server/tests/BrewBotApp.TestSupport/.
Migration fingerprint remains the existing current migration fingerprint. Static candidate snapshot
fixes18 table hashes and this source fingerprint; live CreateCurrent cannot silently regenerate the
expected snapshot. Its schema/migration IDs inherit the accepted baseline, no schema edits.

GenerateExpectedManifest builds current fixed synthetic expectations from accepted factories and
the current source closure; baseline behavior unchanged, candidate uses combined18-table manifests.
Extend pure `generate-manifest [target-path] [--fixture-profile ID]` only: default target depends on
profile, unknown/malformed arguments reject before writing, candidate cannot overwrite baseline or
predecessor assets. Candidate explicit target basename must be brew-plan-fixtures.manifest.json.
After implementation/formatting, an intermediate build may be required to generate the candidate
asset; then format/check and one FINAL solution build after the final asset/source edit. This command
has no DB/admin/cleanup path. Copy new asset to output with PreserveNewest.

## Tests, rollout and acceptance

- [ ] Codex writes selector/manifest/source hash/settings/publication/tuple/cancellation tests and
     5 SQL translation/full-column/no-tracking projections from accepted metadata/requirements.
- [ ] Codex records successful compilation and actual behavioral RED before native handoff.
- [ ] Luna implements complete scope, never edits frozen tests or changes expected values for GREEN.
- [ ] Tool restore, dotnet format style IDE0011/IDE0009/IDE1006 --no-restore, CSharpier format.,
      scripts/check-code-style.ps1; final Release solution build --no-restore bare-m.
- [ ] Infrastructure pure filter: new profile/projection tests, existing read settings/manifest/registry
      path tests and all fixture core/composition/recipe/equipment/unified pure controls.
- [ ] GET selection: ALL nine current readers (inventory balance/detailed/packages/reservations,
      canonical.search,recipes.list/detail,equipment.list/detail) plus fixture.profile negative guard,
      because common preflight changed. Persistent read-only role only, no provisioning/fallback.
- [ ] Run independent Infrastructure/GET projects concurrently Release/net10.0 --no-build --no-restore,
      `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; record CPU/time/exits/counts.
- [ ] Verify frozen/protected hashes, gitdiff/stageddiffcheck, all commands/writes stopped and report.
- [ ] Codex fresh gates and TWO requested independent gpt-6.1-sol reviews of today's/yesterday's code.
      Address material findings, cleanup verified step-owned files only, focused commit/hash.

Candidate currently cannot pass actual18-table preflight on the16-table generation. The new negative
GET test selects the other closed profile relative to the configured generation and proves refusal;
it remains useful after a separately accepted profile switch. It does not prove loading the complete
candidate dataset. That
live materialization/fixture hash proof remains pending separately authorized maintenance. Existing
GET database/reader role/env/Ready registry entries survive. Do not provision or update it in this step.
Later admin loader/update wiring and concrete database maintenance need separate preparation/consent;
historical equipment-only approval does not authorize this operation. No mutating/round-trip suite.

Context7: resolved `/npgsql/efcore.pg`, queried connecting options scoped to provider10.0.3/EF10.0.12.
Primary connecting API documents existing open DbConnection and contextOwnsConnection=false; context
does not close a caller-owned already-open connection. Corpus is main, not patch-specific: compilation,
SQL translation and selected real Npgsql baseline GET gates check pinned behavior. Sources:
https://github.com/npgsql/efcore.pg/blob/main/_autodocs/api-reference/connecting.md
