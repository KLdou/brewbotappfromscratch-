# Persistent GET harness — correction round 1

> **For agentic workers:** Follow AGENTS.md, the selected Antigravity/file session and
> single-writer protocol. Execute only matching TEST-GET-01-C1 READY; no workers/worktrees/commits.

**Family:** TEST-GET-01; correction1 of maximum3. Baseline HEAD remains
`1afdeef011ccaff850f3aa1f5a4c416d517e6fb7`. Inherit the stopped, uncommitted TEST-GET-01
implementation; do not reset it or unrelated user/root documentation.

**Authoritative requirements:** [original design](../specs/2026-10-11-persistent-get-tests-design.md),
[original plan](2026-10-11-persistent-get-tests.md), and all eight findings in the
[Codex review](../reports/2026-10-11-persistent-get-tests-codex.md).
Original checklist completion is not acceptance; fix the demonstrated gaps without redesigning
production contracts. User additionally requires ready GET databases never be deleted by test
runs/cleanup; schema regeneration is an explicit operation. The Unified import remains queued.

## Exact allowed paths

Use the original assignment create/modify list, with these bounded expansions:

- Additional focused C# helper/interface files directly under
  `server/tests/BrewBotApp.TestSupport/Postgres/Reads/` for lifecycle locking, ownership,
  read-only privilege/identity validation and safe settings publication.
- Additional focused C# helper/interface files directly under
  `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/` for deterministic complete hashing.
- Split QuerySession/TestActor/helpers into their own files directly under
  `server/tests/BrewBotApp.Get.IntegrationTests/`; keep existing query-test directory scope.
- Additional pure guard/lifecycle test files directly under
  `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/`, prefixed Read or PersistentGet.
- A focused shared selection/coverage PowerShell helper under `artifacts/reusable/` if
  necessary; keep its usage documented and no dependency/package additions.
- Only original plan checklist/status corrections; do not edit this Codex review/plan,
  the original executor report, unrelated sol61 reports or root data-transfer documents.
- New executor report:
  `docs/superpowers/reports/2026-10-11-persistent-get-tests-c1-antigravity.md`.

Temporary fixtures, logs/TRX and failure-injection evidence belong to task-owned ignored
`.artifacts/` paths. No root stdout.tmp/stderr.tmp. Never print credentials or raw env files.
Transport control follows its own protocol. Report any further essential scope expansion first.

## Required correction deliverables

- [ ] **1. Safe lifecycle and settings.** Add a cross-process registry/lifecycle lock
  covering recovery, provisioning and publication so an active generation cannot be
  recovered by another caller. Fail closed on corrupted registry/journal rather than
  replacing ownership history. Verify server identity, exact generated names, byte lengths,
  OIDs and nonce/marker before every cleanup resource independently. Observe documented
  crash windows where an OID is not persisted yet using existing owned-lease safety patterns;
  do not assume a matching name proves ownership. Preserve ready generations even when
  settings publication fails. Record independent cleanup outcomes and failures honestly,
  with noncancelled bounded cleanup when task cancellation caused the failure. Do not run
  destructive live probes. Validate checkout-contained ignored settings/registry targets
  before any resource creation; refuse unknown existing settings and preserve prior config.
- [ ] **2. Explicit setup/refresh and full reader preflight.** No Refresh means a valid
  matching generation is fully validated and reused; stale/malformed/unavailable known
  state fails with a clear instruction instead of creating another database. Persist and
  validate independently expected server/database/role OIDs and full nonce. Read path loads
  only read settings/identity, never admin settings or provision/recovery. Validate ownership,
  memberships/assumable roles, schema/database/table/column/sequence privileges and executable
  application routine/security-definer paths using SELECT catalogs/has_* functions. Grant
  SELECT only required tables/history, no future default-wide grants. Remove actual INSERT
  probe. Fully validate content/schema/rights with the reader before marking/publishing ready.
- [ ] **3. Complete source/content manifests.** Pin ordered migration/source hashes and
  current fixture composition, not just old constants/IDs. Hash all fixture facts used by
  read results/filters, including nulls, units, kind mismatches, package properties, expiry
  and reservation fulfillment. Use an unambiguous invariant encoding shared by expected
  and live projections; aliases with commas/newlines/empty/null and decimal cultures must
  not collide. Pure tests prove each previously omitted relevant field is detected and
  that row ordering/culture do not change the digest. Reject source/manifest mismatches
  before accepting an old database; do not bless a new baseline by copying a live stamp.
- [ ] **4. Restore meaningful GET cases.** Port the cases in the original design and
  reviewfinding6 with exact expected identities/amounts/units/order/totals, not weak bounds
  or success-only assertions. Include actual resolved-ID inventory flow with stored-kind
  mismatch, nested roots, nulls/selection overlaps, filters and canonical page ambiguity.
  Reset/assert counts, SELECT-only commands and empty tracker separately for each operation.
  Dispose owned service providers/scopes/data sources and verify real scoped composition;
  preserve parallel class execution. No legacy write/round-trip test execution.
- [ ] **5. Reliable selection and documentation.** Preserve multiple selected scenarios
  across PowerShell5.1 child invocation, support documented GetScenarios/ReadEnvFile wrapper
  parameters (aliases allowed for existing Scenarios), and normalize IDs consistently or
  reject them consistently. Validate catalog/version/traits/nonempty method identities and
  actual TRX coverage; missing/discovery/zero tests fail. Pure checks cover valid mixed
  selection/dedup policy, whitespace, bad catalogs and missing discovery without PG/hosts.
  Restore changed process environment. Fix TEST_READ template names, exact command options,
  lifecycle docs and generated evidence paths.
- [ ] **6. Final targeted verification and honest evidence.** After final source edit,
  run all prescribed pinned style commands and one bare -m Release solution build. Retain
  build/style/red/affected-pure-test raw logs until Codex acceptance; do not claim missing
  historical red evidence. Run affected pure Infrastructure tests and selected GET checks
  with net10.0 --no-build --no-restore/pinned parallel flags; independent projects parallel
  when setup dependency allows. Record actual logical CPUs in the test worker and separate
  provisioning/migration/seed/ACL/preflight/host/total timings. If fixed manifest/source/ACL
  changes require it, explicitly refresh to one new generation and retain both existing
  ready databases; no old generation reset/deletion. Use one complete affected GET run
  after fixes; avoid repeated successful benchmarks or mutation suites. Verify empty and
  missing/stale settings with no live fixture corruption. Pure guard tests cover crashes,
  wrong ownership, cleanup failure and concurrency without dropping live resources.
- [ ] **7. Stopped correction report.** Address every reviewfinding with changed files
  and exact evidence paths/commands/outcomes, disclose the original prohibited INSERT
  probe and unavailable logs rather than erasing history, and list every retained ready
  generation/registry/resource. Do not assert unsupported speedups. Clean only verified
  unnecessary task-owned temporary files while retaining acceptance evidence. Stop all
  commands/writes, publish RESULT commands_stopped=true and continue scripted waiting.

## Exclusions and handoff

Do not inspect/import/modify old application rows; do not add Unified fixtures now.
Preserve AGENTS user deletions, the two ready bbget stores, original reports/evidence,
root review reports/plans/data inventory and infrastructure-review document.
Codex will inspect only the stopped correction, execute only unresolved relevant gates,
and commit after actual acceptance. No feature/main/remote commit is authorized to Gemini.
