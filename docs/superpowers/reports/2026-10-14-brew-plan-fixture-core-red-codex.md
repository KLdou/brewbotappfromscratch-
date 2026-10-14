# PREP-PLAN-GET-01A — Codex RED handoff

Date2026-10-14. Session31577e17-e018-4467-8223-3612192a31a8, Antigravity/file;
one Gemini assignment, then explicitly selected Luna. Primary feat/application, baseline
f968747ac1ec2dda1125755518999b7b08cef483. Previous DONE109/STOP/session archived and reconciled;
user resumed work. Existing file transport retained; no CLI/API/UI agent launch.

Original next scope: BrewPlan list/detail with current or explicitly selected old revision, optional
detail-only actual-session reference, no equipment/water or actual measurements/usage/calculators.
This bounded prerequisite adds only isolated candidate fixture factories and full-field encoders.
[Plan](../plans/2026-10-14-brew-plan-fixture-core.md) pins exact8/10/10/10/5 additional rows,
IDs, fields, null/zero semantics, schedule and revision/session anchors, checks and exclusions.
It does not implement query scenarios, wire the active fixture profile or authorize DB maintenance.

Requirements/UI decisions, actual EF rows/configurations and physical frozen-session FK were reviewed.
Resolved draft mistakes: Step.Kind is Action/Timed/Wait/Measurement/Heating/Fermentation; relative offset
must be nonnegative; zero plan targets/ingredient amounts are allowed by actual >=0 CHECK constraints.
Source version/owner/plan/revision context and archived session remain distinguishable.

Codex wrote232 pure cases in BrewPlanFixtureCoreTests before implementation:

- Exact43 candidate-row cases plus counts, status/schedule/owner/frozen/source graph, known/unknown
  targets, immutable ingredient descriptions/properties, step parents and terminal/archive times.
- Fresh row-instance checks for all five factories.
-106 scalar change cases,55 nullable cases, five full field-order cases and five null-row guards.
  Encoding inputs use distinct per-column values so swapping two same-type fields is observable.
- Five metadata controls confirm the independently transcribed columns match actual EF scalar sets.
- Additional five-table manifests compare against independent schema-order encoding/hashing.

The fixture core class is only a compile scaffold: factories/manifests return empty collections and
encoders empty strings. It implements no intended behavior and is not accepted/committed as functionality.
An initial build had three xUnit analyzer diagnostics in Codex tests; these were corrected before RED.
Compilation failure is not counted as RED. All final diagnostics are clean.

```powershell
dotnet csharpier format server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanFixtureCoreTests.cs
dotnet build server/BrewBotApp.slnx -c Release --no-restore -m
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewPlanFixtureCoreTests' --logger 'trx;LogFileName=freeze-red.trx' --results-directory <red-evidence> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~ReadDatabaseManifestTests|FullyQualifiedName~RecipeReadFixtureTests|FullyQualifiedName~EquipmentReadFixtureTests|FullyQualifiedName~UnifiedReadFixtureTests' --logger 'trx;LogFileName=existing-controls.trx' --results-directory <red-evidence> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Final build exit0, zero errors/warnings, host2.354s, bare-m; actual logical processors16.
RED exit1:232 discovered,227 expected assertion failures,5 metadata controls pass,0 skips; host7.079s.
Existing controls exit0:39 passed,0 failed/skipped, host3.295s. Only affected pure Infrastructure tests.
No integration selected: active read path/profile/schema did not change. No DB connection, SQL,
admin/settings mutation, provisioning/refresh/migration/seed/grant/create/drop or database cleanup.
Existing16-table manifest/source fingerprint and protected user/env files remain unchanged.

Evidence retained in ignored `.artifacts/brew-plan-fixture-core/codex-red-ac628577cb60454ebd7cd02ac2279a86`.
Frozen test and protected file hashes: `.agent-exchange/plan-fixture-core-red-lock.json`.
Gemini may not edit/weaken/skip frozen tests or expand scope; report requirement conflicts instead.
All factory/encoder facts must match the plan beyond successful tests. Live FK/SQL proof and integration
into a future GET fixture profile remain separate later work, not claimed here.
No library documentation question arose in this pure preparation; no Context7 lookup is claimed.
Executor uses resolve-then-query against pinned versions when a library question arises.

No implementation assignment was previously published for this step. Codex source/test commands
stopped before READY; source ownership transfers only when Gemini claims the exact fresh assignment.
During RUNNING Codex may prepare only disjoint ignored plan-query drafts, with no shared builds/source
or partial implementation reading. After first stopped handoff/review, any correction/next task uses
user-selected Luna, not another Gemini assignment. No main merge or push.
