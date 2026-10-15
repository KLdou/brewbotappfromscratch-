# PREP-PLAN-RESOURCES-01C — Codex behavioral RED

Baseline55f9ebb905b5bd46fdfe5662287051de72a06324, feat/application primary checkout,
continuous explicit Luna High session31577e17-e018-4467-8223-3612192a31a8. Existing B DONE
exchange/hash reconciled before resuming; no partial executor or DB operation was active.

Codex reconciled the ignored draft against committed A/B and accepted physical model/typed facts.
Frozen batch tests cover31 executable cases:28 exact command/ID/scalar/type bindings, exact total
and dependency order, mutable-object independence/disposal, and disconnected/default-barrier control.
Expectations use reviewed A facts and accepted model columns, not the batch implementation.
Only minimal interface/concrete contract scaffolding returning empty NpgsqlBatch was supplied.

Initial build failed CS0411 on the nongeneric batch collection's Select; explicit
Cast<NpgsqlBatchCommand> matches the accepted existing batch tests and preserves expectations.
That compiler/setup error is not RED. After correction, tool restore, solution style
IDE0011/IDE0009/IDE1006, CSharpier and scripts/check-code-style.ps1 all exit0. Final Release
solution build --no-restore bare-m:exit0,0warnings/errors,3.93sMSBuild,
44.413seconds combined restore/style/format/check/build wall time,16logicalCPUs.

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --framework net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewPlanResourcesFixtureBatchTests' --logger 'trx;LogFileName=batch-red.trx' --results-directory .artifacts/plan-resources-batch-red -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Actual RED:exit1,31discovered/executed,30expectedbehavioralfailures,1controlpassed,0skipped,
3.126seconds wall. Failures are Assert.Equal expected28commands/actual0; disconnected batch
control passes. No compilation/setup/database-configuration error counted. No DB connection,
GET/integration suite or SQL execution selected/claimed; active read path/profile/schema unchanged.

Context7 resolve initially errored; retry resolved `/websites/npgsql_doc` and actual query
documented optional null connection/transaction, batch commands, typed parameters and default
error-barrier behavior. Current corpus is not pinned10.0.3; compilation/tests use actual pinned
Npgsql10.0.3. Links and scope are in the C plan. No fallback web lookup was needed or claimed.

Raw evidence is ignored `.artifacts/plan-resources-batch-red/`, retained until acceptance.
All prior rejected cleanup paths are excluded from future attempts. No maintenance execution,
source provenance/manifest registration, runtime query/tool adapter or commit yet. Future live
insert/constraint/ACL proof requires separately reviewed and approved maintenance.
