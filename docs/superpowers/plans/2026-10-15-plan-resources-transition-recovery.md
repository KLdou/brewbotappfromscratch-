# PREP-PLAN-RESOURCES-01E — closed transition guards and file recovery

> Use requirement-driven TDD in the primary checkout. On 2026-11-30 the user selected
> Antigravity and activated file mode for this working session. Codex owns acceptance and the commit.

**Goal:** reuse accepted transition validation and immutable file recovery for resource fixtures,
without wiring or running database maintenance.
**Architecture:** two private-constructed immutable transition definitions select existing
guard/recovery logic; preserve every legacy public entry point and default behavior. Reuse
the same recovery-marker family so incompatible transitions cannot run over each other.
**Tech stack:** SDK10.0.401/net10.0, Npgsql10.0.3, EF10.0.12, xUnit2.9.3.
**Spec:** `docs/superpowers/specs/2026-10-15-brew-plan-resources-design.md`.
Prerequisite D: `7deea3cc4353167070cff0cd0da9dc2eb73e2589`, accepted and native DONE/hash recorded.

## Global constraints and design decision

Original requirements35–39/51–54, fresh-start/reuse-UI decisions, UI read models, targeted
integration policy and accepted scalar fixtures remain authoritative. This is bounded preparation
within the user-selected separate equipment/water sections. User auto-continue covers preparation,
not actual database writes. No product ambiguity requires another interview here.

Duplicating the existing updater/guard/recovery machinery would duplicate ownership and recovery
rules. Extending it with an arbitrary caller-supplied profile/SQL configuration would enlarge the
maintenance surface. Use a closed immutable data-only definition with exactly Legacy and Resources.
This step delivers independently testable guard and synthetic-file recovery behavior; the updater,
CLI, exact GET expectation evolution and actual operation are explicitly separate later work.

No DB connection, SQL execution, real settings/registry mutation, admin access, ACL changes,
provisioning/migration/drop/reset, global pool clearing, mutating suites, source fixture changes,
Application behavior, runtime tools, merge or push. Tests use fresh ignored synthetic roots only.
Protect AGENTS.md, untracked infrastructure review/external knowledge and all unrelated files.
Do not revisit cleanup-rejected paths from previous tasks, including D's two evidence directories.
Only the selected implementer edits the allowed source during implementation. Codex reviews it
after receiving the report and confirmation that all writes and commands have stopped.

## Exact contracts

New internal sealed data-only `BrewPlanFixtureTransitionDefinition`, private construction, static
`Legacy` and `Resources`, getter-only `BaselineProfileId`, `CandidateProfileId`, `BaselineHash`,
`CandidateHash`, `CommandCount`, `AdditionalTableNames` (immutable/read-only collection, ordinal).
No interface needed for this DTO; no arbitrary profile factory, paths or caller-supplied SQL.

| Definition | Source → target profile | Source → target fixture SHA | Count | Additional tables |
|---|---|---|---|---|
| Legacy | baseline-v1 → brew-plan-v1 | 13f7248254f9df5d72ed3da0b165aec02c025051985a25760a2c05f5209890b8 → 885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189 | 48 | brew_plan_step, brew_session |
| Resources | brew-plan-v1 → brew-plan-resources-v1 | 885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189 → a3911c7e96d325e781cc95c1e277951673c25c45ebd4b1cc238497bc0d7f5367 | 28 | brew_plan_equipment, brew_plan_water, brew_plan_water_addition, water_profile |

Existing public constants remain legacy-compatible. Existing public guard methods retain exact
signatures and behave as Legacy. Add internal overloads with the definition as the last parameter:
`ValidateBaseline(settings,entry,ownership,liveSchemaSha256,definition)`,
`ValidateManifests(baseline,candidate,definition)`, `ClassifyData(tables,definition)` and
`ValidateAffectedRows(rows,definition)`. Preserve cancellation/argument semantics elsewhere.

Resource baseline validation enforces the existing exact generation/name/role, independent OIDs,
server identity, nonce/ownership comments, Ready/not-cleaned registry, exact source profile/hash
and schema. No weakened identity predicates. Resource manifest validation compares both sides
against their fixed selected profiles AND current regenerated manifests, including source hashes,
migrations and schema. Reject missing/extra/duplicate tables and malformed manifests.

Resource live baseline is exactly current18 table facts plus four independently known empty
tables (empty-content SHA256). Candidate is exactly target22 facts including21 ingredients.
Unknown nonempty or partial extra tables, changed old facts and mixed states fail closed.
This pure classifier does not assert that the actual four live tables are empty.
Preserve the legacy full-scalar transcode of three baseline tables: legacy live inventory uses
18-table codecs, while the old16-table snapshot uses partial codecs. Plain old16 equality would
break existing classification. Require exactly28 results of1 for resources,48 of1 for Legacy.

Keep public parameterless `BrewPlanFixtureRecoveryStore()` default Legacy and the same behavioral
interface. Add internal `BrewPlanFixtureRecoveryStore(definition)` constructor. Select source/target
profiles and hashes consistently for Prepare, image validation, ReadValidated, Publish and Complete.
Marker filename remains `<generation>.brew-plan-recovery.marker`. Validate BOTH recorded source
and target hashes against the selected definition before any publication; wrong-transition markers
must be refused in both directions. Do not rename/fork the marker family or mutate record format.

Six durable immutable hashed pre/postimages and original reader LOGIN flag remain required.
Prepare writes no live metadata; publication changes only selected fixture hash/profile, keeps
registry order/membership/unrelated entries, credentials and identity unchanged. Rollback restores
exact preimage bytes; Complete removes the marker only after all selected live images are exact.
Foreign/mixed/corrupt live images or damaged saved images fail without overwriting unrelated data.

Legacy settings append behavior stays byte-compatible. Resource settings already contain the
explicit brew-plan-v1 key: replace ONLY its value, preserving comments, password literals,
quotation/spacing, BOM, line endings and every other byte. Support syntax already accepted by
ReadTestDatabaseSettings (case-insensitive keys, whitespace, double/single/unquoted values).
Reject duplicate/missing/incorrect source profile keys. Never global-replace profile text.
Preserve existing path/reparse checks, durable writes, immutable image hashes and atomic replacement.

## Task 1: Codex tests and actual RED

- [x] Reconcile the two ignored drafts with accepted D contracts and split out all updater work.
- [x] Integrate `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanResourcesTransitionTests.cs`
  and `.../BrewPlanResourcesRecoveryTests.cs` covering exact success, boundary/negative identity,
  manifests/full table classification, every affected-row count, six images, precise key replacement,
  rollback, wrong-transition marker, foreign metadata and completion preconditions.
- [x] Add only minimal compiling definition/overload/constructor scaffolding delegating to Legacy;
  do not implement resource behavior. RED must be actual expected behavioral failures, not setup.
- [x] Build and run the selected new tests and freeze both suites. The run yielded 23 expected
  failures and 119 passes, including all 85 legacy controls. [RED evidence](../reports/2026-11-30-plan-resources-transition-recovery-red-codex.md)

## Task 2: Antigravity bounded implementation

Read this whole plan, linked design, AGENTS.md and accepted predecessor implementations/tests.
Change only:

- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureTransitionDefinition.cs`.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureUpdateGuard.cs`.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureRecoveryStore.cs`.
- New `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanResourcesRecovery.md`.
- Optional new `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanResourcesRecoveryAdditionalTests.cs`.
- `docs/superpowers/reports/2026-11-30-plan-resources-transition-recovery-antigravity.md`.

Implement the full contracts above, preserving all legacy tests and public APIs. Root tests are
frozen; report conflicts instead of changing expectations. No updater/CLI/factory or live-profile
source edits, snapshot regeneration or actual database/configuration action is allowed. Use
Context7 resolve then query first for new library questions and verify pinned versions; disclose
missing coverage before official fallback. No implementer commit, push, merge or worker agents.

Run tool restore; solution style IDE0011/IDE0009/IDE1006 --no-restore; CSharpier format .;
scripts/check-code-style.ps1; final `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m`.
Run Infrastructure `dotnet test ... -c Release -f net10.0 --no-build --no-restore --filter
FullyQualifiedName~BrewPlanResourcesTransitionTests|FullyQualifiedName~BrewPlanResourcesRecoveryTests|
FullyQualifiedName~BrewPlanResourcesRecoveryAdditionalTests|FullyQualifiedName~BrewPlanFixtureMaintenanceGuardTests|
FullyQualifiedName~BrewPlanFixtureRecoveryStoreTests|FullyQualifiedName~BrewPlanFixtureMaintenanceExtraTests|
FullyQualifiedName~BrewPlanFixtureReaderGateTests -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
No GET/integration suite selected: this step changes pure guards and file recovery only, with no
database read path wired. Real maintenance and new live-profile proof remain deferred and explicit.
Keep logs under a fresh step-owned `.artifacts/plan-resources-transition-recovery-antigravity/`; clean
only owned unneeded outputs; preserve evidence needed for unresolved failures. Report exact commands,
results/counts/CPU/concurrency/wall time, limitations and cleanup, then stop all commands/writes.

## Task 3: Codex acceptance

- [x] After stopped RESULT, compare actual implementation with original contracts and root tests.
- [x] Scoped independent GPT-6.1 Sol High review of security, legacy compatibility and recovery.
  [Encoding correction](2026-11-30-plan-resources-transition-recovery-c1.md)
- [x] Run the relevant gates and clean step-owned evidence. [Independent acceptance](../reports/2026-11-30-plan-resources-transition-recovery-acceptance-codex.md)
- Record the focused Conventional Commit hash in the mailbox before any new assignment.
- [ ] Only then hand off separate updater/CLI wiring with profile-aware exact GET assertions.

Family correction budget remains three executor rounds, one used in A; no reset through task split.
The database operation still needs a concrete reviewed preparation and separate explicit approval.
