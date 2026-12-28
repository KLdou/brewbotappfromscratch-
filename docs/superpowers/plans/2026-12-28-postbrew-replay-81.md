# P2-POSTBREW-REPLAY-81 — trustworthy post-brew command replay

Antigravity/file, primary checkout feat/application bbac450. Codex owns acceptance, register,
commit and disjoint next-plan notes under .artifacts/next-review-58 only. No stage/commit/push.
Read AGENTS.md, file protocol and docs/agent-rules/{handoff,test-first,architecture,csharp,database,
verification,review-and-cleanup}.md. Context7 first if library docs needed, per AGENTS.
Authority: docs/agent-tools/sessions/fermentation-packaging-completion.md, Application validation,
prepared commands, actual writer and v1 snapshots. Review 5b4c98271391 is not authority.
Only 81.1–5 in docs/development/phase2-review-priorities.csv; no P3 or unrelated cleanup.

## Scope (exact files relative to the following directories)
- server/src/BrewBotApp.Infrastructure/Repositories/: BrewSessionPostBrewWriteRepository.cs,
  BrewSessionPostBrewWriteRepository.Terminal.cs, BrewSessionPostBrewWriteRepository.Packaging.cs,
  InventoryOperationPersistence.cs (project nullable targets only; no global policy change),
  BrewSessionPostBrewAuditSnapshots.cs only if essential. No new queries, schema or v1 shape changes.
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/: BrewSessionPostBrewWriteReplayTests.cs,
  BrewSessionPostBrewAutoRecalculationTests.cs only if necessary for real writer fixture.
- docs/agent-tools/sessions/fermentation-packaging-completion.md only for relevant replay semantics.
- Report docs/superpowers/reports/2026-12-28-postbrew-replay-81-antigravity.md. Do not edit plan.
  Raw evidence .artifacts/postbrew81/. Preserve unrelated files. No live DB or integrations.

## Validate independently before fixing
For EACH item compare reviewed SHA and HEAD, exercise real repository with offline fixture,
isolate a behavioral RED on unchanged production (separate named cases, one mutation each).
Reject unsupported claims with evidence, do not patch speculation. No changes to valid expectations;
repair demonstrably impossible positive fixtures with writer evidence. Retain all negative coverage.
- 81.1: validator and writer allow Fill but IsValidTransferReplay omits it. First successful
  Fill (active, no source, target+role) then identical key/hash/original expected version against
  captured operation/audit. Same operation, event, new use ID and historical version, WasReplayed.
  Also independent historical v1 Fill. Other three valid kinds still work; unknown/mismatch fails.
- 81.2: owner already filtered. All five writers set TargetSessionId and TargetPlanId but lookup
  drops them. Reject contradictory operation session vs command/audit across five paths and
  plan vs returned plan on Complete/Cancel. Verify nullability/legacy before tightening;
  do not infer missing facts or query current state. Preserve key conflict and owner isolation.
- 81.3: Release requires source U; writer ends U, starts none. Reject missing/wrong ended use,
  inconsistent end/event linkage where persisted, or spurious started use. Valid active and
  terminal Release must replay. Check actual public shapes, not synthetic impossible fixtures.
- 81.4: AddedEntries.All(operation) alone permits empty/substituted packages. Compare count,
  kind, filled count and nominal volume to prepared inputs with writer ordering/duplicates;
  preserve existing checks. Test empty, replacement, valid multi-entry including duplicates.
  Do not equate cumulative totals with additions.
- 81.5: Complete/Cancel effective instant = prepared explicit timestamp or historical committedAt
  using writer precision. Reject mismatched terminal timestamp and missing/changed OccurredAt
  independently. Positive explicit backdate and implicit time; never compare with current clock.
All corrupt cases InvalidData/IdempotencyKey; replay clean rollback, no saves/mutations/version
bumps. Do not change first-write behavior or public contracts. Report blockers, not scope creep.

## Verification (repo root; unique output suffix per retry)
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/postbrew81/red -Phase red -SkipStyle -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrew'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/postbrew81/final -Phase final -Format -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrew'
Final includes full offline App and Infra; no DB read endpoint changed. Keep logs, exit codes,
summary and TRX. Report per-ID findings, paths, commands, CPU/concurrency/time, counters, cleanup,
limitations. Stop writes/commands, RESULT with commands_stopped and Boolean tests_final per rules,
then scripted wait. No other implementation until next READY.
