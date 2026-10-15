# PREP-PLAN-RESOURCES-01B — Codex behavioral RED

Baseline `a5b85720ee03e5ad80c8332b17d4ab45cd774a66`. Codex integrated the previously isolated
B drafts only after A stopped, passed independent review/gates and was committed with its hash
recorded in the exchange. Tests derive expectations from the reviewed22-table contract, fixed
literal counts/IDs and the accepted codecs/fixtures, not B implementation output.

Prepared seven composition and eight projection/argument cases. Minimal scaffolds return empty
candidate data and ID-only scalar projections, sufficient to compile without implementing the
intended behavior. Expected failures are missing full fixture facts/manifests and SQL scalar
fields; four explicit null-argument controls already pass.

One initial build failed xUnit2013 because a test checked one SELECT via Assert.Equal(1,count).
Codex replaced it with Assert.Single on the same matches, preserving semantics. That compilation
failure is not RED evidence. Final tool restore, solution style IDE0011/IDE0009/IDE1006,
CSharpier and scripts/check-code-style.ps1 all passed. Final Release solution build
`dotnet build server/BrewBotApp.slnx -c Release --no-restore -m`:exit0,0warnings/errors,
2.25sMSBuild; formatting/build combined47.783swall on16logicalCPUs.

Actual RED command:

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --framework net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewPlanResourcesFixtureCompositionTests|FullyQualifiedName~BrewPlanResourcesFixtureProjectionTests' --logger 'trx;LogFileName=composition-red.trx' --results-directory .artifacts/plan-resources-composition-red -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Result:exit1,15discovered/executed,11expectedbehavioralfailures,4passed,0skipped,
8.721seconds wall. Failures cover seven missing/empty combined-dataset/manifest behaviors and
four incomplete real-provider SELECT projections. No setup/configuration failure counted.
No active profile/shared GET read path or schema changes; no DB connection or integration suite
selected. SQL translation is disconnected and does not prove real PostgreSQL execution.

Frozen tests: BrewPlanResourcesFixtureCompositionTests.cs and
BrewPlanResourcesFixtureProjectionTests.cs, both under Infrastructure.Tests/Postgres.
Raw evidence remains ignored `.artifacts/plan-resources-composition-red/` until acceptance.
Implementer scope/report/gates are exact in the B plan. All prior rejected cleanup paths remain
retained and must not be retried. No runtime adapter, DB maintenance or roadmap expansion.
