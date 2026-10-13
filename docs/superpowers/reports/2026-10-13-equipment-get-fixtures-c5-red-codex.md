# PREP-EQUIP-GET-01-C5 ? Codex RED handoff

2026-10-13. Session9fd4459d-5622-4461-9329-55bf1dd8b06f; same Gemini, antigravity/file.
User explicitly authorized one further round after C4 findings. Exactly C5, no retry reset/round6.
C4 stopped RESULT94 is preserved, REVIEWING95; [C4 review](2026-10-13-equipment-get-fixtures-review-c4-codex.md)
records actual uncovered requirements and independent real filesystem reproductions. No DB update.

## Boundary and tests

Read full [C5 plan](../plans/2026-10-13-equipment-get-fixtures.md). Codex added
EquipmentFixtureRecoveryBootstrapTests.cs:31 cases covering read-only evidence validation, anchoring
baseline timestamps to archived old entry rather than maintenance marker/current metadata, complete
marker/archive loss, pre-preparation refusal with zero file changes, exact live byte identity,
unauthorized postimage fields even with matching saved SHA, wrong evidence references, fresh directory
ownership and valid DbCommitted bootstrap/historical archive positive controls.

Minimal compile scaffolding only: EquipmentFixtureValidatedRecovery record, IEquipmentFixtureMetadataStore
ReadValidatedRecoveryAsync signature with current null result in store; ValidateFreshEvidenceDirectory
no-op. Implement and wire both to actual flow; remove RED comments/placeholders. No intended behavior
was implemented by Codex. Previous frozen C4 tests remain bit-identical; all181 previous tests pass.

Actual caller requirements still need independent inspection: the evidence read boundary must precede
recovery ALTER and rollback marker removal; baseline comes from archived old bytes; reader identity
is sampled via readerConn, actual current database/user, not admin/expected catalog name lookups.
The store alone publishes MetadataPrepared after durable successor preparation. No test-driven legacy
fallback. Passing isolated guards is insufficient; original function/real SQL and caller ordering matter.

Frozen test/protected/fixture hashes: ignored .agent-exchange/c5-red-tests-lock.json. Do not edit/remove/
skip/weaken Codex test files. Existing older positive test setup may be updated to meet strict evidence
requirements; never retain unsafe production behavior to satisfy obsolete setup. Retain root README
restoration and narrow -text predecessor attribute exactly. Git clean-filtered object bytes independently
match archive SHA84d00211d08670f3b67e01f11c7033a1e2a5a1d8e76c8a89cddf8fbe3ac51b7a; index/HEAD unchanged.

## Actual preparation verification

All mandatory preparation commands executed exit0:

```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
dotnet build server/BrewBotApp.slnx -c Release --no-restore -m
```

Build0 errors/warnings; host11.3943207s, ProcessorCount16, bare-m. No source edits between
build and selected tests. This is RED preparation, not acceptance/final feature commit.

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~EquipmentReadFixtureTests|FullyQualifiedName~EquipmentFixtureUpdateGuardTests|FullyQualifiedName~ReadDatabaseManifestTests|FullyQualifiedName~RecipeReadFixtureTests|FullyQualifiedName~UnifiedReadFixtureTests|FullyQualifiedName~EquipmentFixtureMetadataStoreTests|FullyQualifiedName~EquipmentFixtureRecoveryTests|FullyQualifiedName~EquipmentFixtureRecoveryEvidenceTests|FullyQualifiedName~EquipmentFixtureRecoverySafetyTests|FullyQualifiedName~EquipmentFixtureRecoveryBootstrapTests' --logger 'trx;LogFileName=red.trx' --results-directory <owned evidence> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Actual exit1:212 discovered/executed,184 passed,28 failed,0 skipped/errors/aborted. Previous181 all pass;
new Bootstrap31 has28 expected failures/3 positive controls pass. Eight failures expose existing real
filesystem behavior;20 enforce missing read-boundary/fresh-directory scaffold behavior. No compilation,
setup, configuration or discovery failures. Host4.0455909s, CPU16, MaxCpuCount0 and
xUnitMaxParallelThreads0, one selected project. No independent project to parallelize.
Evidence `.artifacts/equipment-fixtures-01/codex-c5-red-4a4e1a5f197d4328a51147be3eef4b16` contains build/red logs/TRX/timings.

## Preservation, cleanup and parallel preparation

No live PostgreSQL connection, seed/grant/migration/create/drop/cleanup commands or mutating/round-trip
suites. Current generation/settings remain unchanged. All unique filesystem test scratch disposed;
no cleanup failure. Retain RED/C4/prior evidence and baseline until defects are resolved/accepted.
No task test/build process remains before handoff. No source implementation commit/merge/push.

Parallel Codex owns only new equipment-query drafts under .artifacts/equipment-query-test-drafts/.
Provisional fixtures were copied there while C4 was STOPPED; these are reference data, not acceptance
of maintenance, and must be reconciled after acceptance. During C5 RUNNING no partial source reading,
shared source/project/build/HEAD/assignment changes or second executor task. Equipment implementation
still waits for maintenance acceptance/cleanup/commit. User confirmed future BrewPlan equipment/water
is a separate following step; SessionReference remains in detail only. All other query roadmap deferred.
