# P2-USAGE-EVENT-PROOF — 1b9858c009cd P2-2/3
Test-only. AGENTS/GEMINI handoff, C#, test-first, verification, cleanup.
Exact allowlist:
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageCorrectionEventTests.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageAutoRecalculationTests.cs
docs/superpowers/reports/2026-12-27-usage-event-proof-antigravity.md

- Extend Record → Correct → PackageSwap → Void assertions in correction
  event tests. Compare both snapshots' usage and revision IDs against
  independent operation receipts/rows, especially swap before = corrected
  revision NOT original, swap after = new active revision NOT void, Void
  before = swap active. Assert distinct void revision links & ownership,
  after null on Void. Keep existing assertions.
- Prove late recalculation failure rolls back correction events, not just
  early stock rejection. Reuse spy + snapshots. After successful Record,
  for Correct, Void and PackageSwap in independent cases induce StageAsync
  error. Observe new event with correct operation/action and nonempty valid
  metadata at flush BEFORE spy failure, not just Add. Freeze immutable JSON
  for EventSnap at flush (cache per ID to avoid reading disposed documents
  later). Include metadata in durable comparison; verify preexisting events
  preserved, new event never durable, tentative state discarded, rollback
  and no extra commit, exact error. Show successful path persists metadata.
  Distinguish tracked rows from committed state. Do not claim physical
  rollback or mock the repository. Keep all prior coverage.
- No artificial RED, production changes, live DB, integration, commits or
  index edits. If a production defect surfaces report it.
Final gates (shared runner per f48636c replaces manual wrappers; both
partial files belong to BrewSessionUsageAutoRecalculationTests):
./scripts/run-task-gates.ps1 -OutDir .artifacts/usage-event-proof-803/final -Phase final -Format -FocusedFilter 'FullyQualifiedName~BrewSessionUsageAutoRecalculationTests'
Use fresh attempt dirs for retries. Inspect exit codes, summary, logs,
TRX and git status; do not weaken gates or edit unrelated files.
Report commands, CPU, concurrency, elapsed, counters, exits, limitations,
cleanup and retained evidence. Stop task commands/writes before RESULT.
Set tests_final per verification.md; retain evidence for Codex; scripted wait.
Codex owns only .artifacts/phase2-803-prep/ for planning from committed HEAD.