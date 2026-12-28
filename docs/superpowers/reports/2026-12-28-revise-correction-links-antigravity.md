# P2-REVISE-AUDIT-7 — Implementer Report (Antigravity)

- **Task:** `P2-REVISE-AUDIT-7` — link selected `Revise` to its exact correction IDs
- **Branch / Base:** `feat/application` at `55e8a0e490e1a04648571624520f98b13f436504`
- **Plan:** `docs/superpowers/plans/2026-12-28-revise-correction-links.md`
- **Status:** `completed` (`tests_final=true`, `commands_stopped=true`)

## Independent Validation (`69e27540cb8b` vs `55e8a0e`)
- **Reviewed SHA (`69e27540cb8b`):** Design review of slice 8B plan (`docs/superpowers/plans/2026-12-14-brew-measurements-selection-and-corrections.md`, +169 lines) before 8B implementation (`ExternalReview/brewbot-review-69e27540cb8b.md:11`, `docs/superpowers/plans/2026-12-25-external-reviews-followup-for-codex.md:87`).
- **Already implemented at `55e8a0e`:**
  - Preview & dependency binding under lock (`BrewMeasurementWriteRepository.Revisions.cs:226-408,579-628`): loads `targetSelections` and `LoadDependencyBindingAsync`, hashes `selectedRoleStates`, `dependencyBinding`, `CurrentCalculationId`, and `consequenceCodes` via `ComputeRevisePreviewHash`, and re-verifies via `ValidateTrustedConfirmationAsync`. Verified by existing tests in `BrewMeasurementWriteDependencyTests.cs` (`ReviseAsync_OG_preview_hash_invalidates_*`, `ReviseAsync_FG_method_transitions_*`, `ReviseAsync_independent_FG_does_not_query_unnecessary_OG`) and `BrewMeasurementWritePreviewConsequencesTests.cs`.
  - Independent FG is not recalculated for OG revisions (`Revisions.cs:520-528` checks `IsDependentFgRefractometer`).
  - Public `BrewMeasurementWriteResult` DTO, `ComputeReviseHash`, primary audit v1, and legacy v1 replay (`BrewMeasurementWriteRepository.cs:500-510`, filtering `EntityKind == "BrewMeasurement" && Action == action`) are preserved.
- **Confirmed gap at `55e8a0e`:** Unlike `Selections.cs:502-523` and `Corrections.cs:181-198`, `BrewMeasurementWriteRepository.Revisions.cs:539-551` persisted `autoCorrections` without creating `BrewMeasurementCorrectionAuditLinks.CreateLinkRows`, leaving no `DomainAuditRow` (`EntityKind="MeasurementCorrection"`, `Action="Created"`) binding a `Revise` operation to its exact correction IDs.

## Changes Made
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Revisions.cs` (+11/-0): Called `BrewMeasurementCorrectionAuditLinks.CreateLinkRows(ownerId, operationId, now, autoCorrections)` and added each link row to `unitOfWork` in the same transaction before first flush. No extra queries/flushes/timestamp lookups; recalculation map (`createdByRevId`), primary audit v1, DTO, hashes, confirmation, and replay query unchanged.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteReviseCorrectionLinksTests.cs` (new): Real-repository tests covering (1) fixed-clock selected OG R1->R2 with dependent FG asserting exact 2 links and input revisions, same-clock/same-input `CorrectAsync` operation isolation, and zero-write `ReviseAsync` replay; (2) selected OG with independent Hydrometer FG (1 correction, 1 link, no FG recalculation) and unselected revise (0 corrections, 0 links); (3) legacy v1 selected-OG replay without links; (4) Phase-1 flush failure rollback leaving transaction uncommitted while confirming links are staged in the same transaction before first flush.
- Updated 5 existing test files where pre-fix assertions/fakes assumed only 1 `DomainAuditRow` per selected `ReviseAsync` (`BrewMeasurementWriteConfirmationTests.cs`, `BrewMeasurementWriteDependencyTests.cs`, `BrewMeasurementWriteHistoryTests.cs`, `BrewMeasurementWritePreBoilGravityTests.cs`, `BrewMeasurementWriteReplayTests.cs`) to assert both primary `BrewMeasurement` and `MeasurementCorrection` link rows without weakening any assertion.

## Verification & Evidence
- **Behavioral RED (`.artifacts/revise7/red9`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/revise7/red9 -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewMeasurementWrite'` -> `build` EXIT 0 (`0W/0E`, `20.86s`), `focused` EXIT 1 (`95/98` passed, `3` failed; new selected-OG dependent-FG and rollback link tests failed with `Expected: 2, Actual: 0`; legacy v1 control passed). Earlier RED setup retries (`.artifacts/revise7/red`..`red8`) retained.
- **Final clean gates (`.artifacts/revise7/final4`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/revise7/final4 -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewMeasurementWrite'` -> **`ALL_PASSED=True`**, `cpu_count=16`, `max_cpu_count=0`, `max_parallel_threads=0`, `skip_style=true`:
  - `diff-check`: EXIT 0 (`0.08s`) | `git-status`: EXIT 0 (`0.09s`)
  - `build` (Release): EXIT 0 (`19.76s`, `0` warnings, `0` errors)
  - `focused` (`BrewMeasurementWrite`): EXIT 0 (`11.8s`, `98/98` passed) — `.artifacts/revise7/final4/trx-focused/focused.trx`
  - `app` (`Application.Tests`): EXIT 0 (`4.48s`, `1307/1307` passed) — `.artifacts/revise7/final4/trx-app/app.trx`
  - `infra` (`Infrastructure.Tests`): EXIT 0 (`50.92s`, `3434/3434` passed) — `.artifacts/revise7/final4/trx-infra/infra.trx`
  - `CONCURRENT_WALL`: `52.96s` | Summary: `.artifacts/revise7/final4/summary.json` (earlier final retries `final`..`final3` retained).

## Cleanup, Limitations & Handoff
- No staging, commits, schema changes, or live PostgreSQL tests run (offline suites only; style/CSharpier runs at Codex pre-commit per policy).
- Only allowlisted files modified/created; all `.artifacts/revise7/*` logs/TRX retained.
- All task writes and commands have stopped prior to publishing `RESULT`.
