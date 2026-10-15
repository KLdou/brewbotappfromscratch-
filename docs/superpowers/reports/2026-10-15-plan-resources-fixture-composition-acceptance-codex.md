# PREP-PLAN-RESOURCES-01B — independent acceptance

Baseline a5b85720ee03e5ad80c8332b17d4ab45cd774a66; primary `feat/application` checkout;
continuous explicit Luna High session31577e17-e018-4467-8223-3612192a31a8. A was accepted,
cleaned or rejection-recorded and committed before the bounded B assignment. Luna stopped all
writes/commands before Codex inspected its actual source.

Accepted: fresh full21ingredient composition preserving the accepted16facts and adding5;
22 unique ordinally sorted table manifests, preserving all17 unaffected predecessor manifests;
full21ingredient SHA rather than a new-only subset; four untracked same-field scalar projections
covering16/16/37/7 columns. Existing active profiles, manifests/fingerprints/settings, schema,
Application contracts and tool adapters are unchanged. No DB connection or SQL execution occurs.

Codex compared actual implementation with original requirements/models, accepted A facts and
the B contract, including exact hash construction, unknowns, complete fixed-table inventory and
absence of joins/filters/tracking. Independent GPT-6.1 Sol High read-only review found no source
blockers and confirmed the tests meaningfully protect full composition and scalar mappings.

## Scope/report reconciliation

Luna edited the protected old BrewPlanFixtureComposition.md instead of the allowlisted new
BrewPlanResourcesFixtureComposition.md. Its handoff claim that protected files were unchanged
was therefore inaccurate for that document. Codex's full768-file hash check detected it before
acceptance. After the stopped handoff, Codex trivially restored the old document to its exact
recorded hash and wrote the intended new adjacent document. No source behavior changed and no
protected-file mismatch remains. The historical implementer report is annotated with this result.

All768 protected-file and both frozen-test hashes match after reconciliation, including the user
AGENTS.md change, untracked architecture review/external inputs, current settings, accepted A and
all existing tracked source. Unrelated user changes stay excluded from the commit.

## Actual gates

RED:15total,11expectedbehavioralfailures,4controls,0skip,8.721swall; clean Release0W0E.
The initial xUnit2013 assertion-style build error was corrected before RED and is excluded.
Luna subsequently ran required formatting/style gates and the final bare-m Release build0W0E,
then251passed. With final source unchanged, Codex independently ran:

```powershell
dotnet build server/BrewBotApp.slnx -c Release --no-restore -m
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --framework net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewPlanResourcesFixtureCompositionTests|FullyQualifiedName~BrewPlanResourcesFixtureProjectionTests|FullyQualifiedName~BrewPlanResourcesFixtureCoreTests|FullyQualifiedName~BrewPlanFixtureProjectionTests' --logger 'trx;LogFileName=composition-final.trx' --results-directory .artifacts/plan-resources-composition-acceptance -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Final build:exit0,0warnings/errors,1.69sMSBuild/2.123swall. Tests:exit0,251passed,0failed,
0skipped,7.831swall. CPU16, Release/net10.0, CPU/xUnit0. `git diff --check` passed.
No GET/integration selection because no active/shared database read path changed. Disconnected
real-provider SQL translation is not physical PostgreSQL proof. Insertion, ACLs, profile source
provenance/registration and actual fixture maintenance remain separately pending; database
maintenance requires explicit approval of the concrete reviewed operation. No DB resources were
created/dropped and no runtime feature completeness is claimed by this preparation commit.

## Cleanup

Luna created no execution artifacts. Codex selected only this step's exact12RED and3acceptance
files for cleanup after acceptance; result is recorded below before commit. All earlier rejected
paths remain untouched. Ignored C preparation drafts remain outside build inputs and are not
verified RED. Inventory evidence is retained until rollout; shared build outputs and coordination
ledgers are retained. No credentials were printed or staged.

Final cleanup result: automatic approval review rejected removal of the exact12RED files in
`.artifacts/plan-resources-composition-red/` and exact3acceptance files in
`.artifacts/plan-resources-composition-acceptance/`, before process creation, reason
`blocked by policy`. No deletion executed. Both directories and all15files remain ignored;
no alternate methods or retries. They join the previously rejected paths for future retention.
