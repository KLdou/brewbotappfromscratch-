# Report: `P2-USAGE-INGREDIENT-IDENTITY` (antigravity)

- **Task ID:** `P2-USAGE-INGREDIENT-IDENTITY`
- **Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-23-usage-ingredient-identity.md`
- **Branch / Base commit:** `feat/application` @ `7b608e110f0ba42fce425885bb83eb749e09fc64`
- **Executor:** Antigravity/Gemini (`file` transport, session `a9529df5-9dba-4400-ba0a-c3a8398527b3`)
- **Date:** 2026-12-23
- **Outcome:** `completed` (all assigned gates passed; awaiting Codex independent acceptance)
- **Resumption note:** Resumed existing `RUNNING` mailbox sequence `498` where TDD tests and RED evidence had already been created under `.artifacts/usage-497/red/`. Implemented production fixes, expanded test edge-case coverage, updated the tool card, and ran all final gates cleanly.

## Changed Files (within allowlist)

Modified:
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Helpers.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Corrections.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageAutoRecalculationTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageWriteReplayTests.cs`
- `docs/agent-tools/sessions/usage-and-analysis.md`

Added:
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageIngredientIdentityTests.cs`
- `docs/superpowers/reports/2026-12-23-usage-ingredient-identity-antigravity.md`

No API contracts, schema, migrations, GET paths, unrelated files, or Git commits were modified/created.

## Summary of Changes

1. **`AssumedAvailable` canonical identity binding (`RecordIngredientUsageAsync` / `ResolveAndValidateAssumedAvailableAsync`):**
   - For `Tracked` usage, `PlanIngredientExistsAsync` runs only in the tracked branch; tracked record and association behavior are unchanged.
   - For `AssumedAvailable` usage, loads `new { pi.StockMode, pi.CanonicalIngredientId }` with `AsNoTracking()` when `PlanIngredientId` is supplied; missing/foreign line returns `NotFound("PlanIngredientId")`.
   - Rejects mismatch between a canonical plan line and an explicitly supplied `CanonicalIngredientId` with `InvalidRequest("CanonicalIngredientId")`.
   - Resolves the effective canonical ID from explicit ID or the owned frozen plan line; a canonical-less plan line never transfers permission to an unrelated explicit canonical ID.
   - Validates global existence in `CanonicalIngredientRow` via `AnyAsync` before evaluating policy or FK insert; missing ID returns `NotFound("CanonicalIngredientId")`.
   - Evaluates owner-scoped `IngredientStockPolicyRow` (`UserId == ownerId && CanonicalIngredientId == resolvedCanonicalId`) even when the command omitted `CanonicalIngredientId`: `Tracked` vetoes with `Conflict("StockMode")`, `AssumedAvailable` allows, otherwise only the matching explicit `AssumedAvailable` plan line authorizes (else `Conflict("StockMode")`).
   - Persists the resolved canonical ID on both `BrewIngredientUsageRow.CanonicalIngredientId` and `BrewUsageRevisionRow.CanonicalAtUseId` without creating inventory transactions or allocations.

2. **Package replacement snapshot (`CorrectIngredientUsageAsync`):**
   - For all 15 package-derived snapshot properties (`OriginalName`, `IngredientKind`, `ManufacturerName`, `CountryOfOrigin`, `Form`, `CropYear`, `AlphaAcidPercent`, `ColorEbc`, `ExtractPercent`, `ExtractBasis`, `MoisturePercent`, `ConcentrationPercent`, `ConcentrationBasis`, `DensityGPerMl`, `GrainState`), resolves as: explicit patch (including explicit `null` where allowed), else on replacement `replacementPackage.<Prop>` **including `null`**, else on ordinary same-package edit `currentRev.<Prop>`.
   - Common event fields (`OccurredAt`, `Notes`) remain preserved from `currentRev` unless explicitly patched.
   - Preserves paired `ExtractBasis` / `ConcentrationBasis` checks (now validated against replacement values without inheriting old package A's basis), original immutable revision of A, void revision of A, both `StockEffect` ledger allocations, `CanonicalAtUseId`, `UnknownHopAlphaAcid` warnings, real `ActualResult` recalculation (no invented IBU), and exact replay output.

3. **Tool card & fixtures:**
   - Updated `docs/agent-tools/sessions/usage-and-analysis.md` for `brew_session_record_usage` and `brew_session_correct_usage` observable semantics and errors.
   - Seeded actual `CanonicalIngredientRow` records in `BrewSessionUsageAutoRecalculationTests` and `BrewSessionUsageWriteReplayTests` fixtures.
   - Added edge-case assertions in `BrewSessionUsageIngredientIdentityTests.cs` covering: salt line + malt ID mismatch, canonical-less line + malt ID denial, canonical-less line + omitted canonical success, owner `AssumedAvailable` policy independent of other owner's `Tracked` policy, unknown global canonical ID (even with owner policy), foreign plan line, omitted canonical honoring owner `Tracked` veto and persisting resolved canonical on success + exact replay, paired basis checks on replacement without inheriting A's basis, full null-property replacement from A(12%) to B(unknown) with `UnknownHopAlphaAcid` / null IBU / replay, immutable rev A1 + void rev + both ledger effects, explicit 14% AA patch, known package B swap without patch, explicit `null` AA patch over known package, and ordinary partial edit retaining A's fields.

## RED Evidence (before implementation)

- Log: `.artifacts/usage-497/red/red-tests.log`
- TRX: `.artifacts/usage-497/red/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_17_13_56_net10.0.trx`
- Counters: `total=2 executed=2 passed=0 failed=2 skipped=0` (duration `5 s`)
- Expected behavioral failures:
  1. `AssumedAvailable_binds_permission_to_actual_canonical_identity_honors_owner_policy_and_rejects_unknown_or_mismatched_ids`: `Assert.False() Failure: Expected: False, Actual: True` at `BrewSessionUsageIngredientIdentityTests.cs:117` (salt line permission transferred to malt ID).
  2. `Package_replacement_uses_replacement_properties_including_nulls_without_inheriting_old_package_while_ordinary_edit_retains_A`: `Assert.Null() Failure: Expected: null, Actual: 12` at `BrewSessionUsageIngredientIdentityTests.cs:384` (replacement inherited old package A's `AlphaAcidPercent = 12`).

## Final Verification Gates

- Logical processors: `16`
- Concurrency: build `-m`; test `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`

| Gate | Command | Exit | Elapsed | Log / Result |
| --- | --- | --- | --- | --- |
| Tool restore | `dotnet tool restore` | 0 | 0.42s | `.artifacts/usage-497/gates/01-tool-restore.log` |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 31.84s | `.artifacts/usage-497/gates/02-format-style.log` |
| CSharpier | `dotnet csharpier format .` | 0 | 1.45s | `.artifacts/usage-497/gates/03-csharpier.log` |
| Code style | `./scripts/check-code-style.ps1` | 0 | 38.65s | `.artifacts/usage-497/gates/04-check-style.log` |
| Diff check | `git diff --check` | 0 | 0.08s | `.artifacts/usage-497/gates/05-diff-check.log` |
| Build | `dotnet build server/BrewBotApp.slnx -c Release -m` | 0 | 32.93s | `.artifacts/usage-497/gates/06-build.log` (0 warnings, 0 errors) |
| Infra tests | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/usage-497/gates/trx-20261223-144354 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 0 | 168.85s | `.artifacts/usage-497/gates/07-infra-tests.log` |

Test summary line:
`BrewBotApp.Infrastructure.Tests (Release, --no-build): PASS passed=2990 failed=0 skipped=0 total=2990 executed=2990 elapsed=168.85s exit=0`

Current-run TRX:
`D:\Projects\brewbotappfromscratch\.artifacts\usage-497\gates\trx-20261223-144354\Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_17_44_32_net10.0.trx`
- Both new tests verified `Passed` in current-run TRX:
  - `AssumedAvailable_binds_permission_to_actual_canonical_identity_honors_owner_policy_and_rejects_unknown_or_mismatched_ids` (`00:00:00.4701843`)
  - `Package_replacement_uses_replacement_properties_including_nulls_without_inheriting_old_package_while_ordinary_edit_retains_A` (`00:00:01.0541519`)

## Scope Exclusions & Limitations

- Per `docs/decisions/2026-10-11-targeted-integration-tests.md` and the plan: no GET path or database schema changed, so no GET or mutating PostgreSQL integration suites were run.
- Repository unit tests execute against the in-memory `IUnitOfWork` fake used by the existing `BrewSessionUsageAutoRecalculationTests` and `BrewSessionUsageWriteReplayTests` suites; real PostgreSQL FK/constraint behavior is deferred until a schema-change or explicitly authorized mutating DB run.

## Cleanup & Retained Evidence

- No stray files created outside the allowlist and `.artifacts/usage-497/`.
- Retained under ignored `.artifacts/usage-497/` for Codex independent acceptance:
  - `red/` (RED log and TRX)
  - `gates/` (tool/format/style/diff/build/test logs and final TRX)
- No cleanup failures.

## Stop Confirmation

All task commands, builds, test runs, and file writes for `P2-USAGE-INGREDIENT-IDENTITY` have stopped. No Git commit, merge, or push was performed.
