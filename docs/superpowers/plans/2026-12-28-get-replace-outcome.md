# P2-GET-REPLACE-22 — local GET recovery
Antigravity/file feat/application d0913bb. Follow AGENTS, handoff, test-first, architecture,
database, csharp, verification and review rules. No DB, settings outside temp test
sandboxes, real lifecycle, admin, staging, commits, P3 or credentials. Codex owns register.
## Validate separately at reviewed SHA and HEAD
- ExternalReview/brewbot-review-d24591338d53.md:23 (22.3) confirmed unprotected gap.
  RED both activate and rollback: error advancing to VerifyingA after real A replacement
  (use phase-specific hook); also publisher throwing after successful replace e.g. cleanup,
  pre-write failure and ambiguous/external A. Assert actual A/B/R bytes, durable marker
  and sanitized outcome not just exit. Use shared handling for replacing A and advancing
  phase, distinguish observed unchanged (retain specific failure), published bytes
  requiring verification (dedicated failure kind), unknown/external (distinct failure).
  Revalidate paths before observing. Never overwrite external bytes or clear recovery
  on these failures. Don't infer authorship from equal bytes alone. Preserve existing
  VerifyAndRestore protocol, restore hooks and cancellation. Check CLI exposes safe kind.
  Prefer existing seams and temp files; avoid changing shared publisher semantics.
- ExternalReview/brewbot-review-6dc9e7b5c2e5.md:26 (19.2) original plan gap.
  Document explicit manual-only interrupted operation with separate approval if Ready
  but B lost: credentials not recoverable from registry, no duplicate, deletion,
  automatic repair or new credential storage. Verify existing temp-file restart refusal
  test(s), add only if missing. No change in provisioning behavior.
- Same :34 (19.3) historical successful live acceptance did not require a rollback.
  No live authorization: document exact unverified boundary and separate future opt-in
  acceptance cycle with default GET identity after each switch, stable B/R, byte checks.
  Verify/add offline actual selector temp-file activate -> rollback -> activate test
  A=B/R/B, stable B/R, markers cleared; do not claim live coverage.
## Scope
server/tests/BrewBotApp.TestSupport/Postgres/Reads/{ActualResultGetSelection.cs,
ActualResultGetMaintenance.md,ReadSettingsPublisher.cs (only if essential test seam)};
server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultGet*Tests.cs.
Report docs/superpowers/reports/2026-12-28-get-replace-outcome-antigravity.md
with individual verdicts, commands, timings, CPU, totals, cleanup and boundaries.
## Gates
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/replace22/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ActualResultGet'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/replace22/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ActualResultGet|FullyQualifiedName~ReadSettingsPublisher'
Unique retries and preserve evidence.
Full offline Application and Infrastructure. Style at pre-commit only. Stop commands and writes.
Publish RESULT including result.report_path equal to top-level absolute report_path, lowercase
completed, message, Boolean tests_final and commands_stopped. Remove own lock; scripted wait.
