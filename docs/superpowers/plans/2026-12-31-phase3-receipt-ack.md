# P3-RECEIPT-ACK — explicitly link a successful receipt to its one durable Telegram reply

Base 4077552, single integration branch feat/telegram-ai. Gemini owns shared source, no commits.
Per user isolated Sol owns only .artifacts/p3-receipt-reply-sol/ with separate offline harness.
Codex reserves .artifacts/p3-receipt-runtime.md for planning. AGENTS/GEMINI, handoff, test-first,
architecture, csharp, database, verification, review-and-cleanup. Roadmap §3 exactly-once stock
effects and delivery recovery. Reuse receipt journal, inbox verification, staging and positive
ack flow. Never infer receipt delivery from matching reply text, a non-receipt reply to a
message, or just the presence of a journal row. No Application/host/DI activation, model, live
provider, external calls, old application data, secrets in output, persistent GET DB changes.

## Allowlist (only as needed; follow 7388fdb and b3c9910 conventions)
- server/src/BrewBotApp.Infrastructure/Persistence/: Models/Communication/{TelegramReplyOutbox,
  InventoryReceiptJournal}Row.cs, Configurations/Communication/{TelegramReplyOutbox,
  InventoryReceiptJournal}Configuration.cs, navigation-manifest.json,
  Migrations/BrewBotDbContextModelSnapshot.cs and one new <14 digits>_TelegramReceiptOutboxLink
  migration pair. No edits to historical migrations.
  PG command tests TelegramReceiptPreparationFenceTests.cs from da594eb may be fixed only
  for demonstrated harness issues in the first authorized live run (no weakening, report).
- Same Infrastructure: Repositories/{TelegramSlashReplyStagingStore,TelegramReplyDeliveryStore,
  TelegramReplySourceValidation,TelegramReceiptOutbox*,InventoryReceiptRecoveryStore}.cs and
  Telegram/ITelegram*ReplyStagingStore.cs (no breaking existing port changes).
- docs/architecture/database-map.md, schema/{catalog.py,render.py,README.md,
  verification-receipt-ack-2026-12-31.md}, generated catalog.json, table-register.md,
  modules/*.md and svg/*.svg via render.py only.
- server/tests/BrewBotApp.Infrastructure.Tests/{Mapping/{ModelContract,InventoryReceiptJournalMapping,
  TelegramReplyOutboxMapping,TelegramReceiptOutbox*},
  Persistence/TelegramReceiptOutbox*,Telegram/{TelegramReceiptOutbox*,TelegramSlashReplyStagingStore,
  TelegramReplyDeliveryStore},Postgres/{ReadProvisioningMigrationTarget,ReadFixtureSourceDrift,
  *FixtureProfile,ActualResultGetSeed,EquipmentResourcesGetSeed,SessionAnalysisGetSeed}}Tests.cs;
  BrewBotApp.Postgres.IntegrationTests/{Schema/{FullSchema,TelegramReceiptOutbox*},
  Commands/{TelegramReceiptOutbox*,TelegramReplyDeliveryStoreDatabase,TelegramSlashReplyStagingDatabase,
  InventoryReceiptRecoveryStore}}Tests.cs;
  BrewBotApp.RoundTrip.IntegrationTests/{CoverageTests.cs,persistence-coverage.json,
  Modules/CommunicationRoundTripTests.cs}; BrewBotApp.TestSupport/{Fixtures/CommunicationGraph.cs,
  Postgres/Reads/{ReadProvisioningMigrationTarget.cs,ReadFixtureProfiles.md},
  Fixtures/Reads/*.manifest.json} only for graph, exact assembly chain and source digests.
- docs/superpowers/reports/2026-12-31-phase3-receipt-ack-antigravity.md

## Contract
- [ ] Add nullable UUID receipt_journal_id to brew.telegram_reply_outbox, no default/backfill.
  Restrict FK (user_id, receipt_journal_id) to same-owner journal (user_id,id) with EF principal
  key, unique non-null receipt_journal_id (one outbox per receipt). Promote existing uq_inventory_receipt_journal_owner
  index to the corresponding alternate key, as for conversation_message (no duplicate index).
  Preserve uniqueness and existing column positions; restore index on permitted downgrade. Guard Down if links exist. Update both outbox FromSql projections.
- [ ] Concrete staging store adds internal TryStageReceiptAsync taking same args as TryStageAsync
  plus server Guid receiptEntryId before CT. Share existing transaction and staging guards. Under
  inbox lock, then conversation/source locks, lock journal FOR UPDATE. Require exact source:
  journal ID, owner, correlation=inbox ID, bot, invariant private chat string, null thread, positive
  source update=primary update, Telegram message ID. Require Succeeded/Pending and stored success
  payload. Stage with link atomically; no journal delivery transition here. Ordinary TryStageAsync
  must fail closed if a matching journal exists (bot/chat/message or bot/update incl alias),
  except the exact source in terminal Failed/NotReady may stage an unlinked failure reply.
  Preserve slash/ordinary without journal, duplicate completion and deadline/identity recheck.
- [ ] Serialize with immediate claims: while holding journal lock, TryClaimDeliveryAsync must not
  claim a pending receipt with an outbox link (Busy). No inversion: ordinary MVCC link read after
  acquiring journal lock, not FOR UPDATE. Delivery claimed first blocks receipt staging.
- [ ] In TryMarkSentAsync on positive Telegram acknowledgement only, also update the linked
  Succeeded/Pending journal to Delivered with incremented version, nondecreasing timestamp and
  no lease/failure, within the same transaction as outbox Sent and Assistant append. Validate
  trusted original source fields again (incl original Telegram message, NOT send response ID).
  Fail closed and roll back all three if mismatch, stale fence, expiry, cancellation or failed
  persistence. Do not reauthorize mutable access on ack. No journal change on send read, suppress,
  retry, unknown delivery or unlinked reply. Preserve existing cleanup and tracking invariants.

## Evidence
- [ ] Behavioral RED first. Offline mapping + policy checks. Real PG upgrade from populated sixth,
  linked/unlinked roundtrip, invalid owner, duplicate, downgrade guard, catalog parity. Preserve
  historical GET targets/SQL hashes; exact optional seventh only, reject gaps/reorders.
  Real PG store tests including genuine receipt preparation, stage and positive ack, replay,
  unlinked/failed path, concurrent immediate claim exclusion, suppression, retry, late lease loss,
  inconsistent source and rollback. Do not weaken existing tests.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3ack/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramReceiptOutbox' -SkipFull
- [ ] python -B docs/architecture/schema/render.py then --check; dotnet ef migrations
  has-pending-model-changes per repo. Retain evidence.
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3ack/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram|FullyQualifiedName~InventoryReceipt|FullyQualifiedName~ModelContractTests|FullyQualifiedName~ReadProvisioningMigrationTargetTests'
- [ ] ./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4
  Owned disposable DB only, schema README. Verify each child, comparison and cleanup. No manual
  admin commands. Retain evidence; report RED, commands, CPU, elapsed, TRX, limitations, tests_final.
  Stop all commands/writes before RESULT; scripted wait.

## Codex C1 — finish historical compatibility, prevent unacknowledgeable stage, verify all

- Additional allowlist server/tests/BrewBotApp.Postgres.IntegrationTests/Schema/{TelegramReplyOutboxSchemaTests,AiQuotaReservationSchemaTests}.cs
  and report docs/superpowers/reports/2026-12-31-phase3-receipt-ack-c1-antigravity.md.
  Use real failures c27ac02a504d4485835283362baaec70 as RED. Preserve assertions and historical
  migration targets. Handle ALL old schema reads incl tracked concurrency at lines 585/586:
  e.g. composable FromSql with historical columns + NULL::uuid AS receipt_journal_id for both
  tracking contexts (keep actual EF SaveChanges concurrency test), or equivalent. No changes
  to historical migrations, DB admin, timeout, harness or shared config. Keep corrected FullSchema.
- IsMatchingLinkedReceiptForStage currently accepts version long.MaxValue while Ack rejects it;
  staging would permit a real Telegram send with no possible positive ack. Add focused behavioral
  RED for this case then reject max version before staging; preferably share common succeeded /
  pending / payload / version predicate for Stage and Ack. No other scope change.
- Use .artifacts/p3ackc1/{red,final} for baseline and final with original scripts & filters.
  Re-run render --check, has-pending-model-changes and full verify-persistence.ps1 as in original
  plan after fixes. Confirm cleanup including earlier runs, no competing local verifiers.
  Record actual successful evidence in verification-receipt-ack-2026-12-31.md, retain earlier
  results in reports. If a timeout repeats report diagnostic evidence, no unrelated fixes.
  Report tests_final and all writes/commands stopped. Resume scripted wait after RESULT.
