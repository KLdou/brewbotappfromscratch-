# Equipment GET fixtures preparation — PREP-EQUIP-GET-01

Date: 2026-10-13. Status: separate prerequisite authorized after the user explicitly chose to
update the current database. See [narrow maintenance decision](../../decisions/2026-10-13-update-current-get-equipment-fixtures.md).
The initial proposal of a new generation is superseded; never execute -Refresh for this step.

**Goal:** prepare deterministic synthetic equipment fixtures, then add them to the existing persistent
read generation in a separate maintenance invocation after independent source review.
**Architecture:** existing manifest/seeding/ACL provisioning pipeline; no schema changes or new runner.
**Spec:** [equipment contract and read-only audit](../specs/2026-10-13-equipment-queries-design.md).
**Runtime:** SDK10.0.401, net10.0, EF10.0.12, Npgsql/provider10.0.3.

## Scope and ownership

Codex reviews and commits. Gemini is the only source writer during RUNNING and never commits or
updates the database in its source task. Codex performs the explicitly authorized maintenance
invocation after stopped RESULT and review. Main, pushes, worktrees and old app access are excluded.
Keep current Ready database `bbget_3569b40545ab702eed6149f26a7fb217` and all existing databases/roles.
Do not use disposable cleanup. No existing data mutation, migrations source edits or schema changes.

Allowlist (all paths relative to the primary checkout):

- Create `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/EquipmentReadFixtureData.cs`.
- Modify `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/ReadFixtureData.cs`: only integrate
  factories, three tables into SeedAsync, expected deterministic encoding and live SELECT hashing.
- Modify `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/ReadFixtureIds.cs`: append equipment IDs only.
- Modify `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/read-fixtures.manifest.json`: deterministic regeneration.
- Modify `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadDatabaseManifest.cs`: include new source
  file in fixture-source hash; keep deterministic recipe/Unified coverage unchanged.
- Create `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/EquipmentReadFixtureTests.cs`.
- Modify `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadDatabaseManifestTests.cs`
  and `RecipeReadFixtureTests.cs`: exact additive table/count expectations; preserve existing content hashes.
- Modify `artifacts/reusable/README.md`: fixture tables/count, equipment prerequisites and generation preservation.
- Create `server/tests/BrewBotApp.TestSupport/Postgres/Reads/IEquipmentReadFixtureUpdater.cs`,
  `EquipmentReadFixtureUpdater.cs`, `EquipmentFixtureUpdateGuard.cs` and
  `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/EquipmentFixtureUpdateGuardTests.cs`.
- Modify `server/tests/BrewBotApp.TestSupport/Program.cs`: add only explicit maintenance command
  `update-equipment-get-fixtures --env-file .env --settings-file .env.get-tests.local --previous-manifest <archived baseline manifest> --evidence-directory <absolute step-owned path>`.
  No existing prepare/refresh/cleanup command behavior changes.
- Assigned full report `docs/superpowers/reports/2026-10-13-equipment-get-fixtures-antigravity.md`.

No Application queries, production repositories, GET test methods, existing provider/settings/registry
behavior changes, raw secret exports, dependency changes or unrelated query-family fixtures in this step.
Preserve user-owned AGENTS.md SHA256 `05bf10d1a77f0bcba4f033681c004aa7ce655a90211f78db678bdd861988ffea`
and untracked infrastructure review SHA256 `ba76e69448efcc267a4586c22b638c2e03b09edc65bb7b4cb84d6538cae886a9`.

## Deterministic coverage

Use fixed UTC time `2026-10-11T12:00:00Z`, immutable synthetic IDs, existing OwnerA/OwnerB only.
Names are fixture labels, not imported products. Exactly 12 equipment rows:

1. OwnerA active Serviceable Kettle `Fixture Kettle A`, full fractional volume properties and
   BoilOffMlPerHour/Notes (Capacity40000, Min10000, Recommended25000.5, Max35000, Fermentation30000,
   BoilOff2500.25). UpdatedAt=T+20min.
2. OwnerA active Unknown Kettle `Fixture Kettle Unknown`, all optional values null; UpdatedAt=T+20min.
3. OwnerA active Faulty Fermenter `Fixture Fermenter`, non-null StatusNote, actual zero boil-off,
   nullable other fields. UpdatedAt=T+10min.
4. OwnerA active Maintenance Mill `Fixture Mill`, StatusNote; UpdatedAt=T+9min.
5. OwnerA active Unknown Chiller `Fixture Chiller`; UpdatedAt=T+8min.
6. OwnerA active Serviceable TemperatureController `Fixture Controller`; UpdatedAt=T+7min.
7. OwnerA active Serviceable MeasuringDevice `Fixture Refractometer`; UpdatedAt=T+6min.
8. OwnerA active Unknown MeasuringDevice `Fixture Archived Device`; UpdatedAt=T+5min.
9. OwnerA active Unknown Other `Fixture %_!\\ literal`; UpdatedAt=T+4min.
10. OwnerA archived Serviceable Kettle `Fixture Archived Kettle`; UpdatedAt=T+30min, ArchivedAt=T+1day.
11. OwnerB active Serviceable Kettle named `Fixture Kettle A`; UpdatedAt=T+40min.
12. OwnerB active Serviceable MeasuringDevice `Fixture OwnerB Meter`; UpdatedAt=T+3min.

Assign increasing equipment GUID suffixes 01..12 under prefix `0000000c`; tie IDs1/2 must sort ASC.
IDs live in ReadFixtureIds as named readonly fields. Set CreatedAt=T, ConcurrencyVersion>=1 explicitly.
Exactly 6 powers under prefix `0000000d`: root1 active1800, active1000, archived2500;
root10 active1500 and archived2000; root11 active9999. Deliberately insertion order != watt order.
Exactly 3 measurement devices under prefix `0000000e`: root7 active Refractometer with
RawOffset=-0.125, OffsetUnit=Brix, CalibrationTemperatureC=20, WortCorrectionFactor=1.04, Notes;
root8 archived Hydrometer with all optional calibration data null;
root12 active PhMeter with RawOffset=0 and null OffsetUnit/remaining parameters. Preserve independent
child CreatedAt/UpdatedAt/ConcurrencyVersion/ArchivedAt values. No performance/occupancy rows.
Equipment root Kind does not fabricate a measurement subtype for roots without one.

## Implementer steps and gates

- [ ] Read authority/spec/current factories and manifest pipeline. Check STOP before changes.
- [ ] Add meaningful failing pure tests for exact fixture ownership/parent links, nullable-vs-zero,
  root and child archive independence, kinds/statuses, paging tie, literal search name, powers order
  preconditions, determinism and original 13 table content hashes. Record real RED evidence.
- [ ] Add factories and integrate all three tables in seed + expected/live encoders using matching
  exact columns/order/types. Follow existing RecipeReadFixtureData pattern. No database commands.
- [ ] Extend source hash and regenerate manifest with existing TestSupport generate-manifest command;
  build TestSupport as needed before generation. Expected table count16, original13 content unchanged.
- [ ] Implement the maintenance contract below and pure fail-closed guard tests. Do not execute its
  mutating command; Codex owns the reviewed maintenance invocation after RESULT.
- [ ] Run mandatory tool restore, dotnet format style diagnostics IDE0011/IDE0009/IDE1006,
  CSharpier format ., check-code-style.ps1. Inspect scope after formatting; do not modify user files.
- [ ] Final source edit then `dotnet build server/BrewBotApp.slnx -c Release -m` once. If regeneration
  requires an earlier helper build, distinguish it from final build. Record actual CPU and elapsed.
- [ ] `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj
  -c Release -f net10.0 --no-build --no-restore --filter
  'FullyQualifiedName~EquipmentReadFixtureTests|FullyQualifiedName~EquipmentFixtureUpdateGuardTests|FullyQualifiedName~ReadDatabaseManifestTests|FullyQualifiedName~RecipeReadFixtureTests|FullyQualifiedName~UnifiedReadFixtureTests'
  -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
- [ ] `git diff --check`; full report exact files/commands/exits/time/CPU/cleanup, deferred DB gates,
  unneeded step-owned temp cleanup, retained evidence under unique `.artifacts/equipment-fixtures-01/<guid>`.
  Stop all task commands/writes, then RESULT commands_stopped=true. No commit or DB refresh by Gemini.

## Maintenance implementation contract

This is separate from GET testing and is authorized only for the exact generation named above.
Expose behavioral IEquipmentReadFixtureUpdater/EquipmentReadFixtureUpdater. Use existing
TestDatabaseSettings.Load and ReadTestDatabaseSettings.FromSources; secrets never appear in stdout,
arguments, reports or tracked files. Static pure EquipmentFixtureUpdateGuard checks identities/hashes;
no artificial interface for this utility. Resolve Context7 before new library documentation questions.

1. Acquire existing ReadLifecycleLock for the current registry; validate STOP and the exact target
   database, generation and reader role name. Require complete independent settings, a unique Ready
   registry record with matching server/database/role OIDs, ownership nonce and existing schema hash.
   Refuse any other target even if similarly named. Before SQL mutations archive old manifest
   (provided by Codex under step evidence), registry.json and current generation stage journal as
   non-secret metadata. Do not copy env credentials. Evidence directory must be inside ignored
   `.artifacts/equipment-fixtures-01/`; refuse repository root, shared parent or outside paths.
2. Open maintenance admin settings and verify live server identity, database/role OIDs and exact
   ownership markers using existing provisioning identity checks as reference. Open ONLY verified
   target for data operations; compare schema catalog hash to pinned expected hash, no migrate.
3. Require the owned reader originally LOGIN and no other target database connections. Set only
   that reader NOLOGIN; recheck zero other connections after this closes the new-connection race.
   Do not terminate connections; if any exist restore LOGIN and fail. Use one admin target connection
   for maintenance (Pooling=false). Preserve all other role attributes/password/ACLs.
4. In one explicit transaction lock the three equipment tables for writes. Compute live deterministic
   table hashes; all original13 table counts/hashes must exactly match archived old manifest and
   new expected manifest. New tables must all be empty for initial update OR all match new expected
   content exactly for idempotent retry. Any partial/unexpected equipment data fails without overwrite.
5. If empty, insert only 12/6/3 synthetic factory rows in FK order using the same transaction/context;
   do not invoke full ReadFixtureData.SeedAsync. No DELETE/TRUNCATE/reset/upsert over existing rows.
   Grant SELECT only on these3 tables to the exact existing reader. Compare live16 hashes to expected
   new manifest before transaction commit. Pre-commit failures roll back data+ACL transaction.
6. Restore LOGIN in finally on every ordinary failure/success before reader preflight. Record a
   non-secret recovery marker BEFORE disabling login; leave it on interruption and refuse a new
   mutation when unresolved. A recovery invocation is allowed only with revalidated same ownership
   and archived original LOGIN=true: restore LOGIN, preserve evidence, then require normal revalidation.
   Do not clear global pools. Close only owned connections.
7. After commit and restored login run existing ReadTestDatabase.ValidateAsync with NEW manifest
   using existing reader credentials, then exact reader counts12/6/3. These are SELECT-only.
8. Preserve existing registry APIs/immutable defaults. This narrow maintenance command may atomically
   replace target's FixtureSha256 in central registry AND its stage journal only after validation.
   All other fields/entries stay byte-equivalent semantically. Archive originals; compare exact previous
   file hashes immediately before replacements under lifecycle lock. Stage remains Ready. Do not use
   SaveEntry to bypass its immutable identity guard or weaken EnsureSameIdentity/LoadEntries globally.
   A crash between the two replacements must fail closed on next LoadEntries; retain before/after files
   and an explicit recovery marker. Recovery finishes only the exact reviewed hash transition after
   repeating live identity/content/preflight checks; never accept arbitrary mismatched metadata.
   Idempotent repeat after success reports already-current and revalidates, no duplicate rows.
9. .env.get-tests.local stays byte-identical (same credentials/OIDs/nonce/generation). No new generation,
   no create/drop database/role, no cleanup of any database. Output only safe status/counts/hash/timings.

Pure guard tests must reject wrong target/generation/OID/server/nonce/schema, non-Ready or missing
registry entry, changed original13 data, partial/nonmatching new data, outside/shared evidence path
and conflicting metadata transition. Assert accepted empty->expected and expected->expected retry.
No integration/mutating suites by Gemini. Runtime maintenance proof belongs to Codex invocation.

## Codex maintenance step (user authorization recorded)

1. Independently review stopped diff and report. Repeat relevant pure gates; compare original table
   hashes exactly and inspect provider seed/hash ordering without executing seed against current store.
2. Run reviewed `dotnet exec server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll
   update-equipment-get-fixtures --env-file .env --settings-file .env.get-tests.local
   --previous-manifest <absolute baseline manifest from assignment>
   --evidence-directory <absolute unique step-owned maintenance path>`.
   Secrets remain only in ignored env files. Capture output privately; redact before reporting.
   This adds only reviewed fixtures and table SELECT grants to CURRENT verified database,
   updates only its fixture hash metadata and preserves credentials/settings identity. No migrations.
3. Validate unchanged identity/ACL/schema and new fixture hashes through existing SELECT-only preflight;
   read exact counts12/6/3 through the same reader, prove original13 content unchanged, registry still
   Ready with same identity, and env-file hash unchanged. No deletion, broad cleanup or mutating test suite.
4. Write durable Codex acceptance report, clean only verified step-owned temporary evidence,
   focused commit `test: add persistent equipment read fixtures`; record hash in mailbox before next handoff.
5. Publish APP-EQUIP-GET-01 only after the current generation's equipment fixtures are ready and task accepted.

Failure: retain evidence/settings identity, report explicitly, no in-memory/disposable/admin-read
fallback, no deletion of existing generations. Generated manifest intentionally requires refresh;
do not claim old generation passed with the new expected fixture content.

## Correction round1 — PREP-EQUIP-GET-01-C1

Initial implementation was not accepted. Exact findings, reproduced defects and correction criteria:
[Codex review R0](../reports/2026-10-13-equipment-get-fixtures-review-r0-codex.md).
All eight items in that report are acceptance requirements; they refine existing maintenance gates,
not permission to implement equipment queries or execute maintenance. Retain this initial review.

Allowlist stays the same with these focused additions: options/result/data-state main-type files,
`IEquipmentFixtureMetadataStore.cs`, `EquipmentFixtureMetadataStore.cs`,
`EquipmentFixtureRecoveryRecord.cs` under TestSupport/Postgres/Reads, and filesystem-only
`EquipmentFixtureMetadataStoreTests.cs` under Infrastructure.Tests/Postgres. Small private helper
types may remain private inside owning class. Additional behavioral dependencies require interfaces.
No edits to ReadDatabaseRegistry, ReadTestDatabase, provisioning/cleanup/shared GET-policy behavior.
Add `--recover` only to this explicit command, document safe invocation in reusable README.
New report path `docs/superpowers/reports/2026-10-13-equipment-get-fixtures-c1-antigravity.md`.
Correct factual errors in initial report with an explicit dated correction (preserve original run history).
Final Infrastructure filter adds `FullyQualifiedName~EquipmentFixtureMetadataStoreTests` to previous five
families. Run only those affected pure tests; no database commands, schema changes or other suites.
Record meaningful RED reproductions and GREEN final gates; stop all writes/commands before RESULT.

## Correction round2 — PREP-EQUIP-GET-01-C2

C1 remains unaccepted. Resolve all seven concrete items in
[C1 independent review](../reports/2026-10-13-equipment-get-fixtures-review-c1-codex.md).
Same source allowlist and no DB commands; no new query implementation. Regression data must use
the actual13-table baseline and16-table current manifest. The aggregate predecessor FixtureSha256 is
`96612d3f949a0a14cc707e4ae3d6b1cb898c38e45008c4c06cc361359c8221c9`, NOT the archive FILE SHA256.
Keep maintenance/recovery specific to this exact authorized target and reviewed old/new data.

New report `docs/superpowers/reports/2026-10-13-equipment-get-fixtures-c2-antigravity.md`.
Allow one focused additional test file `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/EquipmentFixtureRecoveryTests.cs`
for filesystem/pure recovery bootstrap/state validation. Add its name to exact affected filter.
Small recovery bootstrap/identity validation may be extracted into the existing metadata store and guard;
do not alter shared registry/preflight/provisioner behavior. Meaningful RED evidence then mandatory style,
one final bare-m Release solution build, selected Infrastructure pure tests only, exact evidence/cleanup
and stopped RESULT. Round2 of maximum3; do not claim all findings fixed without concrete verification.

## Correction round3 — PREP-EQUIP-GET-01-C3 (final permitted round)

Resolve all six findings and minor cleanup in
[C2 independent review](../reports/2026-10-13-equipment-get-fixtures-review-c2-codex.md).
Same task family and source scope, no DB commands or shared preflight/registry changes. Add tracked
predecessor manifest named in review and TestSupport.csproj output-copy item; this is the only new
deliverable allowance. Existing guard/metadata/recovery files and tests handle remaining changes.

New report `docs/superpowers/reports/2026-10-13-equipment-get-fixtures-c3-antigravity.md`.
Use actual archived baseline bytes for durable predecessor, not fabricated contents. Keep source
fingerprint manifest synchronized if any tracked fixture source changes. Tests read predecessor
from output and must pass without ignored baseline. Record exact mandatory tool restore/style pipeline,
one final Release solution bare-m build, only affected pure Infrastructure filter, RED/GREEN/evidence/
cleanup/stopped confirmation. No all-project unrelated test runs or Codex probe execution.
No fourth correction without user decision; unverified/unmet criteria must be reported as incomplete.

## User-authorized correction round4 — PREP-EQUIP-GET-01-C4 (test-first)

The user explicitly answered the exhausted-round decision: "Codex пишет RED-тесты, Gemini
исправляет — ещё один круг". This permits exactly one additional round in this same family;
it does not reset the counter or switch the executor. The existing antigravity/file session remains.
Codex resumed BLOCKED90 to REVIEWING91 after checking stopped C3 RESULT and retaining its review.

Resolve the four remaining requirements in
[C3 independent review](../reports/2026-10-13-equipment-get-fixtures-review-c3-codex.md), preserving
the original maintenance objective. No schema changes, DB commands or new Application queries by Gemini.
Codex supplies the frozen behavioral regressions and RED evidence in
[C4 RED handoff](../reports/2026-10-13-equipment-get-fixtures-c4-red-codex.md).

Additional precise scope:

- New Infrastructure.Tests/Postgres files `EquipmentFixtureRecoveryEvidenceTests.cs` and
  `EquipmentFixtureRecoverySafetyTests.cs` are Codex-owned acceptance tests. Do not weaken, skip,
  remove or alter them; report contradictions to Codex. Add separate tests if useful. Existing
  tests may receive realistic evidence setup required by the strict protocol, preserving assertions.
- New TestSupport/Postgres/Reads DTOs `EquipmentFixtureOwnershipSnapshot.cs` and
  `EquipmentRollbackReaderSnapshot.cs` and two guard signatures are minimal RED scaffolding.
  Implement these guards and wire them into the actual updater, not just isolated tests.
  Remove the RED-only comments/no-op bodies. Additional private sampling helpers may remain in updater;
  behavioral dependencies require interfaces, and extra public files require a bounded scope update.
- `EquipmentFixtureRecoveryRecord` gains optional StagePostimageHash/RegistryPostimageHash contracts.
  Actual MetadataPrepared markers require complete independently verified old/new file hashes/references.
  Existing pre-SQL marker phases may omit postimage hashes until preparation finishes.

Durable evidence contract: before SQL mutations archive exact old bytes under
`<unique evidence>/preimages/<generation>.stage.preimage.json`, `registry.preimage.json` and
`previous.manifest.json`. Before the first metadata replacement save complete successor bytes as
`<evidence>/<generation>.stage.updated.json` and `registry.updated.json`, then atomically publish
MetadataPrepared marker at `<registry>/<generation>.equipment-recovery.marker` with references and
all four exact file hashes. Only then replace stage followed by central registry. Use immutable writes;
an existing matching archive belonging to the same marker may be reused, but conflicting content or
a directory from another run must fail before metadata/SQL changes. Do not silently replace archives.
The updater must no longer publish MetadataPrepared before the store has prepared actual snapshots.

Recovery validates the marker's referenced evidence directory, all required archive bytes/hashes,
the exact tracked predecessor file and full identities. Current stage/central files must match exact
saved old/new images; unrelated entries and jointly altered target metadata cannot be adopted as
a new baseline. Valid committed transitions old/old, new/old and new/new finish to saved new bytes;
central-new/stage-old or arbitrary drift fail closed. A failure preserves live metadata, marker and
existing evidence. Bootstrap phases before metadata preparation use verified old images and may
prepare successors only after proving live committed data; they must not invent missing archives.

Rollback with admin-proven empty new tables requires exact old/old metadata and preserved original13
hashes, then a SELECT-only reader probe on only those13 tables. Sample current/session user, actual
database/OIDs/server/markers, all role flags including inherit/replication/bypass-RLS, memberships,
database ownership, database/schema CONNECT/USAGE and absence of CREATE/TEMP/ownership, effective
relation/column mutation privileges across non-system schemas, sequence privileges and executable
application routines. Supply real sampled values to ValidateRollbackState before deleting the marker.
Do not query inaccessible equipment rows as the old reader or weaken shared16-table preflight.

Every LOGIN restoration, including both fresh-connection fallback paths, samples live owned
database/role names, OIDs, server and both markers through that connection and validates against
independent settings and saved baseline BEFORE ALTER ROLE. Guards alone are not SQL-path proof;
Codex independently reviews wiring, probe SQL and exception ordering after stopped RESULT.

Run mandatory format/style pipeline and one final bare-m Release solution build after final source
edit. Selected pure Infrastructure filter is the existing seven families plus
`FullyQualifiedName~EquipmentFixtureRecoveryEvidenceTests|FullyQualifiedName~EquipmentFixtureRecoverySafetyTests`.
Use net10.0, --no-build --no-restore, MaxCpuCount0/xUnitMaxParallelThreads0. No broad or DB suites.
Preserve Codex RED evidence and protected unrelated changes, settings and fixtures12/6/3. No agent
launch/delegation, worktree, commit, merge or push. Report exact commands/results/CPU/timings,
limitations, cleanup and stopped status to
`docs/superpowers/reports/2026-10-13-equipment-get-fixtures-c4-antigravity.md` before RESULT.

Parallel Codex preparation, now explicitly authorized by the user, owns only new drafts under
`.artifacts/equipment-query-test-drafts/` while Gemini runs this correction. It uses committed snapshots
and accepted design, does not read Gemini partial source, modify shared build inputs, run shared
builds/tests, change HEAD or publish a second assignment. Preparation is not permission to start
equipment implementation before fixture maintenance acceptance and commit.

## User-authorized correction round5 — PREP-EQUIP-GET-01-C5

After C4 independent findings, user explicitly said2026-10-13: "Можно еще добавить один круг".
This authorizes exactly round5 with the same Gemini/session, not a reset or round6. C4 remains
unaccepted; read [C4 review and reproductions](../reports/2026-10-13-equipment-get-fixtures-review-c4-codex.md).
Codex prepares additional frozen RED tests before this handoff, retaining all previous181 tests.

The recurring defect is separation between isolated guards and the actual recovery flow. Add one
specific read-only evidence boundary, not a generic recovery framework:

```csharp
Task<EquipmentFixtureValidatedRecovery> IEquipmentFixtureMetadataStore.ReadValidatedRecoveryAsync(
    string registryDirectory, string evidenceDirectory, CancellationToken cancellationToken = default);
EquipmentFixtureValidatedRecovery(
    EquipmentFixtureRecoveryRecord Marker,
    ReadDatabaseRegistryEntry BaselineEntry,
    ReadDatabaseRegistryEntry StageEntry,
    ReadDatabaseRegistryEntry RegistryEntry);
```

This boundary reads/validates without creating, repairing or replacing files. Require the marker and
exact referenced immutable old archives, tracked predecessor bytes, all applicable new snapshots,
known marker phases/owned identity and pinned old/new transition. For MetadataPrepared verify all
four referenced hashes AND that complete new bytes represent only the authorized FixtureSha256
change to the complete saved files. Current live files must match exact saved old or new bytes;
deserialized equivalence is insufficient. For BeforeLoginGate/DbCommitted require exact old/old
metadata and verified old evidence, but do not require/pre-create successor files. Return baseline
identity/timestamps from saved old stage/central, not caller/current files or marker maintenance time.
Reject unrelated entries, unknown-field/whitespace drift and conflicting directory references.
No markerless/evidenceless compatibility path; adapt old test setup rather than weaken this contract.

Actual updater HandleRecovery calls this boundary BEFORE any recovery ALTER/LOGIN action, combines
the returned context with independent settings/live OIDs/markers/schema validation and derives its
baseline from the returned saved entry. Do not independently construct baseline from current stage.
Before clearing rollback marker, require that context's exact saved old/old files still match, prove
admin original13 hashes/new3empty and reader safety. Revalidate live metadata against the same evidence
at completion to detect drift; do not adopt newly reread current files as a baseline.

Reader sampler must derive actual current_database/databaseOID/current_user/roleOID/server/both
markers through readerConn. Remove adminConn from its parameter list and use a private
SampleReaderOwnershipSnapshotAsync(readerConn, token) without expected name parameters. Admin catalog
sampling remains separate for all LOGIN restoration ownership checks. Do not copy expected values
or admin values into readerSnapshot. Existing safety tests cover rejection of sampled bad identity;
Codex independently inspects actual SQL and connection use, and selects SELECT-only live proof.

Remove updater's premature WriteRecoveryMarkerAsync("MetadataPrepared"). Store publishes this phase
only AFTER complete old/new images/hashes are durable, before first replacement. For committed
bootstrap, validate all existing evidence/live files before preparation or marker mutation. Refusal
leaves every existing file and directory entry unchanged. Preserve failures/crash evidence; never
delete markers to get past validation. Avoid check-then-overwrite immutable archive writes.

Codex adds guard signature ValidateFreshEvidenceDirectory(string evidenceDirectory) as RED scaffold.
Before a normal mutation run captures archives or changes SQL, require a newly owned nonexistent
directory and then create it under lifecycle lock. Initial path validation must not unconditionally
create the directory first. Completed idempotent checks may return read-only before fresh-directory
claim, so repeating a successful operation remains safe. Recovery reuses only marker-proven archives.

New exact allowlist additions: TestSupport/Postgres/Reads/EquipmentFixtureValidatedRecovery.cs and
Infrastructure.Tests/Postgres/EquipmentFixtureRecoveryBootstrapTests.cs. Existing store interface,
store/guard/updater and related allowed tests may change. Keep behavioral interfaces and composition;
no public generic pipeline or new dependency. New read-only method/null stub and fresh-directory
no-op are compile scaffolds, never completed functionality or committable placeholders.

Frozen tests: all C4 Codex tests plus BootstrapTests, SHA lock in .agent-exchange/c5-red-tests-lock.json.
Do not edit/weaken/remove/skip them. No production compatibility branch justified by test-only setup.
Codex already restored accidental reusable README deletion and added narrow predecessor -text Git
attribute; preserve both exact files/hashes. No fixture12/6/3 changes, shared registry/preflight behavior,
schema, query implementation, DB commands, CLI/API agent launches, worktrees, commits, merge or push.

After last source edit full mandated restore/format-style/CSharpier/style-check pipeline, one final
Release solution build bare-m, then previous nine-family pure filter plus
FullyQualifiedName~EquipmentFixtureRecoveryBootstrapTests with Release/net10.0/--no-build/--no-restore,
MaxCpuCount0/xUnitMaxParallelThreads0. No broad/integration/mutating suites. Verify frozen hashes.
Report exact commands/exits/timings/CPU/concurrency, each actual caller fix, limitations and cleanup to
docs/superpowers/reports/2026-10-13-equipment-get-fixtures-c5-antigravity.md. Stop all commands/writes
before RESULT. Codex executes authorized current-generation maintenance only after source acceptance.
