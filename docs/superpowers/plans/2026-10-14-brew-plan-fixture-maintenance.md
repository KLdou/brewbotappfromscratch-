# PREP-PLAN-GET-01E — in-place BrewPlan maintenance command

> Required workflow: subagent-driven-development; Codex RED, Luna High implementation,
> independent acceptance and focused commit. This plan authorizes code preparation only.

**Goal:** prepare a runnable, recoverable maintenance command for the existing GET database.
**Architecture:** compose the accepted disconnected batch with explicit transaction ownership,
a pure transition guard, and a file recovery store. Keep equipment maintenance unchanged.
**Stack:** pinned .NET10.0.401, Npgsql10.0.3; no dependencies/schema changes.
**Spec:** targeted integration decision, accepted fixture core/composition/profiles/batch plans,
and original BrewPlan requirements sections35–38. User selected same database, not replacement.

## Fixed transition and authority

Target only `bbget_3569b40545ab702eed6149f26a7fb217`, generation
`3569b40545ab702eed6149f26a7fb217`, reader `bbgetr_3569b40545ab702eed6149f26a7fb217`.
Preserve OIDs, server identity, ownership nonce and schema. Baseline fixture hash
`13f7248254f9df5d72ed3da0b165aec02c025051985a25760a2c05f5209890b8` becomes
`885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189`.
Current baseline and candidate fixed manifest assets and CURRENT source fingerprints must
validate before any DB/role mutation. Never regenerate/edit manifests to hide drift.

Only43additional rows and5freeze updates through `IBrewPlanFixtureBatchFactory`. Grant SELECT
only on `brew.brew_plan_step` and `brew.brew_session` to the fixed existing reader. No new
roles, memberships, elevated/write grants, functions, schema, migrations, baseline seed,
create/drop/delete/truncate, global pool clearing, connection termination or provisioner path.
Normal GET verification stays SELECT-only. No database operation is executed during this task.

## One bounded implementation

Codex owns two new test files under Infrastructure.Tests/Postgres:
`BrewPlanFixtureMaintenanceGuardTests.cs` and `BrewPlanFixtureRecoveryStoreTests.cs`.
Codex also adds `.csharpierignore` for `/external knowledge/`: newly supplied original XML
has multiple roots and must remain untouched. Context7 resolved `/belav/csharpier` then
confirmed gitignore syntax for this configuration; pinned1.3.0 run verifies exclusion.
Luna may edit ONLY these TestSupport/Postgres/Reads files (new unless stated):

- `BrewPlanFixtureDataState.cs` — Baseline or Candidate, unknown states throw.
- `BrewPlanFixtureUpdateGuard.cs` — pure validation/classification plus evidence-path guard.
- `BrewPlanFixtureRecoveryRecord.cs` — baseline identity, target hash, canonical evidence path,
  original login=true and six image SHA256 values; no credentials in marker.
- `IBrewPlanFixtureRecoveryStore.cs`, `BrewPlanFixtureRecoveryStore.cs` — durable image lifecycle.
- `BrewPlanFixtureUpdateOptions.cs`, `BrewPlanFixtureUpdateResult.cs`.
- `IBrewPlanReadFixtureUpdater.cs`, `BrewPlanReadFixtureUpdater.cs`.
- Existing `server/tests/BrewBotApp.TestSupport/Program.cs` for the new command only.
- `artifacts/reusable/update-brew-plan-get-fixtures.md` — exact usage, prerequisites, recovery.
- `docs/superpowers/reports/2026-10-14-brew-plan-fixture-maintenance-luna.md`.

No changes to existing fixture sources, projections, fingerprints, manifests, tests, settings,
equipment tooling, schema, dependencies or user files. Root tests are frozen at handoff.
An extra focused implementer test file may be added only at
`server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanFixtureMaintenanceExtraTests.cs`.

## Observable guard contracts

`ValidateBaseline(settings, entry, liveOwnership, liveSchemaSha256)` rejects any identity,
nonce/marker/OID/schema mismatch, zero/missing independent identifiers, malformed48hex nonce,
non-Ready/cleaned entry, nonbaseline hash/profile. Reuse existing identity/login restoration
guards where appropriate; do not reuse equipment transition/recovery hash decisions.
`ValidateManifests(baseline,candidate)` requires the exact fixed accepted manifests, including
all tables/migrations/source fingerprints. Check their CURRENT generated counterparts too.

`ClassifyData(IReadOnlyList<ReadTableManifest>)` requires exactly18distinct expected table names
and exact counts/hashes. Baseline18 uses13unchanged baseline tables plus FULL scalar encodings
of the2baseline plans,2revisions,6ingredients and empty steps/sessions. Candidate is the exact
accepted18-table manifest. Do not compare full baseline encodings with old partial hashes.
Unknown/mixed/duplicate/missing/extra tables fail closed; order of input tables is irrelevant.
`ValidateAffectedRows(IEnumerable<int>)` requires exactly48counts, each1, not merely sum48.
`ValidateEvidenceDirectory(path,repositoryRoot,recover)` requires a dedicated subdirectory of
`.artifacts/brew-plan-fixtures-01`, fresh/nonexistent for normal mode, existing for recovery;
reject ancestor/target/descendant reparse points before following links. No race immunity claim.

## Immutable recovery images

Store methods: PrepareAsync(settingsFile,registryDirectory,evidenceDirectory,baseline,ct),
ReadValidatedAsync(settingsFile,registryDirectory,evidenceDirectory,ct),
PublishAsync(settingsFile,registryDirectory,evidenceDirectory,state,ct),
CompleteAsync(settingsFile,registryDirectory,evidenceDirectory,state,ct).
Prepare returns the immutable recovery record; ReadValidated returns it after proof.
Publish/Complete return Task. Constructor has no dependencies; expose behavioral store interface.

Before role mutation, save six raw images: `journal.before.json`, `registry.before.json`,
`settings.before.env`, `journal.after.json`, `registry.after.json`, `settings.after.env`.
Before journal/target registry entry must equal the independently validated baseline; unique
registry generation entries, unrelated entries and order retained. After journal and ONLY target
registry entry change FixtureSha256. Settings after preserve connection/identity and set exact
`brew-plan-v1` (seven-key publisher-compatible format). Baseline before settings must be valid
baseline profile and same independent IDs. Images and marker must be durable before NOLOGIN.
Marker at `<registry>/<generation>.brew-plan-recovery.marker` is immutable, CreateNew; write it
last after images/hashes. Preserve evidence on incomplete failure. No mutable phase journal:
the later exact live data classification decides whether DB commit happened.

ReadValidated rejects missing/corrupt images, hashes, invalid record/path/identity, invalid
pre/post semantics, or any live metadata file other than its exact before OR after bytes.
Rehashing a modified image must not bypass semantic validation against the pinned transition.
Read raw registry/journal for recovery, never strict FindEntry before reconciliation. It must
accept legitimate independently mixed before/after files after interrupted publication.
Publish first validates, then atomically replaces only these three live files with chosen
images, using unique same-directory temp/backup files and checking completion. Baseline recovery
restores exact raw bytes; candidate rolls forward exact saved after images. Complete requires
all three live files on the chosen side and deletes only this marker; retain six images until
Codex maintenance acceptance/cleanup. Recovery evidence may contain secrets: ignored only,
never logs/reports/Git. Validate reparse paths before reads/publication as well as initial prepare.

## Database lifecycle

CLI `update-brew-plan-get-fixtures --settings-file <ignored .env.get-tests.local>
--env-file <admin settings file> --evidence-directory <fresh task directory> [--recover]`.
Optional `--registry-dir` must equal repository-owned default. Reject unknown/duplicate flags,
missing values/required args before any configuration or DB access. CLI failures print type
and fixed safe description only, never raw exception.Message/connection/SQL values.

1. STOP, evidence/registry/settings path validation; acquire existing ReadLifecycleLock; STOP
   recheck. Read settings from explicit FILE only with FromSources (no environment overrides).
   Load/validate fixed/current manifests. Reject other unresolved recovery markers before normal
   mutation. Normal mode requires no own marker; recovery requires matching own immutable marker.
2. Normal independent settings+registry Ready validation. Recovery validates saved identity,
   images/live candidate files BEFORE changing anything; use preimage settings/entry for identity.
3. Maintenance postgres connection Pooling=false; validate exact server/database/role OIDs and
   ownership markers against independently configured settings, original reader login=true in
   normal mode, full live schema. Require no competing target connections. Never terminate them.
4. Normal store Prepare before any role mutation. Set NOLOGIN under try/finally; recheck zero
   target connections; fresh target-admin connection Pooling=false; transaction with bounded
   lock_timeout/statement_timeout, locks covering all18verified domain tables so full pre/post
   snapshots cannot change underneath this transaction. Validate full18data state.
5. Normal requires Baseline, never silently treats Candidate as a new successful update.
   Execute accepted batch bound to caller connection/transaction, check each48RecordsAffected,
   grant exactly2SELECT privileges, SET CONSTRAINTS ALL IMMEDIATE, verify full Candidate before
   committing. Recovery NEVER executes inserts: exact Baseline => rollback-side publication,
   exact Candidate => forward-side publication, anything else => refuse/retain marker.
6. Restore original LOGIN only after independently revalidating live OIDs/server/markers, even
   on cancellation/exception, using a bounded independent cleanup token and fresh nonpooled
   connection fallback. Do not restore LOGIN based solely on marker claims or finally execution.
7. Fresh reader connection with independently validated chosen profile verifies full profile,
   role least privileges and schema BEFORE metadata publication. Baseline recovery additionally
   verifies full scalar Baseline18 and absent extra SELECT grants. Reader cannot read steps/session
   in baseline; verify their emptiness/hash via already validated admin path, not a GET fallback.
   ReadTestDatabase preflight uses no registry, so candidate explicit settings may validate before
   publishing local settings. Dispose reader datasource/connections, no global pool clearing.
8. Publish chosen images, validate reader/settings once where needed, Complete removes marker
   only after all proof and files agree. Crash/commit ambiguity keeps marker; --recover can rerun
   safely by live full-state classification. Exception must never silently certify completion.

## Gates and handoff

- [ ] Codex compiles scaffolds and records actual behavioral RED; freeze tests.
- [ ] Luna implements actual command/store/guards, not fake success; may add uncovered tests.
- [ ] Required restore/style/CSharpier/style gate; final Release solution build once with bare-m.
- [ ] Selected pure Infrastructure tests: new maintenance/store plus existing BrewPlan fixture
  and equipment maintenance/recovery guard controls; --no-build/net10.0; CPU/xUnit0; CPU/time recorded.
- [ ] No GET/mutating/integration run: no changed DB read query and no execution authorized.
- [ ] Stopped report, independent diff/original-requirement review and gates; max3corrections.
- [ ] Clean only exact owned test/log resources; preserve unresolved evidence and earlier rejected
  cleanup resources; focused commit/hash in native exchange. Protect user/external knowledge files.

The deliverable is reviewed executable code and exact runbook, not a claimed database update.
Only after this preparation is accepted, present the concrete maintenance command/target and
request the user's explicit authorization for actual43row/2grant in-place transition and downtime.
Client BrewPlan queries/tool cards remain the following separate task, not this maintenance task.

Context7: resolve Npgsql, query `/websites/npgsql_doc` RecordsAffected/batch transactions; int
RecordsAffected per command, explicit transaction recommended. Corpus unversioned; compile against
repository-pinned10.0.3. No runtime SQL proof claimed until separately approved maintenance.
