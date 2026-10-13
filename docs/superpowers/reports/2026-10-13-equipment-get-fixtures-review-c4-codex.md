# PREP-EQUIP-GET-01-C4 — independent review

2026-10-13. Session9fd4459d-5622-4461-9329-55bf1dd8b06f, antigravity/file.
Stopped RESULT94 claimed REVIEWING95. **Not accepted. Database remains unchanged.**
User subsequently explicitly authorized one more correction, C5; no executor switch or retry reset.

## Evidence and useful improvements

Root reviewed the actual stopped source/diff/report. Separate existing Codex reviewer independently
checked LOGIN and rollback paths, read-only with no commands accessing DB/build/tests.
Frozen Codex tests and protected AGENTS/user infrastructure review/GET settings all match C4 lock hashes.
All four LOGIN restore paths now sample and validate catalog ownership before ALTER; rollback now
checks the expected flags/memberships/ownership/ACL categories. The metadata store prepares successor
snapshots before its replacements. Those improvements do not complete the original recovery contract.

Root ran the exact nine-family pure Infrastructure filter from C4 handoff against stopped Gemini
Release/net10.0 binaries with --no-build --no-restore and MaxCpuCount0/xUnitMaxParallelThreads0.
Exit0:181 passed,0 failed/skipped;714ms test duration. CPU16; actual host timing in test-summary.json.
This is preliminary verification, not a final source build or acceptance. Required final gates remain
deferred while material requirements fail. No integration/mutating suite or live DB command executed.

Evidence: `.artifacts/equipment-fixtures-01/codex-c4-review-cc8d4fbc68c749af9678685bd3107bda/`.
Contains selected.log/TRX/test-summary and isolated filesystem probe source/project/log/timing.
Probe uses real current EquipmentFixtureMetadataStore with fixed Codex test-only filesystem setup;
reflection is limited to the frozen test fixture's setup/private paths, never production private logic.
No new package dependencies or shared solution rebuild; no database connection.

## Remaining required behavior

1. **Evidence is not validated before recovery actions/rollback completion.** Updater720-732 still
   obtains baseline CreatedAtUtc from current candidate, not saved old bytes. LOGIN739-781 and rollback
   marker removal806-818 precede any saved-evidence verification. Metadata store only runs committed
   branch844. Empty-table recovery can discard evidence after corrupt/missing archives, jointly changed
   timestamps or changed unrelated registry entries. Add a read-only validated-evidence boundary before
   any recovery ALTER, derive baseline from it, and require exact saved old/old bytes for rollback.
2. **Reader proof uses admin identity.** Updater922-927 samples Ownership through adminConn, then
   samples reader counts/ACLs through readerConn without actual current_database/OID/server/role OID/
   markers. The guard receives admin identity and cannot reject a wrong reader endpoint with matching
   names/counts. Sample actual reader identity entirely through readerConn, independently of expected
   names; retain before-ALTER admin catalog validation for ownership restoration.
3. **Actual updater still publishes MetadataPrepared too early.** Updater577-578 precedes store
   preparation at580-586. A crash there leaves no successor snapshots/hashes; store531 demands them.
   Real filesystem reproduction of that reachable arrangement fails `Saved stage postimage is missing`.
   Store must be the only publisher of MetadataPrepared, after durable preparation. Remove premature
   caller publication; protect valid DbCommitted bootstrap and all actual phase boundaries.
4. **Markerless compatibility branch bypasses required evidence.** Store321-425 explicitly falls back
   without marker/preimages for older unit tests. Probe removes all saved evidence from a controlled
   stage-new/registry-old arrangement: recovery ACCEPTS and changes registry, creating only2 recovered
   files afterward. Expected fail-closed refusal. Remove fallback; adapt old positive test setup to the
   required evidence contract instead of preserving insecure behavior for tests.
5. **Bootstrap mutates evidence before rejecting drift.** Store582-631 saves new images and replaces
   marker before validating live registry at634 onward. Probe with DbCommitted and unrelated generation
   drift throws as expected but marker changes and archive file count grows3->5. Required refusal
   preserves marker/archive/live files. Validate full old/new arrangement before all preparation/writes.
   Exact live byte matches also remain unproven: current recovery compares deserialized fields rather
   than live file SHA to saved complete old/new images. Cover whitespace/unknown-field drift as well.

These gaps explain why isolated tests are insufficient: the original function and actual callers must
be checked separately. C5 must improve evidence boundary/wiring rather than add compatibility branches.

## Small Codex corrections and preservation

The reusable README had been replaced by literal `0` (133 committed lines deleted). Codex restored
all committed content and appended a bounded maintenance section clearly marked pending acceptance.
No existing runner descriptions were removed. No unsafe execution advertised as completed.

Archived predecessor is raw CRLF bytes SHA84d00211d08670f3b67e01f11c7033a1e2a5a1d8e76c8a89cddf8fbe3ac51b7a.
Default Git `* text=auto eol=lf` would normalize it to SHA63b787a72085362f650290918117dad629dd8904889d4ef36fdd9c2f526663e7.
Codex added a narrow -text/whitespace=cr-at-eol .gitattributes entry to preserve the required exact archive
in Git. Its index/blob SHA must be checked before the eventual implementation commit.
These trivial file corrections are uncommitted; safety implementation remains with selected Gemini.

No cleanup failure; owned probe/test scratch disposed. Retain RED/C4 and prior evidence/baseline for
unresolved behavior. No DB/role created/deleted or connection opened. Source verification stopped before
next handoff; user authorized C5 explicitly, so no implicit further round or executor substitution.
Future equipment test/tool drafts remain ignored and uncompiled outside shared solution. User confirmed
BrewPlan equipment/water belongs to its following separate step; detail SessionReference remains agreed.
