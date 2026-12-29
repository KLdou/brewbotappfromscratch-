# P2-PG-RECIPE-WATER — MAJOR-17: recipe and water command persistence
AGENTS/GEMINI + handoff, architecture, database, test-first, csharp,
verification, review-and-cleanup. User explicitly authorizes recipe, water
profile and brew plan writes ONLY on disposable owned PostgreSQL test
databases with cleanup of resources created for those tests only.
No persistent GET, application/legacy data or real Telegram.

## Antigravity scope
Only new server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/RecipeWater*.cs
and docs/superpowers/reports/2026-12-29-pg-recipe-water-antigravity.md.
Codex owns next draft .artifacts/p2-next-plan.md. Test-only proof of accepted
behavior; no manufactured RED. If behavior fails, retain failing test/evidence
and return incomplete for a separate production correction. No shared edits.

## Proof
- Real OwnedPersistenceFixture, command test DI/session, actor and controlled
  clock as appropriate. Independent tests; use fresh contexts to assert committed
  state after command boundaries. No mocks or bypassing constraints.
- IRecipeCommands CreateRecipeAsync, CreateRecipeRevisionAsync,
  UpdateRecipeMetadataAsync and ArchiveRecipeAsync: actual step hierarchy,
  immutable history vs new revision and head, metadata, archival persistence.
- IWaterProfileCommands CreateProfileAsync, UpdateProfileAsync, ArchiveProfileAsync:
  chemistry normalization/precision, patch semantics, unrelated fields preserved,
  persisted archive. Follow accepted contracts and existing Application tests.
- For each aggregate exercise replay without duplicate effects, cross-owner
  isolation and stale-version conflict where supported; verify persisted state
  remains intact. No skipped tests or swallowed exceptions.

## Evidence
From root, after last edit build server/BrewBotApp.slnx -c Release -m once;
only focused Postgres.IntegrationTests --filter FullyQualifiedName~RecipeWater
--framework net10.0 -c Release --no-build --no-restore with TRX and
-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0.
Mirror scripts/verify-persistence.ps1 owned run environment in a dedicated
PowerShell process: unique N GUID run ID, absolute ownership directory,
runner PID/start ticks, schema evidence dir, absolute BREWBOT_TEST_ENV_FILE pointing to root .env without
printing secrets. Never invoke the unfiltered suite. In finally run dotnet
on built BrewBotApp.TestSupport.dll cleanup --report for this exact run,
check exit, HasFailures and findings. Preserve redacted logs, per-step
exit/timing, CPU, TRX and cleanup evidence under fresh .artifacts/p2rw/
attempt directory even on failures. STOP wins; clean owned resources safely.
No staging/commit. Stop all commands and writes before RESULT.
