# Persistence checkpoint - 2026-10-07

## Current state - 2026-10-08

Task2 accepted at `53a4eb5`: all74 EF rows/configurations, full physical migration and exact
source/EF/PostgreSQL comparisons. Task3 is accepted after stopped source and independent reviews:
typed runtime-role write/read graphs for all74 tables, meaningful fresh-context assertions and
actual passing-TRX coverage. Final evidence: `.artifacts/persistence-verification/582af806fc344cf08bb679ef75a70b62/`.
Build had0warnings/errors;31unit+16PostgreSQL+10RoundTrip passed;74/74coverage;schema/EF differences
empty;owned cleanup empty. CPU16;threeprojectsparallel withprescribed settings;elapsed249.725s.
Owned test administration coordinates expensive CREATE/migration/referenceDDL/DROP batches only;
domain DML remainsparallel. DROP90s and outercleanup500s reflect an observed successful56s
checkpoint wait. Application UoW commit20s and rollback/dispose5s are unchanged.

Next: Task4 real UoW/row-lock/atomic-stock/constraint/drift gates and final schema documentation.
Do not restore old draft backups or redispatch Tasks1-3. The Oct7 pause record below is historical.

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

Task3 all-table hand-authored write/read graphs and Task4 transaction/constraint/drift/documentation
acceptance remain pending. Task4 includes user-requested two-connection SELECT FOR UPDATE tests,
lock release on commit/rollback and atomic stock/ledger rollback. Do not mark the schema implemented
or all-table persistence verified based on generated files or the intermediate focused tests.
