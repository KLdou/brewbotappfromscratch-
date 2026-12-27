# P2-MEASUREMENT-CORRECTION-PROOF — Antigravity Report

- Task: `P2-MEASUREMENT-CORRECTION-PROOF` (sequence `789 -> 790`, baseline `ad53cd6`, branch `feat/application`)
- Mode: Paired file mode (`tests_final: true`), test-only extension; no production, query, DB, integration, settings, Git index, or commit changes.
- Rules checked: `AGENTS.md`, `GEMINI.md`, `docs/agent-file-protocol.md`, `docs/agent-rules/verification.md` (unchanged from `7e2dead`).

## Files changed (exact allowlist)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/ConfirmationEvidenceSqlGuard.cs` (new): separates SELECT-list extraction (`TryExtractSelectList` / `ExtractSelectListOrFail`) from direct raw confirmation-column classification (`ContainsDirectColumnProjection`, `AssertNoRawConfirmationDigest`, `AssertNoRawConfirmationEvidence`). Allows leading EF parameter `-- ...` comment lines before `SELECT`, requires non-empty SELECT list and `\bFROM\s+\S` boundary, fails closed on missing/invalid boundaries, and uses left word-boundary `(?<!\w)` on quoted/unquoted column names before `,`, `AS`, or end of SELECT list.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultWriterTests.cs` (`+89/-0`): kept existing outer `MeasurementRevisionId` mutation test; added `StageAsync_rejects_isolated_fg_correction_outcome_measurement_revision_mismatch_and_stages_matched_control` mutating only FG `CorrectionOutcome.MeasurementRevisionId` to OG revision (outer FG unchanged) -> `InvalidData("MeasurementInputs")` and zero staged entities, plus a fresh matched positive control asserting staged `MeasurementCorrectionRow` and `CalculationMeasurementInputRow` share the same FG revision and correction ID.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSqlTranslationTests.cs` (`+102/-47`): replaced local guard with `ConfirmationEvidenceSqlGuard.AssertNoRawConfirmationEvidence` on `historySql` and `evidenceSql` (preserving all other assertions including separate `source_message_id` and JOIN/WHERE checks); replaced `Assert.ThrowsAny` with separate `TryExtractSelectList` + `ContainsDirectColumnProjection` assertions covering both raw columns (quoted/unquoted, comma/`AS`/final, spaces/LF/CRLF including newline before and after `FROM`), derived expressions, EF leading comments, and distinct `ExtractSelectListOrFail` `TrueException` failures on invalid boundaries (empty, whitespace, missing `SELECT`/`FROM`, empty select list, trailing `FROM`, commented `-- SELECT`).
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepSqlTests.cs` (`+1/-14`): switched `evidenceSql` check to `ConfirmationEvidenceSqlGuard.AssertNoRawConfirmationEvidence` (digest + `confirmation_source_message_id`); preserved `opSql` check, separate `source_message_id` regex, and query-shape checks.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultCommandSqlTests.cs` (`+1/-7`): switched `opSql` check to `ConfirmationEvidenceSqlGuard.AssertNoRawConfirmationDigest` (digest-only policy preserved).
- `docs/superpowers/reports/2026-12-27-measurement-correction-proof-antigravity.md` (this report).

## Verification (logical CPUs: `16`, concurrency: `MaxCpuCount=0 xUnit.MaxParallelThreads=0`)
- Initial run (retained in `.artifacts/measurement-correction-proof-789/final/`): `style` exit `0` (`80.81s`), `build` exit `0` (`14.73s`, `0W/0E`), `focused` exit `1` (`9.55s`, `14/3/0`): `BrewActualResultWriterTests` passed immediately; the 3 SQL tests failed closed on EF Core's leading `-- @param='...'` lines in `ToQueryString()`. Allowed optional leading `-- ...` comment lines before `SELECT` in `selectStartRegex` and added explicit tests for EF comments and `-- SELECT`.
- Final run (`.artifacts/measurement-correction-proof-789/final-v2/`):
  - Style/format (`tool restore`, `dotnet format style --diagnostics IDE0011 IDE0009 IDE1006`, `dotnet csharpier format .`, `./scripts/check-code-style.ps1`, `git diff --check`, `git status --short`): exit `0`, `80.73s`, `style.log` / `style.exit`.
  - Build (`dotnet build server/BrewBotApp.slnx -c Release -m`): exit `0`, `7.31s`, `0 Warning(s) | 0 Error(s)`, `build.log` / `build.exit`.
  - Focused (`Infrastructure.Tests`, `--filter "FullyQualifiedName~BrewActualResultWriterTests|FullyQualifiedName~BrewMeasurementWriteSqlTranslationTests|FullyQualifiedName~BrewSessionBoilStepSqlTests|FullyQualifiedName~BrewActualResultCommandSqlTests"`): exit `0`, `9.27s`, `total=17 executed=17 passed=17 failed=0 error=0 notExecuted=0`, `focused.log` / `focused.exit` / `trx-focused/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_22_30_36_net10.0.trx`.
  - Concurrent `Application.Tests`: exit `0`, `4.57s`, `total=1304 executed=1304 passed=1304 failed=0 error=0 notExecuted=0`, `app.log` / `app.exit` / `trx-app/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_22_30_46_net10.0.trx`.
  - Concurrent `Infrastructure.Tests`: exit `0`, `200.6s`, `total=3229 executed=3229 passed=3229 failed=0 error=0 notExecuted=0`, `infra.log` / `infra.exit` / `trx-infra/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_22_30_48_net10.0.trx`.
  - Concurrent wall time: `202.76s` (`concurrent.wall`, via `Start-Job` with explicit `$LASTEXITCODE` files).

## Notes, cleanup & handoff
- `tests_final`: `true` (all final assigned checks passed with explicit exit `0` on unchanged final inputs).
- No artificial RED performed per plan; no production defects found.
- Limitations / unselected checks: offline unit and SQL-translation tests only; PostgreSQL/integration suites not selected.
- Evidence retained under `.artifacts/measurement-correction-proof-789/` (`final/` and `final-v2/`) through review; no pre-existing untracked files touched.
- Confirmation: all task writes and commands have stopped.

## Codex acceptance 792
Verified isolated inner FG revision change, fresh UoW matched correction FK, separate extraction/classification incl malformed boundaries and leading EF comments. Digest-only policy preserved on actual-result. Gemini tests_final=true final-v2 style, build and runners exit 0, focused 17/0/0, App 1304/0/0 and Infra 3229/0/0. No live SQL or Codex rerun.
Removed scoped measurement-correction-proof-789 evidence after review.
