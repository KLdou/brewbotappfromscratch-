# ER-EQUIPMENT-LF — S2-127.01

Against 345d91e. Codex reviewed the small proposed CLI and profile-test
hunks; implement independently, not by applying the bundle. Git index and
worktree are LF for equipment-resources-fixtures.manifest.json, CRLF and
protected -text for actual-results and session-analysis. Preserve all pinned
metadata and manifests. Prior migration pin issue resolved in 01181f2.

- Only server/tests/BrewBotApp.TestSupport/ManifestGenerationCommand.cs
  and server/tests/BrewBotApp.Infrastructure.Tests/Postgres/EquipmentResourcesReadFixtureProfileTests.cs.
  Report docs/superpowers/reports/2026-12-30-phase3-equipment-lf-antigravity.md.
  Apply test-first, csharp, verification, review-and-cleanup.
- RED: via existing temp target CLI test assert output bytes match actual
  tracked canonical equipment-resources fixture in a clean LF checkout,
  UTF-8 no BOM, no CR. Preserve semantic/protection checks. Do not generate
  into repo fixture paths, change manifests, pins, shared serializer, other
  profiles, attributes or protected targets. GREEN: only this profile emits
  explicit LF on all hosts. No DB, no GET path change or fixture refresh.
- scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/erlf/red
  -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReadFixtureProfileTests'
  -SkipFull then same -Phase final -OutDir .artifacts/erlf/final without
  -SkipFull. Report tests_final evidence and stopped confirmation. Retain logs.

Prior acceptance: a5937f5 original debit rollback fake (RED 200 vs 150 g;
91 focused / 1805 app / 3784 infra). Reviewed temporary gate outputs removed.
