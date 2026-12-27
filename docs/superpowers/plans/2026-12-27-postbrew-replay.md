# P2-POSTBREW-REPLAY — 997868254e11 #7
Authority: 2026-12-25 external-reviews-followup-for-codex §1.2; existing
Slice 7C contracts and writer.CreateAuditRow (always EntityId=sessionId).
Follow AGENTS/GEMINI, handoff, test-first, architecture, database, verification,
C#, review rules. Context7 first if needed. No commits. Exact allowlist:
server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionPostBrewWriteRepository.cs
server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionPostBrewWriteRepository.Packaging.cs
server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionPostBrewWriteRepository.Terminal.cs
server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionPostBrewAuditSnapshots.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionPostBrewWriteReplayTests.cs
docs/superpowers/reports/2026-12-27-postbrew-replay-antigravity.md

- For all five replay paths (transition, transfer, packaging, complete, cancel)
  require exactly one matching audit, non-null details, EntityId equal to
  requested BrewSessionId. Project EntityId with Details and validate AFTER
  cardinality so malformed duplicates cannot be hidden. Preserve existing
  scoped lookup, ValidateReplayHeader error precedence and clean rollback.
- Bind replay payload session to command, nested event.OperationId and any
  added packaging entries' OperationId to header, session version to expected
  + 1 with no overflow. Use actual writer event kinds/status invariants:
  transition TargetStatus and IsAllowedStageTransition, transfer kind and
  active unless Release (allowed terminal), packaging transition flag incl.
  completed without transition, terminal previous active and correct final
  session/plan status, valid plan version and committed cancellation shape.
  Verify writer and schema before imposing invariants. Don't compare historical
  state to current rows. No new DB round trips. Never invent absent fields.
- Reject mismatches as InvalidData/IdempotencyKey, dispose JSON, no writes;
  preserve valid v1, cancellation, replay success, new operation behavior,
  request hashes, preview, lock order, public contract, schema and migrations.
- RED through real repository replay with valid header and individually
  corrupted fields including wrong/null entity, duplicates, wrong session,
  nested op IDs and status/version; valid positives for each incl. terminal
  Release and completed packaging. Assert zero saves, clean rollback.
- Offline only; no GET read model touched, no integrations, provisioning or DB edits.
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
--filter "FullyQualifiedName~BrewSessionPostBrewWriteReplayTests|FullyQualifiedName~BrewSessionPostBrewCommandsTests" and unique directories.
Capture stdout/stderr under .artifacts/postbrew-replay-617/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
RED evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-617-prep/ for planning from committed HEAD while running.
