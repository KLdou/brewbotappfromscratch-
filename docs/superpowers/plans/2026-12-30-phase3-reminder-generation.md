# S2-092.01 — allocate available reminder generations

ER-REMINDER-GENERATION / Antigravity file mode. Includes S2-090.03, 091.01,
093.01. Independent check at 508d52b: uq_notification_logical covers the owner,
key and generation regardless of kind, plan or session. The shared store loads
managed history only inside the target scope. Returning generation 1 or latest+1
unconditionally collides even without a race.

Previous tracking task accepted at 508d52b: offline RED 5 then 126 focused,
1757 app and 3778 infra passed. Owned PG both NoTracking scenarios red then
4/4 passed including TrackAll; corrected method class filters verified. First
configuration rejection before leases and build-only failure created no DB;
all provisioned runs cleanup exit 0, no findings. Temporary evidence removed.

## Scope

Only server/src/BrewBotApp.Application/Notifications/ReminderReconciliation.cs
and ReminderReconciliationModels.cs; server/src/BrewBotApp.Infrastructure/Repositories/
ReminderStore.cs. Tests: server/tests/BrewBotApp.Application.Tests/Notifications/
ReminderReconciliationTests.cs and ReminderReadProjectionTests.cs; server/tests/
BrewBotApp.Infrastructure.Tests/Repositories/ReminderStoreTests.cs and
ReminderReconciliationRepositoryTests.cs. Report in docs/superpowers/reports/
2026-12-30-phase3-reminder-generation-antigravity.md. Apply test-first,
architecture, database, csharp, verification. No schema, configuration, migration,
constraint/lock changes, live DB, unrelated edits, patch use or commits.

## Contract

- Add a separate optional occupancy input preserving existing constructors.
  In the shared input loader, query all same-owner rows for desired logical keys
  only, across scopes/kinds/statuses, no tracking; project just key/generation
  (owner if needed). Skip when no desired keys. One bounded translated query,
  no N+1. Keep the read inside the existing write lock/transaction and reuse on
  the read path. Do not change which rows are treated as managed or load foreign
  rows as managed. Existing validated Custom rows in direct inputs also occupy
  their positions. No foreign owner influence. Preserve existing validation.
- For a new occurrence use the first free positive generation beginning at 1,
  or strictly above the latest managed generation when replacing/recreating.
  Skip occupied positions with checked overflow on exhaustion only. Holes
  remain usable; sparse high Custom entries must not force overflow. Do not
  alter existing managed generations or touch Custom rows. Keep ACK, suppression,
  repeat-only update, history validation, idempotency, ordering and read/write
  parity. A racing unique violation is still a conflict, not success.
- Behavioral RED against unchanged production first (including store-level
  same-owner Custom outside scope blocking generation 1; another owner negative
  control). Cover consecutive collisions, changed schedule, acked unchanged
  and changed, repeat, overflow, sparse high occupancy, due/insert agreement,
  projection, replay, owner/key filtering and Npgsql ToQueryString translation.
  No change to existing assertions just to pass.
- scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/ergen/red
  -FocusedProject both -FocusedFilter 'FullyQualifiedName~Reminder' -SkipFull
  then same focus -Phase final -OutDir .artifacts/ergen/final without -SkipFull.
  Preserve tests_final evidence. No matching persistent GET scenario found.
  Do not claim PostgreSQL execution. Leave logs for review.
