# BrewPlan fixture composition implementation plan

> Implementer: selected native Luna, `gpt-6-luna`, reasoning `high`, isolated context.
> Execute only PREP-PLAN-GET-01B; no further delegation or roadmap implementation.

**Goal:** Compose the accepted base and additional BrewPlan facts into a complete, independently
tested candidate dataset and18-table hash set without changing the active GET profile.

**Architecture:** Pure static fixture composition reuses accepted factories and full-field encoders.
Replace the three old partial BrewPlan table hashes with hashes of all combined rows; add steps and
sessions. Preserve the remaining13 table hashes. No live profile registration or database behavior.

**Tech stack:** pinned .NET10/SDK10.0.401, xUnit2.9.3, existing SHA256/row encoder.
**Sources:** original requirements §§35–39 and archive/ownership invariants, fresh-start/UI decisions,
UI read models, accepted query boundaries2026-10-13, accepted core plan/report2026-10-14 and actual
EF models/migration. Core accepted commit `1d1cf4376def1606575e40312a5dd8f9045655c1`.
Baseline `e16beb2cb63253ef2f74638bb87e749a0912d21a`, primary feat/application.

## Exact task and paths

Implement `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanFixtureProfileData.cs` from
the nonfunctional Codex scaffold. Document purpose, usage and unwired status in new
`BrewPlanFixtureComposition.md` beside it. Report
`docs/superpowers/reports/2026-10-14-brew-plan-fixture-composition-luna.md`.
Frozen tests: `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanFixtureProfileDataTests.cs`.
Only Codex changes tests/plan/RED report. Do not edit accepted core/base/IDs/encoders/manifest,
models/schema/configuration/dependencies/queries/DI/tools/settings/provisioners or other existing files.
Preserve user AGENTS deletions, untracked infrastructure review, ignored env and all databases.

Public static methods (all argument-free, fresh independent mutable EF rows on every call):

```csharp
IReadOnlyList<BrewPlanRow> CreateBrewPlans();
IReadOnlyList<BrewPlanRevisionRow> CreateBrewPlanRevisions();
IReadOnlyList<BrewPlanIngredientRow> CreateBrewPlanIngredients();
IReadOnlyList<BrewPlanStepRow> CreateBrewPlanSteps();
IReadOnlyList<BrewSessionRow> CreateBrewSessions();
IReadOnlyList<ReadTableManifest> ComputeTableManifests();
```

Base factories remain untouched. Combined counts:10plans,12revisions,16ingredients,10steps,5sessions.
Include every base and additional row exactly once, preserving its complete saved scalar facts and IDs.
Do not synthesize facts, alter accepted amounts/nulls or look up current package/recipe properties.
I10's accepted quantity is0.125g under amount>0; optional legal zeros elsewhere remain.

Use accepted full scalar BrewPlanReadFixtureData encoders on BOTH base and additional rows. For each
of these five tables: lowercase SHA256 of UTF8 newline-joined ordinally sorted encoded rows, no final
extra newline. Existing baseline13 other table manifest records remain exactly equal, including count
and hash (their historical encoding rule is different and must not be rewritten). Final table records
are unique and sorted by ordinal TableName. Repeated calls have identical values but no mutable row
sharing. No hash constants/reflection/JSON serialization or clocks/random IDs.

## Boundaries and review focus

- This composes candidate data only: no BuildExpectedManifest/source fingerprint/profile selector,
  live materializer, seed, registry/settings publishing or administrator workflow in this task.
- No database connections/SQL/grants/migrations/refresh/seed/create/drop or integration suites.
- Active16-table manifest/source fingerprint and read-only settings remain byte-identical.
- Combined18-table hashes are not hashes of the existing persistent database; don't claim live proof.
- Explicit row composition is required, rather than appending five duplicate table records or reusing
  the candidate-only hashes for combined rows. Sorting/count alone does not prove full composition.
- This is internal test tooling, no client Application contract or future tool card changes.

## Test-first and gates

- [ ] Codex freezes composition/count/exact-scalar/fresh-instance/unchanged-table/hash/order tests.
- [ ] Codex confirms successful compilation and expected behavioral RED, records evidence before handoff.
- [ ] Luna implements the full requirement, preserves frozen tests, reports conflicts to Codex.
- [ ] After last source edit: `dotnet tool restore`; `dotnet format style server/BrewBotApp.slnx
      --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`; `dotnet csharpier format .`;
      `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1`.
- [ ] One final `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m`.
- [ ] Infrastructure Release/net10.0 `--no-build --no-restore` pure filter
      `FullyQualifiedName~BrewPlanFixtureProfileDataTests|FullyQualifiedName~BrewPlanFixtureCoreTests|FullyQualifiedName~ReadDatabaseManifestTests|FullyQualifiedName~RecipeReadFixtureTests|FullyQualifiedName~EquipmentReadFixtureTests|FullyQualifiedName~UnifiedReadFixtureTests`
      with `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
- [ ] Record actual CPU/time/exits, gitdiffcheck, protected hashes, limitations and cleanup.
- [ ] Stop all commands/writes before native completion; no commit/merge/push.
- [ ] Codex independent source/requirement review, fresh gates, step-owned cleanup and focused commit.

No integration selected: active persistence reads/schema untouched. Full reader profile wiring and any
actual database maintenance remain separate concrete steps. Historical equipment maintenance consent
does not authorize another update. Later APP-PLAN-GET-01 still needs query implementation and tools.
