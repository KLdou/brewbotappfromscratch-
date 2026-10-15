# PREP-PLAN-GET-01E/C1 — independent code-preparation acceptance

Date: 2026-10-15. Branch: `feat/application`. Baseline: `a204939d9bbf5728ae9c71a59c2c1ca65e846e6e`.
Continuous working session: `31577e17-e018-4467-8223-3612192a31a8`; executor: Luna (`gpt-6-luna`, High), native transport. All implementer commands and writes stopped before acceptance.

Accepted scope: executable preparation for the fixed existing BrewPlan GET fixture transition, including recovery. **No PostgreSQL connection, SQL execution, maintenance, recovery invocation or database modification occurred in this preparation step.** Actual maintenance remains a separately authorized operation. No merge or push.

## Deliverables and requirement review

The two plans and stopped Luna reports identify the exact source allowlist. This commit adds the TestSupport updater, pure transition/path guard, immutable recovery-image store, reader LOGIN gate and behavioral interfaces; updates only the new CLI route in Program.cs; adds six focused Infrastructure test files and the reusable maintenance runbook. `.csharpierignore` preserves user-supplied external source material during the mandatory repository-wide formatting command. No Application contract changed, so no client tool card change is required in this internal tooling task.

The command is pinned to database `bbget_3569b40545ab702eed6149f26a7fb217`, generation `3569b40545ab702eed6149f26a7fb217`, and its existing reader. It composes the accepted batch of 43 inserts and 5 guarded freeze updates with one explicit transaction, 48 individual affected-row checks, full 18-table locked state classification, immediate constraints and exactly two SELECT grants. It preserves schema, names, OIDs, server identity and ownership nonce. Recovery classifies committed data and never repeats inserts. No provisioner, migration, create/drop, baseline deletion, connection termination or global pool clearing path was added.

Independent review compared source with the original E plan, the C1 correction contract, accepted fixture/batch contracts and the targeted integration policy. It checked baseline partial-manifest versus full-scalar classification, explicit-file configuration, ownership proof before role changes, least-privilege reader validation, metadata semantics and byte preservation, mixed before/after recovery, immutable markers, Windows reparse paths, atomic publication and failure cleanup. Green tests were assessed alongside these requirements.

## RED evidence and corrections

- Initial E guard/store tests: 71 total, 69 expected behavioral failures and 2 controls, 0 skipped; 5.29 seconds host / 642 ms test duration. Setup/compilation failures were resolved before counting RED.
- C1 tests: 45 total, 17 behavioral failures and 28 controls, 0 skipped; 12.19 seconds host / 4 seconds test duration. Three tests created and verified actual Windows junctions and disposed their owned paths.
- Codex corrected an overly exact cancellation exception expectation during stopped C1 reconciliation: valid derived cancellation is allowed, while the exact original exception instance must be preserved. Foreign-proof cleanup may use the specified aggregate wrapper. No ownership, no-LOGIN or disposal assertions were weakened. Amended gate RED: 8 total, 1 original-exception preservation failure / 7 controls, 0 skipped; 6.39 seconds host. Luna removed exception normalization.
- After C1 stopped, Codex made three permitted small fixes: recheck recovery markers under the lifecycle lock; give fallback restoration its own bounded 20-second token; match marker suffixes case-insensitively on Windows. A real deadline regression failed after 20 seconds before the token fix. Marker regression: 5 total, 1 expected failure / 4 controls, 0 skipped before the comparison fix. Primary cleanup and fallback each have a 20-second budget, up to 40 seconds combined plus disposal.

The original rejected round and C1 implementer reports remain historical evidence; this report records final independent results rather than rewriting those results.

## Independent reviews

Two `gpt-6.1-sol` High reviewers independently rechecked database/lifecycle and filesystem/recovery concerns, including security, performance and failure use cases. Agents `review_maintenance_db_resumed` and `review_maintenance_files_resumed` both stopped with no remaining actionable findings after the final fixes. The initial defects and their required corrections are recorded in the round-0 report and C1 plan.

One implementer test silently returns if its optional symbolic-link setup is unavailable; this case alone is not claimed as real reparse proof. The three independent Codex junction cases actually created links and passed. The updater contains unused older private reader-validation helpers; they are nonblocking dead code, not runtime verification evidence.

## Final gates

Available logical processors: **16**. Release / net10.0 throughout. No competing solution builds or source writes during tests. Build uses bare `-m`; VSTest and xUnit parallel settings are both `0`, preserving collection locks.

After the final source edits, Codex ran:

```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
scripts/check-code-style.ps1
dotnet build server/BrewBotApp.slnx -c Release --no-restore -m
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --framework net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewPlanFixture|FullyQualifiedName~EquipmentFixture|FullyQualifiedName~EquipmentEvidence' --logger 'trx;LogFileName=codex-final.trx' --results-directory .artifacts/brew-plan-fixture-maintenance -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

All exited 0. Final formatter processed 434 files (1.199 seconds); style gate passed 434 files (17.978 seconds). Tool restore and style-format command elapsed times were not separately measured. Final solution build: **0 warnings, 0 errors**, 3.806 seconds host / 3.13 seconds MSBuild. Selected tests: **561 passed, 0 failed, 0 skipped**, 23.182 seconds host / 20 seconds test duration, including the real cleanup deadline case.

Against the freshly built Release TestSupport DLL, six fail-fast CLI cases each exited 2: missing arguments; unknown option; duplicate settings option; missing option value; recovery with missing required arguments; unknown option containing a synthetic redaction sentinel. No sentinel was echoed. None was a valid maintenance or recovery invocation; all failed before configuration or database access.

`git diff --check` passed. All **43 protected/frozen file hashes** matched the native assignment, including user AGENTS.md changes, the untracked infrastructure review, ignored GET settings, nine external knowledge files, accepted fixture sources/manifests/profiles/batch and frozen Codex tests. These user files and credentials are excluded from staging.

No integration tests were selected: this step adds maintenance tooling, changes no production GET query or schema, and authorizes no SQL execution. Actual Npgsql/PostgreSQL execution, live catalog/ACL checks and reader verification are explicitly pending the separately approved maintenance run. Pure tests and compilation do not prove live SQL behavior. Context7 lookups for Npgsql, PostgreSQL and CSharpier were performed as recorded in the plans; examples were checked against pinned packages, with unversioned Npgsql corpus coverage disclosed.

## Cleanup and next operation

Test disposers removed their owned local fixtures/junctions; no database, lease or role was created. Codex attempted cleanup only for enumerated root-owned raw RED/final logs and TRX after recording their results here. Durable plans/reports/runbook, native recovery ledger, ordinary shared build outputs and the ignored next-query preparation drafts are retained. Draft BrewPlan query tests are not compiled or claimed RED and authorize no implementation yet. All previous rejected cleanup resources remain untouched.

Automatic approval review rejected deletion of three Luna-owned TRX files with the generic reason `blocked by policy`: `luna/maintenance-final.trx`, `luna/maintenance-green.trx`, and `luna-c1/c1-pure-infrastructure.trx`, under `.artifacts/brew-plan-fixture-maintenance/`. They are retained ignored; Codex does not retry their deletion through another command or API.

Final root cleanup was also rejected by automatic command review before process creation, with the same generic reason `blocked by policy`. No deletion in that command executed. Retained root-owned files under `.artifacts/brew-plan-fixture-maintenance/`: `red.log`, `red.trx`, `c1-red.log`, `c1-red.trx`, `c1-exception-red.log`, `c1-exception-red.trx`, `c1-deadline-red.log`, `c1-deadline-red.trx`, `c1-marker-case-red.log`, `c1-marker-case-red.trx`, `codex-final-build.log`, `codex-final-tests.log`, `codex-final.trx`, `external-input-hashes.json`; also the consumed `.artifacts/brew-plan-fixture-batch/next-maintenance-draft.md`. These ignored artifacts remain because cleanup was rejected, rather than because acceptance still requires their raw evidence. No alternate deletion method was attempted. This cleanup limitation does not modify the code or database acceptance boundary.

After focused commit, record its hash and DONE state in the native exchange. Next request explicit approval for this concrete in-place transition and temporary reader LOGIN downtime, under the targeted integration decision's separate provisioning requirement:

```powershell
dotnet exec server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll update-brew-plan-get-fixtures --settings-file .env.get-tests.local --env-file .env --evidence-directory .artifacts/brew-plan-fixtures-01/20261015-codex-accepted-maintenance
```

The proposed evidence directory was verified absent and was not created. The operation adds 43 rows, applies 5 guarded updates to plan freeze timestamps/revision references and grants SELECT on `brew.brew_plan_step` and `brew.brew_session`; it preserves the existing database. If interrupted, use only the same reviewed command with `--recover` and its exact evidence directory after examining the protected recovery state. Do not provision a replacement database or delete any existing database.
