# P2-NTF-SCHEMA — durable explicit checkpoint steps for Slice 9
Codex approves only this bounded schema prerequisite. The accepted decision
docs/decisions/2026-12-23-phase2-usage-and-reminders.md:57 requires explicit assignment
even before a start exists. A Notification cannot represent this: MashPh requires actual
basis, step and delay. Like BoilStepId, persist three optional typed pointers on the actual
session. Never infer it, use notes, change plans or create fake times/notifications.
Reconciliation: 3d87c31, fixture audit 2026-12-28, #12.1 + #10.2 (guarded downgrade),
#15.1/#19.1 and #89 (preserve exact seed/reader identity and constraints).
Read AGENTS/GEMINI, rules handoff/test-first/architecture/database/csharp/verification/
review-and-cleanup, schema README and database-map generation. Stop on STOP.
Codex owns .artifacts/ntf-commands-next.md, review/register and acceptance.
Gemini report docs/superpowers/reports/2026-12-29-ntf-schema-antigravity.md.

## Scope (only these paths)
- server/src/BrewBotApp.Infrastructure/Persistence: Models/Brewing/BrewSession{,Step}Row.cs,
  Configurations/Brewing/BrewSessionConfiguration.cs, Configurations/Communication/NotificationConfiguration.cs,
  navigation-manifest.json,
  Migrations/BrewBotDbContextModelSnapshot.cs and one dotnet-ef pair
  Migrations/<14 UTC digits>_SessionReminderSteps{,.Designer}.cs. No prior migrations.
- docs/architecture/database-map.md, schema/{catalog.py,render.py,README.md,
  verification-session-reminder-steps-2026-12-29.md} and render.py-generated catalog.json,
  table-register.md, modules and SVG files only as required.
- Under server/tests/BrewBotApp.Infrastructure.Tests: Mapping/{ModelContractTests,
  SessionReminderStepsMappingTests}.cs, Persistence/SessionReminderStepsDowngradeTests.cs,
  Postgres/{ReadProvisioningMigrationTarget,ActualResultGetSeed,SessionAnalysisGetSeed,
  ReadFixtureSourceDrift,*FixtureProfile}Tests.cs for profile compatibility only.
  BrewBotApp.Postgres.IntegrationTests/Schema/{FullSchemaTests,SessionReminderStepsSchemaTests}.cs,
  BrewBotApp.RoundTrip.IntegrationTests/Modules/BrewingRoundTripTests.cs.
  BrewBotApp.TestSupport/Postgres/Reads/{ReadProvisioningMigrationTarget,ActualResultGetSeed,
  SessionAnalysisGetSeed}.cs and ReadFixtureProfiles.md; Fixtures/Reads/*.manifest.json
  only for reproducible source digest changes. No changes to application, shared config,
  credentials, live GET DBs, old data or gate tooling. Report additional scope if necessary.

## Additional user-confirmed scope in the SAME migration
See 2026-12-29-ntf-events.md. Alongside MashInStepId add MashOutStepId
(mash_out_step_id, explicitly selected 78 C mash-out for iodine check) and
GravityCheckStepId (gravity_check_step_id, one explicit end of chilling OR transfer).
Apply identical owner/session/step composite FK patterns and downgrade guard to
all three. Keep existing BoilStepId and no role guessing. Extend ck_notification_value_kind
to also accept WaterSalts, BoilGravity, FinalWortGravity, IodineTest. A WaterSalts
notification requires session and no step; other three new kinds require a step
(and thus session and plan); enforce via check. Existing kinds including Custom
unchanged. Test legal/illegal cases, unknown kind, new kind alone blocks downgrade.
Keep all three navigation pairs distinct. Downgrade lock both affected tables before
checking for data loss, do not delete rows. Render 06 and 07 including SVG.

## RED then GREEN
1. Mapping RED against existing model using metadata names, then implement nullable uuid
   brew.brew_session.mash_in_step_id, no default, no backfill, FK
   fk_brew_session_user_id_id_mash_in_step_id (user_id,id,mash_in_step_id) ->
   brew.brew_session_step (user_id,brew_session_id,id), ON DELETE RESTRICT. Preserve
   existing boil navigation and FK; distinct explicit navigation and inverse, no shadow
   keys, no redundant index. Generate with dotnet ef migrations add SessionReminderSteps
   --project server/src/BrewBotApp.Infrastructure --startup-project server/src/BrewBotApp.Infrastructure
   --output-dir Persistence/Migrations. Review generated operations, no unrelated DDL.
   Down must lock then reject before DDL if any selection or new notification kind exists (see prior downgrade
   guard); otherwise remove the three new FKs/columns and revert the kind CHECK. Check generated SQL and real DB.
2. Real owned PostgreSQL tests: upgrade nonempty second migration, old rows null,
   valid target persists, other owner/session fails specifically on new FK, independent
   boil unaffected, lossy downgrade rejected atomically retaining data and history;
   clear and clean Down works. FullSchema verifies all 3 in order, expected 74 tables,
   1106 columns, 239 FK; compare actual catalogs/EF/SQL, roundtrip non-null pointer.
   Keep tests targeting older migrations pinned; do not retarget historical evidence.
3. Legacy GET stays at initial. Actual-results and session-analysis stay pinned to EXACT
   existing two-migration schema/hash/SQL. ReadProvisioningMigrationTarget.Resolve and
   both seed VerifyAssemblyMigrations must also accept the precise assembly chain with
   this single known named third migration (central allowlist), never arbitrary extras,
   gaps, mismatched profile targets, missing second, or a live database on wrong version.
   Keep original exact-two behavior and all negative cases. Demonstrate generated profile
   SQL excludes new DDL and profile seed is compatible. Keep drift checks, recompute
   affected migration-source hashes using repository tools only; don't weaken live guards.
   Flag stale persistent manifests; no provisioning or refresh. No new GET behavior.

## Gates
- PowerShell scripts/run-task-gates.ps1 -OutDir .artifacts/ntfschema/<fresh> -Phase red
  -FocusedProject infra -FocusedFilter 'FullyQualifiedName~SessionReminderSteps' -SkipFull.
  Final -Phase final (omit -SkipFull) expand filter to also include ModelContractTests,
  ReadProvisioningMigrationTargetTests and GetSeedTests, full offline projects.
- python -B docs/architecture/schema/render.py then --check, dotnet ef migrations
  has-pending-model-changes with same projects. Keep diffs scoped, no global formatting.
- Schema change requires ./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged
  at step end on dedicated owned test resources ONLY per schema README and verification.
  Never print secrets, touch persistent fixtures, run ad hoc admin actions or weaken gates.
  Record full exits, timings, counts, TRX, schema/coverage and independent cleanup evidence
  in report. Report blockers; stop all commands/writes before RESULT. No stage or commit.

Reconciled with 41706e7 and user answers. For fixture compatibility remember currentMigrationSourceSha256 assertions and full migration source drift (including snapshot); no production or persistent GET database writes.

## Codex C1 after RESULT 1094
Keep previous scope and changes; new report docs/superpowers/reports/2026-12-29-ntf-schema-c1-antigravity.md.
- Confirmed final1 infra failures. Authorize Option A: use prescribed ByUserIdId*
  names for all four navigation pairs, preserving existing relational boil semantics.
  Do not change EfSourceSchemaContract. Allow Mapping/ActualResultInputMappingTests.cs
  under BrewBotApp.Infrastructure.Tests to enforce new navigation names.
- Also allow Postgres/ActualResultFixtureContractTests.cs under same project.
  Assert all 21 ordered properties, exact original 18 projected and three new
  columns explicitly excluded from SQL. No weakening historical profile checks.
- Update generated files/hashes, rerun all final checks in fresh paths including
  SchemaChanged owned verification as above. Preserve initial report.

## Codex C2 after RESULT 1098
Preserve both reports. New report docs/superpowers/reports/2026-12-29-ntf-schema-c2-antigravity.md.
Confirmed 46 PG failures. Allow these files under server/tests/BrewBotApp.Postgres.IntegrationTests:
- Schema/ActualResultInputSchemaTests.cs use exact second-migration projection
  (Id + BoilStepId), including storedSession, and a scoped ExecuteUpdateAsync
  or parameterized update for line 271 write asserting exactly one row. No retarget.
- Commands/PostgresCommandTestServiceCollectionExtensions.cs: production already
  registers both repositories at DependencyInjection.cs:222,255. Mirror those scoped
  registrations in the test harness, keep ValidateOnBuild/Scopes; no production changes.
- Check fixed Saved seed. Resolve any further test setup issues directly in these
  files or SessionReminderStepsSchemaTests without weakening assertions. Repeat final
  offline and owned SchemaChanged verification, record evidence including cleanup.
- Codex will handle script variable collision separately. No changes to tooling.
