# Phase 2 — server workflow acceptance, 2026-12-30

Scope: Application and Infrastructure without Telegram, LLM, viewer or a real notification
provider. These are independent cases, not a claim of one end-to-end UI run, an exhaustive
persistence suite, a migration round trip or a production performance certification.

## Live verification

Codex at 95573a1, 16 logical CPUs, Release net10.0, existing build, no restore, TRX
443e5bbb2a164608919163587529c033/accept.trx, 149.99 s including cleanup. Filter:

    FullyQualifiedName~BrewSessionSlice7|FullyQualifiedName~BrewMeasurementSlice8|FullyQualifiedName~InventoryBalanceDatabaseTests|FullyQualifiedName~InventoryPackageReservationDatabaseTests|FullyQualifiedName~InventoryWasteDatabaseTests

28/28 passed, none skipped; test and cleanup exits 0, no findings or remaining leases.
This supersedes the previous fixture failures and the deferred write checks for this filter.
All writes were to disposable PostgreSQL databases. No writes to GET profiles by these tests.

- A and B: [9a49b7e](2026-12-30-stock-antigravity.md), separate final run 3/3.
  Inspected final code, style, Release build, TRX and cleanup. Owned 230 g Magnum, 40 g
  held for X, 190 g usable; three AA values and no other owner's 500 g. Reservation
  seeded against real plan keys, not a lifecycle command test. 20 g at 12% becomes
  16.90 g at 14.2%; unknown reference gives a reason rather than a fabricated dose.
  Fresh stock and receipt unchanged. Mass and volume each reach exactly zero after
  three deductions and one retry; four ledger rows each. Balance and waste races,
  replay, rollback, historical audit and pool exclusions covered by the 28 above.
- D: Slice7A lifecycle and replay; BrewSessionWriteReplayTests.Example_D and
  ReminderScheduleTests.ExampleD cover actual start versus estimate and cascade:
  reached at 10:04, reported at 10:05, 20-minute rest due at 10:24.
- E: Slice7B example E correction and timeline, plus usage replay tests for
  20 to 15 g, returning 5 g without changing the plan. Separate Slice7B test
  exercised active fulfillment, A to B package swap and idempotent replay (46.1).
  Slice7C includes completion, cancellation and both archive/fill race orders.
  Slice8A/B covers measurement history, simultaneous updates, calibration snapshots,
  correction selection and rollback of the second phase.
- Reminders: 3b4efa8 disposable PostgreSQL 3/3, including competing workers,
  catch-up, stale delivery fencing, completion suppression and acknowledgement;
  PlanReminderScheduleTests covers Minsk and DST local midnight. Reconciliation
  schedules mash pH at +15 minutes. Delivery here means the server dispatch boundary.
- 5.16/17/20 and 6.14: f135e41, 2c37fe2 and 70c6db7 (17 recipe, water and
  plan commands in 7 live cases), dc6c99a, 1124108, 4e5bcb0 and 95573a1.
  Distinct read profiles actual-results (159), session-analysis (4), equipment-resources
  (4) passed in their respective runs; final catalog guard 27/27, 48 IDs, 167 methods,
  168 mappings. This is new targeted evidence, not retrospective approval of every
  December change. Temporary phase2accept and p2stock logs are disposable after review;
  keep the durable reports and unrelated unresolved evidence.

## Review dispositions and limits

- 5.5 / 6.12: the double flush described in the review is absent from
  InventoryOperationPersistence. It calls transaction.CommitAsync, not an extra save.
  Write adapters request operations through the scoped UoW/transaction; EfUnitOfWork
  owns the physical transaction and final save. Explicit intermediate UoW flushes are
  needed for dependent rows. Scoped suppression of automatic version advancement for
  manually versioned changes is **not** suppression of the original-version predicate.
  Concrete context use for locks, tracking and suppression remains coupling; the
  October repository boundary is not a claim that writers never request commit.
  Keep the user-approved direction; do not introduce a second transaction owner.
- 6.6: context-local query fault state is intentional. No evidence of a measured
  bottleneck justifying sharing a stateful interceptor or introducing pooling.
- 6.7: inspected loop sites in all seven named files. Recipe and plan writers flush
  by dependency depth/wave, not per sibling; lifecycle, reservation reads, operation
  persistence and account reads do not issue the alleged per-item awaits.
  CanonicalIngredientCatalogRepository preloads same-kind nodes but can still query
  each missing cross-kind ancestor with a visited guard. This is a real conditional
  cost, not seven general N+1 defects. Track deep/cross-kind chains for profiling.
- 6.8 / 6.13: owner locking spans validation, snapshot and audit by design; moving
  decisions outside the lock risks stale allocations. Race tests prove safety, not
  throughput. Lock duration, deep chains and large writer decomposition remain design
  work, not failures of the tested workflow. No blanket closure of either review.
- 46.2: current ProjectionHistory filters revisions by unit, Projection scopes reservations
  by unit and exact touched IDs; PlanLines preserves explicit substitution. No implicit
  neighboring fulfillment by canonical/package. A line ID alone is not proof of historical
  fulfillment; ambiguous legacy event links must not be silently repaired. Keep distinct
  from separately confirmed sibling reductions. Further test-strength findings remain
  individually tracked in the external review register.
