# P2-USAGE-CORRECTION-EVENTS | BRE-05 -> BRE-21 Antigravity Report

- **Date:** 2026-12-24
- **Session ID:** `a9529df5-9dba-4400-ba0a-c3a8398527b3`
- **Task ID:** `P2-USAGE-CORRECTION-EVENTS` (mailbox READY #549 -> RUNNING #550 -> RESULT #551)
- **Branch / Base:** `feat/application` @ `a8e5118fc202824d2815f13b6db903d28928b213`
- **Plan:** `docs/superpowers/plans/2026-12-24-usage-correction-events.md`
- **Environment:** 16 logical CPUs, Release `-m`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`

## Summary of Changes

Replaced `Metadata = null` on `IngredientUsageCorrected`, `IngredientUsageVoided`, and `IngredientUsagePackageReplaced` with compact, invariant, versioned `brew_event.metadata` JSON (`schemaVersion = 1`) and non-misleading event descriptions for property-only corrections, while preserving all existing event kinds, `UsageId` semantics (replacement = new usage), counts, chronology, IDs, and historical `metadata = null` compatibility.

### Modified / Added Files (strictly within allowlist)

- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.CorrectionEvents.cs` (new) — `BuildCorrectionEventMetadata` and `BuildCorrectionEventDescription`:
  - `schemaVersion = 1`, `action` (`"Correct" | "Void" | "PackageSwap"`), `reason` (normalized `command.Reason` or `null`, never inferred from `notes`), `explicitPlanLineDetach` (`bool`), `before` and `after` (`usageId`, `revisionId`, `inventoryItemId`, effective `planIngredientId`; `after = null` on `Void`), `voidRevisionId` (set on `Void` and `PackageSwap`, `null` on `Correct`).
  - `changes` compares actual values (not patch flags) across all 21 stable camelCase fields: `amount`, `unit`, `originalName`, `ingredientKind`, `canonicalAtUseId`, `manufacturerName`, `countryOfOrigin`, `form`, `cropYear`, `alphaAcidPercent`, `colorEbc`, `extractPercent`, `extractBasis`, `moisturePercent`, `concentrationPercent`, `concentrationBasis`, `densityGPerMl`, `grainState`, `occurredAt` (UTC ISO 8601), `notes` (`{ "changed": true }` marker only, never copying free text), and `planIngredientId`. Native invariant JSON numbers/nulls via `Utf8JsonWriter`. Empty `{}` on `Void`.
  - `BuildCorrectionEventDescription` reports `"Updated properties (...) of usage '...'"` for property-only changes instead of misleading amount text, and uses `CultureInfo.InvariantCulture` for amount formatting.
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Corrections.cs` — wired `BuildCorrectionEventMetadata` (with `using var` disposal matching `BrewSessionPostBrewWriteRepository`) and `BuildCorrectionEventDescription` at all three `BrewEventRow` sites; formatted `PackageSwap` amount with `CultureInfo.InvariantCulture`.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageAutoRecalculationTests.cs` — test-fixture-only capture (`EventMetadataJsonById` dictionary populated in `Add<T>` before `JsonDocument` disposal); zero changes to existing assertions.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageCorrectionEventTests.cs` (new) — 3 end-to-end tests covering AA-only correction (description, metadata, zero extra stock/allocations, replay stability), multi-field changes (same-value omitted, explicit null clear, `notes` marker without free text, `null` reason not inferred from notes, explicit detach, `ru-RU` invariant JSON numbers, `PackageSwap` old/new refs & unknown AA, `Void` lifecycle transition with `after = null` & `changes = {}`, failed gate rollback leaving no event), and omitted legacy rev1 recovered line preserved as both `before` and `after` with `explicitPlanLineDetach = false`.
- `docs/agent-tools/sessions/usage-and-analysis.md` — documented `brew_event.metadata` JSON (`schemaVersion = 1`) and deferred `brew_session_list_timeline` GET filtering/typed history.

## RED Evidence (before implementation edits)

- `RED build`: exit `0`, `13.39s`
- `RED-Infra` (`--filter "FullyQualifiedName~Correction_event_metadata"`): `Failed` executed=3 passed=0 failed=3 skipped=0 elapsed=9.30s exit=1:
  - `Correction_event_metadata_records_AA_only_change_...`: `Assert.DoesNotContain() Failure` — found `"to 20 g"` in `"Corrected usage of 'Cascade A' to 20 g."`.
  - `Correction_event_metadata_handles_multi_field_...`: `ArgumentNullException (Parameter 'json')` (`Metadata` was `null`).
  - `Correction_event_metadata_preserves_legacy_rev1_...`: `ArgumentNullException (Parameter 'json')` (`Metadata` was `null`).

## Verification Gates (final build & concurrent runs)

- `dotnet tool restore`: exit `0`, `0.45s`
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`: exit `0`, `32.78s`
- `dotnet csharpier format .`: exit `0`, `1.63s`
- `./scripts/check-code-style.ps1`: exit `0`, `39.83s`
- `git diff --check`: exit `0`, `0.06s`
- `dotnet build server/BrewBotApp.slnx -c Release -m`: exit `0`, `10.47s` (16 CPUs)
- `APP` (`BrewBotApp.Application.Tests`, `-c Release --no-build --logger trx`, `MaxCpuCount=0 xUnit.MaxParallelThreads=0`): `Completed` 1221/0/0 passed/failed/skipped, 4.15s, exit 0
- `INFRA` (`BrewBotApp.Infrastructure.Tests`, `-c Release --no-build --logger trx`, `MaxCpuCount=0 xUnit.MaxParallelThreads=0`): `Completed` 3054/0/0 passed/failed/skipped, 159.69s, exit 0

## Scope Exclusions & Limitations

- No GET, migration, public DTO, confirmation, hash, audit/replay format, calculation, inventory, allocation, or revision semantics changes.
- Query filtering and typed history for `brew_session_list_timeline` (`BRE-21` GET side) remain deferred to a separate follow-up.
- No PostgreSQL / integration / DB tests run (not selected per targeted integration policy). In-memory tests capture JSON prior to `using var` disposal; real PostgreSQL `jsonb` serialization uses the same `BrewSessionPostBrewWriteRepository` pattern.
- No commit, merge, push, or agent automation performed.

## Cleanup & Retained Evidence

All runs under `.artifacts/usage-549/` were clean single-pass runs with no superseded files to delete. Retained for Codex acceptance:
- RED: `red-build.log`, `red-infra.log`, `red-infra-trx/`
- Gates: `gate-tool-restore.log`, `gate-format-style.log`, `gate-csharpier.log`, `gate-check-code-style.log`, `gate-git-diff-check.log`, `final-build.log`
- Verified concurrent test runs: `verify-app.log`, `verify-infra.log`, `verify-app-trx/`, `verify-infra-trx/`

## Stop Confirmation

All task commands and file writes have stopped cleanly before publishing `RESULT`.
