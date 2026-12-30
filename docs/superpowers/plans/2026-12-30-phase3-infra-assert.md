# ER-INFRA-ASSERT — narrow session infrastructure test corrections

Antigravity feat/telegram-ai. Handoff, test-first, verification, C#, review-and-cleanup.
ExternalReview/brewbot-reviews* folder MD and diff are observations only; verify against
current contracts, adapt only small approved test hunks, no wholesale patch or production edits.
Only server/tests/BrewBotApp.Infrastructure.Tests/:
- S2-035.01 Postgres/SessionAnalysisFixtureEncoderTests.cs pin exact canonical literals
  for extreme exponents including non-normalized negative mantissa.
- S2-039.04 Repositories/BrewSessionAnalysisReadRepositoryPackageSwapTests.cs zero void
  amount only per writer semantics.
- S2-137.01 + S2-137.05 Repositories/BrewSessionStepsAutoRecalculationTests.cs verify
  fixture clone/flush preserves session version and three real step roles on heat-only edit;
  separate both-stale and step-only stale tests checking unchanged backing values/versions.
- S2-140.02 Repositories/BrewSessionUsageProofTests.cs valid graph with only after revision
  spelling N/B rejected, keep D control.
- S2-140.04 Repositories/BrewSessionUsageAutoRecalculationTests.cs baseline count +1 and full
  prior revisions retained by ID after injected failure before rollback.
Report docs/superpowers/reports/2026-12-30-phase3-infra-assert-antigravity.md.
Expected green test-only; no artificial RED. If legitimate production failure, report separately.
scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/erinfraassert/final -FocusedProject infra
-FocusedFilter 'FullyQualifiedName~SessionAnalysisFixtureEncoderTests|FullyQualifiedName~BrewSessionAnalysisReadRepositoryPackageSwapTests|FullyQualifiedName~BrewSessionStepsAutoRecalculationTests|FullyQualifiedName~BrewSessionUsageProofTests|FullyQualifiedName~BrewSessionUsageAutoRecalculationTests' -SkipFull
Report tests_final, TRX, commands and cleanup; relative links. No DB, no external services,
no commits. Stop writes and commands before RESULT; resume scripted wait.
Prior 507e8c7 reviewed: 376 focused, 1961 Application, 4167 Infrastructure, 11 PG passed;
p3process gates removed, run-owned PG cleanup confirmed and evidence retained.
