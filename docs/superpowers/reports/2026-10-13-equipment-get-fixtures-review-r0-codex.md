# PREP-EQUIP-GET-01 — initial independent review

Date: 2026-10-13. Session `9fd4459d-5622-4461-9329-55bf1dd8b06f`.
RESULT76 was stopped and claimed as REVIEWING77 before source/report inspection.
Outcome: **not accepted; correction round1 required before any live maintenance**.
No database maintenance command or database write was executed by Codex.

## Verified facts

- Actual current manifest has16 tables; all original13 counts/content hashes match the archived
  baseline exactly. AGENTS.md, user untracked review and .env.get-tests.local hashes are unchanged.
- Source factories follow12 equipment (OwnerA10, OwnerB2),6 powers,3 devices with required nullable,
  zero, enum, archive, search-literal and paging-tie cases. Schema/dependencies remain unchanged.
- `git diff --check` exit0 (only existing manifest CRLF normalization warning).
- Temporary pure probe command `dotnet run --project
  .artifacts/equipment-fixtures-01/codex-review-r0/Probe.csproj -c Release` exit0, ProcessorCount16.
  No database connection opened. It reproduced both defects below against the implementer's built DLL:
  (a) empty previous manifest accepted; (b) replacing stage hash then LoadEntries fails with immutable
  identity conflict. Probe source/output are retained pending correction/acceptance.
- Additional native Codex review attempt failed before work with model capacity; no model/executor
  substitution occurred. This report records root Codex's own source/diff review and reproduction.

## Blocking findings and required correction

1. **Guaranteed registry failure after DB commit.** EquipmentReadFixtureUpdater.cs:413 replaces stage
   with the new fixture hash, then line421 calls ReadDatabaseRegistry.LoadEntries while central still
   contains old hash. Existing EnsureSameIdentity compares FixtureSha256, so LoadEntries throws before
   central update. Capture validated entries before replacement; prepare both postimages before first
   write and use compare-before-replace. Keep an identity-bound recovery record through the whole
   operation, support validated interrupted old/new file recovery, and do not weaken registry defaults.
   Add filesystem-only regression tests covering a complete update, stage-only interruption, retry,
   foreign/unexpected file change rejection and unchanged other entries.
2. **Missing pre-mutation ownership proof.** Live DB/role comments are never read; independent settings
   ExpectedDatabaseOid/ExpectedReaderRoleOid/ExpectedServerIdentity are not compared to live values.
   Comparing registry against admin-selected server alone is insufficient. Require settings, registry,
   live OIDs/server AND exact DB/role `BrewBotAppRead:v1:<gen>:<nonce>` markers before opening target for
   mutation or touching role LOGIN. Reject missing independent fields; no fallback nonce from registry.
   Registry entry must match exact database and role names, pinned previous/new fixture hashes and Ready.
3. **Reader gate and pooling.** target catalog DataSource remains alive with pooling enabled, so its
   idle physical target connection is counted as an outsider by line184. Npgsql pools by default and
   Dispose returns connections to pool. Set Pooling=false for every maintenance connection/DataSource,
   dispose catalog source before exclusive reader check, then NOLOGIN and RECHECK absence of readers.
   Count only the current operation's target backend as self. Do not kill readers or clear global pools.
   Context7 resolve `/websites/npgsql_doc` then actual query confirmed this behavior; pinned Npgsql10.0.3.
   Primary source: https://www.npgsql.org/doc/basic-usage.html#pooling.
4. **Lost recovery and swallowed LOGIN failure.** Marker is blindly overwritten at line206, contains
   no complete ownership/preimage/original LOGIN identity, is not checked on entry, and is deleted in
   finally even when restoring LOGIN fails. NOLOGIN happens outside try/finally. Restore must cover the
   ALTER attempt and cancellation; failure must remain an explicit failed result with marker/evidence.
   Add an explicit bounded --recover path for same verified identity, no source/task expansion; preserve
   marker until reader preflight AND registry/journal transition succeed. Never erase unresolved state.
5. **Validation outside transaction.** Live state is read before table locks; CommitAsync line289 is
   before content verification line293. Begin/lock/re-read live state inside the same transaction,
   insert if all3 empty or validate exact already-current state, grant only3 SELECTs, compare all16
   live hashes BEFORE commit. A content mismatch must roll back data and ACL changes.
6. **Weak manifest/metadata guards and evidence overwrites.** ValidatePreviousManifest accepts an
   empty/partial baseline; ValidateMetadataTransition accepts arbitrary current/new hashes and only
   checks Ready. Require exact13 predecessor table set, exact16 expected set, unchanged migrations/schema,
   internally consistent aggregate fixture hashes and authorized old->reviewed-new or new->same states.
   Match registry predecessor hash. Reject conflicting transitions. Evidence run directory must be new
   and not baseline/shared; never overwrite original backups or recovery evidence on retry.
7. **Misleading report/docs and insufficient evidence.** README claims nonexistent equipment kinds
   AllInOne/BIAB/Traditional3Vessel and Active/Archived statuses and9/3 owners; actual fixtures10/2 use
   accepted kinds/statuses. Report table inventory fabricates beer_style7, recipe_ingredient18,
   recipe_step15 and false hashes although source manifest still has2/7/6 and original hashes.
   Correct descriptions and actual table evidence. Add actual RED command/failure evidence, precise
   CPU/concurrency/wall timings, retained raw evidence paths and correct stopped commands vs monitor.
   Do not rerun unrelated Application/all Infrastructure suites sequentially: exact affected pure
   fixture/guard/metadata filters only, parallel across projects only when >1 project selected.
8. **Public type/file and CLI boundary.** Split options/result/enum into their own main-type files;
   keep updater behavioral interface. Reject unknown/duplicate CLI switches and explicit --recover
   misuse. Program.cs currently prints full exception object; output only safe error code/type/status,
   never raw configuration/connection text or stack/inner details to normal stdout/stderr.

Final style/build/selected pure gates are deferred until correction; running them now would not make
this maintenance command safe. No GET scenarios selected during source correction; Codex will prove
real PostgreSQL maintenance and SELECT-only reader preflight only after corrected source acceptance.

## Cleanup

Only own pure probe scratch was created under `.artifacts/equipment-fixtures-01/codex-review-r0`.
Retain it for unresolved finding evidence. Baseline and implementer evidence retained for acceptance.
No database/session termination, pool clearing, file deletion or other-step resource change performed.
