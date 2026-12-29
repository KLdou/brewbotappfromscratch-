# P2-GET-CATALOG — MAJOR-16 / 5.16
Reconciled with 8a0a34f. AGENTS/GEMINI, handoff, test-first, verification, database,
review-and-cleanup. Codex owns registry, acceptance and .artifacts/p2-next.md.
Antigravity edits only artifacts/reusable/{get-test-scenarios.json,
verify-get-queries.ps1,check-get-test-selection.ps1,README.md} and report
docs/superpowers/reports/2026-12-29-get-catalog-antigravity.md.

## Contract
- Restore selective GET coverage from actual compiled tests. At 42a219b 44
  GetScenario identifiers vs 27 catalog entries, check method membership as well as 17 missing IDs (including
  beer_style.search, water_calculation.mash_ph, recipes.preview, plans.coverage).
  Enumerate all methods and mappings exactly, don't rely on historical counts.
  Preserve public IDs and allow internal underscores within letter-led dot
  segments. No loosening wildcard/filter, duplicate, unknown, delimiter guards.
- Guard against recurrence offline: prove bidirectional exact catalog vs actual
  discovery and correct trait associations (dotnet test --list-tests with
  --filter GetScenario=... or equivalent verified observable approach). No
  silent missing scenarios, misattribution or extra methods. Avoid one process
  per scenario on normal verify path. Preserve no-op empty selection.
- Exercise positive underscore IDs, missing mapping and invalid catalog IDs,
  plus existing guards. Don't mutate tracked catalog during tests; use isolated
  scratch copies/mocks for negative catalog cases. Check existing redaction
  guard uses actual shared helper; don't weaken it. Keep no-DB semantics:
  never reach test execution, use nonexisting explicit read env under scratch.
  Update supported IDs and explain guard prerequisites.
- Real behavioral RED on omitted legit selection before runner/catalog changes.
  After edits build Release solution once -m, run selection guard and GET
  redaction guard, retained logs/exits, timings and counts in fresh ignored
  .artifacts/getcatalog/ directories. No live DB, credentials, changes to
  test sources, fixture refresh, staging or commit. STOP wins; stop all
  commands/writes before RESULT. Report tests_final and limitations.
