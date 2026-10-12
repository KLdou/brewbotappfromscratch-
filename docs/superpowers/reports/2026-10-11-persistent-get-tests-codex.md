# Codex acceptance — TEST-GET-01, 2026-10-11

Status: **not accepted; correction round 1 required**. No feature commit or main merge.
Baseline remains `1afdeef011ccaff850f3aa1f5a4c416d517e6fb7` on `feat/application`.
RESULT sequence33 confirmed commands/writes stopped; Codex atomically claimed REVIEWING34
before reading the report, diff or source. The unique transport backup is retained.

## Independently observed evidence

- Real PostgreSQL metadata lists `bbget_a4415b83e7a1d660b9ea8eef93f7538c`, OID22955356,
  and the previous ready `bbget_c1ae1a146c03bd01f55b1f890d7ba98c`, OID22951805.
  Both are retained. Source `brewbotapp` and maintenance `postgres` remain present.
- Actual TRX in `.artifacts/get-verification/40978286a0174d0d8793c69d7eb17deb/`:
  total17/passed17/failed0/notExecuted0. Runner summary total9.506s, test9.373s.
- Narrow TRX in `fabcb9a40c6d4afba8c014a8c68cba88`: 4/4 passed, total8.505s;
  `0eb29591b2c04936be51a6ab04486bd0`: another4/4 passed, total8.277s.
  Report does not explain the second repetition of the narrow run.
- `7c773f3b65b3441596a1a3c153e1b049` contains4 failed results, consistent with the reported
  fail-fast experiment; it must not be counted as successful scenario coverage.
- All three successful summaries say WorkerProcessorCount="not recorded". Host CPU count
  is not proof of the test worker's available processor count.
- `.env.get-tests.local` is Git-ignored. Its secret content was not printed.
- Codex ran empty GET selection: exit0, documented no-integration path. Source confirms
  this exit precedes connection configuration, build, test host or DB calls.
- A pure PowerShell5.1 argument probe reproduced the inventory-wrapper bug: invoking a
  child `powershell -File ... -Scenarios @('inventory.packages','inventory.reservations')`
  binds only inventory.packages; inventory.reservations becomes an unbound argument.
  Probe is retained under `.artifacts/persistent-get-acceptance/array-probe.ps1` until fixed.
- No mutating integration suite, provision/refresh, database deletion or source build was
  run by Codex during this review. Static defects already prevent acceptance; repeating
  passing provider tests before correction would not resolve them.

The executor's build/style/pure-test claims have no referenced retained raw evidence in
the report. The reported pure-test evidence directory was cleaned before acceptance.
Do not turn those claims into independent verified gates. Corrected work must retain its
final evidence until acceptance. Existing exports and unrelated user changes are preserved.

## Findings requiring correction

1. **P1 — unsafe concurrent provisioning/recovery and cleanup identity.** The registry
   uses an in-process static lock, not a cross-process lifecycle lock. Prepare immediately
   recovers every unfinished record, so a second process can delete an active preparation.
   Recovery does not compare server identity/OIDs, trusts names/comments and interpolates
   registry strings into DDL. One catch surrounds both database and role cleanup; failures
   are swallowed and records become CleanedUp anyway. A settings-publication failure after
   Stage=Ready also reaches cleanup and can delete the ready store. See provisioner45,
   473–520, 525–600 and registry27–98. Ready stores must never enter automatic deletion.

2. **P1 — unrestricted secret-file publication.** SettingsFile and registry paths are only
   GetFullPath-normalized, not restricted to this checkout. There is no pre-write Git-ignore
   check or recognition check on an existing file. File.Move(overwrite:true) can overwrite
   unrelated files or publish reader credentials to a tracked/outside path. Validate before
   resources/writes, use owned atomic publication/recovery, and preserve prior valid settings.

3. **P2 — implicit reprovisioning and incomplete idempotent validation.** Without Refresh,
   stale manifest, missing settings, connection failure or failed server check falls through
   into new generation creation. A matching registry record checks only server ID before
   returning saved identities; it does not validate actual OIDs, complete ACLs/content/schema.
   Fail clearly for stale/unrecognized state; only explicit initial setup/refresh creates.

4. **P1 — incomplete reader boundary and trusted identity.** Preflight merely returns
   observed server/database/role OIDs and accepts a marker prefix; it has no independently
   expected server/OIDs/nonce to compare. It checks neither ownership nor role memberships,
   public/other schemas, non-fixture/column rights, sequence mutation or SECURITY DEFINER
   execution paths. Provision grants SELECT on ALL tables and sets future default grants;
   needed grants should be explicit. The reader's default read-only setting cannot replace
   ACL validation. Source proof of a forbidden actual INSERT probe exists at provisioner435–444;
   remove it and disclose its execution history honestly rather than claiming SELECT-only
   verification. Perform the same full read-only validator before publishing a ready store.

5. **P2 — drift manifest omits relevant data and current-source checks.** The manifest has
   migration IDs but no migration/source hashes. FixtureSha256 is copied from expectations
   into the supposedly live manifest. Current fixture composition is not checked on the GET
   path. Inventory hashes omit ingredient_kind, unit, AlphaAcidPercent and other projected
   properties; reservation hashes omit canonical/type/unit/fulfilled/expiry fields. Changing
   those facts can pass drift validation. Colon/comma concatenation is ambiguous for aliases
   and nulls, and expected decimal formatting uses current culture while live uses invariant
   G29. Use a complete, typed, deterministic encoding and meaningful pure drift cases.

6. **P2 — meaningful scenario coverage was lost.** Seventeen passing tests do not port the
   agreed cases. Summary IncludeEmpty asserts no output difference; ownership tests use
   loose less-than checks. Missing assertions include nested root grouping, exact units/null
   identities, OR-of-AND/overlap selections, stored/canonical/planned-kind mismatches, stable
   ordering, archived/state filters, canonical ambiguity at Limit1/beyond-end, parent context
   and resolved-ID inventory flow. Some methods reset metrics before checking the previous
   operation. Preserve semantic coverage and exact per-operation counts; no test-count target.
   Scope/provider disposal and actual composition-root/scoped identity checks also need care.

7. **P2 — runner selection/coverage gaps.** The wrapper loses multiple array items as
   independently reproduced and has no ReadEnvFile parameter. The GET runner validates
   trimmed IDs but uses original IDs to index catalog/filter/coverage. Catalog structure and
   nonempty expected method lists are not validated, allowing malformed selected entries to
   evade coverage when another scenario runs. Pure checker lacks valid multi-selection and
   missing-discovery cases and creates/deletes fixed stdout.tmp/stderr.tmp in the root.
   Restore temporary environment state and keep all generated evidence in owned ignored paths.

8. **P2 — incomplete/misleading acceptance evidence and docs.** Preflight timing is not
   emitted; provision's migration/seed/ACL Stopwatch values are discarded. Worker CPU is
   unrecorded; original red/final build/unit logs are absent. Report lists nonexistent plural
   fixture tables and aliases table, uses unsupported -AdminEnvFile rather than -EnvFile,
   omits retained previous ready generation, and claims no mutation probes despite source.
   .env.example advertises TEST_GET keys while parser requires TEST_READ keys. Preserve the
   original report as history and write a corrected report with exact commands/raw paths,
   failures/limitations, cleanup findings and both ready resources. Do not claim an observed
   creation-cost breakdown or comparable speedup from the current mixed measurements.

## Disposition

One bounded correction of the same harness family will address these existing acceptance
requirements. Keep production source/schema, Unified import, main and remote state unchanged.
Do not delete either ready database. Pure lifecycle/guard tests should exercise failure and
ownership conditions without live destructive probes. Updated fixture/hash expectations may
require one explicit new generation refresh, retaining the old ready generations.

Passing historical GET runs remain evidence of those executions, not proof of these missing
guards. All existing task evidence, transport backups and exact Unified exports are retained
while findings remain unresolved. Codex has made no task implementation edits during review.
