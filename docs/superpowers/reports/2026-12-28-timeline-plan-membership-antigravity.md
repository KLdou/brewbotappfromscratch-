# P2-TIMELINE-PLAN-101 — Implementer Report (Antigravity)

- **Task:** `P2-TIMELINE-PLAN-101` — validate timeline ingredient links against frozen plan
- **Branch / Base:** `feat/application` at `780f5b619fbdd2b1264dce7f46e339493f193a10`
- **Plan:** `docs/superpowers/plans/2026-12-28-timeline-plan-membership.md`
- **Status:** `completed` (`tests_final=true`, `commands_stopped=true`)

## Independent Validation (`b1be918105b0` vs `780f5b6`)
- **Finding (`ExternalReview/brewbot-review-b1be918105b0.md:14`, P2 #3):** Confirmed at both reviewed SHA `b1be918105b0` and `HEAD` (`780f5b6`).
- **Writer vs Timeline Read:** `BrewSessionUsageWriteRepository.Corrections.cs:185-199` and `BrewSessionUsageWriteRepository.Helpers.cs:277-294` enforce `PlanIngredientExistsAsync(ownerId, session.BrewPlanId, session.PlanRevisionId, planIngredientId)` against `BrewPlanIngredientRow`. In contrast, `BrewSessionAnalysisReadRepository.cs:394-400` did not project `BrewPlanId`/`PlanRevisionId`, and `BrewSessionAnalysisReadRepository.Timeline.cs:242-280,499-606,865-886` checked only UUID syntax (plus `ExplicitPlanLineDetach == true && after.PlanIngredientId != null`). As a result, a v1 correction referencing a real `BrewPlanIngredientRow` from another revision, another plan, another owner, or a missing ID passed as a trusted typed `BrewSessionUsageCorrection`. (Typed audit metadata integrity issue, not cross-user data disclosure.)

## Changes Made
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.cs` (+9/-1): Projected `s.BrewPlanId` and `s.PlanRevisionId` on the visible session query in `ListSessionTimelineAsync` and passed them to `LoadRevisionCorrectionsAsync`.
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.Timeline.cs` (+65/-0):
  - Added `internal static IQueryable<Guid> BuildValidPlanIngredientIdsQuery(...)` (`AsNoTracking`, scoped by `UserId`, `BrewPlanId`, `PlanRevisionId`, and `referencedPlanIngredientIds.Contains(pi.Id)`).
  - Collected distinct non-null `before.PlanIngredientId` and `after?.PlanIngredientId` from parsed v1 metadata and executed at most one batched query when nonempty (zero queries when empty, cancellation propagated, no per-event queries).
  - Validated both sides against `validPlanIngredientIds` in `CollectValidatedV1Correction` before any `AddClaim` call so invalid events suppress the entire typed correction, retain the raw event, and cannot poison valid claims on the same revision. Does not compare against current `usage.PlanIngredientId`, preserving historical transitions between two genuine lines of the same frozen plan. Detach rules, swap semantics, legacy swaps, DTOs, filtering, and pagination unchanged.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs` (+464/-0):
  - Seeded real `BrewPlanIngredientRow` lines in the two existing positive timeline fixtures (`planLineId`, `planOld`/`planNew`) and tracked `PlanIngredientQueryCount` in `CountingUnitOfWork`.
  - Added `ListSessionTimelineAsync_validates_v1_correction_plan_ingredient_membership_against_frozen_plan_without_poisoning_valid_claims` covering after-only foreign revision, other plan, other owner, missing line, before-only foreign revision (`Correct` and `Void`), non-poisoning of valid sibling claim in both event orders, historical `lineA -> lineB` transition with `usage.PlanIngredientId == null`, valid explicit detach, single batched query (`PlanIngredientQueryCount == 1`), and zero writes.
  - Added `ListSessionTimelineAsync_skips_plan_ingredient_query_when_correction_metadata_has_no_plan_lines` (`PlanIngredientQueryCount == 0`, `WriteCount == 0`).
  - Added `BuildValidPlanIngredientIdsQuery_translates_to_Npgsql_sql_offline` verifying Npgsql `ToQueryString()` offline against `"brew_plan_ingredient"`, `user_id`, `brew_plan_id`, `plan_revision_id`, and `ANY`.

## Verification & Evidence
- **Behavioral RED (`.artifacts/timeline101/red`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/timeline101/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionAnalysisReadRepositoryTests'` -> `build` EXIT 0 (`0W/0E`, `39.48s`), `focused` EXIT 1 (`21/22` passed, `1` failed; `ListSessionTimelineAsync_validates_v1_correction_plan_ingredient_membership_against_frozen_plan_without_poisoning_valid_claims` failed with `Assert.Null() Failure` on the foreign-revision after line).
- **Final clean gates (`.artifacts/timeline101/final2`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/timeline101/final2 -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionAnalysisRead'` -> **`ALL_PASSED=True`**, `cpu_count=16`, `max_cpu_count=0`, `max_parallel_threads=0`, `skip_style=true`:
  - `diff-check`: EXIT 0 (`0.1s`) | `git-status`: EXIT 0 (`0.08s`)
  - `build` (Release): EXIT 0 (`19.33s`, `0` warnings, `0` errors)
  - `focused` (`BrewSessionAnalysisRead`): EXIT 0 (`10.46s`, `23/23` passed) — `.artifacts/timeline101/final2/trx-focused/focused.trx`
  - `app` (`Application.Tests`): EXIT 0 (`4.21s`, `1307/1307` passed) — `.artifacts/timeline101/final2/trx-app/app.trx`
  - `infra` (`Infrastructure.Tests`): EXIT 0 (`52.81s`, `3437/3437` passed) — `.artifacts/timeline101/final2/trx-infra/infra.trx`
  - `CONCURRENT_WALL`: `54.85s` | Summary: `.artifacts/timeline101/final2/summary.json` (earlier retry `.artifacts/timeline101/final` retained).

## Cleanup, Limitations & Handoff
- No staging, commits, schema changes, or live PostgreSQL tests run (offline suites + offline Npgsql SQL translation only; style/CSharpier runs at Codex pre-commit per policy).
- Only allowlisted files modified; all `.artifacts/timeline101/*` logs/TRX retained.
- All task writes and commands have stopped prior to publishing `RESULT`.
