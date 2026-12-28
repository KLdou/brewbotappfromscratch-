# P2-SEED-KEYS-89 — test validator only
Antigravity/file feat/application b4d1a8a. Follow AGENTS, handoff, test-first, database,
csharp, verification and review rules. No database, settings, real lifecycle, staging,
commits or P3. Codex owns register. Allowed edits only:
server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetSeedTests.cs
and docs/superpowers/reports/2026-12-28-session-seed-keys-antigravity.md
## Validate individually at 8170b7e76aa3 and HEAD
ExternalReview/brewbot-review-8170b7e76aa3.md:9 and :17. File unchanged. See migration
20261007192548_InitialFullSchema.cs:2252,2255,2291,2293 and SessionAnalysisGetSeed.cs:311.
- 89.1 RED on copied actual batch commands: existing usage wrong real sibling session
  for legacy event, operation under wrong owner. Assert specific violated relationship.
  Model actual composite keys for usage and operation references of revision and event
  including base rows. Preserve null semantics, immediate ordering and existing controls.
- 89.2 independent RED: all inserts valid, change only UPDATE brew_session_id to sibling
  session. Also prove repeated restore fails on non-null pointer. Match exactly one
  usage by full predicate including initial null, check actual target revision FK and
  update simulated pointer. No new schema simulator or changes to real SQL/fixtures.
## Gates
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/seed89/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~SessionAnalysisGetSeedTests'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/seed89/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~SessionAnalysisGetSeedTests'
Report verdicts, evidence, totals, timings, CPU, scope and gaps.
Unique retries and preserve evidence.
Full offline Application and Infrastructure. Style at pre-commit only. Stop commands and writes.
Publish RESULT including result.report_path equal to top-level absolute report_path, lowercase
completed, message, Boolean tests_final and commands_stopped. Remove own lock; scripted wait.
