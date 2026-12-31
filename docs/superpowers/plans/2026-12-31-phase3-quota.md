# P3-QUOTA — atomic daily model and transcription allowance

Base f433acc; additive prerequisite for roadmap §3 Execution and quota limits. No provider,
host, Telegram state machine or live activation. Codex reserves .artifacts/p3-meter.md.
Follow AGENTS/GEMINI, handoff/test-first/architecture/csharp/database/verification/cleanup.
Antigravity, feat/telegram-ai. No commits, credentials in output, old data or GET DB changes.
Use b3c9910 (TelegramReplyOutbox) conventions, schema README, database-map. No discovery
implementation dependency; usage units follow InventoryTurnTokenTotals, not money.

## Scope (only as needed)
- server/src/BrewBotApp.Infrastructure/Persistence/: BrewBotDbContext.cs,
  Models/{Communication/AiQuotaReservation,Identity/AppUser}Row.cs,
  Configurations/Communication/AiQuotaReservationConfiguration.cs, navigation-manifest.json,
  Migrations/BrewBotDbContextModelSnapshot.cs and one new <14 digits>_AiQuotaReservation
  EF migration pair. No historical migration edits. In same Infrastructure: Repositories/
  {IAiQuota*,AiQuota*}.cs (internal, no registration or consumers yet).
- docs/architecture/database-map.md, schema/{catalog.py,render.py,README.md,
  verification-ai-quota-2026-12-31.md}, generated catalog.json, table-register.md,
  modules/*.md and svg/*.svg from render.py only.
- server/tests/BrewBotApp.Infrastructure.Tests/{Mapping/{ModelContract,AiQuota*},
  Persistence/AiQuota*,Repositories/AiQuota*,Postgres/{ReadProvisioningMigrationTarget,
  ReadFixtureSourceDrift,*FixtureProfile,ActualResultGetSeed,EquipmentResourcesGetSeed,SessionAnalysisGetSeed}}Tests.cs;
  BrewBotApp.Postgres.IntegrationTests/{Schema/{FullSchema,AiQuota*},Commands/AiQuota*}Tests.cs;
  BrewBotApp.RoundTrip.IntegrationTests/{CoverageTests.cs,persistence-coverage.json,
  Modules/CommunicationRoundTripTests.cs}; BrewBotApp.TestSupport/{Fixtures/CommunicationGraph.cs,
  Postgres/Reads/{ReadProvisioningMigrationTarget.cs,ReadFixtureProfiles.md},
  Fixtures/Reads/*.manifest.json} only for graph, exact assembly chain and reproducible source digests.
- docs/superpowers/reports/2026-12-31-phase3-quota-antigravity.md.
  No scripts/shared settings, shared DB changes, secrets or network calls to providers.

## One reservation per paid attempt
- [ ] Mapping RED, then brew.ai_quota_reservation, communication module, standard owned
  mutable id uuid PK (trusted nonempty attempt id), user_id required app_user FK RESTRICT,
  owner alternate key; created_at/updated_at timestamptz defaults CURRENT_TIMESTAMP,
  concurrency_version bigint >=1 default 1 EF concurrency token. updated_at >= created_at.
  Required correlation_id uuid nonempty (tracing only, not unique), usage_day date UTC,
  resource text Tokens|AudioSeconds, reserved_units integer >0, charged_units bigint nullable
  (NULL outstanding, else settled >=0, may exceed reservation for real overrun). Enforce with
  checks incl nonempty IDs; index (user_id, usage_day, resource). No content or identifiers
  from external platforms. Guard Down with SQL exception if any rows; empty downgrade works.
- [ ] Store, scoped clean BrewBotDbContext + TimeProvider, asynchronous with cancellation.
  ReserveAsync(ownerId, attemptId, correlationId, resource, requested, dailyLimit, ct):
  trusted internal inputs only; positive int requested & limit, defined resource, nonempty
  IDs. Missing owner/invalid -> reject. Only a newly committed grant permits provider work.
  Reused id (including changed payload, owner, resource, next day, already settled) ->
  conflict without re-grant or disclosing foreign data. Correlation may repeat on new attempts.
  Follow existing scoped IUnitOfWork conventions. Serialize reserve and settlement per owner inside short READ COMMITTED transaction (tracked owner not mutated;
  parameterized SELECT ... FOR UPDATE then separate fresh aggregate). Use UTC day from clock
  after lock. Sum COALESCE(charged_units,reserved_units) for owner/day/resource using
  overflow-safe exact math even at bigint max (e.g. numeric or bounded sum). Deny if no
  remaining. Tokens grant min(requested,remaining), AudioSeconds exact or deny. Return actual
  grant + day. No row on denial. Concurrent duplicate id cannot authorize twice; handle
  exact unique conflicts, not all DB errors. No remote calls in transactions.
- [ ] SettleAsync(ownerId,attemptId,chargedUnits,ct) once on original day even after midnight.
  Nonnegative long, owner-bound, atomic; identical replay succeeds without update, conflicting
  amount or foreign/missing fails unchanged. No double release, no backwards timestamps.
  Crash/unknown usage leaves outstanding fully counted for its day. Persistence errors and
  cancellation must never authorize work. No in-memory cache of allowance. Clean tracker
  on failure; use project patterns. Include a concise contract for future callers.

## Verification
- [ ] Real behavioral RED before implementation (test scaffolds allowed). Mapping by name,
  policy, invalid and boundary cases. Add real owned PostgreSQL coverage for upgrade
  from populated fourth migration, preservation, defaults, checks, FK, downgrade guard,
  concurrency, round trip and catalog parity. Keep historical targets and SQL hashes;
  permit only exact new fifth migration in addition to prior valid chains, test gap/reorder/
  unknown suffix rejection and absence from pinned GET DDL. No fixture weakening.
- [ ] Owned PG repository tests: two concurrent independent contexts requesting 7/10
  tokens grant 7+3 only (deterministic lock contention); replay same id never grants;
  settle 7 at 2 frees 5 once only, competing settlements, actual overrun stops later grants,
  zero settlement, huge charges, day rollover with outstanding and late settlement,
  isolated owners/resources, audio 7 then 4/10 denied, cancellation and rollback.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3quota/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~AiQuota' -SkipFull
- [ ] python -B docs/architecture/schema/render.py then --check; dotnet ef migrations
  has-pending-model-changes with Infrastructure project and startup project per repo.
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3quota/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~AiQuota|FullyQualifiedName~ModelContractTests|FullyQualifiedName~ReadProvisioningMigrationTargetTests'
- [ ] ./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4
  Dedicated disposable test databases per schema README, previously diagnosed parallel load.
  Validate every child, cleanup and catalog. No manual admin commands; redact all evidence.
  Report commands, RED, elapsed, CPU, TRX, cleanup, limitations and tests_final boolean.
  Stop all commands and writes before RESULT; scripted wait.
