# P2-USAGE-STALE-TRACKER — a8e5118fc202 P3 #5
Base b388efc including event snapshot proof. Use existing partial fixture.
Characterization only. AGENTS/GEMINI, handoff, C#, test-first, verification, cleanup.
Only server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageAssociationImpactTests.cs
and docs/superpowers/reports/2026-12-27-usage-stale-tracker-antigravity.md.

Exercise real AssociateStandaloneTransactionAsync, not a private helper.
Existing stale request mismatches initial LoadOwnedSessionForUsageMutationAsync.
Prove the distinct second VerifySessionNotStaleAsync guard in Corrections.cs:
- Valid owned request matches tracked Unchanged session version N. Attach
  that exact row to the repository context. Use a narrow test-local UoW
  decorator like CountingUnitOfWorkSession to return separate fresh row
  for second session query. Preserve async query support, forward others.
- Same owner/id/plan/revision/status/archive; only fresh version N+1.
  Prove second read and Conflict ExpectedSessionConcurrencyVersion,
  rollback, no flush/commit, no additions, durable state unchanged,
  no recalculation. Must fail if guard or version comparison is removed.
- Matched N control on independent identical setup must get past guard;
  use otherwise valid association and assert successful outcome. Keep
  initial stale-request test. No claim of real EF SQL/concurrency proof.
No production changes, artificial RED, DB, integration, index edits or commit.
Report any discovered defect. Final offline gate (fresh dir each attempt):
./scripts/run-task-gates.ps1 -OutDir .artifacts/usage-stale-tracker/final -Phase final -Format -FocusedFilter 'FullyQualifiedName~BrewSessionUsageAutoRecalculationTests'
Inspect exit codes, summary, logs, TRX and status. Report exact commands,
CPU, parallelism, elapsed, counters, exits, gaps, cleanup and retained paths.
Stop writes/commands before RESULT; tests_final per verification.md; scripted wait.
Codex owns only .artifacts/phase2-stale-prep/ for next draft from committed HEAD.