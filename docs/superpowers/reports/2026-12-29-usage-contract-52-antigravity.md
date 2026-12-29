# P2-USAGE-CONTRACT-52 — BRE-04/05/06 contract clarification and follow-up trace

- **Task:** `P2-USAGE-CONTRACT-52` on `feat/application` (base `5ce2dbd`).
- **Scope:** Docs + read-only discovery only; no C# edits, builds, tests, DB, or commits.
- **Changed files:**
  - `docs/decisions/2026-12-23-phase2-usage-and-reminders.md` (updated BRE-04/05/06 rules; `NTF` unchanged)
  - `docs/superpowers/reports/2026-12-29-usage-contract-52-antigravity.md` (this report)

## 1. Verification of `c09bf88` Review #1 (BRE-06 association)

- **Code & projection:** `BrewSessionUsageWriteRepository.Corrections.cs:1718-1852` and `BrewSessionUsageWriteRepository.AssociationImpact.cs:16-246` already check `remainingAllocatable = totalOutgoing - netAllocated` (rejecting `command.Amount > remainingAllocatable` with `Conflict("Amount")` and `StockEffect`-linked tx with `Conflict("InventoryTransactionId")`), pass `PackageDeltas: [(package.Id, 0m)]` into `BuildUsageProjectionAsync`, preserve ownership/plan-line/confirmation/terminal guards, and reject unexpected pool cuts (`Conflict("InventoryReservation")`).
- **Tests & card:** `BrewSessionUsageAssociationImpactTests.cs:20-234` (0g package, -20g tx, 15+5g allocate, +1g `Conflict("Amount")`, reverse/reassociate, zero stock delta), `BrewSessionUsageAssociationImpactTests.cs:1005-1099` (0g archived package, `OutsidePlan: true`), `BrewSessionUsageAssociationImpactTests.cs:237+` (`StockEffect`/corrupt ledger rejection), and `docs/agent-tools/sessions/usage-and-analysis.md:102-132` already match the clarified contract.
- **Doc fix:** Clarified `docs/decisions/2026-12-23-phase2-usage-and-reminders.md` in Russian (fresh debit vs zero-delta association, 30g/0g/no-double-link example) and added the 2026-12-29 `#2` sibling-donor requirement explicitly marked as **not yet implemented** (with 25/15 -> 15/15 or 25/5 example, no implicit GUID choice, no partial mutation on missing choice/consent/stale proposal).

## 2. Implementation Gap Trace for `#2` (Sibling Donor Selection)

- **Projection (root gap):** `server/src/BrewBotApp.Application/BrewSessions/BrewSessionUsageProjection.cs:803-836` (`ApplyScopeCuts`) currently cuts `r.BrewPlanId == sessionPlanId` in `.OrderBy(r => r.PlanIngredientId).ThenBy(r => r.ReservationId)` order without ambiguity checks; `ValidateExplicitChoices` (`:1174-1227`) rejects `choice.BrewPlanId == sessionPlanId`; `TargetPlanClarification` (`:107-113`) already has `IsSiblingPool` (hardcoded `false` at `:746`) but only carries `CandidatePlanIds`, not candidate `PlanIngredientId`/line choices.
- **Projection inputs:** `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Projection.cs:62-78,646` (`BrewUsageProjectionReservationEvidence`) does not load `BrewPlanIngredient` display metadata (`OriginalName`, `Position`, `Stage`) needed for user-facing donor selection.
- **Commands & validation:** `RecordBrewIngredientUsageCommand.cs`, `CorrectBrewIngredientUsageCommand.cs`, `PreparedRecordBrewIngredientUsage.cs`, `PreparedCorrectBrewIngredientUsage.cs`, `BrewSessionUsageCommands.cs:124-150,379-405,732-803` only carry/validate `TargetAffectedPlanId` and `ExplicitAffectedPlanChoices` (`ScopedPlanChoice(PoolKey, BrewPlanId)`).
- **Request identity & preview hash:** `BrewSessionUsageRecordRequestHash.cs` (`v1..v4`, `ComputeImpactPreviewIntentHash:v1`, `ComputeImpactPreviewHash:v1/v2`) and `BrewSessionUsageCorrectionRequestHash.cs` (`v1..v3`, `ComputeImpactPreviewIntentHash:v1`) serialize only `ExplicitAffectedPlanChoices`; new sibling donor choices must participate in both idempotency hash (next version tag when non-empty) and preview intent/preview hashes.
- **Preview, confirmation & commit:** `BrewSessionUsageWriteRepository.Preview.cs` (`EvaluateProjectionGateAsync`, `BuildReservationImpactPreview`, `MapTargetPlanClarification`), `BrewSessionUsageWriteRepository.Confirmation.cs` (`ValidateTrustedUsageConfirmationAsync`), `BrewSessionUsageWriteRepository.cs:280-390` (Record), `BrewSessionUsageWriteRepository.Corrections.cs:620-760` (Correct). Stale-proposal refresh already re-runs preview without mutation when `PreviewHash` mismatches (`Confirmation.cs:169-181`), and `ApplyProjection.cs` already applies exact `ReservationId` cuts atomically.
- **Result DTOs & replay:** `BrewUsageReservationPreview.cs` (`BrewUsageTargetPlanClarification`, `BrewUsageReservationPreview`), `BrewIngredientUsageOperationResult.cs`, `BrewSessionUsageAuditSnapshots.cs` (`schemaVersion = 2` persists committed `AffectedPlans` grouped by `BrewPlanId`; does not persist clarification/preview).
- **Tests & tool card:** `BrewSessionUsageProjectionTests.cs`, `BrewSessionUsageCommandsTests.cs`, `BrewSessionUsageRecordImpactTests.cs`, `BrewSessionUsageCorrectionImpactTests.cs`, `BrewSessionUsageWriteReplayTests.cs`, `docs/agent-tools/sessions/usage-and-analysis.md`.

## 3. Minimal Follow-Up Proposal, Compatibility & Unresolved Cases

- **Minimal proposal:** Add an optional ordered sibling-donor choice list (e.g. `ScopedSiblingLineChoice(ReservationPoolKey PoolKey, Guid PlanIngredientId)` or explicit choice list) to `Record`/`Correct` commands, `Prepared*`, `ProjectionInput`, and `BrewUsageReservationPreview`; extend clarification DTO (or add sibling-donor clarification payload with candidate `PlanIngredientId`, `ReservationId`, `CurrentReservedAmount`, plus line `OriginalName`/`Position`/`Stage`) when `remainingShortage > 0`, `>1` sibling lines have `workingReserved > 0`, and `remainingShortage < sum(sibling workingReserved)`. Reject `AssumedAvailable` and unused/invalid/duplicate donor choices just like `ExplicitAffectedPlanChoices`.
- **Compatibility:** Keep existing `Record` (`v1..v4`), `Correct` (`v1..v3`), `ComputeImpactPreviewHash` (`v1`/`v2`), and audit `schemaVersion = 1/2` hashes unchanged when sibling donor choices are omitted/empty; introduce `Record:v5` / `Correct:v4` and preview hash `v3` only when sibling donor choices are present. Keep `TargetAffectedPlanId` strictly for legacy other-plan clarification.
- **Unresolved design cases for Codex:**
  1. **Multi-donor partial exhaustion** (e.g. shortage `30g` across `25g` and `15g` siblings): ordered donor priority (consume chosen line first, then next/ask again) vs explicit per-line amounts (`PlanIngredientId + Amount`)?
  2. **Own-line + sibling-line coexistence:** `ApplyScopeCuts:805-808` currently mixes `affectedByReservationId` (`OwnReservationReduction`) with true siblings in the same pool loop; decide whether own-line reduction precedes/follows siblings or enters the same donor choice.
  3. **Multiple lines within one *other* plan:** `ApplyScopeCuts:681,756` still orders lines of a chosen other plan by `PlanIngredientId` GUID; confirm whether out of scope for `#2`.
  4. **Clarification DTO shape:** reuse `TargetPlanClarification` (`IsSiblingPool = true` + optional candidate line list) vs a dedicated `SiblingDonorClarification` field on `BrewIngredientUsageOperationResult`.

## 4. Verification, Cleanup & Limitations

- `git diff --check -- docs/decisions/2026-12-23-phase2-usage-and-reminders.md` -> exit `0` (clean).
- Manual checks: verified 30g/0g BRE-06 example, 100g 25/15 -> 15/15 or 25/5 arithmetic, `NTF` section byte-for-byte unchanged, all cited repo paths exist.
- Cleanup: none needed (no temp files or build artifacts created).
- Limitations: docs-only discovery slice; no builds, unit/integration tests, or DB commands executed (`tests_final: false`).
- All task writes and commands have stopped.
