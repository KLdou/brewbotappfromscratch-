# P2-GET-PROFILE — restore positive session reader proofs
AGENTS/GEMINI + handoff, architecture, test-first, csharp, verification, database,
review-and-cleanup. Codex owns already edited PersistentGetFixture.cs (two scoped
registration fixes, keep intact), .artifacts/phase2-next.md and acceptance.
Antigravity edits ONLY server/tests/BrewBotApp.Get.IntegrationTests/Queries/
BrewSessionAnalysisReadTests.cs and docs/superpowers/reports/2026-12-29-get-profile-antigravity.md.

## Evidence and scope
- Codex RED .artifacts/preflight-f7e9d1b6e3d34628b6b70a99dfd35137: sessions
  list/detail/progress 13 failed on A, analysis 4 failed B, all DI failures.
  After scoped registrations Release build 0, A excluding analysis 159/159;
  B 3/4, actual behavioral failure line 101 (missing extract assumption).
  Frozen RED .artifacts/getdi-c79c0f8f7f2a4485bb1a89fe84e96d36/session-analysis-v1.trx.
- Reconcile stale live expectation against bb0ba1c, 91548f4, 846f6e3 and
  fixture. Zero/missing targets or excluded input cannot claim applied reference
  values. Prove this explicitly on unchanged live result (specific diagnostics,
  nulls, missing inaccurate provenance as applicable). Preserve exact positive
  provenance, extract math, zero color, owner denial and isolation using
  existing positive probe on real B projection with appropriate valid inputs.
  No weakening checks, no inventing expected values from actual output; if an
  implementation bug, stop and return incomplete with evidence.
- Keep positive B tests selectable: for any untagged analysis Fact establish
  appropriate GetScenario; report mappings. Do not edit catalog here.
- Release solution build -m after last edit, run all tests in BrewSessionAnalysisReadTests
  only, dotnet test Get.IntegrationTests -c Release --framework net10.0
  --no-build --no-restore --filter FullyQualifiedName~BrewSessionAnalysisReadTests
  with TRX and -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0.
  Child-only BREWBOT_TEST_READ_ENV_FILE and BREWBOT_TEST_GET_ENV_FILE set to
  absolute .artifacts/persistent-get-databases/session-analysis-v1/.env.get-tests.local.
  SELECT only. No refresh, application data, changes to config or git stage/commit.
  Fresh ignored .artifacts/getprofile/ attempt logs, exits, timing, TRX. STOP
  wins. Stop all before RESULT and report tests_final.
