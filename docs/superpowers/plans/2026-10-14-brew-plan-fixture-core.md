# PREP-PLAN-GET-01A — isolated fixture facts and full-field encoding

Date2026-10-14. One Gemini assignment, then user-selected Luna after stopped/reconciled handoff.
Baseline f968747ac1ec2dda1125755518999b7b08cef483; primary feat/application, no worktree.

Goal: a complete, independently tested candidate dataset for the agreed BrewPlan list/detail slice,
including current/explicit-old revisions and detail-only actual-session link. This is fixture preparation,
not implemented queries or authorization to mutate/provision the persistent database.
Equipment/water, calculators/reservations, actual usage/measurements/events and runtime tools are excluded.
Sources: original requirements §§35–39, fresh-start/UI decisions and UI read models, accepted plan
2026-10-13-brew-plan-queries-next-step.md, actual rows/configurations and physical session/frozen FK.

## Isolation and exact files

Create only `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanReadFixtureData.cs`
and optional `BrewPlanFixtureIds.cs`, plus `BrewPlanFixtureCore.md` beside them.
Codex owns frozen `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanFixtureCoreTests.cs`.
Report `docs/superpowers/reports/2026-10-14-brew-plan-fixture-core-antigravity.md`.
No edits to ReadFixtureData/Ids/Manifest/Program, active manifests, predecessor snapshots, updater,
registry/settings/provisioner, application queries, schema/models/configuration/dependencies or old tests.
These new files are NOT wired into the active16-table fixture profile or its source fingerprint.
No database connection/SQL, integration suite, refresh/migration/seed/grants/create/drop or cleanup of DBs.
No commit/merge/push/agent launch. Preserve dirty user AGENTS.md and untracked infrastructure review.
One bounded assignment only; any material remaining correction transfers to Luna after stopped review.

## Public fixture utility contract

All methods static; fresh independent row instances on each factory call:

```csharp
IReadOnlyList<BrewPlanRow> CreateBrewPlans();
IReadOnlyList<BrewPlanRevisionRow> CreateBrewPlanRevisions();
IReadOnlyList<BrewPlanIngredientRow> CreateBrewPlanIngredients();
IReadOnlyList<BrewPlanStepRow> CreateBrewPlanSteps();
IReadOnlyList<BrewSessionRow> CreateBrewSessions();
string EncodeBrewPlan(BrewPlanRow row);
string EncodeBrewPlanRevision(BrewPlanRevisionRow row);
string EncodeBrewPlanIngredient(BrewPlanIngredientRow row);
string EncodeBrewPlanStep(BrewPlanStepRow row);
string EncodeBrewSession(BrewSessionRow row);
IReadOnlyList<ReadTableManifest> ComputeAdditionalTableManifests();
```

The five factories contain ONLY additional rows (8/10/10/10/5), not old base rows. No clock/random
values, hidden state, file writes or auto-loading current entities. Synthetic saved facts below are
explicit test data, not fallbacks for unknown application facts. Unless specified optional fields=null;
CurrentCalculationId and CalculationPolicyId=null. Existing accepted owner/version/operation/global
canonical IDs may be reused, without modifying their fixtures.

## Exact dataset

ID format `0000000f-0000-0000-0000-000000000001` for planP1; P2..P8 suffix2..8.
Revisions prefix`00000010`, ingredients`00000011`, steps`00000012`, sessions`00000013`;
decimal suffixes1..10 (sessions1..5), each twelve digits. These IDs do not collide with accepted fixtures.
Base timestamp B=`2026-10-13T09:00:00Z`; all CreatedAt=B, unless specified. Root concurrency1.
OwnerA=P1..P7, OwnerB=P8; source recipe versions existing owner-specific ReadFixtureIds values.
SourceRecipeName=`Saved Owner A Source` / `Saved Owner B Source`, independent of current source name.

| Plan | Name | Status | Schedule | Current/frozen revision | UpdatedAt |
| --- | --- | --- | --- | --- | --- |
| P1 | Fixture BrewPlan %_!\ literal | Draft | Unscheduled, all optional schedule=null | R1/null | B+20min |
| P2 | Fixture BrewPlan Same Name | Planned | Date,2026-10-20,null,Europe/Minsk | R3/null | B+20min |
| P3 | Fixture BrewPlan Historical | Started | Instant,2026-10-13,2026-10-13T08:00Z,Europe/Minsk | R5/R5 | B+40min |
| P4 | Fixture BrewPlan Fermenting | Started | Unscheduled | R6/R6 | B+50min |
| P5 | Fixture BrewPlan Packaging | Started | Unscheduled | R7/R7 | B+60min |
| P6 | Fixture BrewPlan Completed | Completed | same Instant tuple asP3 | R8/R8 | B+70min |
| P7 | Fixture BrewPlan Cancelled | Cancelled | Date,2026-10-13,null,Europe/Minsk | R9/R9 | B+80min |
| P8 | Fixture BrewPlan Same Name | Planned | same Date tuple asP2 | R10/null | B+90min |

FrozenAt=B+5min forP3..P7, null otherwise; P7 ArchivedAt=B+1day, others null.
P3 Notes=`Saved historical plan notes`, others null. All schedules preserve DateOnly/UTC/zone separately.

R1->P1 number1; R2/R3->P2 numbers1/2; R4/R5->P3 numbers1/2; R6..R9->P4..P7 number1;
R10->P8 number1. SourceRecipeVersionId follows root; OperationId existing owner-specific operation.
NameSnapshot=`Saved Revision N` where N is row suffix1..10, distinct from root Name.
R3 known targets: volume25000.5 Packaged, Og12.5/Fg3.125 Brix, Abv4.75%, Ibu38.125,
Color8.5EBC, Efficiency75.25% MashExtraction; BeerStyleId existing BohemianPilsnerStyle.
R5 boundary targets: volume0 IntoFermenter, Og0/Fg0/Abv0/Ibu0/Color0, Efficiency0 IntoFermenter,
BeerStyleId=null. Other revisions all targets/style=null. Zero volume is allowed by actual >=0 CHECK;
paired basis fields stay co-null/non-null. These are synthetic storage boundaries, not calculator output.

Two ingredients each for(R2,R3,R4,R5,R10), suffixpairs(1,2),(3,4),(5,6),(7,8),(9,10).
Each pair Position1/1; Stage Mash forodd, Boil foreven; SourceRecipeVersionId follows revision.
CreatedAt=B, StockMode=Tracked, PropertyBasis=Explicit unless stated.
Odd rows: Canonical PilsnerMalt, IngredientKind=Malt, Unit=g, OriginalName=`Saved Malt N`.
Amounts I1=5000,I3=4500.123456,I5=4000,I7=4800.25,I9=3000.
I3 declared IngredientKind=Adjunct (stored declaration differs from canonical kind), ManufacturerName=
Saved Plan Malt, CountryOfOrigin=Synthetic Origin, Form=Grain,CropYear2025,ColorEbc3.125,
ExtractPercent79.125/ExtractBasis DryBasis,MoisturePercent4.25,GrainState=Milled.
Even I2/I6/I8: Canonical SaazHop, IngredientKind=Hop, Unit=g, OriginalName=`Saved Hop N`;
amounts50/55/60.5; AlphaAcidPercent4.5/3.5/0 respectively. I4: Canonical=null, IngredientKind=null,
UnmappedPackageId=OwnerAUnmappedPackage, OriginalName=Saved Unmapped Addition,Amount125.125,Unit=g,
PropertyBasis=Package,ConcentrationPercent50/ConcentrationBasis MassFraction,DensityGPerMl0.812345.
I10: Canonical=null,IngredientKind=null,UnmappedPackageId=OwnerBPackage,OriginalName=Saved Unknown Addition,
Amount0.125,Unit=g,PropertyBasis=Unknown,StockMode=AssumedAvailable. Other properties/references=null.
Codex acceptance amendment: the original I10 Amount0 expectation overlooked the additional physical
`ck_brew_plan_ingredient_positive_quantity` CHECK (`amount > 0`), present in the initial migration.
Use a small explicit positive quantity; unknown identity/properties stay null. Preserve legal zero
revision targets, alpha-acid, temperature and duration cases. Correct tests before the scalar fix,
record actual RED and retain the original frozen hash/evidence. No schema change is authorized.
Current package mapping must not rewrite these saved null canonical facts.

Two steps for each same revision/pair; each Position1/1; even ParentStepId=previous odd step;
IngredientId=matching ingredient suffix. Odd Kind=Timed,Name=`Saved Step N`,DurationSeconds1800;
even Kind=Action,Name=`Saved Step N`,DurationSeconds=null. Other optional fields=null except:
S3 Duration3600,RelativeOffset0,TempMin65/Max65,PhMin5.2/Max5.4,ExpectedMeasurement Density,
Description=Saved current mash; S4 Duration0,RelativeOffset0 (zero retained); S7 TempMin0/Max0;
S8 ExpectedMeasurement Temperature. All SourceStepId=null, CreatedAt=B. No negative relative offset:
actual CHECK requires>=0. Kind is the accepted Action/Timed vocabulary, not invented Mash/Boil types.

Sessions1..5->P3..P7, statuses Brewing/Fermenting/Packaging/Completed/Cancelled, exact root frozen IDs.
StartedAt=CreatedAt=B+5min, UpdatedAt=B+90min,ConcurrencyVersion1,Name/InternalNotes/PublicNotes=null,
RemindersEnabled=true exceptsession5=false. Session4 CompletedAt=B+60min,ArchivedAt=B+2days;
session5 CancelledAt=B+75min; other terminal/archive fields=null. No usage/measurement/event rows.

## Full-field encoding and tests

Explicit scalar properties in actual PostgreSQL column order, including every nullable field.
Use accepted DeterministicRowEncoder (record separator, invariant decimals, UTC, DateOnly, null distinct).
No navigation fields/reflection/JSON/ToString row serialization in production encoders. No changes to
the common encoder. Null input should throw ArgumentNullException.
ComputeAdditionalTableManifests has five table manifests, each SHA256(UTF8(join newline of ordinally
sorted encoded rows))), rowCount and lowercase hex; it never publishes active manifest or registry.
Returned mutable EF rows are recreated on each call, not shared static fixture instances.

Codex prepares count/graph/status/schedule/revision/snapshot/value/ordering tests and full scalar/null
hash coverage from the schema before Gemini implementation. Actual RED must be recorded, not failed
compilation/setup. Frozen tests may not be edited/skipped/weakened; report requirement conflicts.
Green is checked against the dataset/constraints and source, not sufficient by itself.

Mandatory final pipeline after last edit: tool restore; dotnet format style solution IDE0011 IDE0009
IDE1006 --no-restore; dotnet csharpier format .; scripts/check-code-style.ps1; one Release solution build
--no-restore with bare -m. Only selected Infrastructure pure tests BrewPlanFixtureCoreTests plus existing
ReadDatabaseManifestTests/RecipeReadFixtureTests/EquipmentReadFixtureTests/UnifiedReadFixtureTests,
Release/net10.0 --no-build --no-restore, MaxCpuCount0/xUnit.MaxParallelThreads0. Record CPU/time/exits.
No integration selected: no live read path changes. Preserve source fingerprint/current16-table manifest
and protected user/env hashes; run git diff --check. Report all writes/commands stopped before RESULT.

After review/acceptance/cleanup/focused fixture commit, record hash before the next handoff. Switch to
user-selected Luna for further implementation; no second Gemini assignment. Later profile wiring/live
hashing and any database refresh are separately planned/authorized. This utility does not claim live
PostgreSQL coverage or ready BrewPlan scenarios and needs no artificial tool card for an internal fixture.
