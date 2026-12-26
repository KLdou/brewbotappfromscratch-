# P2-GET-ANALYSIS-PROFILE | BRE-12/BRE-21

User authorized a separate new test GET database only after confirming missing SELECT.
Preflight confirmed insufficient grants on ingredient_reference, brew_event,
usage_ledger_allocation. This first task prepares a versioned test-only profile;
NO database access, provisioning, registry/settings/env changes, production edits
or activation. Preserve all old profiles, expected manifest bytes and tests.
Read AGENTS, GEMINI, file protocol/collaboration, targeted integration policy and
server/tests/BrewBotApp.TestSupport/Postgres/Reads/{ReadFixtureProfiles,ActualResultGetMaintenance}.md.
No commits or agent launch. Context7 first for library questions.
Allowed files under server/tests/BrewBotApp.TestSupport/ only (expand braces):
- BrewBotApp.TestSupport.csproj; Program.cs (manifest generation protection only)
- Fixtures/Reads/SessionAnalysisFixture{Ids,Data,Encoder,ProfileData}.cs
- Fixtures/Reads/session-analysis-fixtures.manifest.json (new)
- Postgres/Reads/{ReadFixtureProfiles,ReadFixtureProfileSourceFingerprint,SessionAnalysisReadFixtureProfile,SessionAnalysisFixtureQueries,SessionAnalysisGetSeed}.cs
- Postgres/Reads/ReadFixtureProfiles.md
Also server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysis{ReadFixtureProfile,FixtureProfileData,GetSeed}Tests.cs
and docs/superpowers/reports/2026-12-26-get-analysis-profile-antigravity.md.
Goals:
- Closed session-analysis-v1 profile, strict selection, same pinned two migrations
  and schema as actual-results-v1. Compose its 33 table manifests with exactly 3
  additional tables above. Preserve all predecessor facts; account deterministically
  for any added usage/revision rows in combined hashes. No old manifest regeneration.
  No grants. Only new database in later provisioning may receive these fixtures.
- Synthetic facts for later reads: two different reference revisions for PilsnerMalt
  (different extract/basis and color, latest by RevisionNumber), with valid synthetic
  knowledge_document/version FK prerequisites for seed, no reader access to knowledge.
  Include a current OwnerA tracked usage with current PilsnerMalt classification but
  historical CanonicalAtUseId null, no extract, explicit color zero, suitable existing
  OwnerA package/session/plan and committed operation. Keep existing usages unchanged.
  Include nonempty brew_event for existing OwnerA usage correction with null metadata
  (legacy), plus separate v1 correction metadata using accepted schema where valid.
  Ensure owner, operations, revision IDs, constraints and event kind match facts.
  Use existing transactions only for legitimate stock allocations; otherwise keep
  ledger empty with full projection and hash verified, document coverage gap.
  Preserve OwnerC preboil selection for later sessions.forecast GET coverage.
- Seed class composes ActualResultGetSeed.SeedAllAsync plus bounded deterministic
  inserts in FK order, typed parameters, row counts, cancellation, no migrations,
  no connection creation. No execution here. Verify against existing migration SQL.
- Strict deterministic all persisted scalar encoding incl nullable values, UTC,
  decimals and jsonb (canonical order/whitespace, distinguish null). SELECT only
  live verification via existing caller-owned Npgsql, AsNoTracking, explicit
  projections, no writes, no hash from expected constants in live path. Dispose
  JSON resources. Include new sources in profile fingerprint, leave old sets alone.
- Tests first: unknown/blank/case variants rejected, exact 36 table set, unchanged
  predecessors, deterministic/order-independent hashing, changed/deleted/extra
  rows and nullable changes detected, missing/stale manifest fails closed, source
  identity and migration checks, query translation via ToQueryString, cancellation,
  seed content/parameters and identities, no CLI overwrite of protected manifests.
  Use behavioral RED, not compile failures. Document limits without live proof.
- Generate after formatting via dotnet build server/tests/BrewBotApp.TestSupport/BrewBotApp.TestSupport.csproj -c Release -m
  then dotnet server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll generate-manifest --fixture-profile session-analysis-v1
  Verify repeated generation byte-stable and git diff limited to allowlist.
Build Release with bare -m before RED. Run:
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --filter FullyQualifiedName~SessionAnalysis --logger trx --results-directory <unique-red> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0

## Gates
Use separate unique log/TRX paths under .artifacts/get-analysis-profile-579/. Record actual
behavioral RED before implementation (not compilation/setup), exact filtered
commands and counters, then GREEN. Stop commands/writes before RESULT; scripted wait.
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
Run both next commands concurrently (separate unique results paths):
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory <unique-app> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory <unique> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
One final build after last edit. Test-only offline profile; no production or schema changes, no integration or DB runs.
Capture stdout/stderr under .artifacts/get-analysis-profile-579/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.

## C1 — P2-GET-ANALYSIS-PROFILE-C1, supersedes conflicting lines above
Codex verified shared source fingerprint dependency and precedent 6e68d7e8.
Option A: keep the normal closed resolver and real drift detection. Additional
allowlist under server/tests/BrewBotApp.TestSupport/Fixtures/Reads:
{brew-plan,brew-plan-resources,brew-session-detail,brew-measurement,inventory-history,actual-results}-fixtures.manifest.json
ONLY the fixtureSourceSha256 value in each, derived with real fingerprint after
formatting. Preserve all other bytes (including EOL), table data, schema, fixture
hashes, migrations, migration source, baseline and archived snapshots unchanged.
Also server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultReadFixtureProfileTests.cs
ONLY expectedFixtureSourceSha256 constant, plus ReadFixtureSourceDriftTests.cs
only for new session-analysis-v1 probes. Verify byte diff independently. Do not
change existing source sets/logic or weaken tests. No DB access. No other changes
to scope. Empty ledger acceptable per findings. Preserve original blocker report
and append C1 implementation report in same file. Use get-analysis-profile-583
instead of 579 for new logs/TRX. Proceed now through full implementation and gates.

## C2 — P2-GET-ANALYSIS-PROFILE-C2, supersedes conflicting lines above
Original C1 review: keep normal resolver, source fingerprint and C1 allowlist.
Codex found mismatched audit links despite green tests: both events claim one
correction of existing usage; v1 operation did NOT create its after revision.
Keep legacy existing usage correction and null metadata. Instead place v1 on the
new late-mapped usage itself, with a real second revision. Example: notes-only
correction at minute 31, unchanged 50g/occurredAt/properties/no stock change;
new committed operation creates rev2, active pointer and version/times agree.
Metadata before/after point to actual revisions of this usage, plan line null,
inventory item correct; notes.changed true only, no fabricated amount diff.
No sensitive notes in JSON. Verify writer encoding. Legacy usage already proves
amount change. No historical row changes. No unrelated edits.
First add and run RED proving mismatch via joins to actual fixture rows (not just
constants). Assert owner/session, unique usage+revision transition, operation
matches after revision, current pointer, canonical at use null, amount/color,
before/after properties, metadata and null plan link; test seeded parameters
for these links. Existing C1 expectations specific to the inaccurate second event
must be replaced with these facts. Keep schema/fixture scope, zero ledger.
Regenerate only session-analysis-v1, update hash and description in profile docs.
Append C2 report keeping C1/blocker. Logs/TRX under .artifacts/get-analysis-profile-587.
Run all plan gates again, no DB access. Preserve 583/586 evidence for Codex.
Proceed to completion, stop writes and commands before RESULT then scripted wait.
