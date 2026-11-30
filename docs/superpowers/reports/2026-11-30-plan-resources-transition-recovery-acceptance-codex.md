# PREP-PLAN-RESOURCES-01E and 01E-C1 — independent acceptance

2026-11-30 Europe/Minsk. Primary checkout `D:\Projects\brewbotappfromscratch`, branch
`feat/application`, baseline `7deea3cc4353167070cff0cd0da9dc2eb73e2589`.
[Original plan](../plans/2026-10-15-plan-resources-transition-recovery.md) · [Correction plan](../plans/2026-11-30-plan-resources-transition-recovery-c1.md)

Codex reviewed the exact working-tree changes after both stopped Antigravity results. The
closed definitions pin the two transitions, and the resource path recognizes exact baseline
and candidate facts, verifies source and target hashes and carries them into the same recovery
marker family. File recovery retains six validated immutable images and restores or publishes
only checked synthetic metadata. Legacy guard entry points, scalar encoding and append behavior
are preserved.

The separate GPT-6.1 Sol High review found the UTF-8-only replacement incompatible with
settings the reader accepts with UTF-16 or UTF-32 BOMs. Codex reproduced all four cases.
Antigravity corrected the encoding detection and replacement. The follow-up review found the
issue resolved and no consequential findings. Codex also verified all three frozen test SHA-256
values after the correction and examined the stopped reports and the scope of the final diff.
[Initial Antigravity report](2026-11-30-plan-resources-transition-recovery-antigravity.md) · [Correction RED](2026-11-30-plan-resources-transition-recovery-c1-red-codex.md) · [Correction Antigravity report](2026-11-30-plan-resources-transition-recovery-c1-antigravity.md)

## Final independent verification

16 logical processors. Release/net10.0. Bare `-m` and VSTest and xUnit concurrency set to `0`.
Measured wall times per command follow.

| Command | Exit | Wall time | Result |
| --- | ---: | ---: | --- |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 0 | 22.754 s | Tool restore, style verification and CSharpier check passed |
| `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 1.792 s | Zero warnings and errors |
| Focused Infrastructure gate below | 0 | 22.606 s | 159 passed, zero failures and skips |
| `git diff --check` | 0 | Under 1 s | Clean |

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj `
  -c Release -f net10.0 --no-build --no-restore `
  --filter 'FullyQualifiedName~BrewPlanResourcesTransitionTests|FullyQualifiedName~BrewPlanResourcesRecoveryTests|FullyQualifiedName~BrewPlanResourcesRecoveryAdditionalTests|FullyQualifiedName~BrewPlanFixtureMaintenanceGuardTests|FullyQualifiedName~BrewPlanFixtureRecoveryStoreTests|FullyQualifiedName~BrewPlanFixtureMaintenanceExtraTests|FullyQualifiedName~BrewPlanFixtureReaderGateTests' `
  --logger 'trx;LogFileName=transition-recovery-c1-acceptance.trx' `
  --results-directory .artifacts/plan-resources-transition-recovery-c1-acceptance `
  -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

TRX confirmed all 85 Legacy controls and 74 resource cases passed, including all four cases
for byte-exact preparation, publication and rollback with BOM-marked UTF-16 and UTF-32 LE/BE.
The targeted integration policy selected zero integration tests. These changes cover pure
guards and synthetic-file recovery. The updater/CLI and the live resource profile are separate
steps. No application database, live settings, registry, privileges or fixture data changed.

## Cleanup and checkpoint

After verifying the final TRX, Codex removed 31 enumerated step-owned log/TRX files and
eight directories from six verification runs, and removed the two empty step-owned synthetic
test output directories. All removals were verified. Cleanup returned zero failures.
Earlier artifacts, shared build outputs, control records and the durable reports were preserved.
All task build and test commands have finished.

Acceptance covers transition validation and file recovery. The mailbox records the focused
feature-branch commit hash after staging and committing the reviewed files. Unrelated local
changes stay outside the commit. The next preparation step is updater/CLI wiring with
profile-aware exact GET assertions. Actual fixture publication requires separate approval.
