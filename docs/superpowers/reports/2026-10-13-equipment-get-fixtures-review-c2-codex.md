# PREP-EQUIP-GET-01-C2 — independent review

Date2026-10-13; session9fd4459d-5622-4461-9329-55bf1dd8b06f. Stopped RESULT84 was archived;
its uppercase outcome COMPLETED was normalized to protocol completed only, then claimed REVIEWING85.
**Not accepted; final correction round3 required. No database writes/maintenance executed.**

Root Codex reviewed source and ran a pure reproduction; an additional native Codex reviewer independently
read the stopped source and confirmed all six substantive blockers. That reviewer made no edits, tests,
builds or database connections. No executor/model substitution occurred.

## Verified improvements and evidence

Actual archived baseline is now accepted. A pure probe recomputed current expected fixture/source
hashes and `Matches` returned true; source fingerprint8bcc622f84bb7b462f8ff23afb5e0f06191043356021cbe0504cd98abdb8946b.
Original13 counts/content hashes and protected AGENTS/user review/GET-env hashes remain unchanged.
`git diff --check` exit0. Probe command:
`dotnet run --project .artifacts/equipment-fixtures-01/codex-review-c2/Probe.csproj -c Release`, exit0,
ProcessorCount16, no database connection. It reproduces actual updater call with candidateStage=new,
central=old: `RecoverInterruptedTransitionAsync` rejects old central as neither baseline nor target.

## Final correction criteria (all mandatory)

1. **Validate recovery against LIVE identity BEFORE ALTER LOGIN.** Updater581-594 only compares marker
   against settings/candidate; liveDbOid/liveRoleOid/liveServerIdentity/liveCatalogSchemaSha256 arguments
   are unused. Run equivalent ValidateSettingsAndRegistry with a validated candidate/baseline identity
   and ALL passed live fields, require both metadata candidates' full identity and exact old/new hashes.
   Check markers and independent OIDs/server/schema on fresh fallback connections before restoring
   role state; reject changed live server/OID/schema before any ALTER. Marker validation includes exact
   names, nonce, originalLOGIN=true, hashes and allowable recovery phase. No change to shared validators.
2. **Pass verified predecessor identity through recovery.** Updater660 passes new-hash candidateStage;
   store442 then rejects old registry. Establish a verified baseline identity with pinned OLD aggregate
   independent of current stage hash and pass that consistently. Test actual bootstrap combination
   stage=new, central=old, incoming candidate=new, not only direct helper with baselineEntry. Support
   old/old (DB committed before metadata), new/old and new/new; reject foreign/unexpected states.
3. **Empty rollback recovery needs its own narrow baseline checks.** Updater626 calls old13 manifest
   through shared ReadTestDatabase; shared live hashing ALWAYS reads16 tables, lacks equipment grants
   on old store and mismatches predecessor source/table counts. Do not call this path with old manifest.
   Use already-verified admin identity/schema/original13 hashes and all3empty, strict old metadata, then
   SELECT-only reader checks for exact original13 table permissions/counts and its identity/security flags.
   Do NOT query equipment rows via reader lacking grants, change grants, or bypass/change shared preflight.
   Leave old metadata unchanged, restore LOGIN, close marker only when preserved old state is proven;
   return recovered-but-not-updated for later normal retry. Test branch selection and no reader query of3.
4. **Durable immutable recovery evidence still missing.** Capture old manifest/registry/journal before
   SQL mutation in a NEW normal-run directory; no overwrites. Prepare full old/new journal and central
   bytes plus hashes before first replacement. Marker must atomically record evidence references and
   phases (before LOGIN gate, DB committed, metadata prepared/completed), and retain until full success.
   Recovery uses original referenced preimages/postimages and a NEW recovery-run evidence directory;
   compare current files against EXACT saved old/new bytes and reject changed unrelated entries or
   unexpected bytes before repair. Current backupStage files deleted right after replacement are not
   a substitute. Do not overwrite/remove unresolved evidence on error. Test interrupted stages using
   saved snapshots and corrupted current/backup evidence; remove temp/bak own leftovers on success/failure.
5. **Complete metadata identity includes timestamps.** Store EnsureSameIdentity omits CreatedAtUtc and
   CleanedUpAtUtc. Require exact equality for every field except specifically permitted FixtureSha256;
   Ready expected/actual, no cleanup timestamp changes. Tests cover timestamps in normal, fast and
   recovery paths, preserve other generations. Validate target hash before all fast paths too.
6. **Tests must survive clean checkout and artifact cleanup.** RecoveryTests90 requires ignored
   .artifacts baseline. Add exact reviewed original manifest as tracked
   `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/equipment-fixtures.predecessor.manifest.json`
   (byte hash84d00211...; no secrets), copy to output through TestSupport.csproj, and load from output.
   Archived acceptance evidence remains ignored and tests must not depend on it. Add negative mutation
   coverage for actual predecessor/new manifest aggregate/schema/migration/set guards; don't merely assert
   aggregate in test while guard accepts a malformed internally inconsistent manifest.

Minor mandatory cleanup in same correction: remove updater parameterless constructor (CLI already
constructs interface dependency). Fix C2 report claiming all7 verified despite only helper bootstrap
tests; provide real RED/GREEN logs and exact tool restore/style commands, elapsed host times and paths.
Do NOT rerun all Infrastructure/Application suites: only selected affected pure filter. Gemini must
not run Codex scratch probes or change those retained files. Preserve all baseline/probe evidence.

Final full build/selected acceptance tests deferred until corrected source, no schema/DB suite selected.
One correction remains. If round3 still has a material unmet requirement, ask user instead of round4.
No files/resources deleted in this review; own codex-review-c2 probe retained for unresolved evidence.
