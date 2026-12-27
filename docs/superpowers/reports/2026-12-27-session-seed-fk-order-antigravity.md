# P2-SESSION-SEED-FK-ORDER — Antigravity Report

- **Task / Session / Branch / Base HEAD:** `P2-SESSION-SEED-FK-ORDER` (`seq 741 -> 742 -> 743`), session `cc8ffed1-c995-4960-a96a-1085f478f736`, `feat/application`, base `b914ded`.
- **Outcome:** Completed test-only extension within exact allowlist; zero production, seed, profile, DB, or integration edits, and zero commits. `.agent-exchange/STOP` absent.

## Files Changed (`git diff --numstat`)
- `379 / 0` — `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetSeedTests.cs`

## Changes Summary
- Preserved all existing count, type, SQL-shape, two-phase restore, and JSON assertions without weakening any prior test.
- Verified legacy event `EventLegacyCorrection` references exact `SessionAnalysisFixtureIds.ExistingCorrectedUsage` and `SessionAnalysisFixtureIds.ExistingCorrectUsageOperation` confirmed present in `BrewSessionDetailFixtureData.CreateUsages()` and `CreateOperations()`.
- Added private identity-based `ValidateSessionAnalysisBatchFkOrder(commands, baseUsageIds, baseOperationIds)` tracking exact preceding IDs per statement (no arbitrary order between unrelated commands):
  - `knowledge_document` initial `current_version_id IS NULL`; `knowledge_document_version.document_id` must precede version; `knowledge_document` restore must follow both document and owning version; `ingredient_reference.source_document_version_id` must precede ref.
  - `brew_ingredient_usage` initial `current_revision_id IS NULL`; each `brew_usage_revision` must follow its specific `usage_id` and `operation_id`; `brew_ingredient_usage` restore must follow its target `current_revision_id` belonging to that exact usage.
  - Each `brew_event` must follow both matching `operation_id` and `usage_id`.
- Added `Seed_batch_fk_order_validator_rejects_specific_reordered_fk_violations` testing local reordered copies of actual batch commands (zero mutations to seed or DB):
  - Swapping two independent `domain_operation` inserts remains valid.
  - V1 event before its usage (still after operations) fails with `brew_event.usage_id`.
  - Second usage revision after restore fails with `brew_ingredient_usage.current_revision_id`.
  - `rev2` before its own operation (with `usage` still preceding `rev2`) fails with `brew_usage_revision.operation_id`.
  - `usage + v1Event` moved immediately before `v1Event`'s own operation fails with `brew_event.operation_id`.
  - Empty `baseUsageIds` / `baseOperationIds` fails explicitly naming `brew_event.usage_id` / `brew_event.operation_id` with exact `ExistingCorrectedUsage` / `ExistingCorrectUsageOperation` IDs.

## Verification Evidence
Host: `cpu=16`; test args: `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Logs/TRX under `.artifacts/session-seed-fk-order-741/`.

| Gate | Command / Scope | Exit | Elapsed | Result / TRX Counters |
| --- | --- | --- | --- | --- |
| Focused (1) | Build + `SessionAnalysisGetSeedTests` (`focused/trx`) | 1 | 44.49s + 3.89s | `total=4 passed=3 failed=1` (case 3a hit `usage_id` before `operation_id`) |
| Focused (2) | Build + `SessionAnalysisGetSeedTests` (`focused-2/trx`) | 1 | 22.51s + 3.37s | `total=4 passed=3 failed=1` (case 3b shared op with `rev2`, hit `brew_usage_revision.operation_id` first) |
| Focused (3) | Build + `SessionAnalysisGetSeedTests` (`focused-3/trx`) | 0 | 23.87s + 3.4s | `total=4 passed=4 failed=0` |
| Style & diff | `dotnet tool restore`, `dotnet format style --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`, `dotnet csharpier format .`, `./scripts/check-code-style.ps1`, `git diff --check` | 0 | 79.87s | All passed; `git status --short` shows only `SessionAnalysisGetSeedTests.cs` modified |
| Final build | `dotnet build server/BrewBotApp.slnx -c Release -m` | 0 | 20.62s | `0 Warning(s) / 0 Error(s)` |
| Final App | Full `Application.Tests` (`final-app/trx`, concurrent) | 0 | 4.43s | `total=1303 passed=1303 failed=0 executed=1303` |
| Final Infra | Full `Infrastructure.Tests` (`final-infra/trx`, concurrent) | 0 | 202.67s | `total=3182 passed=3182 failed=0 executed=3182` |

## Limitations & Gaps
- Offline-only test-gap fix; no artificial production RED was created.
- PostgreSQL runtime execution, immediate `SET CONSTRAINTS ALL IMMEDIATE`, and live integration/GET suites were intentionally unselected; offline validation checks command order and exact FK parameter identities against fixture data only.

## Cleanup & State
- Retained evidence: `.artifacts/session-seed-fk-order-741/` (logs and TRX).
- No changes made to `.artifacts/phase2-*-prep/`, `.artifacts/persistent-get-databases/`, seed code/data, fingerprints, or profiles.
- All task writes and commands are stopped before publishing `RESULT` (`sequence=743`, `outcome="completed"`, `commands_stopped=true`).

## Codex 744 — corrections required
Legal op1, usage, op2 interleaving rejected by sensitivity test. Removed reviewed 741 and 744 evidence and 741 draft.
Independent restore/style/CSharpier/style script/diff check and Release -m
build passed (0 warnings/errors). Parallel offline runs (16 CPUs,
MaxCpuCount=0, MaxParallelThreads=0), both exit 0, TRX passed/failed/skipped:
Application 1303/0/0 (4.19s), Infrastructure 3182/0/0 (203.96s).

## P2-SESSION-SEED-FK-ORDER-C1 — Antigravity Report (`seq 745 -> 746 -> 747`)
- **Scope / Outcome:** Completed test-only C1 corrections on `feat/application` (base `b914ded`, same allowlist); zero production, seed, profile, DB, integration, or commit changes.
- **Files Changed (`git diff --numstat` vs `b914ded`):**
  - `569 / 27` — `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetSeedTests.cs`
- **C1 Changes Summary:**
  - Removed duplicate local `ParamValue` in `Seed_batch_inserts_in_fk_order_with_typed_parameters_and_two_phase_restores` and reused `GetParamValue`.
  - Extracted `AssertSensitivityChecks` and added `Seed_batch_fk_order_validator_allows_usage_between_operations_and_rejects_fk_violations` testing two legal interleavings from real batch copies (`op1, usage, op2, ...` and `v1Event` placed before `rev1/rev2`), alongside the original batch.
  - Removed `Assert.True(usageInsertIdx > lastOpIdx)`; case 1 now explicitly moves V1 event, its usage, revisions, and restore together after all operations with V1 event first.
  - Case 3a now defers any `brew_event` sharing `rev2`'s `operation_id` that preceded `rev2` in baseline so `brew_usage_revision.operation_id` is isolated without assuming V1 follows `rev2`.
  - Case 3b places V1 event right before its own `operation_id`, moving `usage` before V1 event only when `usage` followed that operation in baseline (preserving earlier revisions' FK to `usage`).
- **Verification Evidence (Host `cpu=16`; args `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; logs/TRX under `.artifacts/session-seed-fk-order-745/`):**

| Gate | Command / Scope | Exit | Elapsed | Result / TRX Counters |
| --- | --- | --- | --- | --- |
| Focused RED | Build + `SessionAnalysisGetSeedTests` (`red/trx`) | 1 | 20.81s + 3.41s | `total=5 executed=5 passed=4 failed=1 skipped=0` (new interleaved control failed `Assert.True(usageInsertIdx > lastOpIdx)`) |
| Focused GREEN | Build + `SessionAnalysisGetSeedTests` (`focused/trx`) | 0 | 10.79s + 3.37s | `total=5 executed=5 passed=5 failed=0 skipped=0` |
| Style & diff | `dotnet tool restore`, `dotnet format style --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`, `dotnet csharpier format .`, `./scripts/check-code-style.ps1`, `git diff --check` | 0 | 78.81s | All exit 0; `git status --short` shows only `SessionAnalysisGetSeedTests.cs` modified |
| Final build | `dotnet build server/BrewBotApp.slnx -c Release -m` (`final-build/`) | 0 | 3s | `0 Warning(s) / 0 Error(s)` |
| Final App | Full `Application.Tests` (`final-app/trx`, concurrent) | 0 | 3.87s | `total=1303 executed=1303 passed=1303 failed=0 skipped=0` |
| Final Infra | Full `Infrastructure.Tests` (`final-infra/trx`, concurrent) | 0 | 209.75s | `total=3183 executed=3183 passed=3183 failed=0 skipped=0` |

- **Limitations & Gaps:** Offline-only test verification; PostgreSQL runtime execution, immediate FK checks, and live integration/GET suites remain intentionally unselected.
- **Cleanup & State:** Retained `.artifacts/session-seed-fk-order-745/` logs and TRX. Untouched `.artifacts/phase2-*-prep/` and `.artifacts/persistent-get-databases/`. All task writes and commands are stopped before publishing `RESULT` (`sequence=747`, `outcome="completed"`, `commands_stopped=true`).

## Codex 748 — corrections required
Legal op1, usage, rev1, op2 interleaving invalidated by relative swaps. Removed reviewed 745 and 748 evidence and 745 draft.
Independent restore/style/CSharpier/style script/diff check and Release -m
build passed (0 warnings/errors). Parallel offline runs (16 CPUs,
MaxCpuCount=0, MaxParallelThreads=0), both exit 0, TRX passed/failed/skipped:
Application 1303/0/0 (4.2s), Infrastructure 3183/0/0 (209.26s).

## P2-SESSION-SEED-FK-ORDER-C2 — Antigravity Report (`seq 749 -> 750 -> 751`)
- **Scope / Outcome:** Completed test-only C2 simplification on `feat/application` (base `b914ded`, same allowlist); zero production, seed, profile, DB, integration, or commit changes.
- **Files Changed (`git diff --numstat` vs `b914ded`):**
  - `499 / 27` — `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetSeedTests.cs`
- **C2 Changes Summary:**
  - Replaced conditional in-place swaps (`AssertSensitivityChecks`) with one shared `ExtractExtensionBatchParts(original)` helper using `ReferenceEqualityComparer.Instance` that extracts `op1` (`rev1.operation_id`), `op2` (`rev2.operation_id`), `usage`, `rev1`, `rev2`, `restore`, `v1Event` by IDs once, keeps all other commands (incl. legacy event, docs, refs) in original order as `Prefix`, and asserts `original.Count == Prefix.Count + tracked.Count` (zero assumptions on `op1` before `op2` in `original`).
  - Validated `original` unchanged; kept all negative controls as short explicit lists isolating the intended FK relation (`brew_event.usage_id`, `brew_ingredient_usage.current_revision_id`, `brew_usage_revision.operation_id`, `brew_event.operation_id`) plus missing `baseUsageIds` / `baseOperationIds` checks naming exact fixture IDs.
  - Preserved both `[Fact]` test names and existing assertions; explicit positive controls cover `[..Prefix, Op2, Op1, Usage, Rev1, Rev2, Restore, V1Event]`, `[..Prefix, Op1, Usage, Op2, Rev1, Rev2, Restore, V1Event]`, `[..Prefix, Op1, Usage, Rev1, Op2, Rev2, Restore, V1Event]`, and `[..Prefix, Op2, Op1, Usage, V1Event, Rev1, Rev2, Restore]`.
- **Verification Evidence (Host `cpu=16`; args `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; logs/TRX under `.artifacts/session-seed-fk-order-749/`):**

| Gate | Command / Scope | Exit | Elapsed | Result / TRX Counters |
| --- | --- | --- | --- | --- |
| Focused RED | Build + `SessionAnalysisGetSeedTests` (`red/trx`) | 1 | 17.01s + 3.37s | `total=5 executed=5 passed=4 failed=1 skipped=0` (`rev1` before `op2` failed `brew_usage_revision.operation_id` on `rev1` after in-place op swap) |
| Focused GREEN | Build + `SessionAnalysisGetSeedTests` (`focused/trx`) | 0 | 13.45s + 3.33s | `total=5 executed=5 passed=5 failed=0 skipped=0` |
| Style & diff | `dotnet tool restore`, `dotnet format style --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`, `dotnet csharpier format .`, `./scripts/check-code-style.ps1`, `git diff --check` | 0 | 79.66s | All exit 0; `git status --short` shows only `SessionAnalysisGetSeedTests.cs` modified |
| Final build | `dotnet build server/BrewBotApp.slnx -c Release -m` (`final-build/`) | 0 | 2.85s | `0 Warning(s) / 0 Error(s)` |
| Final App | Full `Application.Tests` (`final-app/trx`, concurrent) | 0 | 3.87s | `total=1303 executed=1303 passed=1303 failed=0 skipped=0` |
| Final Infra | Full `Infrastructure.Tests` (`final-infra/trx`, concurrent) | 0 | 200.66s | `total=3183 executed=3183 passed=3183 failed=0 skipped=0` |

- **Limitations & Gaps:** Offline-only test verification; PostgreSQL runtime execution, immediate FK checks, and live integration/GET suites remain intentionally unselected.
- **Cleanup & State:** Retained `.artifacts/session-seed-fk-order-749/` logs and TRX. Untouched `.artifacts/phase2-*-prep/` and `.artifacts/persistent-get-databases/`. All task writes and commands are stopped before publishing `RESULT` (`sequence=751`, `outcome="completed"`, `commands_stopped=true`).

## Codex acceptance 752
Reviewed actual FK parameter identities, two-phase restores, base IDs,
the C1 and C2 counterexamples and RED evidence. Explicit permutations
now isolate missing dependency failures without assuming a later
operation must precede the first revision. Offline, no DB execution.
Independent restore/style/CSharpier/style script/diff check and Release -m
build passed (0 warnings/errors). Parallel offline runs (16 CPUs,
MaxCpuCount=0, MaxParallelThreads=0), both exit 0, TRX passed/failed/skipped:
Application 1303/0/0 (4.38s), Infrastructure 3183/0/0 (204.77s).
Removed scoped session-seed-fk-order-749 and session-seed-fk-order-752 evidence after review.
