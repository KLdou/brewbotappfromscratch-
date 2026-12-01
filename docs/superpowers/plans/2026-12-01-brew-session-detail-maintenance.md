# BrewSession detail fixture maintenance implementation plan

**Task** — `PREP-BREW-DETAIL-01E`, one test-first assignment covering the guarded transition command and recovery. Work in the primary checkout `D:\Projects\brewbotappfromscratch` on `feat/application` at `92b083b7c0056a986538872853cb36b0aefbe16e`.

**Goal** — prepare the command to move the owned persistent GET database from `brew-plan-resources-v1` to `brew-session-detail-v1` and reconcile an interrupted run from the actual database state.

**Architecture** — add a closed third transition to the existing TestSupport maintenance path. Reuse its lifecycle lock, reader gate, transaction, exact ACL checks and immutable recovery images. The candidate profile supplies observed table facts in both paths. The source profile supplies the fresh reader proof before maintenance and after baseline recovery.

**Stack** — pinned .NET SDK 10.0.401, EF Core 10.0.12, Npgsql 10.0.3 and xUnit 2.9.3.

[Accepted batch](../reports/2026-11-30-brew-session-detail-fixture-batch-acceptance-codex.md) · [Accepted profile](../reports/2026-12-01-brew-session-detail-profile-registration-acceptance-codex.md) · [Precedent](2026-11-30-plan-resources-maintenance-wiring.md) · [Database test policy](../../decisions/2026-10-11-targeted-integration-tests.md) · [Architecture requirements](../../requirements/ai_first_homebrewing_architecture_spec.md)

## Scope and ownership

Codex defines and independently reviews the contract. Antigravity owns behavioral tests, synthetic fixtures, behavioral RED and implementation through GREEN. Codex reviews only after the executor has stopped all task writes and commands. Codex alone stages and commits accepted work. Read the four collaboration and repository instructions, the fresh-start decision, the linked accepted work and this plan before editing.

Exact executor write scope:

- `server/tests/BrewBotApp.TestSupport/Program.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureTransitionDefinition.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureUpdateGuard.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanReadFixtureUpdater.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureRecoveryStore.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewSessionDetailFixtureBatchFactory.cs`, only if needed to implement the existing shared factory interface with the same method. All accepted SQL, parameter bindings and order are frozen.
- New `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewSessionDetailMaintenanceWiringTests.cs`
- New `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewSessionDetailTransitionTests.cs`
- New `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewSessionDetailRecoveryTests.cs`
- New `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewSessionDetailMaintenance.md`
- New `docs/superpowers/reports/2026-12-01-brew-session-detail-maintenance-antigravity.md`

Keep existing tests, registered profiles, manifests, archive, source fingerprint paths, fixture data/projections, gate, schema, migrations, API, catalog, and user-owned changes out of this assignment. Keep prior accepted command behavior. The step uses disconnected command/guard tests and owned synthetic recovery files only. No real database connection, maintenance invocation against the persistent test store, registry/role/settings changes, schema changes, integration tests, staging, commit, merge or push. STOP applies. A later explicit authorization is required for live rollout or live recovery.

## CLI and transition contract

- Add `update-brew-session-detail-get-fixtures` to the normal TestSupport CLI dispatch and help. Reuse `Program.RunBrewPlanMaintenanceAsync` and keep the current flags and validation: required `--settings-file`, `--env-file` and `--evidence-directory`, optional `--registry-dir` and `--recover`. Invalid/duplicate flags, missing/blank values and unknown subcommands fail before config or updater construction. Preserve exit codes and redacted runtime failures. Exercise the production command selection and the real disconnected updater composition.
- Define one closed transition from the exact source to the exact candidate. Its command count is 24, baseline manifest table count 22 and candidate manifest table count 25. Pin source fixture SHA-256 `a3911c7e96d325e781cc95c1e277951673c25c45ebd4b1cc238497bc0d7f5367` and candidate fixture SHA-256 `60d0ce8119aa3a02241e1a0522ab97671d063191c421dd72cbe7aee451c42b6c`. The schema SHA-256 stays `599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b`. Validate the fixed and regenerated manifests through existing profile APIs. Preserve the exact archived predecessor bytes, SHA-256 `677c9f6f8e9c33a545780deec578af1791b5d2e087996e969be636439f9ef33e`. Use the current source snapshot for present-day source provenance. The archive remains historical evidence.
- The closed definition's added tables, in ordinal order, are `brew_ingredient_usage`, `brew_session_step` and `brew_usage_revision`. Grant table-level SELECT on exactly those three qualified `brew` tables to the pinned reader, without grant option. The existing `domain_operation` grant already covers the full projection. Preserve the resources and legacy transitions and their factories, table sets and grants.

## Normal transition

1. Enforce existing repository-owned paths, STOP and lifecycle lock, incompatible marker refusal, generation, database and reader names, independent database/reader OIDs, server, nonce, Ready registry, and exact live schema. Sample competing sessions as in the existing workflow. Before preparing evidence or disabling LOGIN, use a fresh connection as the existing reader to prove the original 22-table source profile and prove the reader has no effective SELECT or other privileges on the three added tables. Prepare the same durable settings/journal/registry images and marker with the pinned transition.
2. Reuse the validated reader gate. Use a single bounded serializable transaction with ACCESS EXCLUSIVE locks on all 25 candidate-covered tables in deterministic order. Compute observed facts from the candidate profile through the same transaction connection. Require the exact locked baseline and baseline ACL before any batch or GRANT. Exact candidate is a valid classifier result, but starting a normal invocation on it fails without executing DML.
3. Lock-time baseline equals the 21 unchanged source manifest table facts, the two accepted predecessor `domain_operation` rows encoded in the candidate's **22-field** order, and three empty new tables. Use the accepted profile-data composition and predecessor fixture rows for expected facts. The independent full-format `domain_operation` digest is `8d734e6266ed1839b85181c4f7906bdcb745608eee8d1002256573d208782d1f` for two rows. The old 10-field digest `deefdbf6ffa322b247c974acad663ce35392035de0e35c37de8410f3c153ea11` cannot satisfy the lock-time check. Each empty new table has row count 0 and SHA-256 of empty bytes. Check individual names, row counts and digests, independent of observation order. Reject missing, duplicate, extra or changed facts, partial candidate and old-projection-only equality, including drift in a formerly unobserved operation field.
4. Use the accepted `BrewSessionDetailFixtureBatchFactory` unchanged, bound to that transaction, with no per-command error barriers. It issues six operation inserts, three step inserts, five usage inserts, six revision inserts and four guarded usage updates in the accepted order. Read **each** command's `RecordsAffected` and require 24 results all equal to one. An aggregate affected count cannot establish this. Any failure before a proven commit allows the transaction to roll back.
5. In the same transaction, grant only the three SELECTs, force immediate constraints, and verify effective table and column ACLs for the three added tables. Reject missing table SELECT, column-only SELECT, grant options, and effective non-SELECT permissions, including column-level write or REFERENCES privileges. Prove the exact 25-table fixed candidate before commit. Candidate counts on the changed tables are eight operations, three steps, five usages and six usage revisions. Full row equality is required.
6. Restore LOGIN through the existing independently checked gate, including its fresh fallback after interrupted commands or cancellation. Prove the actual reader on the candidate profile and confirm the three added-table ACLs through fresh reader connections before publishing metadata. Publish the exact candidate images, verify completion and remove the marker only after success. Retain recoverable evidence after a commit ambiguity, incomplete publication or failed reader proof. Preserve database, role, their identity and reader credentials. No global pool clearing, session termination, provisioning, migration or change to unrelated ACLs.

## Recovery and metadata

Recovery uses the same command with `--recover` and the original evidence directory. Validate the matching marker and all six saved image hashes and semantics before DB access. The operation is scoped by source/candidate hashes, profile IDs, registry identity and exact evidence path. Refuse legacy/resource markers and reject foreign metadata. Each live metadata file must equal its saved before or after image. Atomic publication may have advanced only a subset of files.

| Observed after locking all 25 tables | Added-table ACL state | Result |
| --- | --- | --- |
| Exact full-projection source | No effective grants | Restore LOGIN, prove the source reader and baseline ACL, publish exact before images |
| Exact fixed candidate | Exact SELECT-only grants | Restore LOGIN, prove the candidate reader and candidate ACL, publish exact after images |
| Unexpected/incomplete data or inconsistent ACLs | Any | Fail, leave evidence and existing metadata for diagnosis, restore LOGIN safely if gated |

Both recovery branches classify the actual rows and ACLs, regardless of metadata side or a previous commit result. Recovery issues no accepted batch, replay, INSERT, UPDATE, DELETE, GRANT or REVOKE. It may use the existing checked LOGIN gate. Keep marker removal contingent on fresh reader proof and exact completion. Source-to-candidate settings publication changes only the profile value, preserving encoding/BOM, quoting, comments, whitespace, trailing newline state and credentials. Journal and registry change only the target fixture hash semantically. Preserve registry membership, order and unrelated records. Successful baseline recovery publishes the original file bytes.

Document command shape, rollout prerequisites, both outcomes and recovery handling in the assigned maintenance Markdown. The document must identify live operation authorization as a separate step.

## Required behavioral evidence

- [x] Before implementation, write tests against the expected behavior. Minimal compiling scaffolds may expose missing behavior. Capture failing assertion names, reasons and counts for meaningful RED, plus passing controls. Configuration/build failures and zero tests do not count. Keep assertions through GREEN.
- [x] Cover the real CLI dispatch, flag validation/forwarding, runtime redaction, exact closed composition, 25 lock tables, disconnected 24-command batch, three-table SELECT statement and shared strict ACL guard. Check old names against the prior behavior. A fake updater is appropriate for testing production CLI routing; its success is not PostgreSQL evidence.
- [x] Cover the locked baseline derived independently using the fixed full operation digest, its difference from the old digest, candidate matching in reversed order, and rejection for every missing/duplicate/extra or altered table, partial candidate and drift limited to an operation field absent from the old projection. Include manifests and identity validation positives and negative mismatches. Check 24 ones, wrong result counts, and a zero, negative or multirow result including a vector whose sum is 24 despite individual failures.
- [x] Cover all three tables in baseline and candidate ACL decisions, inconsistent data/ACL pairs, effective column-only permissions and grant-option/other privilege refusal. Verify the same guard selection is wired to normal and recovery execution. Exercise recovery selection with disconnected inputs and synthetic file persistence, using the existing gate/disconnected coverage where the code is unchanged. Independently inspect that the real `--recover` branch cannot reach batch construction/execution or fixture GRANT.
- [x] Exercise synthetic recovery images for both states, partial metadata publication, replay-safe convergence, wrong transition/directory, tampered or foreign file, candidate settings replacement fidelity, unchanged identity/order, and marker retention until all files match. Cover missed/broken reader proof through the recovery workflow if a test seam is needed. Existing reader-gate tests cover cancellation, ambiguity and fallback; keep them green. Do not add unrelated architecture merely to mock database internals.
- [x] Run the gates below. Record actual CPU/concurrency, wall times, commands, results, cleanup and limitations. Evidence under ignored `.artifacts/brew-session-detail-maintenance-antigravity/`. Preserve necessary RED evidence until independent review and remove unneeded owned temp output. Finish and report all writes and commands before RESULT.

## Verification

Run in order through the final Release build. Verify the formatter stayed within the allowlist. Run the maintenance and source-drift filters sequentially. The initial combined run reproduced a file-copy race between the source-drift mirror of the test output directory and recovery tests writing temporary files there. Each split run keeps the same xUnit parallelism. The maintenance change affects no GET route or persistent reader path prior to the separately authorized operation, so zero GET or round-trip integrations are selected. The tests here prove the disconnected contract and synthetic recovery metadata; PostgreSQL execution, real per-command row counts and live candidate reader proof remain pending.

```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1
dotnet build server/BrewBotApp.slnx -c Release -m
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewSessionDetail|FullyQualifiedName~BrewPlanResources|FullyQualifiedName~BrewPlanFixtureMaintenance|FullyQualifiedName~BrewPlanFixtureRecoveryStoreTests|FullyQualifiedName~BrewPlanFixtureReaderGateTests|FullyQualifiedName~BrewPlanFixtureBatchFactoryTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~ReadFixtureSourceDriftTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
git diff --check
```

- [x] Codex checks the actual new tests, RED evidence, production lifecycle and data/ACL state matrix against this plan. Independently run relevant gates after the stopped handoff. Verify frozen asset hashes and exact diff scope, clean owned evidence, record limitations and commit only the reviewed files. Record the accepted hash before any next step. Show the command to the user for separate live authorization.
