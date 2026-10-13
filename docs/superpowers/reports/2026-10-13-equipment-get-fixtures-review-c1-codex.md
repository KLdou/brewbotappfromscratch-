# PREP-EQUIP-GET-01-C1 — independent review

Date2026-10-13; same session `9fd4459d-5622-4461-9329-55bf1dd8b06f`.
Stopped RESULT80 claimed as REVIEWING81. **Not accepted; correction2 required.** No DB writes.

Actual improvements: non-pooled maintenance connections, disposed catalog DataSource, both live
ownership markers and independent identity fields, transaction locks/read/content validation before
commit, CLI duplicate/unknown switches, split public types. Initial table content remains unchanged.
These improvements do not resolve the following concrete blockers.

## Reproduced without PostgreSQL

`dotnet run --project .artifacts/equipment-fixtures-01/codex-review-c1/Probe.csproj -c Release`, exit0,
ProcessorCount16, no database connection opened. Observations:

1. The REAL archived13-table manifest is rejected by ValidatePreviousManifest. Its FILE SHA256 is
   `84d00211d08670f3b67e01f11c7033a1e2a5a1d8e76c8a89cddf8fbe3ac51b7a`, but its FixtureSha256
   aggregate (also actual registry fixture identity) is
   `96612d3f949a0a14cc707e4ae3d6b1cb898c38e45008c4c06cc361359c8221c9`.
   PinnedBaselineFixtureSha256 incorrectly contains the FILE hash. Fix to aggregate; keep a separately
   named file hash only if checking archived bytes. Add regression that loads ACTUAL tracked/archived
   manifest data, not artificial test values copied from a wrong constant. Check aggregate recomputation,
   exact predecessor/successor table SETS, migrations and versions, pinned schema/new content aggregate.
2. Metadata store already-current fast path accepts both journal/central DatabaseOid999 while its
   caller verified DatabaseOid123. Matching hashes alone are not matching identity. Compare ALL fields
   to verified currentEntry before ANY fast path, replace or recovery, allowing only exact old/new
   FixtureSha256 difference. Require one target entry, reject duplicate/foreign/mismatched fields.
   Existing filesystem tests must verify altered OID/role/server/nonce/CreatedAt/Stage/schema identities,
   not only corrupted hashes; then preserve every other generation exactly.

## Remaining source defects

3. **Recovery still unreachable for its primary case.** UpdateAsync calls ReadDatabaseRegistry.FindEntry
   before dispatching HandleRecoveryAsync. FindEntry -> LoadEntries rejects old central/new journal
   hash conflict, so stage-only interruption cannot reach metadata recovery. Under explicit --recover
   parse validated saved old/new preimages and recovery record WITHOUT the strict reconciler, verify
   every immutable field against independent settings/live markers and candidate snapshots, perform
   appropriate validation, then repair exact old/new transition. Ordinary LoadEntries must remain strict.
   Add filesystem-only recovery-bootstrap regression that begins with real ReadDatabaseRegistry
   stage/central conflict; testing the metadata method alone bypasses the failing entry path.
4. **NOLOGIN and recheck still outside try/finally.** Failure/cancellation between ALTER success and
   recheck completion leaves the reader NOLOGIN on an ordinary exception. The restoration try/finally
   must begin BEFORE attempting ALTER, cover gate/recheck/transaction, and use a fresh non-pooled verified
   maintenance connection if the first is broken. Record restoration failure explicitly, retain marker.
   Current finally logs raw ex.Message; safe diagnostic type/code only. CLI also prints arbitrary
   ex.Message from settings loaders: use allowlisted stage/type/SQLSTATE, never raw config values.
5. **Recovery reorders validation and loses states.** HandleRecoveryAsync validates only names from
   marker, ignores OIDs/server/nonce/old/new hashes/OriginalReaderCanLogin, changes metadata BEFORE
   reader content preflight, and cannot recover MarkerCreated / rollback-before-commit / DB-committed
   before either metadata file changed. Require full record identity and OriginalReaderCanLogin=true.
   Restore login, inspect live16 hashes with verified admin; if all3empty + original13 unchanged, leave
   original metadata untouched, validate preserved old state, close marker as rollback recovery and
   allow normal retry. If all3exactnew, SELECT-only new reader preflight FIRST, then complete transition
   for old/old, new/old, or new/new metadata. Reject all partial data and any other hashes. Assert counts.
   Idempotent normal invocation after success should avoid ALTER/GRANT/transactional writes entirely;
   simply verify reader/content/metadata and return alreadyCurrent.
6. **Recovery evidence still overwritten and not durable enough.** UpdateAsync File.Copy(overwrite:true)
   runs before recovery validation and replaces baseline backup with interrupted state on same-directory
   retry. Require new normal-run evidence directory; recovery uses original immutable preimages identified
   in marker plus a new recovery-run directory. Persist complete old/new registry/journal snapshots and
   their exact hashes BEFORE first replacement; compare each current file to its reviewed old/new bytes.
   Keep marker across reader-preflight/metadata failure, no blanket overwrite. Atomic marker publication
   (temp+replace) and stage updates with recovery phase/preimage references; do not leave a truncated marker.
7. **Composition/tests/evidence.** Updater must constructor-inject required metadata interface; CLI is
   composition root and constructs dependencies. Test scratch paths belong to ignored repo .artifacts,
   not system TEMP; remove only verified owned test directories and fail/record cleanup errors (currently
   catch silently ignores deletion failure). Provide actual RED and raw evidence, not claims. C1 report
   claims Context7 queried without ID/query results or distinction from Codex supplied lookup; state
   actual tool availability/actions precisely. It also reports a nonexistent Codex r0-probe path; actual
   preserved directories are codex-review-r0 and codex-review-c1. Amend facts without rewriting run history.

No final build/test acceptance gates run for this unsafe source version; pure reproductions above
justify correction before touching current DB. No schema change or mutating suite selection.
Keep13-table baseline and both Codex probes until accepted; no other-step resources deleted.
