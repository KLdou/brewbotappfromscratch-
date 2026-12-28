# P2-OWN-REDUCTION-53 — classify selected-line loss and obtain its own consent

Antigravity/file on primary feat/application 9755fe7. Codex owns acceptance, register and commit.
Read AGENTS and applicable handoff, architecture, test-first, csharp, database, verification and
review rules. Context7 first for dependency docs. No stage, commit, schema, live DB or P3.

## Validate independently
ExternalReview/brewbot-review-c813b8c043a0.md:11 P2 #1 only. Compare c813b8c043a0 and HEAD;
trace real correction, affected lines even at zero effective delta, package/pool shortage,
preview, apply and replay. See docs/decisions/2026-12-23-phase2-usage-and-reminders.md:5-21.
RED first. If disproved report evidence instead of changing behavior.

## Contract
- Reproduce single C required 20 fulfilled 10 reserved 10 g. Correct usage linked to earlier
  standalone A to actual B deduction of 10 on C. No physical refund of A. B 10->0, fulfillment
  10->10, reserve 10->0, deficit 10. No sibling change or sibling consent for C.
- Keep allocation order, amounts, eligibility and validation. Classify pool cuts on explicitly
  affected own reservation IDs separately (not based on nonzero fulfillment delta). Append
  OwnReservationReduction enum value, distinct reason and OwnReservationReductions list;
  distinct from fulfillment transitions, siblings and other plans. Preserve deterministic
  ordered transitions, scopes, version once, deficit and audit. Reject malformed apply input.
- Explicit independent category per agreed rule: append optional default-false
  ConfirmOwnReservationImpact to relevant command/prepared models and propagate through
  Application and repository. Expose RequiresOwnReservationConfirmation on projection,
  operation result and preview. Require explicit flag AND existing trusted owner-bound,
  expiring hash for this loss, not sibling or cross-plan consent instead. Show actual cuts
  and deficit, bind to preview hash. Never silently waive consent. No writes until all
  required categories confirmed. Do not change unaffected hashes or existing committed
  replay semantics, including legacy requests. Do not invalidate unrelated prior previews.
- Tests: projection RED above; repository correction preview -> refusal with wrong/missing
  consent -> verified commit -> replay. Cover mixed own + true sibling, separate other plan
  gate, ordinary fulfillment and reversal controls, no false own flag, stale evidence and
  no partial writes. Check Application forwards flag. Preserve existing 30/70 g examples.

## Allowed edits only (as needed)
- server/src/BrewBotApp.Application/BrewSessions/ BrewSessionUsageProjection.cs,
  Commands/BrewSessionUsage{Commands,RecordRequestHash,CorrectionRequestHash}.cs,
  Models/Commands/{Record,Correct}BrewIngredientUsageCommand.cs and Prepared{Record,Correct}BrewIngredientUsage.cs,
  Models/Results/{BrewUsageReservationPreview,BrewIngredientUsageOperationResult}.cs.
- server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository*.cs.
- server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionUsage*Tests.cs and
  server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsage*.cs.
- docs/superpowers/reports/2026-12-28-own-reservation-reduction-antigravity.md with verdict,
  changes, exact commands, timings, CPU, totals, cleanup and limits. Flag scope blockers.

## Gates from root; unique retry dirs and retain evidence
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/own53/red -Phase red -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~BrewSessionUsageProjectionTests'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/own53/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionUsage'
Full offline Application and Infrastructure. Style at pre-commit only. Stop commands and writes.
Publish RESULT including result.report_path equal to top-level absolute report_path, lowercase
completed, message, Boolean tests_final and commands_stopped. Remove own lock; scripted wait.
