# PREP-PLAN-RESOURCES-01D — independent acceptance

Accepted the stopped Luna High result against
`docs/superpowers/plans/2026-10-15-plan-resources-fixture-profile.md` and the resource design.
Baseline: `8ccc04884ea175058ba28cc20dae6f6efd5ff388`; continuous session
`31577e17-e018-4467-8223-3612192a31a8`. This accepts fixture tooling, not the client resource query.

The closed `brew-plan-resources-v1` profile inventories 22 complete scalar tables. Its fixture
SHA is `a3911c7e96d325e781cc95c1e277951673c25c45ebd4b1cc238497bc0d7f5367`.
Its final source SHA is `76bebf6b82dbc962dcbe2bc7d7b726230d2276333433fb16eab2290363382471`.
Existing v1 retains all 18 table facts, fixture/schema/migration hashes; only its source SHA changes
from `8fc07256d369f286c65c5b3ccba2bd7849bf9940f525f39dc97ab86069c0de94`
to `66061ffb68b900630e23645d1e8e6addc5a1ff58a8d670425362240ef0aa1b36`.
Frozen exact predecessor SHA remains
`e8829b127456891fc5e8553c5ed6dce98515307d51f97d318fb29619a1da8f13`.

Codex reviewed actual source, snapshots, source closure, settings publication, CLI guards,
project content copies and all test/catalog changes. All 776 protected file hashes matched.
GPT-6.1 Sol High independently found one P2: the new profile still accepted an arbitrary
nonprotected output basename. Codex added four behavioral cases: actual RED was one expected
failure (exit 0 instead of refusal), three passing controls, zero skips; 12.019s including the
successful preparatory build. A trivial one-condition correction enforces the exact filename
for every supported nonbaseline profile. This is a Codex acceptance fix, not another executor
correction assignment. The family remains at one correction round used in earlier step A.

Codex also removed a redundant ingredient query: the delegated v1 loader already inventories
the complete live ingredient table. The resource loader now appends only four new inventories.
Regeneration in an owned isolated output directory changed only the new snapshot's source SHA;
a parsed comparison proved every other field unchanged. The Luna report records its earlier
source SHA and is retained as historical execution evidence.
The same independent reviewer rechecked both corrections and independently recomputed the final
13-file source fingerprint: no remaining findings; all review commands stopped.

Independent final checks used 16 logical processors, Release/net10.0 and CPU/xUnit limits 0:

- `dotnet tool restore`; `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`;
  `dotnet csharpier format .`; `scripts/check-code-style.ps1`: exit 0, 472 files checked.
- Final `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m`: exit 0,
  zero warnings/errors, MSBuild 1.38s, wall 1.760s. Earlier build was needed to run the
  corrected pure manifest generator before this final content-copy build.
- Infrastructure `dotnet test ... -c Release -f net10.0 --no-build --no-restore`, OR filter
  `BrewPlanResourcesFixtureProfileTests`, `ReadFixtureProfileTests`, `ReadFixtureSourceDriftTests`,
  `ReadFixtureProfileEnvironmentTests`, `BrewPlanResourcesFixtureProjectionTests`:
  **83 passed, zero failures/skips**, wall 14.314s.
- GET project with OR of all 12 catalog `GetScenario` values, same configuration/framework,
  `--no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`:
  **82 passed, zero failures/skips**, wall 14.783s. This includes both negative profile controls.
  Shared profile/source/settings routing affects every catalog reader, justifying this selection.
- `git diff --check`: exit 0.

GET verification explicitly selected ignored root `.env.get-tests.local`, cleared process read
overrides and refused nonempty user overrides. Its SHA stayed
`d9bb741d76ba68775dbbe731316c47ffb27475356aaa689fe03521cae728b606`.
Only the existing read-only role and current `brew-plan-v1` store were used. No admin connection,
fixture write, ACL change, migration, provisioning/reset, fallback or mutating/round-trip suite ran.
Positive live execution of the new 22-table profile remains deferred until separately approved
in-place maintenance supplies verified rows and four SELECT grants. Unknown current resource
table counts remain unknown; no empty state is inferred from missing reader privileges.

Cleanup: Luna removed its two newly owned temporary directories. Codex separately attempted
cleanup of its verified `.artifacts/plan-resources-profile-red/` (14 files) and
`.artifacts/plan-resources-profile-codex-acceptance/` (14 files, including one manifest subdirectory).
Automatic approval review rejected both commands before process creation: `blocked by policy`.
All 28 files remain ignored; no alternate deletion method or retry was used. Older rejected
resources were untouched. The ignored coordination ledger and next-step maintenance drafts
remain needed for the ongoing resource feature and handoff reconciliation.

User changes in AGENTS.md, the untracked infrastructure review and external knowledge stay
outside the focused commit. No main merge or push. Commit hash is recorded in native exchange
after the commit. Next bounded work prepares transition guards/recovery, then maintenance wiring;
actual database modification still requires a concrete separate approval.
