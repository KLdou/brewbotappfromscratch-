# PREP-PLAN-RESOURCES-01D — Codex behavioral RED

Baseline8ccc04884ea175058ba28cc20dae6f6efd5ff388; feat/application primary checkout,
continuous explicit Luna High session31577e17-e018-4467-8223-3612192a31a8. C stopped,
accepted, independently gated/cleaned-or-rejection-recorded and committed before D integration.

Codex tests use the existing public profile APIs and literal new ID, so no production selector
stub or source fingerprint was changed before RED. They cover closed profile routing, exact22
tables/schema/migrations, supplied fact hashing, full13file source closure, explicit null/cancel
behavior, synthetic settings roundtrip, exact predecessor/source-only v1 metadata evolution,
CLI source drift and protected snapshot filenames. Existing drift cases remain intact. New GET
negative-profile control/catalog entry is frozen for the subsequent read-only integration gate.

Exact old v1 JSON copied before implementation to brew-plan-fixtures.pre-resources.manifest.json,
SHA256 e8829b127456891fc5e8553c5ed6dce98515307d51f97d318fb29619a1da8f13. It is frozen evidence,
not an active settings change. Only the current v1 source fingerprint may change during D;
all18table content facts/hash, schema/migrations and baseline snapshot remain exact.

Initial executable26case RED yielded13fail/13pass. Codex then moved Profile() resolution before
the null-connection Throws assertion so an absent profile is asserted directly rather than wrapped
as a misleading exception-type mismatch. No expected behavior changed. Final tool restore,
solution style IDE0011/IDE0009/IDE1006, CSharpier and style check all exit0. Final solution
Release --no-restore bare-m build:exit0,0warnings/errors,2.07sMSBuild,
41.747scombined format/buildwall,16logicalCPUs.

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --framework net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewPlanResourcesFixtureProfileTests|FullyQualifiedName~ReadFixtureSourceDriftTests' --logger 'trx;LogFileName=profile-frozen-red.trx' --results-directory .artifacts/plan-resources-profile-red -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Final frozen RED:exit1,26discovered/executed,13expectedbehavioralfailures,13controls passed,
0skipped,11.050seconds wall. Eight missing-resource-profile assertions, one missing source-only
v1 provenance evolution, two unsupported new CLI profile generations and two unprotected new
snapshot filename overwrites in isolated mirrors. All are explicit assertion failures, not
compilation, configuration or missing-file setup failures. No actual protected asset overwritten.

No DB connection/GET suite selected during this RED; tests use pure manifest generation and
synthetic isolated files, no admin/config fallback. After implementation, changed shared routing/
source/settings code requires all12cataloged GET scenarios (82method names including2fixture
profile controls) against the unchanged current brew-plan-v1 store with SELECT-only reader.
Target22table positive live verification remains pending separately approved maintenance.

Raw evidence `.artifacts/plan-resources-profile-red/` retained until acceptance; new settings and
mirror helper resources cleaned by their owned-test lifecycle. Previously rejected paths are
untouched. No database update, schema mutation, client query implementation, commit or push yet.
