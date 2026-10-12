# TEST-GET-01-C2 — finalization with Luna

User explicitly stopped Gemini and selected Luna for finishing this task. This is correction
round 2 of the existing family, not a new feature. Gemini RESULT37/REVIEWING38 confirmed
commands stopped. Baseline remains `1afdeef011ccaff850f3aa1f5a4c416d517e6fb7` on feat/application.

Read AGENTS.md, collaboration policy, original persistent GET design/plan, Codex review and
C1 plan/report. Original acceptance requirements remain authoritative. C1 report is not proof:
the following residual defects were independently observed in stopped source.

## Scope and requirements

Use the entire C1 allowlist (original runner/project/test/support/doc paths, focused Reads
helpers and Infrastructure.Tests/Postgres/Read* or PersistentGet* tests). Do not edit production
contracts/schema/dependencies, AGENTS.md, historical reports, root Unified/review documents or
this plan. No worktree, commit, merge, push, Unified import, old write suites or live destructive
probes. Only one implementer. Context7 first for documentation questions.

- [ ] Settings publication must reject tracked/unignored paths, `.env.example`, `.env`,
  paths outside checkout and reparse-point escapes. Validate registry and settings targets
  before creating directories/resources. Existing settings must have only recognized READ
  identity keys, not ADMIN keys or arbitrary text containing a substring. Publish atomically
  using unique owned temporary/backup paths; preserve existing settings on failure.
- [ ] Independently expected server/database/role OIDs and full nonce are mandatory on the
  normal read path, persisted with published settings or an explicitly located immutable
  identity sidecar. Missing/corrupt registry must never silently skip identity comparisons.
  Keep parsing pure and secret-safe; no catch-all bypass for unit tests. Dispose reader
  preflight/reuse resources and owned pools normally.
- [ ] Registry must reject null/incomplete/duplicate/inconsistent records, validate exact
  generated names, identity and transitions, and reconcile per-generation journals. Ready
  in either durable journal or registry is never automatically dropped, including publication
  failure and crash between journal/central writes. Cross-process lock spans entire lifecycle.
  Cleanup reports independent DB/role outcomes, verifies exact server/OID/nonce, continues the
  other resource on mismatch/failure, and never marks CleanedUp after skipped/failed cleanup.
  Missing ownership identity fails closed. Handle creation crash windows conservatively:
  retain ambiguous resources and report them, never guess ownership. Bounded cleanup survives
  operation cancellation. Add meaningful pure failure/transition/ownership/concurrency tests,
  using fake resource boundaries; do not exercise DROP against live databases.
- [ ] Complete SELECT-only privilege checks across all non-system schemas, tables/partitions,
  columns, sequences, ownership/memberships and executable application/security-definer
  routines. Include REFERENCES/TRIGGER and any applicable mutation privileges. Do not rely on
  default_transaction_read_only. Least-privilege explicit grants only; no INSERT probes.
- [ ] Manifest must pin ordered migration/source hashes and current fixture composition;
  normal GET compares these against current sources, not only a stale JSON file. Hash every
  projected/filter-relevant package/reservation/canonical fact, including moisture,
  concentration/basis, density and grain state where present. Deterministic typed framing
  covers nulls, strings/arrays, cultures and row boundaries. Pure tests prove relevant-field
  changes and source drift are rejected. Never derive expected content by trusting live stamps.
- [ ] Restore agreed GET semantics: actual alias-search -> resolved identity -> inventory
  flow (including stored-kind mismatch), nested root grouping, null/unit/overlap selection,
  package state/archived filters, planned-kind reservation case, canonical ambiguity with
  Limit1/beyond-end and parent context. Assert exact results and per-operation SELECT counts,
  empty tracking, stable paging; do not reset metrics before checking prior operation.
  Verify scoped composition/provider disposal. Preserve parallel test classes.
- [ ] Validate scenario catalog on the actual runner path, normalize IDs consistently,
  preserve multiple scenarios through PowerShell5.1 child calls, restore environment, verify
  nonempty discovery and actual TRX coverage. Extend pure selection checks for valid mixed
  selections, malformed catalogs, missing discovery, whitespace and duplicates.

## Verification and report

Use meaningful pure regressions first; retain failing/passing evidence. After final edits:
tool restore, prescribed dotnet format style, CSharpier and style checker, then one Release
solution build with bare `-m`. Run affected pure projects concurrently with selected GET project
when setup dependencies permit, net10.0 --no-build --no-restore and pinned parallel flags.
Do not run legacy mutating suites. One explicit new-generation Refresh is authorized only if
fixed manifests/ACL require it; retain all Ready generations, including c1ae..., a441..., c8ac....
Do not rerun successful GET benchmarks without a new failure/change. Record actual worker CPU,
exact full commands/exit codes/TRX/log paths and phase/total timings. Existing evidence remains
until root acceptance. Cleanup only proven unnecessary task-owned files; preserve exact Unified
exports, registry/settings, every Ready store and unresolved evidence.

Write `docs/superpowers/reports/2026-10-11-persistent-get-tests-c2-luna.md` honestly distinguishing
fixed, verified and unmet items, actual retained resources and historical inaccurate claims.
If any essential scope/technical limitation prevents completion, report it rather than claiming
success. Stop all writes/commands and return native completion; do not use Gemini mailbox.
Root reviews stopped source, commits only accepted files, and finishes for today without starting
the queued Unified fixture task.
