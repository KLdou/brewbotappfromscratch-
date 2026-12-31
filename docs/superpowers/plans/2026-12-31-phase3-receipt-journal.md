# P3-RECEIPT-JOURNAL — durable atomic InventoryReceiptRecoveryStore

Base 5579bfb. Roadmap §3 no duplicate stock mutation, existing Application Communication/Recovery,
2026-12-30-phase3-receipt-recovery plan and InMemoryInventoryReceiptRecoveryStore tests
define behavior. AGENTS/GEMINI + handoff/test-first/architecture/csharp/database/verification/
review-and-cleanup. Antigravity, feat/telegram-ai. No commits, external APIs, host/DI wiring,
secret output, old data or persistent GET DB changes. No changes to Application, tools, inbox,
outbox or generic tool_execution. Codex reserves .artifacts/p3-receipt-bridge.md.

## Allowed paths (only as needed, follow 1e8850e conventions)
- server/src/BrewBotApp.Infrastructure/Persistence/: BrewBotDbContext.cs,
  Models/{Communication/InventoryReceiptJournal*,Identity/AppUser}Row.cs,
  Configurations/Communication/InventoryReceiptJournal*Configuration.cs, navigation-manifest.json,
  Migrations/BrewBotDbContextModelSnapshot.cs and one new <14 digits>_InventoryReceiptJournal
  migration pair. No old migration changes. In same Infrastructure: Repositories/
  InventoryReceipt{Journal*,RecoveryStore*}.cs (internal, no consumers yet).
- docs/architecture/database-map.md, schema/{catalog.py,render.py,README.md,
  verification-receipt-journal-2026-12-31.md}, generated catalog.json, table-register.md,
  modules/*.md and svg/*.svg via render.py only.
- server/tests/BrewBotApp.Infrastructure.Tests/{Mapping/{ModelContract,InventoryReceiptJournal*},
  Persistence/InventoryReceiptJournal*,Repositories/InventoryReceipt{Journal*,RecoveryStore*},
  Postgres/{ReadProvisioningMigrationTarget,ReadFixtureSourceDrift,*FixtureProfile,
  ActualResultGetSeed,EquipmentResourcesGetSeed,SessionAnalysisGetSeed}}Tests.cs;
  BrewBotApp.Postgres.IntegrationTests/{Schema/{FullSchema,InventoryReceiptJournal*},
  Commands/InventoryReceipt{RecoveryStore*,Journal*}}Tests.cs;
  BrewBotApp.RoundTrip.IntegrationTests/{CoverageTests.cs,persistence-coverage.json,
  Modules/CommunicationRoundTripTests.cs}; BrewBotApp.TestSupport/{Fixtures/CommunicationGraph.cs,
  Postgres/Reads/{ReadProvisioningMigrationTarget.cs,ReadFixtureProfiles.md},
  Fixtures/Reads/*.manifest.json} only for graph, exact assembly chain and source digests.
- docs/superpowers/reports/2026-12-31-phase3-receipt-journal-antigravity.md

## Contract
- [ ] Add brew.inventory_receipt_journal and brew.inventory_receipt_journal_update.
  Immutable ID, owner (restrict AppUser FK), exact route (bot, chat, optional thread),
  primary update, message, correlation, arguments, globally unique normalized server key
  (1..256 UTF8 bytes). Unique bot+chat+message (thread is access fence, not identity).
  Every update including primary mapped exactly once by PK bot+update to same-bot entry
  via composite FK. Atomic create with first mapping. Index FK paths; guard populated Down.
  Positive update/message/version, nonempty identifiers, nonblank route/key.
- [ ] Persist PreparedInventoryReceiptRecord losslessly. Strictly typed columns or bounded
  typed JSONB object snapshots for arguments/result/error (roundtrip decimal, optional
  fields, DateOnly, exact DateTimeOffset, replay flag, CommandFailureKind); no raw inbound,
  model, exceptions or provider details. Reject invalid payloads fail closed. State CHECKs
  enforce matrix below incl nullability (beware PostgreSQL UNKNOWN), UTC lease only while
  Executing/Delivering, safe delivery failure code only for failed delivery, version >=1.
- [ ] Internal InventoryReceiptRecoveryStore : IInventoryReceiptRecoveryStore. Inject trusted
  IApplicationActorContext, IServiceScopeFactory and TimeProvider. Each call fresh isolated
  scope/context, IUnitOfWork transaction for writes, never share ambient tracked domain
  context even after failed commit. Honor cancellation, propagate uncertainty, no hidden
  retries of domain actions. Require nonempty current actor with CanMutateDomain matching
  owner. Claims/saves select by actor owner + entryId; foreign indistinguishable from missing.
  No returned data on mismatch. Valid inputs per InventoryReceiptRecoveryCoordinator.
- [ ] Prepare atomic under concurrency even if overlapping keys (transaction advisory locks
  per identity/message/key in deterministic sorted order, separate fresh read after locks,
  or equivalent). No unstable process hash, no global lock. Existing exact match or same
  message on new update returns immutable first winner, regardless of new proposal/key;
  bind new alias only on authorized prepare. Conflict for split identities, different
  message on known update, or new message reusing key. Compare exact trusted route incl
  thread and owner. Lookup follows in-memory semantics incl same message new update,
  no writes; coherent snapshot for both indexes. No stale tracked reads.
- [ ] Lock row before clock sample/transition. Lease 2 min (UTC, expired at equality).
  Use monotonic ConcurrencyVersion starting at 1, advance exactly once per transition;
  claim returns positive new version as fencing token. Reject wrong/expired/stale tokens
  or stage without mutation (StaleFencingToken). Never hold locks across calls.
  Prepared/NotReady -> Executing/NotReady; active Busy; unknown or expired Executing
  requires AllowRecovery otherwise RecoveryRequired. Only valid active execution save:
  CommitOutcomeUnknown/NotReady, Failed/NotReady with typed error only (terminal), or
  Succeeded/Pending with typed receipt only. No second execution of terminal outcomes.
  Only Succeeded eligible for delivery: Pending, Failed or expired Delivering ->
  Delivering; active Busy; delivered terminal. Save Delivered or Failed, allow only
  delivery_failed/delivery_exception as failure code. NotEligible and Busy per fake.
  This is durable state, NOT permission to directly send a Telegram reply.

## Evidence
- [ ] Real mapping/policy RED before implementation. Owned PG schema tests upgrade
  populated fifth migration, constraints incl invalid state/lease/payload, owner FK,
  aliases and downgrade guard, roundtrip and catalog parity. Preserve historical GET
  targets and SQL hashes; allow only exact optional sixth migration after previous
  chain. Reject gaps/reorders/unknown suffixes. No weakening fixture checks.
- [ ] Owned PG store tests: independent scopes racing same update and message, aliases,
  key collision/split identity, foreign and revoked actor, immutable winner and typed
  roundtrip, simultaneous claims; deterministic TimeProvider expiry + takeover and stale
  saves, unknown then recovery, success, typed failure, delivery retry and terminal
  replay. Include isolated store usage with real coordinator and fake adapter/delivery.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3journal/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~InventoryReceiptJournal' -SkipFull
- [ ] python -B docs/architecture/schema/render.py then --check; dotnet ef migrations
  has-pending-model-changes per repo. Keep evidence.
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3journal/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~InventoryReceipt|FullyQualifiedName~ModelContractTests|FullyQualifiedName~ReadProvisioningMigrationTargetTests'
- [ ] ./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4
  Owned disposable DB only per schema README, allow ~20+ minutes. Validate children,
  schema comparison and cleanup. No manual admin commands. Report RED, commands,
  duration, CPU, TRX, limitations, tests_final; stop all commands/writes before RESULT.
  Scripted wait.

## Codex C1 — enforce lease at commit and lossless persisted quantities

Base 5579bfb, same assignment, Gemini / Antigravity. Preserve initial evidence. Only edit
Repositories/InventoryReceipt{RecoveryStore,JournalSerializer}.cs and corresponding
Infrastructure.Tests/Repositories and Postgres.IntegrationTests/Commands
InventoryReceiptRecoveryStoreTests.cs from original scope, schema verification note
(results only) and docs/superpowers/reports/2026-12-31-phase3-receipt-journal-c1-antigravity.md.
No migration, harness or registry changes.

- Store samples UTC at the locked read but uses unconditional CommitAsync at original lines
  574,655,736,815,903,975,1058. A delayed UPDATE can publish an already expired claim
  or stale save. Use existing IUnitOfWorkTransaction.TryCommitBeforeAsync with the same
  clock for both claims (new lease) and all five fenced saves (locked active lease).
  A false result rolls back: claim returns Busy without token or entry; save returns
  StaleFencingToken without updated entry. Do not catch uncertain commit as success.
  Compute lease from sampled UTC, not a clamped future UpdatedAt; fail closed on clock
  regression if a valid 2 minute lease cannot be guaranteed. Keep normal prepare unfenced.
  Add deterministic owned PG coverage crossing equality AFTER update before commit for
  both claims and execution + delivery saves. Verify unchanged row and version by fresh
  read and valid retry; no wall sleeps.
- InventoryReceiptJournalSerializer.ReadDecimalString currently accepts strings rounded by
  decimal.TryParse, e.g. 0.00000000000000000000000000001 becomes zero. Reject noncanonical
  persisted decimal strings by ordinal comparison to invariant G serialization after parse
  for arguments and receipt; keep valid precision/scale. Reject malformed UTF16 strings
  before Utf8JsonWriter can silently replace with U+FFFD; no payload in diagnostics.
  Add behavioral RED unit tests for underflow, rounding near one, malformed strings and
  valid scale/Unicode round trips.
- Initial PG 6ad0a1615e924979916903c157033cb0 225/226: harness RoleCommitted failed on
  global registry read (OwnedDatabaseTests.cs:231). No proof of cause; do not weaken or
  skip tests. Rerun full schema gate on corrected tree, retain diagnostic evidence.
- ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3journalc1/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~InventoryReceiptRecoveryStore' -SkipFull
- ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3journalc1/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~InventoryReceipt|FullyQualifiedName~ModelContractTests|FullyQualifiedName~ReadProvisioningMigrationTargetTests'
- ./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4
  Allow ~20+ minutes. Validate each child, schema catalog, cleanup. No old data or GET
  DB, external services, secrets or manual admin. Report commands, duration, CPU, TRX,
  limitations, tests_final. Stop all commands and writes before RESULT; scripted wait.
