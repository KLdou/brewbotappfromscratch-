# Test-first handoff

- Study requirements, decisions, architecture/UI and models first. Resolve contradictions and
  define observable acceptance criteria before writing tests or assigning implementation. If
  behavior/scope is unclear, decide with user first; record agreed answers in the contract/plan
  before deriving tests.
- Default TDD: Codex specifies behavioral scenarios, invariants,
  boundary/negative/ownership/unknown cases, success and independent expectations; executor writes
  tests, records real behavioral RED failures (compile/setup/missing-DB/zero-test errors are not
  RED), implements to GREEN, and reports both. Codex may freeze critical/high-risk contract RED
  tests itself before handoff. Test authors run RED; scaffolds must not implement behavior.
- Green tests are not the task: never hard-code fixtures, bypass behavior, weaken/skip/delete
  assertions, or change expectations just for GREEN. Report spec contradictions to Codex. Codex
  independently compares tests and implementation against requirements and selected persistence
  gates. [Review Gemini's final evidence](verification.md#gemini-final-test-handoff) instead of
  duplicating verified tests; require fixes for gaps. RED never permits acceptance/merge. Use
  proportionate checks for docs/trivial edits.
- A mock tests behavior in its model. `ToQueryString()` checks SQL translation. Neither proves
  that PostgreSQL executed the query or returned the expected rows. For live checks, follow
  [integration selection](verification.md#integration-selection-and-persistent-get-database).

## Parallel preparation

- During implementation/corrections start the next authorized plan from accepted commits outside
  shared build inputs (e.g., `.artifacts/`). Never touch executor files, shared config, `HEAD`, or
  live assignment. Reconcile with the accepted commit and `ExternalReview/` before publishing.
  Record disjoint ownership first. No shared builds/RED until stopped. Corrections take priority;
  no scope expansion. Monitor only in file mode.
