# P3-REPLY-SCHEMA — durable private reply outbox

Reconciled at a88c357. Codex review: TelegramReplyDeliveryWorker and TelegramPrivateSlashProcessor have
separate ports, not durable stores. Existing NotificationDelivery is not a reply;
Assistant history must not imply delivery before acknowledgement. Approve the bounded
additive prerequisite in [outbox design](2026-12-30-phase3-telegram-outbox-lease.md).
This step is storage only; no worker/host activation or data transfer. Follow AGENTS,
GEMINI, handoff/test-first/architecture/database/csharp/verification/review-and-cleanup,
schema README, database-map, prior 8aee7db conventions. Codex owns .artifacts/p3-stores.md.
Antigravity on feat/telegram-ai. No commits or external calls.

## Exact scope (only as required)
- server/src/BrewBotApp.Infrastructure/Persistence/: BrewBotDbContext.cs,
  Models/{Communication/{TelegramReplyOutbox,ConversationMessage},Identity/AppUser}Row.cs,
  Configurations/Communication/TelegramReplyOutboxConfiguration.cs, navigation-manifest.json,
  Migrations/BrewBotDbContextModelSnapshot.cs and one new <14 digits>_TelegramReplyOutbox
  EF migration pair. No edits to historical migrations.
- docs/architecture/database-map.md, schema/{catalog.py,render.py,README.md,
  verification-telegram-reply-outbox-2026-12-30.md} and generated catalog.json,
  table-register.md, modules/*.md and svg/*.svg from render.py only.
- Under server/tests/: BrewBotApp.Infrastructure.Tests/{Mapping/{ModelContract,
  TelegramReplyOutboxMapping},Persistence/TelegramReplyOutboxDowngrade,
  Postgres/{ReadProvisioningMigrationTarget,ReadFixtureSourceDrift,*FixtureProfile,
  ActualResultGetSeed,SessionAnalysisGetSeed}}Tests.cs;
  BrewBotApp.Postgres.IntegrationTests/Schema/{FullSchema,TelegramReplyOutboxSchema}Tests.cs;
  BrewBotApp.RoundTrip.IntegrationTests/{CoverageTests.cs,persistence-coverage.json,
  Modules/CommunicationRoundTripTests.cs}; BrewBotApp.TestSupport/{Fixtures/CommunicationGraph.cs,
  Postgres/Reads/{ReadProvisioningMigrationTarget.cs,ReadFixtureProfiles.md},
  Fixtures/Reads/*.manifest.json} for exact chain and reproducible migration source digest only.
- docs/superpowers/reports/2026-12-30-phase3-reply-schema-antigravity.md.
  Report unexpected needs. No scripts, application, shared config, old DBs or persistent GET edits.

## Contract and RED
- [ ] Mapping metadata RED by name, then brew.telegram_reply_outbox standard owned mutable
  table per schema/catalog.py: id uuid PK, user_id uuid required (app_user FK),
  owner alternate key, created_at and updated_at timestamptz default CURRENT_TIMESTAMP,
  concurrency_version bigint >=1 default 1 EF concurrency token. All FK deletes RESTRICT.
  Required message_id uuid globally unique; (user_id,message_id) references
  conversation_message(user_id,id). Store original User source id, not inbox id. No new
  route/credentials. Required plain_text text nonblank <=4096 characters at DB; stricter
  UTF16, source role, identity, immutable outcome and fence checks belong to stores.
- [ ] Required status text Pending|Claimed|Sent|Suppressed, attempts integer >=0 default 0.
  Nullable lease_token uuid, lease_until timestamptz, sent_telegram_message_id bigint.
  Match TelegramReplyDeliveryTransitions including retry Pending with positive attempts:
  updated_at >= created_at; non-Pending requires attempts >=1; Claimed requires nonzero
  token and deadline strictly after updated_at; all others both null. Sent requires
  positive sent id; all others null. Explicit IS NOT NULL to prevent CHECK unknown.
  Index for scheduling by status, lease_until, created_at, id. No duplicate indexes.
- [ ] Generate dotnet ef migrations add TelegramReplyOutbox --project server/src/BrewBotApp.Infrastructure
  --startup-project server/src/BrewBotApp.Infrastructure --output-dir Persistence/Migrations.
  No unrelated DDL. Down takes ACCESS EXCLUSIVE lock, rejects nonempty outbox BEFORE
  destructive DDL, preserves history and data, permits clean rollback when empty.
- [ ] Real owned PostgreSQL: upgrade nonempty third migration, preserve existing message,
  roundtrip new row and defaults, owner mismatch and duplicate source fail specifically,
  invalid combinations/checks incl null traps, valid states, concurrency, guarded and
  clean downgrade, compare EF/SQL/catalog and verify coverage. Keep historical tests pinned.
  Existing GET targets, hashes of target SQL, fixtures, live verification unchanged;
  accept only precise fourth assembly chain in addition to prior valid chains. Test
  gap, reorder, unknown suffix and absence of new DDL in pinned profile output.
  Recompute source digests with repo procedure, no weakening. No GET refresh.

## Gates
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3schema/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramReplyOutbox' -SkipFull
- [ ] python -B docs/architecture/schema/render.py then --check; dotnet ef migrations
  has-pending-model-changes with same project and startup project.
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3schema/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramReplyOutbox|FullyQualifiedName~ModelContractTests|FullyQualifiedName~ReadProvisioningMigrationTargetTests'
- [ ] Schema change gate: ./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged
  on dedicated disposable test resources only, per schema README. No manual admin
  commands or secret output. Check each batch, cleanup and catalog evidence; report
  exact commands/results, timings, parallelism, logs/TRX, limitations, tests_final,
  cleanup, and confirm stop of all commands/writes before RESULT then scripted wait.

## Codex C1 — recover the failed schema gate, no staging-store work

P3-REPLY-SCHEMA-C1. Same rules and branch. No editing original report, migrations or schema
unless a proven defect. Scope extension only for the three blockers of this gate:
- server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramSlashScopeDatabaseTests.cs,
  server/src/BrewBotApp.Infrastructure/{Telegram/Telegram{PrivateSlashProcessor,SlashExecutor,
  SlashServiceCollectionExtensions},Repositories/Telegram{Inbox{ClaimRepository,BindRepository,
  BoundReader,BoundVerification,LeaseTransitions},ConversationAppendRepository}}.cs and
  corresponding Infrastructure.Tests/{Telegram,Repositories}/*Tests.cs, only minimal proven fix.
- server/tests/BrewBotApp.TestSupport/Postgres/OwnedDatabaseRegistry.cs and
  server/tests/BrewBotApp.Infrastructure.Tests/Postgres/OwnedDatabaseRegistryTests.cs.
- scripts/verify-persistence.ps1, scripts/tests/test-verify-persistence-failure.ps1.
- docs/architecture/schema/verification-telegram-reply-outbox-2026-12-30.md (final evidence),
  docs/superpowers/reports/2026-12-30-phase3-reply-schema-c1-antigravity.md.
Codex reserved draft only .artifacts/p3-stores.md. No other changes. Report if further scope needed.

1. Frozen RED: .artifacts/persistence-verification/bc541f85210c40108efa78c306017942/postgres-results/postgres.trx
   and 08775092...; slash null lines 223/446/761; direct claim/bind + executor test passed.
   Diagnose first rejection (temporary test-only tracing, no secrets, inspect actual fences,
   DI clocks, selection/append, payload and route, compare passing separate repository tests).
   Fix cause not symptoms. Preserve revocation, owner, locking, time, version, duplicate and
   assertion semantics; no loosening, skips, retries, network or wall-clock substitution.
   Rerun affected PG on owned DBs per schema gate, include regression for any uncovered branch.
2. Check parallel failure Registry.Save:105. ReadEntries:146 File.OpenRead can prevent Windows
   atomic replacement during OwnedDatabaseTests.LoadAll scans. Reproduce with deterministic
   controlled overlapping registry read/save on disposable local files (baseline RED, then
   GREEN). Keep atomic publish, allow replacement during reads without concurrent in-place
   writes, keep corrupt/unreadable evidence fail closed. No lock removal or exception masking.
3. Reproduce ValidateSet Reason overwritten by foreach $reason (:123) in synthetic child failure
   using actual script fragment, no database, verify reason retained and failure reported,
   then fix loop variable only. Keep all exits, cleanup, reporting and gate criteria.
4. Run offline final as above under .artifacts/p3schemac1/final with focused filter
   'FullyQualifiedName~Telegram|FullyQualifiedName~OwnedDatabaseRegistry'; run script regression.
   Run full ./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4
   once final on dedicated disposable resources, all suites + cleanup required. No persistent GET.
   Preserve evidence. Report each cause/fix, exact results/exits/TRX/cleanup and tests_final.
   All commands/writes stopped before RESULT then scripted wait. No commits.

## Codex C2 — make the schema verification gate trustworthy under concurrent runs

P3-REPLY-SCHEMA-C2. Base now 0af0467 (only workflow docs changed; refresh them).
No changing application/schema, earlier reports, GET, external services or commits.
Only scripts/{verify-persistence.ps1,tests/test-verify-persistence-failure.ps1},
server/tests/BrewBotApp.TestSupport/Postgres/OwnedDatabaseRegistry.cs,
server/tests/BrewBotApp.Infrastructure.Tests/Postgres/OwnedDatabaseRegistryTests.cs,
docs/architecture/schema/verification-telegram-reply-outbox-2026-12-30.md,
docs/superpowers/reports/2026-12-31-phase3-reply-schema-c2-antigravity.md.
Codex owns .artifacts/p3-stores.md only. Same handoff rules, tests_final and stopped writes.

Frozen RED .artifacts/persistence-verification/5c224c7a280743049ac87e0f926612e8:
1. Line 148 incorrectly rejects 75 proven tables. Compare exact nonempty distinct table
   names (ordinal) with docs/architecture/schema/catalog.json instead of hardcoded 74;
   continue requiring passing child and each proof. Synthetic RED/GREEN via actual script
   logic for correct coverage, missing, duplicate/substitution, failed child and missing proof.
2. Registry.LoadAll failed in Recovery...RoleCommitted during concurrent churn. Current
   ReadEntries lists *.json and treats even FileNotFoundException between enumeration and
   open as unreadable. Reproduce deterministically in isolated local registry; distinguish
   a removed entry from a locked, malformed, unreadable, or still present entry. Only
   skip a genuinely gone path (confirm via fresh successful directory enumeration if
   necessary, never File.Exists alone). Fail closed for all other errors, preserve
   ownership and cleanup semantics. Keep C1 overlap regression, no retries masking faults.
3. Full real 4-thread PG gate exceeded 900s with 191/194. Use bounded 1800s budget in
   verify-persistence.ps1 for parallel jobs, keep exit/TRX/cleanup enforcement unchanged.
   No relaxing checks or serializing. End with script regression, offline final as C1
   under .artifacts/p3schemac2/final then full ./scripts/verify-persistence.ps1
   -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4. Report actual
   timings/counters/commands, causes, cleanup, limitations, evidence paths and exits.
   Preserve all evidence. No partial pass. Publish RESULT then scripted wait.
