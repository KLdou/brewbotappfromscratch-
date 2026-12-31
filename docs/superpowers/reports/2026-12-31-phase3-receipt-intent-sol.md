# P3-RECEIPT-INTENT — native Sol handoff, 2026-12-31

Status: **ready for Codex integration/review**. Authority: scoped parallel assignment, base
`7388fdb`; the trusted Pilsner fixture is from the base Phase 3 inventory-dialogue suite.

## Deliverables

- `InventoryReceiptIntent.cs` → `server/src/BrewBotApp.Application/Communication/Recovery/`.
- `InventoryReceiptIntentTests.cs` → `server/tests/BrewBotApp.Application.Tests/Communication/Recovery/`.
- This report → `docs/superpowers/reports/`. Harness and evidence remain in ignored scratch.

`Matches` requires an entire affirmative purchase utterance, exact trusted name and nonempty ID,
exact amount and lowercase Latin proposal unit code, compatible kind if supplied, and no date.
Utterance aliases are case-insensitive; decimal separators are invariant and quantities must meet
the existing receipt storage bounds. No unit conversion is allowed to satisfy proposal equality.
Ordinary spaces and one terminal period are permitted; trusted names are limited to 128 UTF-16
code units of letter/digit tokens with single spaces or internal ASCII hyphens. Text is limited
to 256 code units. Unsupported or ambiguous text returns false, not a denial of user intent.
This is evidence only; callers still own authorization, freshness, routing and receipt constraints.

## Evidence

SDK `10.0.401`, target `net10.0`, 16 logical CPUs. Harness linked only the two deliverables and
compiled UTF-8 source snapshots from `git show 7388fdb:<path>`. Package versions came from the
base central package file. The only restore source was an empty local directory inside the
harness, so packages were resolved from the existing NuGet cache; project-local
`RestoreLockedMode=false` and `NuGetAudit=false` kept shared files unchanged.

From `.artifacts/p3-intent-sol/harness`:

- `dotnet restore IsolatedReceiptIntent.Tests.csproj --source <absolute harness/OfflineSource>`
- `dotnet test IsolatedReceiptIntent.Tests.csproj --no-restore --disable-build-servers --logger 'trx;LogFileName=<batch>.trx' --results-directory <absolute scratch/evidence> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`

Batches (wall times; matching logs, exit files, durations and TRX under `evidence/`):

- Restore: success, 1.56 s, exit 0.
- RED against the constant-false stub: 68 passed, 16 failed, 0 skipped (84 executed), 6.74 s, exit 1.
  `Matches_SeededPilotReceipt` failed on `Assert.True` (expected true, actual false); `evidence/red.log`.
- GREEN: 84 passed, 0 failed, 0 skipped, 5.51 s, exit 0.
- Final GREEN after readability-only formatting: 84 passed, 0 failed, 0 skipped, 7.00 s, exit 0.

All tests, writes and command invocations are stopped. No shared source, Git state, or exchange
state changed; no shared builds, database, provider, credentials, commits, or remote operations.
Harness, local outputs and evidence are retained for review. The repository-wide final gates,
integration with the bridge, and committing remain with Codex after both implementers stop.

## Codex integration — feat/telegram-ai

Integrated after both executors stopped, directly on `cc46b97`. No divergent feature branches.
`./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3intent/final -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryReceipt'`
Release; 16 logical CPUs; both thread limits 0. Build passed, 0 warnings/errors, 50.27s, exit 0.
Verified TRX (passed/failed/skipped):
- InventoryReceipt: PASS 194/0/0, 3.49s, exit 0.
- Application.Tests: PASS 2150/0/0, 4.93s, exit 0.
- Infrastructure.Tests: PASS 5253/0/0, 64.66s, exit 0.

No database or live provider. Temporary harness and gate artifacts scheduled for cleanup after commit.
