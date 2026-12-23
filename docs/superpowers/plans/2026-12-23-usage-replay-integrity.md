# Phase 2 | BRE-06 replay and usage audit integrity

Review ed4d309aa452 #14 only. Read 2026-12-14-brew-session-usage-forecast-timeline-design.md
in docs/superpowers/specs, docs/agent-tools/sessions/usage-and-analysis.md, audit/operation models.
Allowlist server/src/BrewBotApp.Infrastructure/Repositories/{BrewSessionUsageAuditSnapshots,BrewSessionUsageWriteRepository.Helpers}.cs,
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/{BrewSessionUsageWriteReplayTests,BrewSessionUsageAuditSnapshotsTests}.cs
(new file optional), docs/agent-tools/sessions/usage-and-analysis.md and
docs/superpowers/reports/2026-12-23-usage-replay-integrity-antigravity.md.

RED then GREEN via real repository calls. A committed usage operation replays its exact original
result except WasReplayed=true. Preserve actor/action/idempotency checks, hash, transaction cleanup.
BRE-06 associate 60 of outgoing 100 then another 20 under a different key; replay first with
original versions returns original full AssociationPreview (already=0 remaining=100, exact
package, name, kind, tx, unit, timestamp) and original usage, not current values. No writes, no
new calculation or stock change. Persist all nine preview fields in immutable audit schema v2;
require preview for association action only and explicit null for other v2 actions. Preserve valid
v1 replay including legacy null preview (field not stored; never synthesize from live state).
Document v1 limitation and new semantics. No table migration, request or public DTO changes.

Fail closed as InvalidData IdempotencyKey, no exception/no writes, on non-object or malformed
audit, unsupported schema, non-string status, numeric-like enum, unknown or non-Committed status,
v2 missing/wrong-kind or inconsistent preview (check matching inventory item and unit, nonempty
identifiers, positive outgoing, 0 <= allocated <= total, remaining = total - allocated).
Check JSON kinds before typed getters including nested values. Cover corrupt cases, v1 fixture
and valid record/correction/replay regressions. Keep decimal precision and timestamps per existing
canonical formats. No timeline, change to confirmation policy, accounting, forecast or unrelated work.
Base c09bf88ca250694ff0bbb122a40c0f1361890f52. Follow AGENTS.md and GEMINI.md. Final gates:
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory <unique> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
One final build after last edit. No affected GET or schema, no integration or DB runs.
Capture stdout/stderr under .artifacts/usage-501/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
