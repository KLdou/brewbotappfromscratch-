# Unified GET fixture correction 1

**Assignment:** DATA-UNIFIED-GET-01-C1, Antigravity/file, primary checkout on
`feat/application`, baseline `c3ca45ecc7367507c117a6d1a2cabfd2ccbea9ea`.
Execute only after the matching READY claim. No worktree, commit or push.

Implement the numbered findings in
[the independent review](../reports/2026-10-12-unified-get-fixtures-review-1-codex.md).
Preserve the initial implementation and immutable input export.

## Exact scope

- `.gitattributes`: only a specific `-text` rule for
  `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/Unified/unified-dictionary.source.json`.
- Existing files under `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/Unified/`:
  correct provenance, deterministic LF serialization/documentation and loader
  locator cleanup. The exact source JSON bytes must not change.
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/UnifiedReadFixtureTests.cs`:
  authoritative field/alias/provenance checks and pure current-vs-pinned manifest
  check. Use the fixed source as the independent oracle; assert original IDs,
  keys, names, timestamps, active state, all 1000 aliases, explicit kind mapping,
  defaults, null parents/descriptions, all 207 endpoints and source scopes.
  Validate provenance SHA/counts/actual spellings and 354+15=369 composition.
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/read-fixtures.manifest.json`:
  regenerate source hashes after final formatting. Fixture content hashes should
  remain unchanged for metadata-only corrections; diagnose any difference.
- `artifacts/reusable/README.md`, existing Unified inventory transfer doc and
  initial implementer report: correct factual claims and document actual state.
- Own report:
  `docs/superpowers/reports/2026-10-12-unified-get-fixtures-c1-antigravity.md`.
- Evidence: `.artifacts/unified-get-01/<unique-run>/`. Preserve earlier evidence
  wherever it exists, link both failed and successful GET runs, never overwrite.

No production, schema, lifecycle, ACL, repository or Application/tool-contract
changes. No old database access. Do not change AGENTS.md or the unrelated review
document. Explain the AGENTS dirty-state discrepancy using actual operations or
evidence; if original content is unavailable, disclose it without guessing.

## Checks and handoff

1. Prove exact export SHA and Git-filter byte preservation. Generated hash-covered
   sources must match the bytes Git will store; do not globally disable Git filters.
2. Run prescribed tool restore, IDE style diagnostics, CSharpier and style checker.
   Regenerate/copy the pinned manifest after the last hashed source edit. Use the
   existing manifest generation entry point; do not add lifecycle infrastructure.
3. Build the solution once with bare `-m` Release after final source edits.
   Run affected pure tests with `--no-build --no-restore --framework net10.0`
   and `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; independent
   affected projects run concurrently if more than one is selected. No need to
   rerun unaffected Application tests. Save exact commands, exit codes and TRX.
4. If fixture row hashes are unchanged, reuse generation
   `3c5c2f050b5d6628d2ea6758527f1ffa`; do not Refresh or modify its contents.
   Run the five GET IDs once after the manifest correction using the supported
   comma-string runner with Release/NoBuild. Save logs/TRX and actual CPU/time.
   If row hashes unexpectedly change, stop and report the cause before provisioning.
5. Retain every Ready database, registry, settings and exact export. Clean only
   verified unnecessary C1-owned scratch files; retain unresolved failure evidence.
   Do not delete prior GET artifacts whose cleanup was automatically rejected.
6. Provide the honest full report, including earlier failures, missing evidence,
   deferred checks, actual cleanup, original field-state reconciliation and stopped
   writes/commands. Publish RESULT with `commands_stopped=true`, then shared wait.

This correction does not need user approval: it implements the existing approved
transfer invariants and repairs demonstrated checkout/provenance defects.
