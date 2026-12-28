# P2-FG-DEPENDENCY-27 — Implementer Report (Antigravity)

- **Task:** `P2-FG-DEPENDENCY-27` (Phase 2 27.2 — historical FG correction dependency on OG revision)
- **Branch / Base:** `feat/application` at `8540dba`
- **Plan:** `docs/superpowers/plans/2026-12-28-fg-original-dependency.md`
- **Verdict:** **Verified** (`ExternalReview/brewbot-review-17df85455de1.md:13` P2 #2 confirmed at `17df85455de1` and `HEAD` `8540dba`; `BrewActualResultReadRepository.Inputs.cs` was unchanged between both). `BrewActualResultWriter.Inputs.cs` (`IsValidOriginalExtractDependency`) enforces that a dependent FG correction's `OriginalExtractRevisionId` matches the calculation's selected OG revision, while DB FK on `measurement_correction.original_extract_revision_id` only validates `(user_id, brew_session_id, id)` against *any* revision in the session. `LoadAndValidateInputsAsync` previously returned `OriginalExtractRevisionId` without reconciling it against the calculation's historical OG input, accepting inconsistent snapshots (e.g., explicit OG=R2 with dependent FG referencing R1).

## Changes

- `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultReadRepository.Inputs.cs`:
  - Added in-memory `AreOriginalExtractDependenciesValid(measurementInputs)` called in `LoadAndValidateInputsAsync` immediately after validating measurement rows (zero extra DB round trips, zero mutations/tracking, after visibility/context checks, before usage-input query).
  - **Malformed cases rejected with `InvalidData("MeasurementInputs")` (no partial result):**
    - Empty `OriginalExtractRevisionId` or self-reference (`origRevId == input.MeasurementRevisionId`).
    - Non-FG explicit role (`Role != null && Role != "FG"`) carrying a non-null `OriginalExtractRevisionId`.
    - Explicit `"OG"` input present (`explicitOgCount > 0`), but ambiguous (`explicitOgCount != 1`) or `origRevId != explicitOgRevisionId` (including explicit OG=R2 with dependent FG referencing R1, or explicit OG=R2 plus a null-role R1).
    - No explicit `"OG"` input (`explicitOgCount == 0`), and referenced `origRevId` does not uniquely match a legacy `Role == null` input in this calculation (rejects missing OG, non-OG explicit role such as `PreBoilGravity` with matching ID, or ambiguous duplicate null-role revision).
  - **Valid cases preserved:**
    - Explicit `"OG"` + dependent `"FG"` with matching revision ID regardless of input order or intentionally different `OgBrix` vs `OriginalExtractBrix`.
    - Independent FG (`OriginalExtractRevisionId == null`).
    - Legacy nullable roles (both existing mixed `Role = null` OG / explicit `Role = "FG"` fixture and all-null legacy roles where `origRevId` uniquely matches a null-role input in the same calculation).
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultReadRepositoryTests.cs`:
  - Added behavioral RED/GREEN test `Dependent_fg_correction_referencing_different_og_revision_returns_InvalidData_for_current_and_details` (normal & reversed input order, `GetCurrentAsync` & `GetDetailsAsync`, zero writes).
  - Added 8 malformed-dependency cases (`missing-og`, `ambiguous-explicit-og`, `non-og-explicit-role-matches-id`, `empty-dependency-id`, `self-reference`, `non-fg-role-with-dependency`, `legacy-null-missing-referenced-og`, `explicit-og-r2-plus-null-r1-mismatch`) and 4 positive controls (`explicit-matching-ids-different-brix`, `explicit-matching-ids-reversed-order`, `independent-fg-no-dependency`, `legacy-all-null-roles-matching-id`), asserting zero writes on `RepositoryTestUnitOfWork`.

## Verification

- **RED** (`.artifacts/fg27/red`):
  `./scripts/run-task-gates.ps1 -OutDir .artifacts/fg27/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewActualResultReadRepositoryTests'`
  - Exit `1`, build 0W/0E (`39.42s`), focused `33/35` passed, `2` expected failures (`10.01s`).
- **Final (clean)** (`.artifacts/fg27/final`):
  `./scripts/run-task-gates.ps1 -OutDir .artifacts/fg27/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewActualResultRead|FullyQualifiedName~BrewActualResultHistoryRead'`
  - Exit `0`, `ALL_PASSED=True`, `tests_final_candidate=True`, CPU `16`, `Release`, `MaxCpuCount=0`, `MaxParallelThreads=0`, `skip_style=true`.
  - `diff-check`: exit `0` (`0.07s`), `git-status`: exit `0` (`0.09s`), `build`: exit `0`, 0W/0E (`27.51s`).
  - `focused`: `49/49` passed (`10.24s`, `.artifacts/fg27/final/trx-focused/focused.trx`).
  - `app`: `1307/1307` passed (`4.43s`, `.artifacts/fg27/final/trx-app/app.trx`).
  - `infra`: `3430/3430` passed (`53.79s`, `.artifacts/fg27/final/trx-infra/infra.trx`).
  - `CONCURRENT_WALL=55.9s`. Summary: `.artifacts/fg27/final/summary.json`.

## Cleanup, Limits & Handoff

- **No stage/commit/push/schema/live DB** performed; only the 2 allowlisted code/test files edited.
- **Pending/unselected checks:** style/formatting (deferred to Codex pre-commit per policy), live PostgreSQL GET integration tests (unchanged query shape; zero new SQL round trips).
- **Handoff:** `tests_final=true`, `commands_stopped=true`. All task writes and commands stopped prior to `RESULT` publication.
