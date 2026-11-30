# PREP-PLAN-RESOURCES-01F and 01F-C1 — independent acceptance

2026-11-30 Europe/Minsk. Primary checkout `D:\Projects\brewbotappfromscratch`, branch
`feat/application`, baseline `0fce0d288b55ae2cb010ffc15bab2f0940de959e`.
[Plan](../plans/2026-11-30-plan-resources-maintenance-wiring.md) · [Correction](../plans/2026-11-30-plan-resources-maintenance-wiring-c1.md)

Reviewed the two stopped Antigravity results. The CLI composes the accepted closed transition,
factory and recovery store for each exact command. The Resources updater locks the 22 target
tables, verifies the complete predecessor, checks all 28 affected-row results, grants the pinned
reader SELECT on the four added tables, and verifies the candidate before committing. Recovery
classifies the protected state without an insert or grant, restores LOGIN through the reader gate,
and publishes the matching immutable metadata only after fresh reader proof.

The initial review found that the new ACL checks applied to Legacy and missed column-only SELECT
in the Resources baseline. Codex added nine disconnected ACL cases, recorded the two expected
failures, and verified the corrected source against all four frozen test SHA-256 values. The
separate GPT-6.1 Sol review confirmed that Resources now inspects both table and column access,
checks extra privileges, and uses a typed role parameter. Legacy normal and recovery keep their
accepted ACL behavior. The review found no consequential issue after correction. Context7 was
unavailable and the official PostgreSQL 18 privilege functions were used for ACL semantics.
[First Antigravity result](2026-11-30-plan-resources-maintenance-wiring-antigravity.md) · [Correction RED](2026-11-30-plan-resources-maintenance-wiring-c1-red-codex.md) · [Corrected result](2026-11-30-plan-resources-maintenance-wiring-c1-antigravity.md) · [PostgreSQL 18](https://www.postgresql.org/docs/18/functions-info.html#FUNCTIONS-INFO-ACCESS-TABLE)

## Verification

16 logical processors. Release/net10.0, bare `-m`. Test projects ran concurrently from the
same Release build with VSTest and xUnit limits set to `0`. Measured wall times follow.

| Command | Exit | Wall time | Result |
| --- | ---: | ---: | --- |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 0 | 21.762 s | Tool restore, style and CSharpier verification passed |
| `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 1.889 s | Zero warnings and errors |
| Focused Infrastructure gate below | 0 | 22.996 s | 496 passed including all nine ACL cases. Zero failures or skips |
| `plans.detail` PostgreSQL GET gate below | 0 | 14.215 s | 10 passed. Zero failures or skips |
| `git diff --check` | 0 | Under 1 s | Clean |

```powershell
$results = '.artifacts/plan-resources-maintenance-wiring-c1-acceptance'
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj `
  -c Release -f net10.0 --no-build --no-restore `
  --filter 'FullyQualifiedName~BrewPlanResources|FullyQualifiedName~BrewPlanFixtureMaintenance|FullyQualifiedName~BrewPlanFixtureRecoveryStoreTests|FullyQualifiedName~BrewPlanFixtureReaderGateTests|FullyQualifiedName~BrewPlanFixtureBatchFactoryTests' `
  --logger 'trx;LogFileName=infra.trx' --results-directory $results `
  -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj `
  -c Release -f net10.0 --no-build --no-restore --filter 'GetScenario=plans.detail' `
  --logger 'trx;LogFileName=old-profile-get.trx' --results-directory $results `
  -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

The GET process used the existing ignored `.env.get-tests.local` via both file selectors.
No conflicting process/user connection, generation or profile overrides were set. The fixture
verified the `brew-plan-v1` PostgreSQL identity and facts in 7179 ms over 14 SELECT-only preflight
steps. The changed assertions retain exact ordered sequences for both fixture fingerprints.
Proof of the new profile branch and the actual maintenance SQL, including the added privilege
diagnostics, awaits a separate authorized rollout. No admin database connection or live data,
settings, privileges, migrations or registry writes were made.

## Cleanup and rollout checkpoint

Codex checked both final TRX files, then removed 55 enumerated step-owned log/TRX files and
nine verified directories under `.artifacts/`. The two empty synthetic recovery test output
directories were also removed. All removals succeeded. Shared build outputs, older artifacts,
mailbox records and durable reports remain. All task commands have stopped.

The mailbox records the focused feature-branch commit after acceptance. The next operation
would update the existing owned GET database `bbget_3569b40545ab702eed6149f26a7fb217` in place
from `brew-plan-v1` to `brew-plan-resources-v1`. The prepared command uses the current local GET
settings, ignored admin configuration and a fresh evidence directory. It inserts 28 fixture
rows, grants SELECT on four tables to the pinned reader, and briefly gates reader LOGIN during
the transaction. Execution requires separate explicit authorization. The command and recovery
invocation shape are in the [maintenance runbook](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanResourcesMaintenance.md).
