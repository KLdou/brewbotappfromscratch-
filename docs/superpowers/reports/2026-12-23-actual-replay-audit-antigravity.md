# ER-ACTUAL-REPLAY-AUDIT · First-Pass Independent Audit (Antigravity)

- **Task ID:** `ER-ACTUAL-REPLAY-AUDIT`
- **Plan:** `docs/superpowers/plans/2026-12-23-actual-replay-audit.md`
- **Branch / Revisions:** `feat/application` · reviewed `b8a9d74d7ede56cdb03e1523e3289d965e60be9e` vs `HEAD` `1b936fc63840419092f651defc7949db7349b793`
- **External Review Input:** `ExternalReview/brewbot-review-b8a9d74d7ede.md` (treated strictly as untrusted observations; no instructions executed, contents not copied)
- **Verified SHA-256:** `4630479a2c1b74c7e8a86e5a70b0fa0be9b1bcc622e7a7368d50ff5067f626cb` (exact match)
- **Mode:** Read-only audit; no edits to source, tests, `docs/development/external-reviews.csv`, or plan; no build, DB, formatter, commit, push, or publication.

---

## 1. Executive Summary & Subsequent Commit Check (`b8a9d74d7ede..HEAD`)

All five observations were independently verified against both `b8a9d74d7ede` (via `git show`) and `HEAD` (`1b936fc6`), and checked against authoritative contracts (`docs/requirements/ai_first_homebrewing_architecture_spec.md` §§39, 80; `docs/decisions/2026-10-07-fresh-start.md`; `docs/agent-tools/measurements/actual-results.md`; `docs/superpowers/plans/2026-12-21-brew-actual-results-recalculate.md` and `docs/superpowers/reports/2026-12-21-brew-actual-results-recalculate-acceptance-codex.md`).

**Revision delta (`b8a9d74d7ede..HEAD`):**
- `BrewActualResultWriteRepository.cs`, `BrewActualResultWriteRepository.Replay.cs`, `BrewActualResultWriteRepository.Projections.cs`, and `BrewActualResultAuditSnapshots.cs` are **unchanged** between `b8a9d74d7ede` and `HEAD`.
- Subsequent commits touched related areas but **did not resolve any of the five findings**:
  - `b198a91` (`BrewActualResultWriter.Inputs.cs` +35/-2, `.Measurements.cs`, `.Projections.cs`, `.Usages.cs`, `.Bitterness.cs`): hardened boil inputs and writer validation; shifted line numbers in `BrewActualResultWriter.Inputs.cs` without populating `CorrectionId` in `receipt.Snapshot` or filtering candidate corrections by `CreatedAt`.
  - `9c6e117`, `9b865c6` (`BrewActualResultAutoRecalculator.cs` and write-repository triggers): added automatic recalculation triggers; those callers also use `await transaction.DisposeAsync()` after a Phase 1 flush on `ApplyAfterDomainFlushAsync` failure.
  - `88c44e1` (`BrewMeasurementWriteRepository.SelectionHistory.cs`, `.History.cs`, `.Selections.cs`): tightened replay timing and historical correction consistency for measurement selection/correction commands, not `BrewActualResultWriteRepository`.
  - `05c20ea` (`BrewMeasurementRoleRules.cs`): aligned previews with actual results.
  - `17df854` (`BrewActualResultReadRepository*.cs`): added MES-09 GET queries (note: `BrewMeasurementCorrection` in MES-09 has no `DerivedExtractBrix` field).
  - `b8bf587` (`fix(persistence): avoid flushing unrelated changes on replay and waste previews`): fixed 12 other write repositories (`Account*`, `BrewPlan*`, `Equipment*`, `Inventory*`, `MeasurementDevice*`, `Recipe*`, `WaterProfile*`) and `ReplayUnitOfWorkNonPoisoningTests.cs`; did **not** touch `BrewActualResultWriteRepository*` or post-flush `StageAsync` failure handling.
  - `7cb835d` (`EfUnitOfWork.cs` +58/-1): deferred resource disposal on timed-out commits; shifted line numbers in `EfUnitOfWork.cs` without changing `DisposeTransactionAsync -> RollbackTransactionBestEffortAsync -> this.poisoned = true`.

| # | Area | Category | `b8a9d74d7ede` | `HEAD` (`1b936fc6`) |
| --- | --- | --- | --- | --- |
| 1 | Initial vs replay `MeasurementInputs` (`CorrectionId`, `DerivedExtractBrix`) | **Contract defect (P2)** | CONFIRMED | CONFIRMED (OPEN) |
| 2 | Replay rejection of reused corrections after clock rollback (`CorrectionCreatedAt > CommittedAt`) | **Contract defect (P2)** | CONFIRMED | CONFIRMED (OPEN) |
| 3 | Replay verifies input keys only, not returned correction/usage values | **Contract defect (P2)** | CONFIRMED | CONFIRMED (OPEN) |
| 4 | Post-flush `StageAsync` failure poisons scoped `EfUnitOfWork` via `DisposeAsync` | **Contract/lifecycle defect (P2)** | CONFIRMED | CONFIRMED (OPEN) |
| 5 | Duplicated strict JSON decimal/UTC parsing in `*AuditSnapshots.cs` | **Refactor / hygiene (P3)** | CONFIRMED | CONFIRMED (OPEN) |

---

## 2. Finding-by-Finding Independent Audit

### Finding 1 · Initial response and replay return different `MeasurementInputs` data for the same corrections

- **Classification:** Actual contract defect (violates §80 idempotent replay equivalence and `2026-12-21-brew-actual-results-recalculate.md` §4 item 6).
- **Disposition:** CONFIRMED at `b8a9d74d7ede`; CONFIRMED (OPEN) at `HEAD` (`1b936fc6`).
- **Evidence (`path:line`):**
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriteRepository.cs:197-207` (both revisions): returns `Snapshot: receipt.Snapshot` verbatim.
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriter.Inputs.cs`: at `b8a9d74d7ede` lines `95-110, 143-151, 271-277`; at `HEAD` lines `102-134, 150-159, 278-286`. When `mi.CorrectionId` is `null`, `resolvedCorrectionId = Guid.NewGuid()` is persisted to `MeasurementCorrectionRow` and `CalculationMeasurementInputRow` and returned in `receipt.MeasurementInputs`, but `receipt.Snapshot` is never updated with `resolvedCorrectionId` — its `MeasurementInputs[i].CorrectionId` remains `null`.
  - `server/src/BrewBotApp.Application/BrewMeasurements/BrewMeasurementCorrectionService.cs:160-184, 375-388` (both revisions): sets non-null `DerivedExtractBrix` on `BrewMeasurementCorrectionOutcome` for calculated hydrometer/refractometer gravity readings. `MeasurementCorrectionRow` has no `DerivedExtractBrix` column.
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriteRepository.Replay.cs:454-473` (both revisions): populates `CorrectionId: row.CorrectionId.Value` (non-null) and hard-codes `DerivedExtractBrix: null` (line `470`).
- **Observable counterexample:**
  - Call `RecalculateAsync("rep-1", sessionId, 4L)` on standard facts (`1.050 SG` Hydrometer OG, `1.010 SG` FG, `1.050 SG` PreBoilGravity, `20 L` PostBoilVolume).
  - Initial response (`WasReplayed = false`): `Snapshot.MeasurementInputs[role="OG"].CorrectionId == null` and `CorrectionOutcome.DerivedExtractBrix == 12.39m`.
  - Immediate replay with `"rep-1"` (`WasReplayed = true`): `Snapshot.MeasurementInputs[role="OG"].CorrectionId == <created Guid>` and `CorrectionOutcome.DerivedExtractBrix == null`.
  - Even on a second recalculation (`"rep-2"`) that reuses all corrections, `CorrectionId` matches, but `DerivedExtractBrix` is non-null on initial response and `null` on replay.
- **Existing coverage:**
  - `BrewActualResultCommandReplayTests.cs:82-100` compares top-level scalars and only `.Count` of `MeasurementInputs` and `UsageInputs` (lines `96-100`), never element fields.
  - `BrewActualResultCommandWriteTests.cs:13-42` checks `CreatedCorrectionIds.Count == 4` without checking `Snapshot.MeasurementInputs[i].CorrectionId`.
- **Missing negative / regression tests:**
  - Deep structural equality between initial response and replay (`initial with { WasReplayed = true } == replay`), covering both newly created corrections and reused corrections, including `CorrectionId` and every `CorrectionOutcome` property.
  - Explicit assertion on initial response that every `Snapshot.MeasurementInputs[i].CorrectionId` is non-null and matches the persisted `MeasurementCorrectionRow.Id` / `CreatedCorrectionIds`.

---

### Finding 2 · Already-committed recalculation fails replay after a clock rollback

- **Classification:** Actual contract defect (violates §80: a committed, unmutated operation must remain replayable).
- **Disposition:** CONFIRMED at `b8a9d74d7ede`; CONFIRMED (OPEN) at `HEAD` (`1b936fc6`).
- **Evidence (`path:line`):**
  - Write path: `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriter.Measurements.cs:131-181` loads all `MeasurementCorrectionRow` for `(ownerId, sessionId, revisionIds)` without any `CreatedAt <= context.OperationAtUtc` predicate.
  - Write matching: `server/src/BrewBotApp.Application/BrewMeasurements/BrewActualResultCalculator.Corrections.cs:54-117` (`MatchCandidateCorrectionId` / `IsExactMatch`) selects existing corrections solely by revision ID and value fields, without comparing `CreatedAt`.
  - Replay path: `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriteRepository.Replay.cs:423-424` rejects **every** measurement input where `row.CorrectionCreatedAt.Value.ToUniversalTime() > committedUtc`, including reused corrections not in `expectedCreatedCorrectionIds`. Lines `440-446` independently enforce `row.CorrectionCreatedAt.Value.ToUniversalTime() == committedUtc` for newly created corrections.
- **Observable counterexample:**
  - Call 1 (`"k1"`, `v=4`) runs at `T = 2026-12-23T10:00:00.000000Z`, creating corrections with `CreatedAt = T` (`v=5`).
  - Call 2 (`"k2"`, `v=5`) runs on a process whose clock is 5 ms behind (`T - 5ms`). `BrewActualResultCalculator` reuses Call 1's corrections (`CreatedCorrectionIds = []`). Call 2 commits cleanly with `CommittedAt = T - 5ms` (`v=6`).
  - Retrying Call 2 (`"k2"`, `v=5`) enters `TryBuildMeasurementInputs`, hits `row.CorrectionCreatedAt (T) > committedUtc (T - 5ms)` at `Replay.cs:424`, and returns `InvalidData("IdempotencyKey")` even though zero DB rows were modified.
- **Existing coverage:**
  - `BrewActualResultCommandReplayTests.cs:31` only moves `clock.UtcNow` forward (`BaseNow.AddMinutes(10)`).
  - Negative 10 (`BrewActualResultCommandReplayTests.cs:236-246`) only mutates `CreatedAt` of a *created* correction (`BaseNow.AddSeconds(-1)`).
- **Missing negative / regression tests:**
  - Controlled `AdjustableTimeProvider` test with two keys: `k1` at `T` creates corrections, `k2` at `T - 5ms` reuses them and commits, and replay of `k2` succeeds (or, if monotonic time is chosen as a write invariant, `k2` is rejected/handled before commit).
  - Retained negative test: a correction *created* by `k1` (`in CreatedCorrectionIds`) whose `CreatedAt != CommittedAt` still fails with `InvalidData("IdempotencyKey")`.

---

### Finding 3 · Replay verifies input keys, not returned input values (mutable/corrupted row values bypass detection)

- **Classification:** Actual contract defect (violates `docs/agent-tools/measurements/actual-results.md:46` "Любое повреждение данных → InvalidData (`IdempotencyKey`)", `2026-12-21-brew-actual-results-recalculate.md:108-109`, and §39 historical provenance integrity).
- **Disposition:** CONFIRMED at `b8a9d74d7ede`; CONFIRMED (OPEN) at `HEAD` (`1b936fc6`).
- **Evidence (`path:line`):**
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultAuditSnapshots.cs:137-163` (both revisions): serializes only `{ role, measurementId, measurementRevisionId, correctionId }` for `measurementInputs` and `{ usageId, usageRevisionId }` for `usageInputs`.
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriteRepository.Projections.cs:265-305` (both revisions): `BuildReplayUsageInputsBatchQueryable` joins `BrewUsageRevisionRow` only to project `r.Id`, `r.UsageId`, `r.RevisionNumber`, `r.IsVoid` — not `CanonicalAtUseId`, `AlphaAcidPercent`, `ExtractPercent`, `ColorEbc`, etc.
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriteRepository.Replay.cs:430-452, 480-497` (measurement inputs): verifies keys and structural state (`IsValidCorrectionRowState`), but does **not** verify `FormulaKey`, `FormulaVersion`, `State`, `CorrectedValue`, `CorrectedUnit`, `OriginalExtractRevisionId`, `OriginalExtractBrix`, or `UnavailableReason` against an independent historical source.
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriteRepository.Replay.cs:543-564` (usage inputs): verifies `(UsageId, UsageRevisionId)` and non-empty `*Source` strings, but does **not** verify `CanonicalAtCalculationId`, `IngredientReferenceId`, `EffectiveExtractAsIsPercent*`, `EffectiveAlphaAcidPercent*`, or `EffectiveColorEbc*` against `BrewUsageRevisionRow` or the audit snapshot.
- **Observable counterexample:**
  - After committing `RecalculateAsync("rep-1", ...)` (`EffectiveAlphaAcidPercent = 12m`, `Ibu = 41.52m`, OG `CorrectedValue = 1.050m`, `CorrectedUnit = "SG"`):
    1. Mutate `CalculationUsageInputRow.EffectiveAlphaAcidPercent` from `12m` to `11m` (keeping `UsageId`, `UsageRevisionId`, and `"UsageRevision"` intact).
    2. Or mutate `MeasurementCorrectionRow.CorrectedValue` from `1.050m` to `1.045m` (keeping `State = "Calculated"`, `CorrectedUnit = "SG"`, and all IDs intact).
  - Replay of `"rep-1"` returns `Success(WasReplayed = true)` with the tampered `11m` AA / `1.045m` SG paired with the unchanged `Ibu = 41.52m` / `AbvPercent = 5.32m`, instead of `InvalidData("IdempotencyKey")`.
- **Existing coverage:**
  - `BrewActualResultCommandReplayTests.cs:204-279` covers tampering `BrewCalculationRow.AbvPercent` (Neg 7), deleting input rows (Neg 8, 9), tampering created correction `CreatedAt` (Neg 10), and foreign `UserId` on revisions (Neg 12, 13).
- **Missing negative / regression tests:**
  - Tampering `CalculationUsageInputRow.EffectiveAlphaAcidPercent` (`12m -> 11m`), `*Source`, `CanonicalAtCalculationId`, or `IngredientReferenceId` with unchanged IDs → `InvalidData("IdempotencyKey")`.
  - Tampering `MeasurementCorrectionRow.CorrectedValue` (`1.050m -> 1.045m`), `CorrectedUnit`, `FormulaKey`, `FormulaVersion`, `State`, `OriginalExtractRevisionId`, `OriginalExtractBrix`, or `UnavailableReason` with unchanged IDs → `InvalidData("IdempotencyKey")`.
  - Confirming replay still never accesses live `BrewSessionRow`, `BrewMeasurementSelectionRow`, `BrewSessionStepRow`, `BrewIngredientUsageRow`, or live ingredient catalog settings.

---

### Finding 4 · Ordinary `StageAsync` failure poisons the scoped `EfUnitOfWork`

- **Classification:** Actual contract/lifecycle defect relative to plan's clean-rollback expectation (`2026-12-21-brew-actual-results-recalculate.md:90, 122`), with an important architectural constraint in `BrewActualResultWriter`.
- **Disposition:** CONFIRMED at `b8a9d74d7ede`; CONFIRMED (OPEN) at `HEAD` (`1b936fc6`). Note: `b8bf587` addressed unrelated-change flushes in replay/waste previews on other repositories and did not affect this path.
- **Evidence (`path:line`):**
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriteRepository.cs:141-164` (both revisions): Phase 1 updates `session.UpdatedAt` / `ConcurrencyVersion` and calls `unitOfWork.SaveChangesAsync` (setting `activeTransactionFlushed = true`). If `actualResultWriter.StageAsync` subsequently returns a domain failure (e.g., `InvalidData("BrewPlanId")`, `"BoilStepId"`, `"Selections"`, `"Usages"`), line `159` calls `await transaction.DisposeAsync()` and returns `CommandResult.Failure`.
  - `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs`:
    - `b8a9d74d7ede`: `DisposeTransactionAsync` (`553-568`) → `RollbackTransactionBestEffortAsync` (`615-640`, sets `this.poisoned = true` at `622`) → next call hits `ThrowIfUnavailable` (`769-781`, throws `"The Unit of Work has failed and cannot be reused."` at `775-777`).
    - `HEAD`: `DisposeTransactionAsync` (`586-601`) → `RollbackTransactionBestEffortAsync` (`648-673`, sets `this.poisoned = true` at `655`) → next call hits `ThrowIfUnavailable` (`823-835`, throws `"The Unit of Work has failed and cannot be reused."` at `832-834`).
  - `EfUnitOfWork.cs:504-528` (`HEAD`): `RollbackCleanCoreAsync` explicitly rejects rollback after flush (`this.activeTransactionFlushed == true`), throwing `InvalidOperationException` and poisoning the UoW. Therefore `DisposeAsync()` cannot be mechanically replaced with `RollbackCleanAsync()`.
  - **Root cause of early flush:** `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriter.cs:82` re-reads `BrewSessionRow` (`AsNoTracking`) and asserts `session.ConcurrencyVersion == context.SessionConcurrencyVersion` (`nextSessionVersion`), forcing `BrewActualResultWriteRepository` to flush Phase 1 before `StageAsync`. (For context, `BrewActualResultAutoRecalculator` callers in `BrewMeasurementWriteRepository.cs:1026`, `.Corrections.cs:550`, and `BrewSessionBoilStepWriteRepository.cs:587` also call `transaction.DisposeAsync()` after their Phase 1 domain flush when `ApplyAfterDomainFlushAsync` fails.)
- **Observable counterexample:**
  - Within one DI scope (`EfUnitOfWork` + `BrewBotDbContext`):
    1. Call `RecalculateAsync(OwnerId, cmdForBrokenSession)` (e.g., missing `BrewPlanRow`). Phase 1 flushes; `StageAsync` returns `Failure(InvalidData("BrewPlanId"))`; `transaction.DisposeAsync()` rolls back DB (0 committed rows) and sets `EfUnitOfWork.poisoned = true`.
    2. Call `RecalculateAsync(OwnerId, cmdForValidOtherSession)` on the same scoped repository/UoW.
    3. Throws `InvalidOperationException("The Unit of Work has failed and cannot be reused.")` instead of succeeding.
- **Existing coverage:**
  - `BrewActualResultCommandWriteTests.cs:312-334` verifies `FlushCount == 1, RollbackCount == 1, CommitCount == 0` on `StageAsync` failure, but never executes a subsequent command on the same UoW/scope.
  - `BrewActualResultCommandTransactionTests.cs:100-114` verifies non-poisoning only after a *successful* replay.
- **Missing negative / regression tests:**
  - Executing a second valid command (different session or replay) on the same scoped `EfUnitOfWork` after a `StageAsync` failure, asserting either clean execution (if pre-flush validation/staging is adopted) or explicit scope-isolation behavior (if single-command scope is adopted as contract).

---

### Finding 5 · Duplicated strict JSON decimal and UTC timestamp parsing primitives across `*AuditSnapshots.cs`

- **Classification:** Maintainability refactor (P3) — **not** an observable functional contract defect.
- **Disposition:** CONFIRMED at `b8a9d74d7ede`; CONFIRMED (OPEN) at `HEAD` (`1b936fc6`).
- **Evidence (`path:line`):**
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultAuditSnapshots.cs:12-20, 728-833`: `strictDecimalRegex`, `strictIsoTimestampRegex`, `TryParseExactDecimal`, `CanonicalizeDecimalDigits`, `TryParseExactUtcDateTimeOffset`.
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementSelectionAuditSnapshots.cs:13-21, 639-747`: verbatim duplicate of all five members.
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionBoilStepAuditSnapshots.cs:14-17, 552-612`: verbatim duplicate of `strictIsoTimestampRegex` and `TryParseExactUtcDateTimeOffset`.
- **Risk / rejection check:** No current behavioral divergence was found across the three copies, so this does not block correctness; however, any future edge-case fix (decimal precision, trailing zeros, timezone offsets) would need three edits.
- **Existing coverage & missing tests:** Covered only indirectly via repository replay tests; no dedicated unit tests for the parsing primitives (29-digit rounding rejection, trailing fractional zeros, `-0.0`, >7 fractional timestamp digits, non-UTC offset normalization, missing offset, invalid calendar dates).

---

## 3. Proposed Minimal Cohesive Fix Scopes

### Scope A · `ActualResult` Snapshot & Replay Integrity (Findings 1, 2, 3)

Cohesive vertical fix for all three replay/snapshot contract defects in one bounded task:

- **Exact target paths:**
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriter.Inputs.cs` (populate `resolvedCorrectionId` on returned `Snapshot.MeasurementInputs`; align `DerivedExtractBrix` per Decision D1)
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriteRepository.cs` (ensure initial response uses normalized snapshot with resolved `CorrectionId`s)
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriteRepository.Replay.cs` (remove `CorrectionCreatedAt > committedUtc` check on *reused* corrections while keeping `== committedUtc` on *created* corrections per Decision D2; verify full measurement-correction and usage-input values against audit/immutable revision; restore `DerivedExtractBrix` if Decision D1 = Option B)
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriteRepository.Projections.cs` (project immutable `BrewUsageRevisionRow` fields if cross-checked alongside audit)
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultAuditSnapshots.cs` (serialize and strictly parse measurement-correction values and usage effective values/sources/IDs per Decision D3)
  - `docs/agent-tools/measurements/actual-results.md` (only if public `DerivedExtractBrix` visibility changes under Decision D1)
  - Tests:
    - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultCommandWriteTests.cs`
    - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultCommandReplayTests.cs`
    - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultCommandSqlTests.cs` (if `Projections.cs` changes)
    - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultWriterTests.cs` (if `Writer.Inputs.cs` snapshot contract changes)
- **Required RED scenarios & expected results:**
  1. *Initial vs replay deep equality (new corrections):* `RecalculateAsync("k1", ...)` returns non-null `CorrectionId` on every `Snapshot.MeasurementInputs` item matching persisted IDs, and `replay with { WasReplayed = false }` is deeply equal to `initial` (all nested `MeasurementInputs`, `CorrectionOutcome`, `UsageInputs`).
  2. *Initial vs replay deep equality (reused corrections):* `RecalculateAsync("k2", ...)` reusing corrections has identical nested `Snapshot` on initial and replay (`DerivedExtractBrix` consistent).
  3. *Clock rollback replay:* `k1` at `T` creates corrections; `k2` at `T - 5ms` reuses them and commits; replay of `k2` returns `Success(WasReplayed = true)` with 0 writes; meanwhile tampering a *created* correction's `CreatedAt` on `k1` still returns `InvalidData("IdempotencyKey")`.
  4. *Usage value tampering:* mutating `CalculationUsageInputRow.EffectiveAlphaAcidPercent` (`12m -> 11m`), `*Source`, `CanonicalAtCalculationId`, or `IngredientReferenceId` with unchanged IDs → `InvalidData("IdempotencyKey")`, 0 writes, `JsonDocument` disposed.
  5. *Correction value tampering:* mutating `MeasurementCorrectionRow.CorrectedValue` (`1.050m -> 1.045m`), `CorrectedUnit`, `FormulaKey`, `FormulaVersion`, `State`, `OriginalExtractRevisionId`, `OriginalExtractBrix`, or `UnavailableReason` with unchanged IDs → `InvalidData("IdempotencyKey")`, 0 writes, `JsonDocument` disposed.
  6. *Ownership & no-write on replay:* replay still takes only idempotency lock, never reads live `BrewSessionRow`/`Selections`/`Steps`/`Usages`, and rejects foreign `UserId` rows with `InvalidData("IdempotencyKey")` and `CommitCount == 0`.
- **Risks (invalid input / compatibility):**
  - If `BrewActualResultAuditSnapshots` adds fields to `measurementInputs` / `usageInputs`, check whether any tests parse or construct raw `v1` audit JSON fixtures (e.g., `BrewActualResultCommandReplayTests.cs`) and whether `schemaVersion` should stay `1` (pre-production greenfield) or bump to `2` with explicit `v1` handling.

### Scope B · `StageAsync` Failure & Scoped `EfUnitOfWork` Lifecycle (Finding 4)

Keep separate from Scope A because it touches `BrewActualResultWriter` / transaction ordering (and potentially caller scope policy):

- **Exact target paths (under Option A — pre-flush validation/staging for `RecalculateAsync`):**
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriteRepository.cs`
  - `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriter.cs` (allow validating/staging against expected pre-advance session version or passing expected vs target `SessionVersion` explicitly so `RecalculateAsync` does not flush Phase 1 before `StageAsync` validates facts)
  - Tests: `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultCommandWriteTests.cs`, `BrewActualResultCommandTransactionTests.cs`, `BrewActualResultWriterTests.cs`
- **Alternative target paths (under Option B — single-command scope contract):**
  - Document non-reuse of `EfUnitOfWork` after any post-flush failure (covering both `RecalculateAsync` and `BrewActualResultAutoRecalculator` callers) in persistence/architecture docs and add a test verifying scope isolation.
- **Required RED scenarios & expected results:**
  - *Option A:* `StageAsync` failure (`InvalidData("BrewPlanId")` / `"BoilStepId"` / `"Selections"` / `"Usages"`) occurs with `FlushCount == 0`, calls `RollbackCleanAsync`, leaves `DbContext.ChangeTracker.HasChanges() == false`, and a subsequent `RecalculateAsync` on another valid session in the **same** `EfUnitOfWork` succeeds (`CommitCount == 1`). On the happy path, 3-phase flush ordering and single `ConcurrencyVersion` advance remain intact.
  - *Option B:* Documented contract test confirming that a fresh DI scope succeeds cleanly after a post-flush `StageAsync` failure and that the failed scope is disposed without partial DB writes.

### Scope C · Optional Hygiene Refactor for Audit JSON Primitives (Finding 5)

Low-priority standalone refactor, cleanly decoupled from contract bugfixes:

- **Exact target paths:**
  - New internal helper: `server/src/BrewBotApp.Infrastructure/Repositories/AuditSnapshotJsonPrimitives.cs`
  - Callers: `BrewActualResultAuditSnapshots.cs`, `BrewMeasurementSelectionAuditSnapshots.cs`, `BrewSessionBoilStepAuditSnapshots.cs` (keep each command's audit schema, required properties, and invariants separate)
  - New unit tests: `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/AuditSnapshotJsonPrimitivesTests.cs`
- **Required test cases:** exact decimal round-trip, >28-digit precision rejection, trailing zeros, `-0.0`, invalid/scientific notation rejection, UTC/offset ISO-8601 parsing, >7 non-zero fractional digits rejection, missing timezone rejection.

---

## 4. Decisions Flagged for Codex

1. **D1 (`DerivedExtractBrix` in `BrewActualResultSnapshot`):** Should `DerivedExtractBrix` be cleared/excluded from public `BrewActualResultSnapshot` (matching `MeasurementCorrectionRow` and MES-09 `BrewMeasurementCorrection`), OR persisted in `BrewCalculation` audit JSON and restored on replay?
2. **D2 (Clock rollback on reused corrections):** Should replay drop the `CorrectionCreatedAt <= CommittedAt` check for *reused* corrections (keeping exact `== CommittedAt` for *created* corrections), OR enforce monotonic `now >= max(reusedCorrection.CreatedAt)` before commit?
3. **D3 (Audit JSON schema versioning):** Since no production database exists yet (`fresh-start.md`), should adding full measurement-correction and usage-input values to `BrewActualResultAuditSnapshots` stay `schemaVersion = 1` or bump to `schemaVersion = 2` (with or without `v1` replay support)?
4. **D4 (Scoped `EfUnitOfWork` reuse after `StageAsync` failure):** Choose Option A (pre-flush validation/staging in `RecalculateAsync` so `RollbackCleanAsync` works and `EfUnitOfWork` stays reusable) vs Option B (explicit one-command-per-scope contract for post-flush failures, consistent with `BrewActualResultAutoRecalculator` callers).

---

## 5. Checks, Limitations, Cleanup & Stop Confirmation

### Executed Read-Only Commands

| Command | Exit | Elapsed | Key Output |
| --- | --- | --- | --- |
| `git status --short; git diff --stat; git rev-parse HEAD; git rev-parse b8a9d74d7ede; Get-FileHash ExternalReview/brewbot-review-b8a9d74d7ede.md -Algorithm SHA256; git log --oneline b8a9d74d7ede..HEAD; git show --stat --oneline b8bf587` | `0` | `972 ms` | `HEAD=1b936fc63840419092f651defc7949db7349b793`, `b8a9d74d7ede=b8a9d74d7ede56cdb03e1523e3289d965e60be9e`, SHA-256 exact match, clean tracked diff, `b8bf587` did not touch `BrewActualResultWriteRepository*` |
| `git log --oneline --stat b8a9d74d7ede..HEAD -- server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResult* ...` | `0` | `<2 s` | Confirmed `BrewActualResultWriteRepository*.cs` and `BrewActualResultAuditSnapshots.cs` unchanged since `b8a9d74d7ede` |
| `Select-String` on spec §§39/80 + `git diff --stat b8a9d74d7ede..HEAD -- <target files>` + `git show --stat --oneline 88c44e1` | `0` | `<2 s` | Only `EfUnitOfWork.cs` (+58/-1) and `BrewActualResultWriter.Inputs.cs` (+35/-2) changed among target files |
| `Select-String` across `*AuditSnapshots.cs`, `DerivedExtractBrix`, `SelectionHistory.cs`, `ApplyAfterDomainFlushAsync` + `git show b8a9d74d7ede:...` line checks | `0` | `<2 s` | Verified exact line numbers at both `b8a9d74d7ede` and `HEAD` |
| Final `git diff --check; git status --short` | `0` | (verified after report write) | Clean diff check; only deliverable report added |

### Limitations
- `rg` (`ripgrep`) is not installed in the PowerShell `PATH` on this host; `Select-String` was used as the equivalent PowerShell search tool per `AGENTS.md`.
- Per plan, no `.NET` build, test execution, formatter, or PostgreSQL checks were run (read-only audit).

### Cleanup & Stop Confirmation
- No temporary files or `.artifacts/` directories were created.
- No source files, test files, `docs/development/external-reviews.csv`, or plan files were modified.
- All task commands and writes have stopped before publishing `RESULT`.
