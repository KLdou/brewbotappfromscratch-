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

## Phase 2 server decision

The roadmap's server workflow is accepted on feat/application. The acceptance
boundary is Application calls plus persistence and the reminder worker with an
injected transport. No Telegram sender, continuously hosted job, UI, merge, deployment
or external publication is implied. User acceptance remains separate.

The priority snapshot contains 53 P1/MAJOR references, not 53 independent defects.
Reviewed against the dated register notes and evidence above; none is an outstanding
functional blocker for the server workflow.

| Queue | References | Evidence / disposition |
| --- | ---: | --- |
| A | 13 | Fill replay, confirmation binding, failed saves and clean replays, locks, reservations, measurement lineage, archive guard and log redaction: 81, 1, 2, 5, 6, 7 register entries. |
| V | 7 | Guarded Down on populated history (12.1); Slice7B/C including swap and barriers now green (1.3, 3.16, 10.1); actual-results-v1 reader (15.1, 19.1): 131/131 and reciprocal inventory-history-v1 rejection in [Dec 18 acceptance](2026-12-18-brew-actual-results-get-provision-acceptance-codex.md#отдельное-поколение-postgresql). The [Dec 29 run](2026-12-29-get-profile-antigravity.md) covered session-analysis-v1 only (BrewSessionAnalysisReadTests 4/4); migration history DI (5.1). |
| B | 6 | Lock namespace follows shared unique keys; audit disposal, NUL, fermenter isolation, Whirlpool and reservation pool verified (6.3, 5.6/7/11/14/15). |
| T | 3 | 5.16/17 and 6.14 above. |
| D | 10 | DI, bounded cleanup, style exclusions and GET baseline corrected or verified; transaction ownership and measured-vs-possible performance costs distinguished above. |
| X | 14 | Prior dispositions retained: usage, forecast, correction and measurement contracts (3, 7, 8), read-only mutation denial (6.1 CommandAccessServiceTests), external originals ignored and none tracked (9.1). |

Additional controls: 1a7867e verified stale writer rejection and fresh metadata,
captured four measurement revisions, required distinct matching corrections and one
usage input from pre-command seeds. A deliberately dropped link is detected.
Scope is the tested projections, not a general EF simulator.
See [step C1](2026-12-30-steps-proof-c1-antigravity.md).

The register remains itemized. Test-only P2/P3 observations, structural costs and
future surfaces are not marked resolved by these passes. No legacy migration,
profile rollback drill or blanket sign-off on unrelated findings was performed.

4629599: [usage proof](2026-12-30-usage-proof-antigravity.md) and
[C1](2026-12-30-usage-proof-c1-antigravity.md) verify rollback for record, correct,
void, swap and associate, including non-empty prior snapshots, calculation metadata,
stock and transactions. Successful writes preserve earlier events as the history
grows from one to two, three and four entries.

Final evidence reviewed (passed/failed/skipped, all final exits 0):
- Step C1: 27/0/0 in 25.7 s; Infrastructure 3751/0/0 in 62 s.
- Usage: initial null metadata exposed the fake baseline gap. After correction,
  focused 91/0/0 in 23.27 s, Application 1418/0/0 in 5.33 s and Infrastructure
  3753/0/0 in 59.72 s before assertion-only C1.
- Usage C1: Release build 14.06 s, no warnings or errors; focused 91/0/0 in 23.82 s.

Retained reports; removed verified transient evidence for phase2accept, p2stock,
p2steps/C1 and p2usageproof/C1. Unrelated prior ntfpg diagnostics retained.
