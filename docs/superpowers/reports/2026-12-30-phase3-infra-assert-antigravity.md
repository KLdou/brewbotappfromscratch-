# ER-INFRA-ASSERT — Antigravity report

- Task: `ER-INFRA-ASSERT` (`feat/telegram-ai`, base `5a8ef47`)
- Plan: [2026-12-30-phase3-infra-assert.md](../plans/2026-12-30-phase3-infra-assert.md)
- Status: `completed`
- `tests_final`: `true` (test-only scope; final focused gate passed on unchanged final inputs)
- `commands_stopped`: `true` (no running builds, tests, or writes)

## Changes (tests only; no production edits)

- `S2-035.01` — [SessionAnalysisFixtureEncoderTests.cs](../../../server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisFixtureEncoderTests.cs): pinned exact canonical literals `JSON:{"value":1e1000}`, `JSON:{"value":1.25e-500}`, and non-normalized negative mantissa `-0.125e-499` -> `JSON:{"value":-1.25e-500}` while keeping alternate-spelling and length assertions.
- `S2-039.04` — [BrewSessionAnalysisReadRepositoryPackageSwapTests.cs](../../../server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryPackageSwapTests.cs): changed `MakeRev` amount to `isVoid ? 0m : 20m` to match writer semantics (`BrewSessionUsageWriteRepository.Corrections.cs:832,850` sets `Amount = 0m` when `IsVoid = true`).
- `S2-137.01` + `S2-137.05` — [BrewSessionStepsAutoRecalculationTests.cs](../../../server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionStepsAutoRecalculationTests.cs): copied `MashInStepId`, `MashOutStepId`, and `GravityCheckStepId` in `CloneSession` (`BrewSessionRow.cs:34-36`); added `Step_only_flush_preserves_role_pointers_on_unchanged_session` (all three real step rows seeded, heat-step-only edit, session stays v5); split `Identity_mode_flush_rejects_stale_concurrent_updates_atomically_without_version_regression` into both-stale (`8L` / `"External Winner Name"`) and step-only-stale (`5L` / `"Initial Name"`) passes.
- `S2-140.02` — [BrewSessionUsageProofTests.cs](../../../server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageProofTests.cs): switched `before.usageId`, `before.revisionId`, and `ParseNonEmptyGuid` to `Guid.TryParseExact(..., "D", ...)` matching `BrewSessionAnalysisReadRepository.Timeline.cs:980,1067`; added canonical `D` positive control and `N`/`B` rejection checks for `after.revisionId`.
- `S2-140.04` — [BrewSessionUsageAutoRecalculationTests.cs](../../../server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageAutoRecalculationTests.cs): asserted `baseline.UsageRevisions.Length + 1 == tentative.UsageRevisions.Length` and full `UsageRevSnap` record equality by ID for all baseline revisions after injected failure before rollback.

## Contract & review checks

- External review folder (`ExternalReview/brewbot-reviews-2026-12-30-345d91ead17d`) treated as observations only; only the five assigned test hunks were adapted.
- Initial `final` attempt failed build with `CS0165` at `BrewSessionUsageProofTests.cs(184,20)` (`parsed` in `ParseNonEmptyGuid` after short-circuit `&&`); restored `return Guid.Parse(element.GetString()!);` (matching the approved hunk) and re-ran into a new directory `final-2`.
- Note: `summary.json` reports `tests_final_candidate: false` because `-SkipFull` was requested; per `verification.md` test-only policy and the assigned plan, the full solution build plus focused class filter satisfies `tests_final: true`.

## Verification commands and results

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, `STEP_TIMEOUT_SECONDS=900`, `PS_VERSION=5.1.26100.9168`.

Command (`final-2`):
`./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/erinfraassert/final-2 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~SessionAnalysisFixtureEncoderTests|FullyQualifiedName~BrewSessionAnalysisReadRepositoryPackageSwapTests|FullyQualifiedName~BrewSessionStepsAutoRecalculationTests|FullyQualifiedName~BrewSessionUsageProofTests|FullyQualifiedName~BrewSessionUsageAutoRecalculationTests' -SkipFull`

- `final` (superseded): build failed (`CS0165`, 0 warnings, 1 error, `48.71s`, exit `1`); log: [build.log](../../../.artifacts/erinfraassert/final/build.log)
- `final-2` diff-check / diff-check-staged / git-status: passed, `0.26s` / `0.21s` / `0.22s`, exit `0`
- `final-2` build: passed, `0 warnings / 0 errors`, `25.86s`, exit `0`; log: [build.log](../../../.artifacts/erinfraassert/final-2/build.log)
- `final-2` focused (`infra`): passed, `126/0/0` (executed `126`, total `126`), `28.88s`, exit `0`; TRX: [focused.trx](../../../.artifacts/erinfraassert/final-2/trx-focused/focused.trx), summary: [summary.json](../../../.artifacts/erinfraassert/final-2/summary.json), env: [env.txt](../../../.artifacts/erinfraassert/final-2/env.txt)
- Matched classes in TRX: `BrewSessionUsageAutoRecalculationTests` (91, includes partial `BrewSessionUsageProofTests`), `BrewSessionStepsAutoRecalculationTests` (18), `BrewSessionAnalysisReadRepositoryPackageSwapTests` (10), `SessionAnalysisFixtureEncoderTests` (7).

## Cleanup, limitations, and pending checks

- Retained `.artifacts/erinfraassert/final/` and `.artifacts/erinfraassert/final-2/` logs, exit codes, and TRX for Codex review; no unneeded scratch files created.
- No database, external services, or network calls used; no commits made; pre-existing untracked files untouched.
- Full `Application.Tests`, full `Infrastructure.Tests`, style/formatting hook, and DB integration suites were not selected (test-only scope).
- No artificial RED run executed (per plan).
