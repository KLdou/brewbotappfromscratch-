# P2-GET-RESTORE-20 — compensation evidence and safe interruption

Antigravity/file feat/application a9ecea7. Read AGENTS, handoff, test-first, architecture,
csharp, database, verification and review rules. Offline synthetic files only, no real
settings or DB, no lifecycle on real files, staging or commits. Codex owns docs and register.

## Validate separately
- 14.1 ExternalReview/brewbot-review-5e3dd14c6e36.md:7 design C2 vs C3 and HEAD.
  Check ActualResultGetRecoveryTests around 610,704: restored A + VerifyingA
  already appears manual-only. Do NOT loosen. Determine whether interruption
  before compensation could silently reselect A on retry.
- 20.1 ExternalReview/brewbot-review-722b93c25f43.md:9 design C3 vs HEAD:
  ActualResultGetSelection.VerifyAndRestoreAfterReplaceAsync can lose primary
  B/R conflict on guarded write error. Confirm before fixing. Behavioral RED.
## Contract
For activate AND rollback, keep original cause and separately distinguish confirmed
restoration, external A, failed/unconfirmed write in safe CLI diagnostics. Fixed
allowlisted tokens only; no raw values, messages, paths or secrets. Preserve existing
failure kinds for established cases. Retain marker on uncertain outcomes and auxiliary
conflicts; no automatic retry of failed compensation. Before attempting compensation
persist a manual-only restore intent (if needed; reuse an existing suitable fail-closed
phase if possible). Do not bypass identity/paths/sha guards or overwrite external A,
B/R. Preserve safe cancellation behavior and ordinary successful restore cleanup.
Document any residual failure window. No changes to prepare, DB, or forward replace
protocol (22.3 separate). Test actual synthetic bytes, marker, retry/manual outcome,
both diagnostics in both directions incl. injected failure before compensation replace
and interrupted states before/after restore. Prefer existing seams, no global failpoints.
## Scope
server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultGet{Selection,Recovery,Snapshot,Commands}.cs
and server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultGet*Tests.cs
only as needed. Report docs/superpowers/reports/2026-12-28-get-restore-failures-antigravity.md
with verdicts, commands, timings, CPU, totals, cleanup and gaps.
## Gates
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/restore201/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ActualResultGetSelection|FullyQualifiedName~ActualResultGetRecovery'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/restore201/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ActualResultGet'
Unique retries and preserve evidence.
Full offline Application and Infrastructure. Style at pre-commit only. Stop commands and writes.
Publish RESULT including result.report_path equal to top-level absolute report_path, lowercase
completed, message, Boolean tests_final and commands_stopped. Remove own lock; scripted wait.


## Codex correction 1 — P2-GET-RESTORE-20-C1 (base unchanged)
Fix caught intent Save failures (both own and external A branches), not process death.
Do not compensate unless manual-only phase persisted. Preserve existing marker and
safe primary conflict plus independent outcome (unconfirmed if marker write failed).
Ensure both simultaneous external A and B/R conflict reported: retain established
ActiveModifiedExternally FailureKind for compatibility, extra fixed token if needed.
Do not label unreadable A as proven external in new outcome. Keep diagnostics safe.
Test RED on actual paths both directions, simulate intent save failure with local
seam before Save, assert no writes to A, preserved files/marker and diagnostic,
and simultaneous A+B/R changes. No broad redesign. Preserve existing tests.
Same allowed scope. Focused RED restore201/red5 then full final restore201/final3
per plan (unique retries). No DB. Append evidence, report unavoidable pre-intent
window, stop commands, publish RESULT then wait.


## Codex correction 2 — P2-GET-RESTORE-20-C2 (base unchanged)
Replace both new markerLock injections with deterministic instance-local pre-Save
failure seam (optional callback, no static/global, no public production bypass).
Use one common restore intent Save before the three outcomes, preserve C1 semantics.
Keep assertions for both directions and byte-level files, marker and diagnostic.
No new behavior requested; retain C1 behavioral RED, rerun full gates restore201/final4.
Same scope, no DB. Append evidence, stop commands, publish RESULT then wait.
