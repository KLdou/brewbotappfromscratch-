# P2-USAGE-SAVE-CONFLICT — follow-up §4.2
Baseline: 2026-12-25 external-reviews-followup-for-codex §1.1, BRE-21,
BrewSessionPostBrewWriteRepository.SaveWithExceptionMappingAsync,
EfUnitOfWork.SaveCoreAsync and RollbackCleanCoreAsync. Follow AGENTS/GEMINI,
handoff, test-first, architecture, database, verification, C#, review rules.
Context7 first if needed. No commits. Exact allowlist:
server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Helpers.cs
server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Corrections.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageSaveConflictTests.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/RepositoryTestUnitOfWork.cs
  (only if necessary: opt-in per-instance failure injection, defaults unchanged)
docs/superpowers/reports/2026-12-27-usage-save-conflict-antigravity.md

- Map each of the 10 direct SaveChangesAsync sites through one narrow helper:
  DbUpdateConcurrencyException → Conflict/ExpectedSessionConcurrencyVersion
  per session writer precedent; DbUpdateException whose immediate inner is
  PostgresException 23505 exactly uq_domain_operation_idempotency →
  Conflict/IdempotencyKey. No wildcard mapping or exception text matching.
  Leave unrelated exceptions, cancellation, recalculation and commit failures
  alone. No retry, schema, new dependencies, public API or hash changes.
- Stop immediately on mapped error with typed failure from every phase
  (record, associate, void, swap, correction). Preserve ordering, suppression
  scopes, successful outputs, expiry guard, recalc, replay and transaction.
  Important: EfUnitOfWork.SaveCoreAsync already rolls back and poisons on
  failed flush. Never call RollbackCleanAsync on dirty/flushed/failed UoW,
  do not swallow disposal errors or attempt a second rollback.
- RED first: offline Infrastructure.Tests injecting failures through real
  production path, early and late flush, assert no subsequent flush, commit
  or recalc after failed save, exact error and propagation negative controls
  (wrong constraint/state, cancellation); cover successful flow and scope
  cleanup. Prefer existing test fixtures and real EfUnitOfWork with fake
  session where practical. No production test hooks. Explain remaining gaps.
- No GET (write-only); no mutating/PG integrations, provisioning or DB edits.
  Record deferred real-provider rollback and constraint verification.

Behavioral RED then GREEN; no compilation-only RED. Final gates:
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
Run both next commands concurrently after final build:
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory <unique-app> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory <unique-infra> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
For RED build Release -m first, then same test commands with
--filter "FullyQualifiedName~BrewSessionUsageSaveConflictTests|FullyQualifiedName~BrewSessionUsageCommandsTests" and unique directories.
Capture stdout/stderr under .artifacts/usage-save-conflict-613/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
RED evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-613-prep/ for planning from committed HEAD while running.
