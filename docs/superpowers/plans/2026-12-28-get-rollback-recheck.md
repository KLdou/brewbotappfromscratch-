# P2-GET-ROLLBACK-22 — idempotent rollback evidence

Antigravity/file feat/application b1afe3a. Read AGENTS, handoff, test-first,
architecture, database, csharp, verification and review rules. Offline synthetic files
only; no DB, real settings or credentials, staging or commits. Codex owns docs/register.
## Validate independently
22.2 ExternalReview/brewbot-review-d24591338d53.md:15 vs HEAD. In RollbackAsync
ValidateCanProceedForRollback precedes async R,A checks; A==R branch appears to
clear marker without validating B again. Verify C2 and current maintenance docs.
## Contract
- For interrupted rollback A==R, require original marker still present and unchanged,
  and revalidate exact A/B/R hashes and generations against its original evidence
  immediately before clearing. Reuse authoritative checks. No B live connection
  required. Drift or ambiguous state must fail without writing settings or clearing
  marker. With no initial marker and A==R keep current verified no-op including absent
  B; never clear a newly appeared marker. Do not change forward replace or 22.3.
- RED production RollbackAsync via fake reader using synthetic files: delete/change B
  during async A validation after RollbackVerifyingA; also changed marker/registry,
  positive unchanged interrupted rollback, no-marker absent B. Assert actual bytes,
  marker and no live B validation. Do not use OS-specific lock assumptions.
- Only server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultGet{Selection,Recovery}.cs
  and server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultGet*Tests.cs
  as needed. Report docs/superpowers/reports/2026-12-28-get-rollback-recheck-antigravity.md
  with verdicts, commands, timings, CPU, totals, cleanup and gaps.
## Gates
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/rollback222/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ActualResultGet'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/rollback222/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ActualResultGet'
Unique retries and preserve evidence.
Full offline Application and Infrastructure. Style at pre-commit only. Stop commands and writes.
Publish RESULT including result.report_path equal to top-level absolute report_path, lowercase
completed, message, Boolean tests_final and commands_stopped. Remove own lock; scripted wait.
