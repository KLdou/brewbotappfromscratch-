# PREP-EQUIP-GET-01-C4 ? Codex RED handoff

2026-10-13. Session9fd4459d-5622-4461-9329-55bf1dd8b06f, antigravity/file.
User explicitly authorized one extra round: Codex writes RED tests, Gemini implements GREEN.
BLOCKED90 was reconciled to REVIEWING91; stopped C3 source was available to Codex.
No database command/connection/update was performed. Current persistent generation remains unchanged.

## Objective and test ownership

Resolve all four requirements in [C3 review](2026-10-13-equipment-get-fixtures-review-c3-codex.md)
under [C4 plan](../plans/2026-10-13-equipment-get-fixtures.md). Original maintenance scope remains:
update only authorized current generation, preserve original13 fixture hashes/settings/identity,
add equipment12/powers6/devices3 and SELECT grants, no schema change/create/drop/refresh generation.

Codex added frozen acceptance files under Infrastructure.Tests/Postgres:
EquipmentFixtureRecoveryEvidenceTests.cs and EquipmentFixtureRecoverySafetyTests.cs.
The filesystem tests run the actual metadata store with real owned scratch files, independent saved
old/new byte images, marker hashes, corrupt/missing archives, unrelated generation drift, jointly
changed timestamps, immutable evidence and a deterministic Windows sharing failure between replacements.
The three valid recovery arrangements old/old, new/old, new/new are protected as positive controls.

Security expectations use minimal compilation scaffolding in the existing guard: empty
ValidateLoginRestoration and ValidateRollbackState methods, plus typed ownership/reader snapshots.
Recovery record adds optional successor file hash fields. These no-op bodies implement no intended
behavior; they must be implemented AND used by actual Npgsql sampling/SQL paths before acceptance.
Tests cover fresh-connection OIDs/names/server/both ownership markers/settings, rollback old/old,
all elevated role flags/memberships/ownership/ACLs, exact13 SELECT/count coverage and reader identity.
Pure success alone cannot prove probe SQL or that ALTER/marker removal uses these guards; Codex
will independently inspect actual wiring and ordering after stopped RESULT. No stubs may be committed.

Frozen file hashes and protected unrelated file hashes are in ignored
.agent-exchange/c4-red-tests-lock.json. Gemini must not alter/remove/skip/weaken Codex acceptance tests.
Existing positive tests may gain realistic saved-evidence setup, retaining their required assertions.

## Actual verification

Mandatory preparation pipeline executed successfully (exit0 for each):

```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
dotnet build server/BrewBotApp.slnx -c Release --no-restore -m
```

Final preparation build:0 errors/warnings, host16.5763406s, ProcessorCount16, bare-m.
No source edits occurred between build and tests. This is a RED preparation gate, not acceptance.

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~EquipmentFixtureRecoveryEvidenceTests|FullyQualifiedName~EquipmentFixtureRecoverySafetyTests' --logger 'trx;LogFileName=red-measured.trx' --results-directory <owned evidence> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Actual exit1:66 discovered/executed,61 failed,5 passed,0 skipped;818ms test duration,
host3.0730006s, ProcessorCount16. Eighteen failures expose current real filesystem defects;
43 are expected security assertions against deliberately empty compile scaffolds. Failure classes:
43 expected InvalidOperationException not thrown,17 expected refusal exceptions absent,1 missing
successor snapshot before stage-only crash. No compile/setup/missing-configuration/discovery failures.

First invocation completed the same66 tests but PowerShell ErrorActionPreference=Stop interrupted
stderr capture/host summary. Retried once with Continue to capture the native exit and exact timings;
red.trx and red.log retained with measured rerun. This was an evidence-capture correction, no source fix.

Previous seven-family affected pure Infrastructure filter also ran --no-build --no-restore:
EquipmentReadFixtureTests,EquipmentFixtureUpdateGuardTests,ReadDatabaseManifestTests,
RecipeReadFixtureTests,UnifiedReadFixtureTests,EquipmentFixtureMetadataStoreTests,
EquipmentFixtureRecoveryTests. Exit0:115 passed,0 failed/skipped;474ms test duration,host2.7585923s.
Same net10.0/Release,MaxCpuCount0/xUnitMaxParallelThreads0. One selected project; no independent
project to run concurrently. No broad/mutating/integration suites selected or run.

## Coordination, cleanup and next handoff

User authorized parallel preparation of next-topic requirements/tests. Documentation-only commit
`d16e43c6792904f5b50bd53e56f3601ad4949be4` contains only new pipeline rules in AGENTS.md and
agent-collaboration.md. Original11-line user AGENTS deletion remains unstaged; untracked user review
and ignored GET settings remain untouched. Earlier documentation commitc1d1f09 remains separate.

All unique filesystem test scratch directories were deleted by test Dispose; no cleanup failure.
Retain RED logs/TRX/build summaries at .artifacts/equipment-fixtures-01/codex-c4-red-b5ad094a51ce4670874c2ee7555bda78 for unresolved behavior and C4 acceptance.
Retain prior reviews/evidence/baseline. No database/role created or deleted. Source/test commands stopped
before C4 publication. Only Gemini owns assigned source after RUNNING claim; parallel Codex work
is limited to new drafts under .artifacts/equipment-query-test-drafts/, outside shared build inputs.
Topic2 implementation waits for previous acceptance/gates/cleanup/focused commit; drafts are not RED.
