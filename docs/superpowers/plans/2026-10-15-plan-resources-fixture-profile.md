# PREP-PLAN-RESOURCES-01D — closed resource profile implementation plan

> Use subagent-driven-development and requirement-driven TDD. Primary checkout and repository
> roles override skill worktree/implementer-commit/retry defaults; Codex commits, Luna High implements.

**Goal:** independently verifiable resource fixture profile and source provenance, no DB mutation.
**Architecture:** closed profile selector delegates to scalar inventories and fixed manifest;
accepted source closure authenticates expected data, current v1 remains usable until approved rollout.
**Tech stack:** SDK10.0.401/net10.0, EF10.0.12, Npgsql10.0.3, xUnit2.9.3.
**Spec:** `docs/superpowers/specs/2026-10-15-brew-plan-resources-design.md`.
Prerequisite C accepted/committed8ccc04884ea175058ba28cc20dae6f6efd5ff388 with hash recorded.
Codex integrated the disjoint draft only after C's stopped acceptance. Preserve all user files.

Goal: register an exact22-table `brew-plan-resources-v1` read fixture profile with complete live
scalar hash projections, fixed manifest/source provenance and settings/CLI compatibility.
No resources inserted, no ACLs changed, no actual settings/journal/registry publication, admin
access, provisioning/reset/migration/drop, maintenance or client query implementation.

Use `BrewPlanResourcesReadFixtureProfile : IReadFixtureProfile`, consistent with accepted
profiles. Closed ReadFixtureProfiles ID/name/generation routing; manifest name exactly
`brew-plan-resources-fixtures.manifest.json`. Generate from accepted B22tables. Schema,
migrations and migration source unchanged; deterministic full fixture hash; source fingerprint
includes exact original8file v1 closure plus five resource files:
Fixtures/Reads/BrewPlanResourcesFixtureIds.cs
Fixtures/Reads/BrewPlanResourcesFixtureData.cs
Fixtures/Reads/BrewPlanResourcesFixtureProfileData.cs
Postgres/Reads/BrewPlanResourcesFixtureQueries.cs
Postgres/Reads/BrewPlanResourcesReadFixtureProfile.cs.
No self-referential JSON snapshot in source closure. Include exact paths+bytes ordinally through
accepted framed source-fingerprint algorithm, discriminated by closed profile ID. Existing
ComputeCurrent(string baselineSHA) remains v1 behavior; add internal profile-specific overload
or equivalently scoped helper, preserving public existing API and invalid input behavior.

Live resource profile reuses v1 full18-table scalar inventory (its ingredient hash naturally
covers all21rows after rollout) plus the four accepted B untracked resource projections. Each new
table codec uses accepted A, rows sorted consistently ordinal encoding/ID, full table without
owner/filter/join. Return22unique sorted table manifests. Caller owns/opened connection; no local
open/close. Pre-cancellation precedes nullconnection error, no own SQL if already cancelled.
LoadExpectedManifest refuses source/data/migration drift against fixed snapshot, no auto rewrite.

Provenance compatibility: selector/helper source changes alter oldv1source fingerprint even when
old18tabledata stays identical. Before mutation Codex captures exact accepted old JSON to
`brew-plan-fixtures.pre-resources.manifest.json` (frozen SHA e8829b127456891fc5e8553c5ed6dce98515307d51f97d318fb29619a1da8f13).
Update current brew-plan-fixtures.manifest.json ONLY FixtureSourceSha256 with documented reason;
all other fields/tablecount/hash/migration/schema and old fixtureSHA
885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189 preserved EXACTLY.
Baseline16table read-fixtures.manifest.json and equipment predecessor unchanged. No blindly
regenerated old data or acceptance of silent drift. New/predecessor JSON copied as content via
TestSupport csproj. Future old-tool guard compares fixture facts; new updater will explicitly
validate this provenance version rather than pretending old source CRC didn't change.

Compatibility gaps discovered from accepted code:
- ReadSettingsPublisher writes profilekey only for BrewPlanId. Extend to all supported nonbaseline
  profiles; test synthetic ignored settings roundtrip and old baseline/v1 byte compatibility.
- Program generate-manifest enforces filename only for v1 and protects only2old filenames from
  baseline output. Extend closed profile matching/protection for all accepted/predecessor files,
  including case variants on Windows; preserve existing CLI semantics/defaults. Never generate
  into protected assets to test refusal: use isolated mirrored repo/owned synthetic files.
- Existing v1 source-drift mirror fixture copies accepted directories so new JSON/source comes
  along. Add resource-path drift cases in owned mirror, never mutate actual accepted source.

Exact source allowlist: ReadFixtureProfiles.cs, ReadFixtureProfileSourceFingerprint.cs,
new BrewPlanResourcesReadFixtureProfile.cs, ReadSettingsPublisher.cs, Program.cs (manifest branch
only), TestSupport.csproj (contentcopy only), current v1 JSON sourceSHAonly, new resource JSON,
new adjacent profile doc and stopped report. Root owns frozen new tests and exact oldpredecessor
copy. No other existing sources/factories/GET expectations may be edited. Exact full paths below.

Codex tests before implementation (can use existing public APIs/literalnewID, so no selector stub
changes that would invalidate old sources during RED): resolve/name/manifest routing;22table
exact content+schema+migrations; full source closure; source-only v1 evolution vs frozen oldJSON;
settings synthetic publication/fileload; argument/cancel/unknown profile semantics; pure CLI
generation and protected target rejection; isolated source mutation changes only source hash.
Read old/current actual manifests and accepted codecs/facts, not implementation under test output
as goldens. Each new unsupported resolve should be asserted via Record.Exception/Assert.Null to
produce an explicit missing-behavior RED rather than counting setup errors.

Verification: new and affected old pure profile/settings/drift/projection tests, format/style/final
Release bare-m. Since shared preflight/source routing changes, run all cataloged GET readers on
CURRENT unmodified brew-plan-v1 store with explicit .env.get-tests.local selection/read role only,
zero mutation/fallback. Record catalog counts and any noncatalog GET-only collection selected.
No mutating/roundtrip suites. Target22table live execution is deferred until separately approved
maintenance grants/inserts; disconnected SQL translation and oldprofile GET are not its proof.

Next separately: recoverable resource fixture updater guarded from exact currentv1 to resourcev1,
inventory of four unknown tables,28insert/4SELECT grants, profile-aware exact olddetail fixture
expectations, concrete reviewed operation approval; only then Application resource query RED/code
and linked futuretool card. No database deletion or whole-roadmap permission inferred.

## Review focus

Silent profile loss in settings; wrong or overwritten snapshot; forgotten source dependency;
old v1 content changed under source-only label; cancellation/null connection causing DB access.
Tests cover each before implementation; actual SQL execution for the new profile is deferred.

## Task 1: Codex test contract and actual RED

Codex owns new Infrastructure.Tests/Postgres/BrewPlanResourcesFixtureProfileTests.cs, targeted
changes to existing ReadFixtureSourceDriftTests.cs, new GET negative profile refusal test and
catalog entry, and frozen exact predecessor JSON. Existing public APIs permit tests to compile
without adding a selector stub that would change source provenance before RED. After actual
RED, freeze tests/predecessor and record expected behavioral failures in the Codex RED report.

## Task 2: Luna High bounded implementation

Editable files (all under server/tests/BrewBotApp.TestSupport unless report):

- Postgres/Reads/ReadFixtureProfiles.cs
- Postgres/Reads/ReadFixtureProfileSourceFingerprint.cs
- Postgres/Reads/BrewPlanResourcesReadFixtureProfile.cs (new internal profile)
- Postgres/Reads/ReadSettingsPublisher.cs (profile key only)
- Program.cs (generate-manifest profile filename checks only)
- BrewBotApp.TestSupport.csproj (two content-copy entries only)
- Fixtures/Reads/brew-plan-fixtures.manifest.json (FixtureSourceSha256 field ONLY)
- Fixtures/Reads/brew-plan-resources-fixtures.manifest.json (new exact22table snapshot)
- Fixtures/Reads/BrewPlanResourcesFixtureProfile.md (new usage/provenance note)
- optional new Infrastructure.Tests/Postgres/BrewPlanResourcesProfileAdditionalTests.cs
- docs/superpowers/reports/2026-10-15-plan-resources-fixture-profile-luna.md (stopped report)

Use public constant ReadFixtureProfiles.BrewPlanResourcesId for new literal profile ID. Keep
all old public signatures and case-sensitive closed routing. The class's live loader delegates
to old v1 scalar inventory and four B resource queries; no full entities/local connection opens.
New snapshot computed from reviewed B manifests with current source closure; no manual fixture
hash answer or timestamp filler. Old frozen predecessor never edited; baseline manifest untouched.
The allowed current-v1 source-only snapshot update must be explained with before/after hashes.
Read original requirements35–39/51–54, accepted decisions and models. Context7 first for new
library questions; accepted patterns/actual pinned compilation remain authoritative.

Run tool restore; solution style IDE0011/IDE0009/IDE1006 --no-restore; CSharpier format .;
scripts/check-code-style.ps1; final Release bare-m build --no-restore. Infrastructure filter:
FullyQualifiedName~BrewPlanResourcesFixtureProfileTests|FullyQualifiedName~ReadFixtureProfileTests|
FullyQualifiedName~ReadFixtureSourceDriftTests|FullyQualifiedName~ReadFixtureProfileEnvironmentTests|
FullyQualifiedName~BrewPlanResourcesFixtureProjectionTests.
Then all cataloged GET scenarios because shared preflight/settings/routing changed, with explicit
file selectors pointing to root ignored .env.get-tests.local, read-only role only; no reader
connection/generation/profile environment overrides. SameRelease/net10.0 --no-build --no-restore,
CPU/xUnit0. Select catalog trait values by OR; record exact count, selection and timings. Add any
extra tests. No DB admin access/provisioning/maintenance/mutation/round-trip gate is authorized.

Clean only newly owned outputs. All previously rejected paths, including batch-red and
batch-acceptance, remain untouched. No worker agents, commit, push or merge. Frozen tests cannot
be changed to obtain GREEN; report requirement conflicts. Stop all writes and commands and report
actual gates/limitations/cleanup. This task does not update the ignored live GET settings.

## Task 3: Independent Codex acceptance and focused commit

After stopped RESULT review actual diff against full contract and fixed predecessor, validate
old JSON difference is exactly sourceSHA; independent scoped review and selected gates. Record
all hashes/counts and deferred new live loader proof. Clean owned resources or record rejection,
then commit and record hash before next task. Family max3corrections, one already used in A.
