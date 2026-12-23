# Report: P2-PERSISTENCE-GUARDS (READY #477)

## Assignment

- **Task ID:** `P2-PERSISTENCE-GUARDS`
- **Mailbox:** `READY #477` -> `RUNNING #478` (session `a9529df5-9dba-4400-ba0a-c3a8398527b3`)
- **Base commit / branch:** `65feff4501adf26f6c3eea69ad9c12c18fb573b7` on `feat/application`
- **Plan:** `docs/superpowers/plans/2026-12-23-measurement-persistence-guards.md`
- **Report:** `docs/superpowers/reports/2026-12-23-measurement-persistence-guards-antigravity.md`

## Changed Files

Only files inside the task allowlist were created or edited:

1. `server/src/BrewBotApp.Infrastructure/Repositories/MeasurementCorrectionRowFactory.cs` (new internal static pure helper)
2. `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriter.Inputs.cs`
3. `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Corrections.cs`
4. `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Revisions.cs`
5. `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSqlTranslationTests.cs`
6. `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultWriterCorrectionsTests.cs`
7. `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteCorrectionTests.cs`
8. `docs/superpowers/reports/2026-12-23-measurement-persistence-guards-antigravity.md`

`BrewMeasurementWriteHistoryTests.cs` required no edits and passed baseline and final runs unchanged. Formatting/style commands introduced zero drift outside the allowlist.

## Summary of Changes

1. **Raw confirmation evidence SELECT guard (`BrewMeasurementWriteSqlTranslationTests.cs`):**
   - Extracted the existing SELECT projection guard unchanged into shared `AssertNoRawConfirmationEvidenceProjected(string sql)` for both `historySql` and `evidenceSql`, and demonstrated behavioral RED on trailing unaliased `confirmation_callback_digest` / `confirmation_source_message_id` before `FROM` (plain, quoted, `\nFROM`, `\r\nFROM`).
   - Updated `AssertNoRawConfirmationEvidenceProjected` to locate the `\bFROM\b` boundary via regex and reject `@"""?confirmation_callback_digest""?\s*(?:,|AS\b|\z)"` and `@"""?confirmation_source_message_id""?\s*(?:,|AS\b|\z)"`, catching comma-separated, `AS`-aliased, and trailing unaliased direct projections (including quoted identifiers and newlines) while permitting legitimate derived expressions (`length(...) = 32`, `IS NOT NULL`, GUID `<>` comparisons). No SQL or query production code was edited.
2. **Sealed `BrewObservationSnapshot` record value equality (`BrewMeasurementWriteRepository.Revisions.cs`):**
   - Verified 100% equality equivalence across all 19 properties of `public sealed record BrewObservationSnapshot` (`Kind`, `RawValue`, `RawUnit`, `Stage`, `StepId`, `Method`, `DeviceId`, `DeviceNameSnapshot`, `TemperatureC`, `ObservedOn`, `ObservedAt`, `ObservedTimeZone`, `TimePrecision`, `FermentationContext`, `InstrumentOffset`, `InstrumentOffsetUnit`, `CalibrationTemperatureC`, `WortCorrectionFactor`, `Notes`): `string` uses ordinal equality, `decimal`/`decimal?` uses numeric value equality, `DateTimeOffset?` compares UTC instants, and `Guid?`/`DateOnly` use value equality.
   - Replaced the hand-written 19-field comparison in `AreSnapshotsEqual` with `a == b` (and `currentSnapshot == proposedSnapshot!` in `ReviseAsync`), preserving `AreSnapshotsEqual` signature for `BrewMeasurementWriteRepository.History.cs` (outside allowlist), narrow distinct typed snapshot sources, UTC conversion (`rev.ObservedAt?.ToUniversalTime()`), null/error handling, and ordering.
3. **Shared pure `MeasurementCorrectionRow` factory (`MeasurementCorrectionRowFactory.cs`, `BrewMeasurementWriteRepository.Corrections.cs`, `BrewActualResultWriter.Inputs.cs`):**
   - Added pure `internal static class MeasurementCorrectionRowFactory` with `Create(Guid id, Guid ownerId, Guid brewSessionId, BrewMeasurementCorrectionOutcome outcome, DateTimeOffset createdAt)` (explicit ID/owner/session/time + outcome; no `Guid.NewGuid()` in the factory).
   - Wired both `BrewMeasurementWriteRepository.CreateCorrectionRow` and `BrewActualResultWriter.ValidateSnapshotAndStage` to `MeasurementCorrectionRowFactory.Create(...)`, preserving both revision identity checks (`mi.MeasurementRevisionId != expectedSelection.CurrentRevisionId` and `mi.CorrectionOutcome.MeasurementRevisionId != expectedSelection.CurrentRevisionId`), DTO creation, caller-owned `IUnitOfWork.Add` registration, audit links, and mismatch rejections.
   - Strengthened characterization assertions in `BrewActualResultWriterCorrectionsTests.cs` and `BrewMeasurementWriteCorrectionTests.cs` to verify full persisted `MeasurementCorrectionRow` fields for both `Calculated` and `Unavailable` outcomes (identity, owner, session, revision, formula key/version, state, corrected value/unit, OG provenance, unavailable reason, and creation time) via public behavior.

## TDD & Refactoring Evidence

- **Environment:** `16` logical processors (`[Environment]::ProcessorCount = 16`); VSTest/xUnit flags `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
- **Baseline GREEN (Items 2 & 3) + Behavioral RED (Item 1):**
  - Command: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter "FullyQualifiedName~BrewMeasurementWriteSqlTranslationTests|FullyQualifiedName~BrewActualResultWriterCorrectionsTests|FullyQualifiedName~BrewMeasurementWriteCorrectionTests|FullyQualifiedName~BrewMeasurementWriteHistoryTests" --logger trx --results-directory .artifacts/guards-477/red -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - Result: `BASELINE_RED | total=19 passed=18 failed=1 skipped=0 | elapsed=24.52s | exit=1`
  - Actual RED cause: `Raw_confirmation_evidence_select_guard_catches_direct_projections_and_allows_derived_expressions` failed with `Assert.ThrowsAny() Failure: No exception was thrown Expected: typeof(Xunit.Sdk.XunitException)` because the original regex `@"""?confirmation_callback_digest""?\s*(?:,|AS\b)"` did not match a trailing unaliased column before `FROM`.
  - All 18 existing baseline tests passed prior to refactoring Items 2 & 3 (honest refactoring workflow: baseline GREEN -> characterization -> GREEN, no fake RED).
  - Evidence: `.artifacts/guards-477/red/baseline-red.log` and `.artifacts/guards-477/red/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_16_30_45_net10.0.trx`
- **Targeted GREEN (all 4 test classes after all changes):**
  - Command: same targeted filter with `--results-directory .artifacts/guards-477/green`
  - Result: `TARGETED_GREEN | total=19 passed=19 failed=0 skipped=0 | elapsed=17.35s | exit=0`
  - Evidence: `.artifacts/guards-477/green/targeted-green.log` and `.artifacts/guards-477/green/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_16_32_44_net10.0.trx`

## Final Verification Gates

All final gates were run after the final source edit (one final `Release` build with bare `-m`, followed by `--no-build` tests; `16` logical CPUs):

| Gate | Command | Exit | Elapsed | Result / Evidence |
| --- | --- | ---: | ---: | --- |
| Tool restore | `dotnet tool restore` | 0 | 0.35s | `.artifacts/guards-477/gates/01-tool-restore.log` |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 31.84s | `.artifacts/guards-477/gates/02-format-style.log` |
| CSharpier | `dotnet csharpier format .` | 0 | 1.38s | `.artifacts/guards-477/gates/03-csharpier.log` |
| Code style check | `./scripts/check-code-style.ps1` | 0 | 37.37s | `.artifacts/guards-477/gates/04-check-code-style.log` |
| Diff check | `git diff --check` | 0 | 0.06s | `.artifacts/guards-477/gates/05-git-diff-check.log` |
| Solution build | `dotnet build server/BrewBotApp.slnx -c Release -m` | 0 | 8.87s | `.artifacts/guards-477/final/06-build.log` |
| Infrastructure tests | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/guards-477/final/trx -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 0 | 162.27s | `total=2988 passed=2988 failed=0 skipped=0`; `.artifacts/guards-477/final/07-infra-tests.log` and `.artifacts/guards-477/final/trx/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_16_34_36_net10.0.trx` |

## Limitations & Targeted Integration Policy

- Per `docs/decisions/2026-10-11-targeted-integration-tests.md` and the task plan, no GET read path, SQL query, schema, or tool contract was changed; no integration or DB suites were run.
- No commits, merges, or pushes were performed.

## Cleanup & Retained Evidence

- **Cleanup:** No temporary files were created outside ignored `.artifacts/guards-477/`.
- **Retained under ignored `.artifacts/guards-477/` for Codex acceptance:**
  - `red/` (baseline GREEN + Item 1 RED log and TRX)
  - `green/` (targeted GREEN log and TRX)
  - `gates/` (tool restore, format, csharpier, style check, `git diff --check` logs)
  - `final/` (final `Release` build log, full `Infrastructure.Tests` log and TRX)

## Handoff Confirmation

All task commands and file writes have stopped. No background task commands remain running.
