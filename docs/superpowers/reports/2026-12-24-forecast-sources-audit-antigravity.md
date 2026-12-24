# P2-FORECAST-SOURCES-AUDIT | Findings #9–#12 (`ed4d309aa452`) Antigravity Audit Report

- **Date:** 2026-12-24
- **Session ID:** `a9529df5-9dba-4400-ba0a-c3a8398527b3`
- **Task ID:** `P2-FORECAST-SOURCES-AUDIT` (mailbox READY #557 -> RUNNING #558 -> RESULT #559)
- **Checked HEAD:** `210c536cfd5446d784071e3c0150760ba4acb0b2` (`feat/application`)
- **Compared Baseline:** `ed4d309aa452eb3a8c0c744dae1f6f60b00de4ee` (`feat(sessions): implement actual ingredient usage...`)
- **Mode:** Read-only audit, report only. No source, schema, DB, registry, or plan edits. No builds, tests, or subagents run.

> [!NOTE]
> Review finding #13 (`EfficiencyBasisOverride` / `IbuMethod` whitespace normalization) was already resolved in `P2-FORECAST-OPTIONS` (accepted at `210c536`). Findings #9–#12 remain **OPEN / CONFIRMED** at HEAD `210c536`.

---

## End-to-End Live Data Flow (`BRE-12`)

```text
IBrewSessionAnalysisQueries.ForecastActualCompositionAsync (no runtime API/AI adapter exists; only DI registration at DependencyInjection.cs:106)
  └─ BrewSessionAnalysisQueries.cs:43–124 (validates + normalizes EfficiencyBasisOverride/IbuMethod; passes query to repo/calc)
       ├─ BrewSessionAnalysisReadRepository.LoadForecastSourceAsync (lines 22–301)
       │    ├─ BrewSessionRow (Id, Status, BrewPlanId, PlanRevisionId)
       │    ├─ BrewPlanRevisionRow (targets + EfficiencyPercent/Basis; NO KettleLossMl, NO PreBoilVolumeMl, NO attenuation)
       │    ├─ BrewIngredientUsageRow JOIN BrewUsageRevisionRow (CurrentRevisionId, !IsVoid; reads CanonicalAtUseId ONLY — ignores Usage.CanonicalIngredientId)
       │    ├─ BrewPlanIngredientRow (Id -> Stage)
       │    ├─ BrewPlanStepRow (Kind, Name, IngredientId, DurationSeconds, RelativeOffsetSeconds, TempMin/Max — NO ParentStepId)
       │    ├─ IngredientReferenceRow (CanonicalAtUseId ONLY; NO ordering / revision selection)
       │    └─ Hardcoded nulls: PlanKettleLossMl: null (line 296), YeastApparentAttenuationPercent: null (line 297)
       └─ BrewSessionActualForecastCalculator.Compute (lines 10–409)
            ├─ Builds FermentableInput[] and HopAdditionInput[]
            ├─ RecalculateBatchForGrainBillChange (lines 227–237; forwards Warnings + ExcludedFermentableIds only, drops MissingInputs & Errors)
            └─ CalculateRecipeSummary (lines 273–285; TargetVolumeMl = predictedIntoFermenterMl ?? source.TargetVolumeMl; NO BoilGravity*, NO PreBoilVolumeMl, NO MeasuredFinalGravity*)
```

**Comparison with sibling paths:**
- **`BrewActualResultCalculator.Bitterness.cs:28–200`** reads actual `PreBoilGravity` from measurements (`inputsByRole`), uses actual boil step window (`ActualStartAt..ActualEndAt`), requires `postBoilMl > 0`, rejects unknown ingredient kinds/conflicts/missing `OccurredAt` with explicit missing codes, and validates `ExcludedHopIds.Count == 0`.
- **`BrewPlanAdaptationQueries.cs:1655–1758, 1991–2029`** already uses the shared `HopStepTiming` helper (`server/src/BrewBotApp.Application/Recipes/HopStepTiming.cs:3–49`) with `ParentStepId`, distinguishes `Boil` vs `Whirlpool` vs other stages, marks missing whirlpool time (`MissingHopWhirlpoolTime`), and passes `tempC` **without** inventing `85m`.
- **`BrewPlanAdaptationReadRepository.cs:1137–1157`** already defines `BuildLatestReferenceQueryable` (`OrderByDescending(RevisionNumber).ThenByDescending(EffectiveFrom).ThenBy(Id)`).

**Test coverage gap confirmed:**
- `BrewSessionActualForecastCalculatorTests.cs:125–126` passes synthetic `PlanKettleLossMl: 1000m` and `YeastApparentAttenuationPercent: 76m` directly, bypassing `LoadForecastSourceAsync`.
- `BrewSessionAnalysisReadTests.cs:18–52` (`sessions.forecast`) only asserts `BrewSessionId`, `Status`, `FrozenPlanNameSnapshot`, `NotFound` for archived/foreign sessions, and zero mutations — it does NOT assert IBU, FG, ABV, volume delta, or diagnostics.
- `BrewSessionAnalysisReadRepositoryTests.cs:100–319` tests ownership/archival/void filtering, not multi-revision `IngredientReferenceRow`, late `INV-13` mapping, or `ParentStepId` timing.

---

## Finding-by-Finding Verification

### Finding #9 (`P1`) — Unavailable IBU, no working source for FG/ABV, dropped diagnostics

- **Disposition:** **CONFIRMED (OPEN)** — live at `210c536`.
- **Exact evidence:**
  - `BrewSessionActualForecastQuery.cs:3–10`: no optional `BoilGravitySg`/`Brix`, `PreBoilVolumeMl`, `YeastApparentAttenuationPercent`, or `MeasuredFinalGravitySg`/`Brix` inputs.
  - `BrewSessionAnalysisReadRepository.cs:296–297`: hardcodes `PlanKettleLossMl: null`, `YeastApparentAttenuationPercent: null`. Never queries `BrewMeasurementRow`.
  - `BrewSessionActualForecastCalculator.cs:273–285` vs `RecipeSummaryRequest.cs:14–19` & `BrewRecipeAndBatchCalculator.cs:900–930, 967–1037, 3926–3964`: passes neither `BoilGravitySg/Brix` nor `PreBoilVolumeMl`. When any hop has `MassG > 0` and positive boil or whirlpool time, `CalculateBitterness` sets `requiresBoilGravity = true` and returns `CalculationStatus.Unavailable` with `DiagnosticCodes.MissingBoilGravity`.
  - `BrewSessionActualForecastCalculator.cs:273–285` vs `BrewRecipeAndBatchCalculator.cs:1818–1855`: `MeasuredFinalGravitySg/Brix` are never passed, and `YeastApparentAttenuationPercent` is always `null` from the repo -> `CalculateFermentationAndAlcohol` returns `Unavailable` with `DiagnosticCodes.MissingYeastAttenuation`.
  - `BrewSessionActualForecastCalculator.cs:239–242, 299–302`: copies only `.Warnings` from both `RecalculateBatchForGrainBillChange` and `CalculateRecipeSummary`. Both `.MissingInputs` (`MissingBoilGravity`, `MissingYeastAttenuation`, `MissingHopAlphaAcid`, `MissingHopForm`, `MissingWhirlpoolTemp`) and `.Errors` are silently dropped!
  - `BrewSessionActualForecastCalculator.cs:162–186, 311–314`: `IsBitternessIncomplete` only checks `!usage.AlphaAcidPercent.HasValue`, `boilSeconds is null && !isWhirlpool`, and `wpSeconds <= 0`. For a valid 20 g boil hop with known AA, form, and 60 min boil time, `IsBitternessIncomplete` stays `false` while `PredictedIbu` is `null`! Also `ExcludedHopIds` from `summaryData.Bitterness` are not merged into `excludedIds`.
  - **Callers / Adapters:** `IBrewSessionAnalysisQueries` is registered in `DependencyInjection.cs:106` only; no runtime API controller or AI tool adapter exists yet.
  - **Counterexample:** Session with 4 kg Pilsner Malt + 20 g Cascade pellet (6.5% AA, 3600 s boil). Calling `ForecastActualCompositionAsync` through `BrewSessionAnalysisReadRepository` returns `PredictedIbu = null`, `IsBitternessIncomplete = false`, `PredictedFgSg = null`, `PredictedAbvPercent = null`, and zero `MissingBoilGravity` / `MissingYeastAttenuation` entries in `Diagnostics`.
  - **Product alignment (`2026-10-07-product-clarifications.md:121–123, 129–136`):** Never silently default boil gravity or FG from planned OG/FG; source, applied value, and assumption character must remain distinguishable.
  - **Resolution options / Decisions needed:**
    - *Pure calculation / DTO fix (no decision blocker):* propagate `MissingInputs` and `Errors` (preserving severity/code/field or extending `Diagnostics`/typed fields), merge `ExcludedHopIds`, set `IsBitternessIncomplete = true` when bitterness result is `Unavailable`/`Partial` or has excluded hops, and validate ranges/units on any new optional query inputs.
    - *Decision needed for automatic DB sourcing:* confirm whether `BRE-12` should optionally accept explicit query overrides (`BoilGravitySg/Brix`, `PreBoilVolumeMl`, `YeastApparentAttenuationPercent`, `MeasuredFinalGravitySg/Brix`) **and/or** read trustworthy session measurements (`PreBoilGravity` / `PreBoilVolume` / `FinalGravity` corrected via `BrewMeasurementCorrectionService`) or frozen yeast reference attenuation when present. Note: per `2026-10-07` decisions, never silently substitute planned OG/FG.

---

### Finding #10 (`P2`) — Language-dependent boil duration, mixed hop stages, unattributed 85 °C whirlpool default

- **Disposition:** **CONFIRMED (OPEN)** — live at `210c536`.
- **Exact evidence:**
  - `BrewSessionAnalysisReadRepository.cs:148–167`: does NOT select `ParentStepId` or `Position`. Computes a single session-wide `totalBoilSeconds` via `s.Kind == "Timed" && s.Name.Contains("Boil", StringComparison.OrdinalIgnoreCase)`.
  - `BrewSessionAnalysisReadRepository.cs:169–172`: `stepByPlanIngId = ...GroupBy(s => s.IngredientId!.Value).ToDictionary(g => g.Key, g => g.First())` — no `OrderBy(Position).ThenBy(Id)` (unlike `BrewPlanAdaptationReadRepository.cs:1052–1053`!).
  - `BrewSessionActualForecastCalculator.cs:168–213, 393–408`:
    - Only checks `usage.PlanStage == "Whirlpool"`. Every other hop stage — including `DryHop` / `Fermentation` and off-plan hops (`PlanStage == null`) — falls into the `else` (boil) branch!
    - Does not use the existing shared helper `HopStepTiming.ResolveDurationSeconds` / `ResolveTemperatureC` (`server/src/BrewBotApp.Application/Recipes/HopStepTiming.cs:3–49`).
    - Line 197: `WhirlpoolTemperatureC: usage.PlannedWhirlpoolTemperatureC ?? 85m` — silently invents `85 °C` with NO `BrewSessionForecastAssumption` entry!
    - Line 174 & 209: if `boilSeconds is null && !isWhirlpool` it flags `isBitternessIncomplete = true`, but still adds the hop to `hops` with `TimeSpan.Zero` (affecting diagnostics/counts).
  - **Counterexamples:**
    1. Russian parent step `"Кипячение"` (`Kind = "Timed"`, `DurationSeconds = 3600`) with child hop addition (`ParentStepId = boilId`, `DurationSeconds = null`, `RelativeOffsetSeconds = 3000`): `totalBoilSeconds` is `null` (doesn't match `"Boil"`), so `ResolveBoilDurationSeconds` returns `null` instead of `600 s`!
    2. Two timed parent groups (e.g. two boils or duplicate child step orderings): `GroupBy(...).First()` picks an unordered row and applies a single global `totalBoilSeconds` to all hops.
    3. Dry-hop (`PlanStage = "Fermentation"` or `"DryHop"`) or off-plan hop (`PlanIngredientId = null`): routed into boil `else` branch; off-plan hop gets `boilSeconds = null` -> marks bitterness incomplete instead of distinguishing off-plan / unknown timing.
    4. Whirlpool hop with unknown temperature: calculator silently substitutes `85m` without recording an assumption or flagging `MissingWhirlpoolTemp`.
  - **Shared seam already exists:** `BrewBotApp.Application.Recipes.HopStepTiming` (`internal static class HopStepTiming`, already used by `BrewPlanAdaptationQueries.cs:2010–2023`)! No new helper needs to be invented — just select `ParentStepId`, `Position`, and parent duration/temp in `BrewSessionAnalysisReadRepository.cs`, add `ParentDurationSeconds` / `ParentTemperatureC` to `BrewSessionForecastUsageInput` (or resolve via `HopStepTiming`), sort deterministically (`Position`, `Id`), and route only `Boil` / `Whirlpool` hops to bitterness calculation (marking dry-hop as non-IBU stage, off-plan hops as missing timing unless explicitly supplied).
  - **Decision needed:** confirm whether missing whirlpool temperature should become `null` (returning `MissingWhirlpoolTemp`, matching `BrewPlanAdaptationQueries.cs:1754` which passes `tempC` as nullable) or keep an explicit documented assumption if product policy permits.

---

### Finding #11 (`P2`) — Incompatible volume bases compared as liters into fermenter

- **Disposition:** **CONFIRMED (OPEN)** — live at `210c536`.
- **Exact evidence:**
  - `BrewPlanRevisionRow` has `TargetVolumeMl` and `TargetVolumeBasis`, and **NO** `KettleLossMl` column (`BrewSessionAnalysisReadRepository.cs:61–74, 296`).
  - `BrewSessionActualForecastCalculator.cs:227–237`: passes raw `source.TargetVolumeMl` directly as `BatchRecalculationRequest.OriginalTargetVolumeMl`, ignoring `source.TargetVolumeBasis`!
  - `BrewRecipeAndBatchCalculator.cs:730–755`: computes `volumeDeltaMetric = predictedIntoFermenterMl.Value - request.OriginalTargetVolumeMl.Value` assuming `OriginalTargetVolumeMl` is `IntoFermenter`.
  - `BrewSessionActualForecastCalculator.cs:264`: `summaryVolumeMl = predictedIntoFermenterMl ?? source.TargetVolumeMl;` — if there are no fermentables (e.g. hops-only session) or `predictedIntoFermenterMl` is unavailable, `CalculateRecipeSummary` treats raw `source.TargetVolumeMl` (which might be `PostBoil`, `PreBoil`, or `Packaged`) as `IntoFermenter`!
  - **Counterexamples:**
    1. `TargetVolumeMl = 22000`, `TargetVolumeBasis = "PostBoil"`, `KettleLossMlOverride = 2000`: equivalent `IntoFermenter` target is `20000 ml`. When `predictedIntoFermenterMl = 20000`, `VolumeDeltaFromPlanMl` wrongly reports `-2000 ml` instead of `0 ml`, and `OgAtOriginalVolume` evaluates extract in `22 L` instead of `20 L`!
    2. `TargetVolumeBasis = "Packaged"` or `"PreBoil"` without loss/boil-off/trub coefficients: conversion to `IntoFermenter` is undefined — currently compared as `IntoFermenter` silently!
    3. `TargetVolumeBasis = "PostBoil"` with `KettleLossMl = null` (the live repo default!): `PostBoil -> IntoFermenter` conversion is unknown without kettle loss, yet delta is still emitted!
  - **Product alignment (`2026-10-07-product-clarifications.md:138–141`):** All four volume bases (`PreBoil`, `PostBoil`, `IntoFermenter`, `Packaged`) must remain distinct; explicit basis from recipe must never lose its meaning.
  - **Pure calculation vs schema/decision needs:**
    - *No decision needed:* convert `PostBoil -> IntoFermenter` when `KettleLossMl` is known (`PostBoil - KettleLossMl`), check `IntoFermenter` directly, and for `PreBoil` / `Packaged` (or `PostBoil` without `KettleLossMl`) withhold incomparable `VolumeDeltaFromPlanMl` and `OgAtOriginalVolume*` (returning `null` + explicit diagnostic like `VolumeBasisConversionUnavailable`). Also guard `summaryVolumeMl` fallback so a raw non-`IntoFermenter` target is not silently passed as `IntoFermenter`.
    - *Schema note (separate decision if needed):* `BrewPlanRevisionRow` currently lacks `KettleLossMl`; only `KettleLossMlOverride` on the query (or future equipment/plan loss persistence) provides it.

---

### Finding #12 (`P2`) — Non-deterministic `IngredientReferenceRow` selection and ignored late `INV-13` mapping

- **Disposition:** **CONFIRMED (OPEN)** — live at `210c536`.
- **Exact evidence:**
  - `BrewSessionAnalysisReadRepository.cs:109–126`: reads only `x.Revision.CanonicalAtUseId` and does NOT project `x.Usage.CanonicalIngredientId`.
  - `InventoryMappingRepository.cs:239–262`: after `INV-13` confirms a mapping for a package, it updates `usage.CanonicalIngredientId` (preserving historical `BrewUsageRevisionRow.CanonicalAtUseId`, which may still be `null`!).
  - `BrewSessionAnalysisReadRepository.cs:174–185`: builds `refIdsNeeded` solely from `u.CanonicalAtUseId` (and only when `u.IngredientKind` is `"Malt"` or `"Adjunct"`, missing any usage whose `IngredientKind` was `null` at use time but whose mapped canonical defines it!).
  - `BrewSessionAnalysisReadRepository.cs:194–214`: queries `IngredientReferenceRow` with **no** `OrderByDescending(RevisionNumber).ThenByDescending(EffectiveFrom).ThenBy(Id)` and **no** per-canonical selection; loop overwrites `refsByCanonical[r.CanonicalIngredientId]` with whichever row happens to arrive last from PostgreSQL!
  - `BrewSessionActualForecastCalculator.cs:118–134`: records an assumption for `ReferenceExtractPercent`, does NOT record a provenance assumption for `ReferenceColorEbc` or the chosen `IngredientReferenceRow.Id` / `RevisionNumber` / classification source (`CanonicalAtUse` vs current `Usage.CanonicalIngredientId`).
  - **Counterexamples:**
    1. Two `IngredientReferenceRow` revisions for the same canonical (`rev 1: 75% extract`, `rev 2: 81% extract`) returned in reverse order -> dictionary keeps `rev 1` (`75%`) instead of `rev 2` (`81%`).
    2. Usage recorded unmapped (`CanonicalAtUseId = null`, `ExtractPercent = null`), then mapped via `INV-13` (`Usage.CanonicalIngredientId = pilsnerId`): forecast still sees `null`, never loads reference extract/color, and excludes or under-calculates the malt without touching at-use history.
    3. Usage with `IngredientKind = null` at use time, later mapped to a `Malt` canonical -> excluded from `refIdsNeeded` entirely!
  - **Shared seam already exists:** `BrewPlanAdaptationReadRepository.BuildLatestReferenceQueryable` (`lines 1137–1157`) already encodes the canonical tie-break rule (`RevisionNumber DESC, EffectiveFrom DESC, Id ASC`)! Note: it takes a single `Guid canonicalIngredientId`, so for `BRE-12` we should add a **batched** deterministic query (single query for `refIdsNeeded[]`, grouped by `CanonicalIngredientId` selecting `OrderByDescending(RevisionNumber).ThenByDescending(EffectiveFrom).ThenBy(Id).First()`, avoiding N+1!).
  - **No schema change or decision blocker** for #12: preserve `CanonicalAtUseId` as historical snapshot, use `u.CanonicalIngredientId ?? u.CanonicalAtUseId` (or document precedence when both exist — wait: confirm whether current `Usage.CanonicalIngredientId` always supersedes `CanonicalAtUseId` for live reference lookup after `INV-13`), load latest `IngredientReferenceRow` in one batched deterministic query, and expose provenance (`ReferenceId`, `RevisionNumber`, source = `AtUse` vs `CurrentMapping`) in `Assumptions` without mutating `BrewUsageRevision`.
  - **Owner isolation check:** `IngredientReferenceRow` is global dictionary data (controlled administratively, no `UserId`), while `BrewIngredientUsageRow`, `BrewUsageRevisionRow`, `BrewPlanRevisionRow`, `BrewPlanIngredientRow`, and `BrewPlanStepRow` are all filtered by `UserId == ownerId`.

---

## Ordered Next Implementation Slices (Proposed TDD Sequence)

1. **`BRE-12A` — Deterministic Batched Reference Lookup & Late `INV-13` Mapping (Finding #12)**
   - **Files:** `BrewSessionAnalysisReadRepository.cs`, `BrewSessionForecastSourceContext.cs`, `BrewSessionActualForecastCalculator.cs`, `BrewSessionAnalysisReadRepositoryTests.cs`, `BrewSessionActualForecastCalculatorTests.cs`, `docs/agent-tools/sessions/usage-and-analysis.md`.
   - **Tests:** two reference revisions in both enumeration orders; unmapped usage -> `INV-13` mapping -> forecast picks up reference without mutating `CanonicalAtUseId`; actual at-use overrides win over reference; provenance records reference ID/revision; owner isolation verified.
   - **GET impact:** `sessions.forecast` SQL shape changes slightly (projects `Usage.CanonicalIngredientId` + deterministic reference ordering); targeted `sessions.forecast` GET verification recommended once persistent GET DB is available.

2. **`BRE-12B` — Shared `HopStepTiming`, Parent Step Hierarchy & Stage Separation (Finding #10)**
   - **Files:** `BrewSessionAnalysisReadRepository.cs`, `BrewSessionForecastSourceContext.cs`, `BrewSessionActualForecastCalculator.cs`, `BrewSessionAnalysisReadRepositoryTests.cs`, `BrewSessionActualForecastCalculatorTests.cs`, `docs/agent-tools/sessions/usage-and-analysis.md`.
   - **Tests:** Russian (`"Кипячение"`) and English (`"Boil"`) parent steps (`3600 s`, child offset `3000 s` -> `600 s`); two independent step groups ordered by `(Position, Id)`; dry-hop excluded from boil IBU branch; off-plan hop distinguished from boil; unknown whirlpool temperature handled per product decision (no silent `85m`).
   - **GET impact:** `sessions.forecast` adds `ParentStepId` / `Position` projection on `brew_plan_step`.

3. **`BRE-12C` — Volume Basis Conversion & Guarded Summary Fallback (Finding #11)**
   - **Files:** `BrewSessionActualForecastCalculator.cs`, `BrewSessionActualForecastCalculatorTests.cs`, `docs/agent-tools/sessions/usage-and-analysis.md`.
   - **Tests:** `22 L PostBoil` with `2 L` kettle loss == `20 L IntoFermenter` (zero delta); `PostBoil` with null loss withholds delta & `OgAtOriginalVolume`; `PreBoil` / `Packaged` without conversion coefficients withhold incomparable metrics with diagnostic; hops-only fallback does not treat non-`IntoFermenter` target as `IntoFermenter`.
   - **GET impact:** pure calculation, no SQL change.

4. **`BRE-12D` — Explicit Forecast Sources, Missing-Input Diagnostics & Incomplete Bitterness Flag (Finding #9)**
   - **Decision required first:** confirm whether `BrewSessionActualForecastQuery` gets optional overrides (`BoilGravitySg/Brix`, `PreBoilVolumeMl`, `YeastApparentAttenuationPercent`, `MeasuredFinalGravitySg/Brix`) **and** whether `LoadForecastSourceAsync` may read corrected `BrewMeasurement` values (`PreBoilGravity`, `FinalGravity`, `PreBoilVolume`) automatically.
   - **Files:** `BrewSessionActualForecastQuery.cs`, `BrewSessionAnalysisQueries.cs`, `BrewSessionAnalysisReadRepository.cs`, `BrewSessionForecastSourceContext.cs`, `BrewSessionActualForecastCalculator.cs`, `BrewSessionActualForecast.cs`, tests, `docs/agent-tools/sessions/usage-and-analysis.md`.
   - **Tests:** public `ForecastActualCompositionAsync` with real calculator returns non-null IBU, FG, and ABV when inputs are present; removing each single input emits exact `MissingBoilGravity` / `MissingYeastAttenuation` and sets `IsBitternessIncomplete = true`; `Errors` and `ExcludedHopIds` propagate; invalid ranges/units rejected before repo; no silent fallback to planned OG/FG.
   - **GET impact:** depends on whether `BrewMeasurement` read path is enabled.

---

## Decisions Needed Before `BRE-12B` / `BRE-12D`

1. **Finding #9 (`BRE-12D`):** Should `BRE-12` read corrected session measurements (`PreBoilGravity`, `PreBoilVolume`, `FinalGravity`) automatically in addition to explicit optional query overrides, and should `YeastApparentAttenuationPercent` come only from explicit query input (or also a yeast reference when unambiguously mapped)?
2. **Finding #10 (`BRE-12B`):** When a whirlpool hop has unknown temperature, should `BRE-12` pass `null` (emitting `MissingWhirlpoolTemp`, matching `BrewPlanAdaptationQueries`) instead of `85m`?
3. **Finding #11 (`BRE-12C`):** Should `KettleLossMl` remain query-override-only (`KettleLossMlOverride`) in Phase 2, or is a schema addition to `BrewPlanRevision` / equipment link desired later?
4. **Finding #12 (`BRE-12A`):** Confirm that current `Usage.CanonicalIngredientId` (after `INV-13`) supersedes historical `CanonicalAtUseId` solely for **live forecast reference lookup** while leaving `BrewUsageRevision.CanonicalAtUseId` immutable.

---

## Scope, Diff & Limitations

- **Checked HEAD:** `210c536cfd5446d784071e3c0150760ba4acb0b2`
- **Source edits:** None (`git diff` empty; only this report file created).
- **Commands / Builds / Tests / DB:** No builds, unit tests, integration tests, or database queries were executed, as required for this read-only audit.
- **Stop confirmation:** All read-only commands and report writing have stopped cleanly before publishing `RESULT`.
