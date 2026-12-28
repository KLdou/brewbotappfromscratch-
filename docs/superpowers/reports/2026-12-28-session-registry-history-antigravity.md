# P2-REGISTRY-95-107 — Implementer Report (Antigravity/Gemini)

- **Branch / Base:** `feat/application` at `955e25241e0bbdfef702dbe9cf8dbea95baafd20` (`955e252`)
- **Plan:** `docs/superpowers/plans/2026-12-28-session-registry-history.md`
- **Status:** `completed` | `tests_final=true` | `commands_stopped=true`

## Independent Finding Verdicts (at Reviewed SHAs & `955e252`)
- **95.1 (`ExternalReview/brewbot-review-93ea38581383.md:9`) — Confirmed production bug:** `ReadDatabaseRegistry.Reconcile` (`central.Stage == journal.Stage`) preserved only `central.CleanedUpAtUtc`, dropping contradictory journal `CleanedUpAtUtc` before `SessionAnalysisGetGuard.EnsureNoExistingReadyTargetWithoutSettings` inspected merged entries. Verified via RED on `Failed`/`CleanedUp` (journal missing date) and `Ready` (journal unexpected date).
- **107.1 (`ExternalReview/brewbot-review-d2b6d17de77a.md:9`) — Confirmed production bug:** `ReadDatabaseRegistry.HasUnreconciledCentralChanges` deserialized `registry.json` with default `JsonUnmappedMemberHandling.Skip`, so unknown central fields (e.g. `operatorNote` on entry `A`) passed isolated-creation preflight and would be dropped when `SaveEntry` rewrote `registry.json` from DTOs. Verified via RED.
- **107.2 (`ExternalReview/brewbot-review-d2b6d17de77a.md:11`) — Missing test / oracle gap (NOT a production bug):** `ReadDatabaseRegistry.HasUnreconciledCentralChanges` already compares full typed records (`pair.Value != centralEntry`), so same-stage `CleanedUp` with matching dates and central `DatabaseOid=0` vs journal `821` already returned `UnreconciledRegistryHistory` (already green in RED; no fake RED). Strengthened test coverage and replaced merged-load oracle with direct typed `registry.json` deserialization + unchanged journal byte checks on the positive reordered case.

## Changes (Allowlist Only)
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadDatabaseRegistry.cs`:
  - Added scoped `strictCentralJsonOptions` (`JsonUnmappedMemberHandling.Disallow`) used only inside `HasUnreconciledCentralChanges` in the same central read. When `strictCentralJsonOptions` throws `JsonException` on valid 12-field JSON with extra fields, flags `wouldModifyCentral = true` without attaching or echoing the field name/value; genuinely malformed JSON still throws `InvalidOperationException`. Ordinary `LoadEntries`/recovery, existing `B` reuse, and other profiles remain unchanged; JSON formatting/property-order/array-order tolerance preserved.
  - Added `internal LoadEntriesWithPhysical(string, out IReadOnlyList<ReadDatabaseRegistryEntry>)` returning every validated physical central and journal entry prior to merging.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/SessionAnalysisGetGuard.cs`:
  - Updated `EnsureNoExistingReadyTargetWithoutSettings` to call `LoadEntriesWithPhysical` and check `Ready`/`Failed`/`CleanedUp` cleanup-date presence against every physical central/journal entry matching BOTH `targetManifest.SchemaSha256` and `targetManifest.FixtureSha256` before merged `Ready` duplicate checks.
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetMaintenanceRegistryHistoryTests.cs`: Added 13 offline `PrepareAsync` test cases covering `95.1` (both directions for `Failed`/`CleanedUp` missing date and `Ready` unexpected date, consistent terminal controls, unrelated schema/fixture controls), `107.1` (`operatorNote` rejected without echoing field/value; existing `B` reuse unaffected with preserved central bytes), and `107.2` (same-stage `CleanedUp` central `DatabaseOid=0` vs journal `821`).
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetMaintenanceTests.cs`: Strengthened `Allows_prepare_when_central_registry_differs_only_in_order_and_json_formatting` to verify typed prior `A`/`C` and new `B` directly from `registry.json` and unchanged journal bytes for `A`/`C`.

## Verification & Evidence
- **Host / Concurrency:** `cpu_count=16`, `Configuration=Release`, `max_cpu_count=0`, `max_parallel_threads=0`, `skip_style=true` (formatted 4 touched files with `dotnet csharpier format` in `1166ms`; pre-commit style only per plan).
- **RED (`.artifacts/reg95107/red`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/reg95107/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~SessionAnalysisGetMaintenance'` — `build` `EXIT=0` (`0W/0E`, `39.5s`), `focused` `EXIT=1` (`9.72s`, `44/48` passed, `4` failed: `95.1` `Failed`/`CleanedUp` `journal_missing_date`, `Ready` `journal_unexpected_date`, and `107.1` unknown central field `operatorNote`; `107.2` already green).
- **Final (`.artifacts/reg95107/final`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/reg95107/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~SessionAnalysisGet|FullyQualifiedName~ReadDatabaseRegistry|FullyQualifiedName~ReadProvisioning'` — `ALL_PASSED=True`:
  - `diff-check`: `EXIT=0` (`0.1s`), `git-status`: `EXIT=0` (`0.07s`), `build`: `EXIT=0` (`23.67s`, `0W/0E`)
  - `focused`: `EXIT=0` (`11.89s`, `123/123`, `0` failed, `0` skipped) — `.artifacts/reg95107/final/trx-focused/focused.trx`
  - `app`: `EXIT=0` (`4.35s`, `1307/1307`, `0` failed, `0` skipped) — `.artifacts/reg95107/final/trx-app/app.trx`
  - `infra`: `EXIT=0` (`52.4s`, `3516/3516`, `0` failed, `0` skipped) — `.artifacts/reg95107/final/trx-infra/infra.trx`
  - `CONCURRENT_WALL=54.45s`; summary at `.artifacts/reg95107/final/summary.json`.

## Cleanup, Limitations & Handoff
- Temp directories cleaned via `IDisposable`; `.artifacts/reg95107/{red,final}` preserved for Codex inspection. No DB, real settings/lifecycle, staging, or commits touched.
- Offline synthetic-file verification only; live PostgreSQL/GET integration and pre-commit style check remain outside this task scope.
- All task writes and commands stopped prior to `RESULT` publication.
