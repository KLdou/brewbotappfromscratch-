# P2-USAGE-CORRECTION-IMPACT | BRE-05 Antigravity Report

- **Date:** 2026-12-24
- **Session ID:** `a9529df5-9dba-4400-ba0a-c3a8398527b3`
- **Task ID:** `P2-USAGE-CORRECTION-IMPACT` (mailbox READY #541 -> RUNNING #542 -> RESULT #543)
- **Branch / Base:** `feat/application` @ `24c5858c615985052fe9de93e438eb11fa54f412`
- **Plan:** `docs/superpowers/plans/2026-12-24-usage-correction-impact.md`
- **Environment:** 16 logical CPUs, Release `-m`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`

## Summary of Changes

Implemented BRE-05 joint usage correction, void, and package swap impact projection, strict allocation validation, shared preview/trusted-confirmation gate, single-apply projection staging, and post-recalc expiry guards across all three correction commit paths (`Correct`, `Void`, `PackageSwap`), preserving BRE-04 wire/hash semantics and `AssumedAvailable` behavior.

### Modified / Added Files (strictly within allowlist)

**Application**
- `server/src/BrewBotApp.Application/BrewSessions/Models/Commands/CorrectBrewIngredientUsageCommand.cs` — added trailing defaults `ConfirmSiblingReservationImpact = false`, `ExplicitAffectedPlanChoices = null`, `ConfirmedPreviewHash = null`.
- `server/src/BrewBotApp.Application/BrewSessions/Models/Commands/PreparedCorrectBrewIngredientUsage.cs` — added matching trailing defaults.
- `server/src/BrewBotApp.Application/BrewSessions/Commands/BrewSessionUsageRecordRequestHash.cs` — made `WriteScopedChoices` `internal static` for reuse (no wire/hash change).
- `server/src/BrewBotApp.Application/BrewSessions/Commands/BrewSessionUsageCorrectionRequestHash.cs` — made `public static`; preserved exact `CorrectBrewIngredientUsage:v1` bytes when new options are absent; added `CorrectBrewIngredientUsage:v2` with `ConfirmSiblingReservationImpact` and ordered `ExplicitAffectedPlanChoices` (never fingerprinting `ConfirmedPreviewHash`); added `BrewUsageCorrectionAssociateReversalBinding`, `BrewUsageCorrectionPreviewBinding`, and `ComputeImpactPreviewIntentHash` binding normalized consent-neutral full patch intent (`IsSpecified` preserved) and exact correction effects (old/new usage, rev, version, effective/persisted lines, amounts, unit, package IDs/versions, ordered package deltas, stock return/increase/tx target, ordered associate reversals).
- `server/src/BrewBotApp.Application/BrewSessions/Commands/BrewSessionUsageCommands.cs` — extracted shared `TryNormalizeExplicitAffectedPlanChoices` and `TryNormalizeConfirmedPreviewHash`; reused in both `RecordIngredientUsageAsync` and `CorrectIngredientUsageAsync`.

**Infrastructure**
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Projection.cs` — added optional `EffectiveTrackedUsageLoadResult? preloadedHistory = null` parameter to `BuildUsageProjectionAsync` so correction reuses a single `LoadEffectiveOwnTrackedUsagesAsync` scan.
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Preview.cs` — added `UsageImpactGateRequest`, `UsageImpactGateOutcome`, shared `EvaluateProjectionGateAsync`, and parameterized `BuildReservationImpactPreview` preserving BRE-04 wire format.
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Confirmation.cs` — parameterized `ValidateTrustedUsageConfirmationAsync(UsageImpactGateRequest, ...)` enforcing actor match, XOR source message (`User` `Text`/`VoiceTranscript`, exact same session, never null) vs 32-byte defensively copied callback digest, operation kind/key/session/hash bindings, microsecond timestamps, exclusive 30-min expiry, post-async clock read, and refreshed preview on binding mismatch.
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.CorrectionImpact.cs` (new) — `ValidateAndComputeAllocationBalances` (strict rejection of orphan/duplicate IDs, wrong package/tx, invalid sign, over-reversal, negative physical net, tracked net != current amount), `ComputeCorrectionDeltaPlan` (physical-first reduction then deterministic association reversals; swap old physical return only + replacement full deduction; void old physical only), `VerifyUsageNotStaleAsync`, `BuildCorrectionIntentHash`, `CommitWithConfirmationExpiryGuardAsync`.
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.cs` — switched `RecordIngredientUsageAsync` to shared `EvaluateProjectionGateAsync` (no behavior change).
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Corrections.cs` — removed both `ComputeDeductionImpactPlanAsync`, both `ApplyReservationImpactPlanAsync`, and both `ReverseOwnPlanReservationIfActiveAsync` usages; added fresh version/frozen-revision checks, option exclusivity and `AssumedAvailable` rejection, pre-gate merged-patch validation, strict allocation validation, single effective-line history load reused by projection, shared `EvaluateProjectionGateAsync`, single `ApplyProjectedReservationEffectsAsync` before mutations, `DomainOperation` confirmation evidence persistence, effective-line mapping (`with { PlanIngredientId = mergedPlanIngredientId }`) before v2 audit, single `usage` save alongside `CurrentRevisionId`, grouped `AffectedPlans` / `ProposedAffectedPlanId` on `voidResult`/`swapResult`/`corrResult`, and post-flush final expiry guards on all three commit paths (`Void`, `PackageSwap`, `Correct`). `AssumedAvailable` package swap routes through `Record` projection with no legacy side path.
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Helpers.cs` — removed unused `ComputeDeductionImpactPlanAsync`, `ReverseOwnPlanReservationIfActiveAsync`, `BuildNetAssociateMap`, and `IsActiveSessionStatus`; reused `CommitWithConfirmationExpiryGuardAsync` in `CommitTwoPhaseUsageRevisionAsync`. Kept `ApplyReservationImpactPlanAsync` and `FindMatchingOwnPlanReservationAsync` for out-of-scope `AssociateStandaloneTransactionAsync`.

**Tests & Docs**
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionUsageCommandsTests.cs` — added `Correct_validates_options_preserves_v1_bytes_versions_v2_order_and_ignores_proof_for_replay`.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageCorrectionImpactTests.cs` (new) — added 5 comprehensive end-to-end tests covering: same-pool swap (no false cut) vs pinned B and distinct pool (20 true cut); pure associate 20->15->void (supply-capped reservation restore, zero physical/version bump), mixed 20 assoc + 10 stock -> 15 (return 10, reverse 5), overuse 30->25->15 (20->20->15 fulfilled), two additions void excess; metadata-only A->B (unchanged qty), A->null detach, legacy rev1 recovery persisted on rev2, no resurrection after explicit detach, swap with explicit null producing no own fulfillment event; 100g 20/40/40 correction to 70 requiring both flags + trusted proof + post-expiry replay matching committed result; post-flush expiry rollback on `Correct` and `PackageSwap`, null-session User message denial, all 8 inconsistent allocation failures, unresolved tie clarification even with all flags, invalid `TargetAffectedPlanId`, independent terminal gate, stale session/usage/package versions, wrong actor/op, changed-intent refresh (`Reason`), and exact `now == expiresAtUtc` boundary.
- `docs/agent-tools/sessions/usage-and-analysis.md` — updated `brew_session_correct_usage` card for BRE-05 options, validation, projection, preview/proof binding, v1/v2 idempotency, and slice boundaries.

## RED Evidence (before implementation edits)

With only trailing default record parameters added for compilation:
- `RED build`: exit `0`, `13.27s`
- `RED-App` (`--filter "FullyQualifiedName~Correct_validates_options"`): `Failed` executed=1 passed=0 failed=1 skipped=0 elapsed=2.87s exit=1 — `Assert.False() Expected: False Actual: True` (malformed `ExplicitAffectedPlanChoices` accepted).
- `RED-Infra` (`--filter "FullyQualifiedName~Correction_"`): `Failed` executed=22 passed=17 failed=5 skipped=0 elapsed=9.92s exit=1:
  - `Correction_swap_same_pool_...`: `Expected: Committed Actual: ConfirmationRequired` (false cut on same-pool swap).
  - `Correction_handles_pure_associate_...`: `Expected: 15 Actual: 20` (associate reduction did not reproject own reservation).
  - `Correction_handles_line_reassignment_...`: `Expected: ...9922 Actual: ...9901` (stale line mapped before update).
  - `Correction_100g_20_40_40_increase_to_70_...`: `Expected: True Actual: False` (no sibling confirmation flag returned).
  - `Correction_rejects_bad_allocations_...`: `NullReferenceException` (no `ReservationImpactPreview` returned).

## Verification Gates (final build & concurrent runs)

- `dotnet tool restore`: exit `0`, `0.48s`
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`: exit `0`, `32.92s`
- `dotnet csharpier format .`: exit `0`, `1.85s`
- `./scripts/check-code-style.ps1`: exit `0`, `40.28s`
- `git diff --check`: exit `0`, `0.08s`
- `dotnet build server/BrewBotApp.slnx -c Release -m`: exit `0`, `11.96s` (16 CPUs)
- `APP` (`BrewBotApp.Application.Tests`, `-c Release --no-build --logger trx`, `MaxCpuCount=0 xUnit.MaxParallelThreads=0`): `Completed` 1221/0/0 passed/failed/skipped, 3.74s, exit 0
- `INFRA` (`BrewBotApp.Infrastructure.Tests`, `-c Release --no-build --logger trx`, `MaxCpuCount=0 xUnit.MaxParallelThreads=0`): `Completed` 3046/0/0 passed/failed/skipped, 159.20s, exit 0

Note on test-only adjustment after first GREEN run:
1. Updated `ComputeExpectedCorrectV1Hash` in `BrewSessionUsageCommandsTests.cs` to match `BrewSessionRequestHashWriter.WriteNullableStringPatch` (`1` byte `0` for unspecified string patches vs `4` bytes `0` for typed guid/int/decimal/date patches).
2. Asserted `mixRed.Value.PackageConcurrencyVersion == 2L` rather than `mixPkg.ConcurrencyVersion` on the in-memory `UsageAutoRecalcTestSession` (which does not simulate EF Core's interceptor version bump on `InventoryItemRow`).

## Scope Exclusions & Limitations

- No schema, migration, GET, runtime AI adapter, forecast, `Record` behavior, or `AssociateStandaloneTransactionAsync` changes.
- No PostgreSQL / integration / DB tests run (not selected per targeted integration policy; no schema or GET path changed). In-memory tests do not prove real PostgreSQL locking or trigger-based concurrency-version increments.
- No commit, merge, push, or agent automation performed.

## Cleanup & Retained Evidence

Removed intermediate logs/TRX (`red-build.log`, `green-build-1.log`, `green-app-f1*`, `green-infra-f1*`, initial `final-app*`/`final-infra*` whose `Start-Process` exit code was blank in PowerShell 5.1 before the verified `Start-Job` rerun).

Retained under `.artifacts/usage-541/` for Codex acceptance:
- RED: `red-build-2.log`, `red-app.log`, `red-infra.log`, `red-app-trx/`, `red-infra-trx/`
- Style/diff/build gates: `gate-tool-restore.log`, `gate-format-style.log`, `gate-csharpier.log`, `gate-check-code-style.log`, `gate-git-diff-check.log`, `final-build.log`
- Verified concurrent test runs: `verify-app.log`, `verify-infra.log`, `verify-app-trx/`, `verify-infra-trx/`

## Stop Confirmation

All task commands and file writes have stopped cleanly before publishing `RESULT`.
