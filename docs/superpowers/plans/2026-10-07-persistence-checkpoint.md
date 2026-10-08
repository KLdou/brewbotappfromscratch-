# Persistence checkpoint - 2026-10-07

## Current state - 2026-10-08

Task2 accepted at `53a4eb5`: all74 EF rows/configurations, full physical migration and exact
source/EF/PostgreSQL comparisons. Task3 is accepted after stopped source and independent reviews:
typed runtime-role write/read graphs for all74 tables, meaningful fresh-context assertions and
actual passing-TRX coverage. Its final evidence remains `.artifacts/persistence-verification/582af806fc344cf08bb679ef75a70b62/`.

Task4 is accepted and committed at `b62c93e`. Stopped-source review and scoped correction
review passed; final whole-branch review approved the persistence slice with no Critical or
Important findings. One nonblocking test-diagnostic Minor is recorded in the
[final review](../../architecture/schema/review-full-persistence-2026-10-08.md) and
[execution decisions](../../decisions/2026-10-08-persistence-execution.md).
Final runner evidence: `.artifacts/persistence-verification/3f8796d27eca484a9c7ecf9e258b964a/`.
Build had 0 warnings/errors; 31 unit + 47 PostgreSQL + 10 round-trip tests passed; 74/74 table
coverage; live/catalog and EF/source differences empty; owned cleanup had no findings. CPU16;
three projects parallel with prescribed settings; elapsed 289.173s. The full acceptance record is
in [verification-full-persistence-2026-10-07.md](../../architecture/schema/verification-full-persistence-2026-10-07.md).
Owned test administration coordinates expensive CREATE/migration/reference-DDL/DROP batches only;
domain DML remains parallel. DROP90s and outercleanup500s reflect an observed successful56s
checkpoint wait. Application UoW commit20s and rollback/dispose5s are unchanged.

Task4 review fix round 1 adds test-scoped worker cancellation/join and runtime-role PK/required-FK
negative proofs. Its affected-class rerun `008b01ec9d0f4f6ba7fa2cc764c42954` passed 18 UoW + 16
constraint tests; cleanup was empty. It used one bare-`-m` Release build, 16 processors and the
prescribed max-zero settings. Full suite/schema evidence above remains valid because this fix did
not change production code, EF mapping, migration, or schema metadata; see the appended section in
the [acceptance report](../../architecture/schema/verification-full-persistence-2026-10-07.md).

The persistence schema is complete for all 74 storage tables. Feature-phase work remains separate.
All four implementation tasks are complete. Keep the committed `feat/full-persistence` branch
and its worktree for review; integration/publishing have not been requested.
Do not restore old draft backups or redispatch Tasks1-4. The Oct7 pause record below is historical.

## Historical pause

Stopped at the user's request for today. All implementer commands/writes have stopped;
no Task2 PostgreSQL lease or background helper remains. Work resumes in the existing worktree.

## Workspace

- Worktree: `D:/Projects/brewbotappfromscratch/.worktrees/full-persistence`
- Branch: `feat/full-persistence`
- Accepted foundation: `3f6c5d5` (`build: add persistence unit of work and owned database harness`).
- Mapping decision/plan: `4117acf`; additional transaction test contract: `4827a23`.
- Main checkout has not been merged. No push/publish was performed.
- Local ignored connection file: `D:/Projects/brewbotappfromscratch/.env`.
  Use the runner's explicit `-EnvFile`; never print/commit credentials.

## Accepted Task1

Pinned six-project solution, Application UoW ports, transactional EF adapter,
exact-owned PostgreSQL test database/role lifecycle, interruption recovery and verification runner.
Stopped implementation independently reviewed and committed after two fix rounds.
Final gate: 19 unit +12 actual PostgreSQL18 integration tests passed, no failures/skips;
cleanup exit0/no findings; 16 logical processors; elapsed49.064s.
Evidence: `.artifacts/persistence-verification/7129d9ca9d834eb0b18a9f24130488be/`.

UoW begins a database transaction before its callback, keeps intermediate Flush operations
inside that transaction and commits at the end. Precommit failures roll back; lost commit
responses are reported as an unknown outcome without automatic retry or compensating deletion.
Real stock/ledger atomicity and row-lock contention gates are scheduled for Task4.

## Task2 draft, not accepted

Uncommitted source is intentionally preserved: generator, 74 typed POCOs, 74 configurations,
234-physical/233-runtime navigation manifest, DbContext changes, design-time factory,
initial EF migration scaffold/snapshot and initial model tests.
Implementer reports Infrastructure compiled with no warnings/errors and 2 focused model tests passed;
this is an intermediate checkpoint, not the prescribed final solution/real-PG gate or code acceptance.
The accidental shadow FK was corrected. No source review or Task2 acceptance has occurred.
Migration `20261007192548_InitialFullSchema` still represents runtime EF metadata; the exact physical
constraint substitutions, deferred FK and special indexes remain to be implemented.

Draft backup: `.artifacts/checkpoints/2026-10-07-task2-partial/task2-draft.zip` and `snapshot.txt`.
Detailed stopped report: `.superpowers/sdd/2026-10-07-full-persistence/task-2-report.md`.
Persistent task ledger: `.superpowers/sdd/2026-10-07-full-persistence/progress.md`.

## Resume

Resume Task2 of [the approved plan](2026-10-07-full-persistence.md), not Task1.
Assign a bounded Luna implementation task with the existing brief and checkpoint report;
keep Codex responsible for stopped-source acceptance and commits.
Start with generator `--check`, then finish exact model assertions, frozen physical migration,
no-op migration gate, independent source/EF/live schema exporter/comparer, real owned-PG schema
integration and runner wiring. Follow the [nullable-key mapping decision](../../decisions/2026-10-07-ef-physical-schema-mapping.md).
After final source edits perform the prescribed build/test/cleanup gates and independent review.

At this historical pause, Task3 all-table hand-authored write/read graphs and Task4
transaction/constraint/drift/documentation acceptance were pending. They are complete now; see the
current evidence above. The former stop-state describes the Oct7 workspace and is retained as history.
