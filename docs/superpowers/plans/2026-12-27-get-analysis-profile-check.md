# P2-GET-ANALYSIS-PROFILE-CHECK | test-only GET reader verification

Base 1677d52. Codex provisioned authorized separate B and verified reuse (exit 0 twice,
29.68s/10.28s, 16 CPUs, Release -m build exit 0 48.18s). A reader settings and previous
stage files byte-identical, B settings stable. No switch. B fixture.profile RED 5/1/0
12.23s exit 1: Actual_results_and_inventory_history_profiles_are_not_interchangeable_on_the_active_store
throws unsupported active profile from ResolveUnselectedProfile. Evidence retained:
.artifacts/get-verification/00f6efb00413496f947d5545724cf750/results/get-tests.trx.
Fix this prerequisite only, before BRE-12 reference fallback.

Read AGENTS.md, GEMINI.md, docs/agent-rules/{handoff,test-first,csharp,verification,review-and-cleanup}.md
and SessionAnalysisGetMaintenance.md. Only edit:
- server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultFixtureMismatch.cs
- server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultFixtureMismatchTests.cs
- server/tests/BrewBotApp.Get.IntegrationTests/Queries/ReadFixtureProfileReadTests.cs if needed
- docs/superpowers/reports/2026-12-27-get-analysis-profile-check-antigravity.md

First add behavioral unit RED, then GREEN. Preserve all seven mappings and strict refusal
semantics. Recognize exact session-analysis-v1 as configured and verify its live identity,
schema and fixtures. Compare against inventory-history-v1 (different schema); accept only
proven exact directional mismatch against pinned manifests for this pair. Do not assume
actual-results-v1 is structurally different from B. Reject unknown/case drift, swapped or
foreign hashes, arbitrary exceptions, DML/ownership errors, unrelated profiles or generic text.
No skipping, weakening, leaking credentials, production changes, changes to validator, profile,
DB, environment files, seeds or grants. No admin, provisioning, switching, write suites or commits.
Codex owns only ignored .artifacts/phase2-597-prep/ for parallel drafting from committed HEAD.

dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
Run both next commands concurrently (separate unique results paths):
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory <unique-app> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory <unique> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
In parallel run only fixture.profile on B and A separately via child-only absolute
BREWBOT_TEST_READ_ENV_FILE (.artifacts/persistent-get-databases/session-analysis-v1/.env.get-tests.local
for B; .env.get-tests.local for A). Use unique TRX paths per run:
dotnet test server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj -c Release --no-build --filter GetScenario=fixture.profile --logger trx --results-directory <unique-get> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
RED: Release -m build then above Infrastructure command filtered FullyQualifiedName~ActualResultFixtureMismatchTests.
Capture logs and TRX in .artifacts/profile-check-597/; record commands, current counters,
exit codes, elapsed, CPU, parallelism, RED cause, cleanup, limitations and stopped commands/writes.
Stop before RESULT; then scripted wait. No other integration.