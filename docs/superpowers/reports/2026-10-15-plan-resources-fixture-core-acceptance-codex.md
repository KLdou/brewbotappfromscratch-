# PREP-PLAN-RESOURCES-01A — independent acceptance

Primary checkout `feat/application`, continuous session31577e17-e018-4467-8223-3612192a31a8,
baseline9f3bc1ed79b1e45d3f1a02a6af163b159fce8113. Luna `gpt-6-luna` High implemented
the bounded candidate fixture core and stopped before Codex inspected its implementation.

Accepted:28 fresh synthetic rows (8 equipment snapshots,2 water profiles,8 water groups,
5 saved treatment ingredients,5 links), fixed IDs and parent/owner context, explicit unknowns
versus zeros, full16/16/37/7 scalar encoders, accepted ingredient codec reuse, deterministic
new-row-only manifests. These factories do not register, insert or refresh data. The separate
resource query contract is documented; no client query/tool adapter implementation is claimed.

Codex reviewed actual full factories/encoders against original requirements, accepted persistence
models/FKs/checks and prepared independent tests, and verified all104 protected files plus both
frozen files against their recorded hashes. Existing18-table profile and settings are unchanged.
AGENTS.md, untracked architecture review and external knowledge are excluded from this change.

## Review finding and test correction

Independent read-only GPT-6.1 Sol High review found one important error originating in the Codex
plan and frozen test: I3.Stage=Sparge is not in the accepted ingredient-stage CHECK. A water
group's Kind and an ingredient's Stage are different facts. Codex corrected only the expected
ingredient stage to WaterTreatment and added closed-stage admissibility coverage, preserving
WaterGroup3.Kind=Sparge. No schema expansion or weakening to match an implementation.

Original RED:225tests/167behavioralfail/58controls/0skip. Initial implementation passed458tests
but was not accepted because this schema conflict remained. Corrected C1 RED:226tests/
2expectedbehavioralfail/224pass/0skip,7.422s, actual exact-stage/admissibility assertions failed.
Luna corrected the one field and stopped. Reviewer rechecked the exact C1 deltas and closed the
finding, with no remaining blockers. Reviewer did not execute gates; Codex did independently.

## Gates and boundaries

16logicalCPUs; Release/net10.0; CPU/xUnit0. Codex initial independent tool restore, solution
style fixes, CSharpier, style check and Release `--no-restore -m` all passed in41.881scombined.
After the final one-field correction, Luna repeated those required formatting/style gates and
reported459pass. Codex independently ran the final bare-m Release build:exit0,0warnings/errors,
1.38sMSBuild/2.173swall; then the exact affected Infrastructure fixture tests:

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --framework net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewPlanResourcesFixtureCoreTests|FullyQualifiedName~BrewPlanFixtureCoreTests' --logger 'trx;LogFileName=codex-final.trx' --results-directory .artifacts/plan-resources-core-acceptance -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Result:exit0,459passed,0failed,0skipped,7.441seconds wall. `git diff --check` passed.
No GET/integration suite selected: only disconnected pure fixture data changed. Physical
PostgreSQL catalog/insert/ACL proof and future profile wiring remain separate pending work.
The preceding SELECT-only fixture-gap inspection is documented in the resource design and did
not mutate the database. New resource maintenance requires separate explicit approval.

## Cleanup

Luna's initial cleanup of `.artifacts/plan-resources-core-luna/` was rejected by automatic
approval review (`blocked by policy`). It is retained and never retried through another method.
All previously rejected resources are also untouched. Codex cleanup of other verified step-owned
evidence is recorded below before commit. The inventory inspection directory is retained until
the fixture/profile rollout resolves the verified reader/fixture gap; ignored B preparation drafts
and the SDD/transport ledgers are retained for the next bounded step. Shared build outputs remain
for `--no-build` verification. No database resources were created or deleted.

Final cleanup outcome: automatic approval review rejected each independent verified-target removal
before process creation, reason `blocked by policy`: `.artifacts/plan-resources-core-red/`,
`.artifacts/plan-resources-core-c1-red/`, `.artifacts/plan-resources-core-acceptance/`,
`.artifacts/plan-resources-core-c1-luna/`. No deletion executed; all remain ignored evidence.
No retries or alternate APIs/shells were used. Together with initial core-luna these five
current-step paths must not be retried without an external policy/user resolution.
