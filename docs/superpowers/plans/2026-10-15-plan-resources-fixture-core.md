# PREP-PLAN-RESOURCES-01A — isolated deterministic resource fixtures

Objective: pure disconnected candidate data and full typed encoders for the agreed separate resource
read. Read the resources design, original requirements, accepted models/FKs/checks, AGENTS and
collaboration policy first. Codex writes behavioral RED; Luna High implements one bounded task.
The current18-table profile, all accepted factories/encoders/manifests, source fingerprints,
settings, SQL loaders, maintenance tooling, schema, dependencies and client queries are untouched.
No DB access/GET tests, provisioning, writes, migrations or application/tool adapter implementation.

Exact implementer paths:

- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanResourcesFixtureData.cs`.
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanResourcesFixtureCore.md`.
- Optional additional tests only `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanResourcesAdditionalTests.cs`.
- Stopped report `docs/superpowers/reports/2026-10-15-plan-resources-fixture-core-luna.md`.

Codex owns frozen `Postgres/BrewPlanResourcesFixtureCoreTests.cs` and minimal empty scaffolds.
Codex provides frozen `BrewPlanResourcesFixtureIds.cs` as the exact public identifier contract;
the implementer uses those named IDs and does not rename or reassign them.
No fixture facade/profile registration or edits to existing data. All factories create fresh row
instances and navigation defaults; no side effects. B=2026-10-13T09:00:00Z for new snapshots.
Profile CreatedAt2026-10-12T07Z, UpdatedAt2026-10-14T07Z; profile1 archived2026-10-15T08Z.

## Fixed28rows

IDs use prefixes14 equipment,15 profiles,16 water groups,17 ingredients,18 additions, followed
by12-digit decimal index, e.g. Equipment1=00000014-0000-0000-0000-000000000001.
Named static readonly fields Equipment1..8, WaterProfile1..2, WaterGroup1..8, Ingredient1..5,
Addition1..5. Parent Pn/Rn refer to existing accepted BrewPlanFixtureIds.PlanN/RevisionN.
OwnerA except P8/R10 rows and profile2 (OwnerB). Never invent owners or change root/revision data.

All omitted nullable scalar facts below are null. Every new scalar timestamp=B unless profile
dates above; profile ConcurrencyVersion1; ingredients/links have no concurrency version.

| Equipment link | Plan/revision | Existing equipment | Role / NameSnapshot | Saved values |
| --- | --- | --- | --- | --- |
| E1 | P2/R2 | OwnerAEquipmentKettleA | Boil / Old saved kettle | Capacity28000,Min10000,Max24000,Watts1200,Heating0.0125,BoilOff1800 |
| E2 | P2/R3 | OwnerAEquipmentKettleA + OwnerAEquipmentPower1 | Boil / Current saved kettle | Capacity30000.5,Min0,Max25000.5,Watts1500,Heating0.025,BoilOff1250.125 |
| E3 | P2/R3 | OwnerAEquipmentKettleA | Mash / Saved mash role | Capacity30000.5,Heating0,BoilOff0 |
| E4 | P3/R4 | OwnerAEquipmentFermenter | Ferment / Old saved fermenter | Capacity40000,FermentationMax30000 |
| E5 | P3/R5 | OwnerAEquipmentArchivedKettle | Boil / Saved archived-source kettle | Capacity0,Min0,Max0,Heating0,BoilOff0 |
| E6 | P7/R9 | OwnerAEquipmentKettleUnknown | Boil / Saved archived-plan kettle | all optional values null |
| E7 | P8/R10 | OwnerBEquipmentKettleA | Boil / Saved Owner B kettle | Capacity22000,Watts1800 |
| E8 | P2/R3 | OwnerAEquipmentKettleUnknown | Boil / Saved unknown kettle | all optional values null |

PowerId only E2, otherwise null. Working bounds/fermentation capacities in ml, rates in C/s and
ml/hour, Watts integer>=1 when known. No stored0Watts. Source names/values deliberately differ.

Profiles:1OwnerA,Name="Current archived source",ions Ca90 Mg9 Na11 Cl12 So413 Hco314,pH7.8,
Notes="Current profile differs from saved water";2OwnerB,Name="Current Owner B source",ions
Ca88 Mg8 Na10 Cl11 So412 Hco313,pH7.6,Notes=null,not archived. SourceDocumentVersionId=null.

| Water group | Plan/revision | Kind / profile | SourceName / VolumeMl | State |
| --- | --- | --- | --- | --- |
| G1 | P2/R2 | Mash/1 | Saved old mash water /10000 | NotCalculated |
| G2 | P2/R3 | Mash/1 | Saved current mash source /18000.125 | Calculated |
| G3 | P2/R3 | Sparge/null | null /9000 | UnknownSource |
| G4 | P3/R4 | Mash/1 | Saved old frozen source /12000 | NotCalculated |
| G5 | P3/R5 | Mash/1 | Saved frozen source /15000 | Calculated |
| G6 | P7/R9 | Sparge/1 | Saved archived plan source /null | Incomplete |
| G7 | P8/R10 | Mash/2 | Saved Owner B source /7777.777777 | NotCalculated |
| G8 | P3/R5 | Sparge/null | null /0 | NotCalculated |

G1 SourceCa11.111111,SourcePh7.1;G2 source[Ca12.345678,Mg0,Na3.25,Cl4.5,So4null,Hco315.75],
SourcePh6.75; targets Ca[40.125,60.875],Mg[5,15],Na[null,null],Cl[25,45],So4[null,100],
Hco3[null,null]; predicted[50.5,10,3.25,35,70.75,15.75];CalculationMethod="saved-fixture-v1",
Notes="Saved treatment only". G3 targetCa[0,0], all source/predicted unknown. G5 source6known0,
targetCa[0,0],predicted6known0,CalculationMethod="saved-zero-fixture". G6 targetCa[10,null].
G7 SourceCa77.777777. G8 source6known0 but predicted allnull. Other nullable properties null.
Do not fill omitted target/source/predicted values from a current profile or computed defaults.

| Ingredient/link | Plan/revision/group | OriginalName | Amount/unit | Concentration/basis/density |
| --- | --- | --- | --- | --- |
| I1/A1 | P2/R2/G1 | Saved old calcium chloride |2.25g | null/null/null |
| I2/A2 | P2/R3/G2 | Saved calcium chloride solution |3.125g |20/MassFraction/1.125 |
| I3/A3 | P2/R3/G3 | Saved lactic acid |1.234567ml |80/MassFraction/1.21 |
| I4/A4 | P3/R5/G5 | Saved frozen treatment |0.125g | null/null/null |
| I5/A5 | P8/R10/G7 | Saved Owner B treatment |0.625g | null/null/null |

All saved IngredientKind="WaterAddition",canonical/package/reference/sourceIngredient IDs null,
PropertyBasis="Explicit",StockMode="AssumedAvailable",Position10,Stage=Mash except I3StageWaterTreatment.
Correction C1: the original plan/test incorrectly used Ingredient.Stage=Sparge, which is not
permitted by the accepted ingredient CHECK. The linked water group's Kind remains Sparge;
no schema or water-group behavior changes. Codex corrects this expectation against the existing
schema and adds closed-stage admissibility coverage before the executor correction.
ManufacturerName="Saved treatment supplier" and Form="Liquid" only I2/I3; other physical
properties null. SourceRecipeVersionId matches its accepted owner/revision (OwnerARecipeVersion
or OwnerBRecipeVersion). No free stock, reservations, actual water calculations or current pricing.
Each link refers to its own new ingredient and water group with the same owner/plan/revision.
P1 intentionally has no resource snapshots. G4/G6/G8 have known-empty addition collections.

## Pure API and encodings

`CreateEquipment`, `CreateWaterProfiles`, `CreateWaterGroups`, `CreateIngredients`,
`CreateWaterAdditions` return IReadOnlyList of their corresponding persistence rows.
`EncodeEquipment`, `EncodeWaterProfile`, `EncodeWaterGroup`, `EncodeWaterAddition` return the
existing deterministic length-prefixed scalar format. Encode ALL persisted scalar columns in
physical column order (16,16,37,7fields respectively), preserving null, decimals, units, IDs,
provenance and timestamps. Reuse existing accepted `BrewPlanReadFixtureData.EncodeBrewPlanIngredient`
for new ingredient rows; do not duplicate/modify its31-field encoder.
`ComputeAdditionalTableManifests` returns exactly5tables (equipment,water_profile,water,
ingredient,addition with full physical names), ordinal TableName order, row counts and SHA256
over UTF8 row encodings sorted by ID then joined by newline without a trailing newline.
These are new-row-only hashes, NOT a manifest of the active database or combined profile.
Adding treatment lines will later extend exact base-detail ingredient lists as described in the
resource design. That future profile-aware assertion change is Codex-owned in the profile/rollout
step; do not edit existing GET tests or wire these rows into the active profile in this task.

Codex tests independent exact fixture values/IDs/context/FK/unique constraints, known-vs-null,
fresh mutable rows, physical EF scalar coverage and every scalar/nullable encoding mutation,
invariant culture/length-delimiter behavior and manifest algorithm. Minimal scaffolds compile
and return empty datasets/encodings, not the desired behavior. Record actual RED before handoff.

Gates: tool restore, dotnet format style solution IDE0011/IDE0009/IDE1006 --no-restore,
dotnet csharpier format ., scripts/check-code-style.ps1, final Release solution build --no-restore
bare-m. Then Infrastructure only --no-build --no-restore --framework net10.0, filter
FullyQualifiedName~BrewPlanResourcesFixtureCoreTests|FullyQualifiedName~BrewPlanFixtureCoreTests
(plus additional tests if added), CPU/xUnit0, processors and times recorded. No GET integration
selection because no active read path/profile changes. Report limitations: physical PostgreSQL
catalog/insert/ACL proof remains separately pending. Clean only current-step-owned evidence,
never retry previous rejected resources; no commit/push/merge by implementer.
