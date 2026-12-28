# P2-STOCK-EFFECT-56 — physical movement validation before correction

Antigravity/file on primary feat/application b996407. Codex owns acceptance, register and commit.
Read AGENTS and applicable handoff, architecture, test-first, csharp, database, verification and
review rules. Context7 first for dependency docs. No stage, commit, schema, live DB or P3.

## Validate independently
ExternalReview/brewbot-review-dd01b5d503dc.md:21 P2-3 only; compare dd01b5d503dc and HEAD.
Trace writer and DB constraints, existing validation and all StockEffect readers on correction.
Distinguish inconsistent persisted history from what normal writer can create. No scope creep
to 56.4. RED before changes on public repository path; if disproved document evidence.

## Contract
- Existing tracked usage 20 g: StockEffect +20 vs actual movement -10; also two +10 lines
  pointing at one -10. Void and package swap must fail InvalidData(UsageLedgerAllocation)
  before mutation, not refund 20. Prove no writes, flushes, history, version or balance changes.
- If verified: validate StockEffect movements under existing lock after existing business
  preflight, before projection/confirmation/mutation. Use bounded batch queries, owner scoped
  AsNoTracking, cancellable and EF translatable, no N+1. Same inventory item, operation,
  nonzero opposite signed delta and matching amount; validate kind consistent with production
  BrewUsage / Correction writer. Verify one physical use per transaction across owner history
  including duplicate reference on another usage. No owner leakage. Preserve error mapping,
  clean rollback, replay and existing order. Do not assume allocation and movement LineNumber
  equal. No changes to normal Associate sharing, ReverseAssociation or legitimate corrections.
- Negative missing/mismatched movement, sign, owner/item/operation, wrong kind and duplicate
  cases. Positive real Record -> increase/decrease -> swap/void covering signed corrections,
  partial shared standalone associations and replay. Check generated query translation offline
  if nontrivial. Report exact coverage and limits. Preserve existing tests and assertions.

## Allowed edits only as needed
- server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Corrections.cs
  and BrewSessionUsageWriteRepository.CorrectionImpact.cs.
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsage*.cs.
- docs/superpowers/reports/2026-12-28-stock-effect-validation-antigravity.md with verdict,
  changes, exact commands, timings, CPU, totals, cleanup and limits. Codex updates tool card.

## Gates from root; unique retry dirs and retain evidence
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/stock56/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionUsageCorrection'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/stock56/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionUsage'
Full offline Application and Infrastructure. Style at pre-commit only. Stop commands and writes.
Publish RESULT including result.report_path equal to top-level absolute report_path, lowercase
completed, message, Boolean tests_final and commands_stopped. Remove own lock; scripted wait.
