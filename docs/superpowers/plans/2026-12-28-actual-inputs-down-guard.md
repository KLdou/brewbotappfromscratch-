# P2-DOWN-GUARD-12 — prevent downgrade loss of historical provenance

Antigravity/file on primary feat/application c008f0a. Codex owns acceptance, register,
review of integration gates and commit. Read AGENTS, applicable handoff, test-first,
architecture, csharp, database, verification and review rules. Context7 first if docs
needed. No staging/commits or live DB by implementer. Codex handles owned integration
verification after writes stop. No other findings or touching any existing databases.

## Validate separately
- 12.1 ExternalReview/brewbot-review-f9e07a4de539.md:9 P1 at implementation and HEAD.
- 10.2 ExternalReview/brewbot-review-0257bd5181e3.md:25 P2 at design plan and HEAD.
Compare spec docs/superpowers/specs/2026-12-14-brew-measurements-and-actual-results-design.md
157-165 and migration. Report both verdicts. RED before production. No edits if disproved.

## Contract
- Only Down of 20261215090725_ActualResultInputs. No changes to Up, designer, model,
  target schema, migration IDs or data. Before any destructive operation, block writes
  to all affected tables through check and DDL in same normal migration transaction.
  Explicitly reject downgrade if ANY of seven added columns is non-null OR the seventh
  selection role PreBoilGravity is present. Stable clear exception, no payloads. No
  clearing/backfilling/deleting rows. Legacy data with null delta must allow rollback.
- Offline RED on actual EF-generated Npgsql downgrade SQL with checks on ordering,
  transaction/locks, each column/table and selection role before destructive DDL.
- Add owned disposable integration tests using existing migration fixture patterns:
  nonempty legacy rows survive Up Down Up; nonempty historical provenance after clearing
  selection causes explicit guard rejection, data and migration history preserved;
  cover new selection without other deltas. Verify committed data via fresh context.
  Build integration tests, do NOT launch them yourself. No live DB in offline gates.

## Allowed changes
- server/src/BrewBotApp.Infrastructure/Persistence/Migrations/20261215090725_ActualResultInputs.cs
- server/tests/BrewBotApp.Infrastructure.Tests/Persistence/ActualResultInputsDowngradeTests.cs
- server/tests/BrewBotApp.Postgres.IntegrationTests/Schema/ActualResultInputSchemaTests.cs
- docs/superpowers/reports/2026-12-28-actual-inputs-down-guard-antigravity.md with both verdicts,
  commands, timings, CPU, totals, files, cleanup, limitations and pending integration.

## Gates from root; unique retry dirs and retain evidence
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/down12/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ActualResultInputsDowngradeTests'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/down12/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ActualResultInputsDowngradeTests'
Full offline Application and Infrastructure. Style at pre-commit only. Stop commands and writes.
Publish RESULT including result.report_path equal to top-level absolute report_path, lowercase
completed, message, Boolean tests_final and commands_stopped. Remove own lock; scripted wait.


## Codex correction 1 — P2-DOWN-GUARD-12-C1 (base unchanged)
Verified initial red and reviewed blocked result: generated SQL checks pass but 295
Infrastructure failures in .artifacts/down12/final. ReadDatabaseManifest.cs:66-79
includes migration sources (even Down-only). Extend allowed scope to the eight existing
server/tests/BrewBotApp.TestSupport/Fixtures/Reads/*.manifest.json and five existing
server/tests/BrewBotApp.Infrastructure.Tests/Postgres/*FixtureProfileTests.cs listed
in the initial report that pin 6ea518a5...; update ONLY migration source SHA values
using exact repository algorithm. No other fixture fields, schema or hash logic changes,
no disabling tests or validation. Confirm Up unchanged. Preserve initial RED and failure
evidence. Check formatting of migration before calculating pins (no unrelated reformatting).
Run full final gates per plan in .artifacts/down12/final2 (unique retries). No live DB,
staging or commits. Append correction evidence to existing report including current
hash, any implications for persistent GET fixtures, limitations and totals. Publish
completed RESULT only after commands/writes stop as above, remove own lock and wait.
