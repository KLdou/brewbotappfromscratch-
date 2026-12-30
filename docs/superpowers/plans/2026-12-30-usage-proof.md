# P2-USAGE-PROOF — usage rollback and correction event evidence
AGENTS/GEMINI, handoff, verification, csharp, architecture, database,
test-first, review-and-cleanup. Codex owns .artifacts/p2-review-final.md.
Antigravity scope server/tests/BrewBotApp.Infrastructure.Tests/Repositories/
BrewSessionUsageAutoRecalculationTests.cs, BrewSessionUsageCorrectionEventTests.cs,
new BrewSessionUsage*Proof*.cs partials if needed, report
docs/superpowers/reports/2026-12-30-usage-proof-antigravity.md.
Source observations are local, ignored files, not part of a clean clone. Match each
`ExternalReview/brewbot-review-{644185116d86,b388efc030cb}.md` by filename and SHA-256
in the [register](../../development/external-reviews.csv); see [priorities](../../development/phase2-review-priorities.csv)
83.1–83.3 and 103.1–103.2 respectively. If absent or mismatched, record the limitation:
the checks below can be run from Git, but do not claim coverage of an unverified source.
Do not commit the originals.
No production change, no database access. Verify current code, keep test helpers focused.

- 103.1: behavioral RED before changing fake. Snapshot baseline including existing
  nonempty metadata, then flush A, replace with B, flush again, clear and flush;
  published snapshot equals last flush, never post-flush mutations. Reuse captured
  text only for same document identity and event, including disposed unchanged
  documents. Never silently map a missing capture to JSON null.
- 103.2: assert tentative and committed JSON against actual snapshot scalar keys,
  operation, owner, before/after usage, revision links, voidRevisionId, event usage,
  active/void, for Correct, Void and PackageSwap. Reject malformed lineage in controls.
- 83.1-3: for all five paths prove tentative persisted current revision at writer
  entry, fixtures consistent with stock ledger/effect, operation, version and balance
  (30 g issued from 200 g cannot leave 200 g). Seed a prior calculation with real
  linked inputs and pointer, prove it survives rollback, not merely empty collections.
  No loosening assertions or synthetic production changes. Report precise limitations.
- Final Release solution build -m once, style, offline full Infrastructure tests
  net10.0 Release --no-build --no-restore with TRX and -- RunConfiguration.MaxCpuCount=0
  xUnit.MaxParallelThreads=0. Evidence under .artifacts/p2usageproof/ unique attempts.
  Report redacted commands, CPU, elapsed, exits/logs/TRX and tests_final. No staging
  or commit. STOP wins. Halt commands and writes before RESULT.

## C1 — retain previous append-only checks
Only BrewSessionUsageCorrectionEventTests.cs and new report
docs/superpowers/reports/2026-12-30-usage-proof-c1-antigravity.md. Keep all prior files.
Restore lost checks: both paths assert the original single recorded event kind,
record operation ID and null metadata after recording. Preserve it through prior
correction in rollback baseline. For committed Correct, Swap, Void assert exact
counts 2/3/4 and preservation of the preceding events' compared fields: ID, owner,
operation, kind, step, usage and metadata. EventSnap does not compare session ID,
occurrence time, description, measurement ID or creation time. Check swapSpy and voidSpy
tentative event equals committed event, as for Correct. No other changes.
Test-only assertions: style, Release solution build -m and focused
FullyQualifiedName~BrewSessionUsageAutoRecalculationTests only using final gates
-SkipFull with TRX under .artifacts/p2usageproofc1. No live DB.
