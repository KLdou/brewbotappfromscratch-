# P2-TIMELINE-HISTORY — BRE-21 #15 read side
Authority: 2026-12-14 brew-session-usage-forecast-timeline-design, tool card,
2026-12-25 external-reviews-followup-for-codex #15, accepted writer 1b9858c
(BrewSessionUsageWriteRepository.CorrectionEvents.cs and correction call sites).
Read AGENTS/GEMINI, handoff, test-first, architecture, database, csharp,
verification and review-and-cleanup rules, relevant integration rules. Context7
first if needed. No commits. Exact allowlist (new partial/record if needed):
server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionUsageRevisionSummary.cs
server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionUsageCorrection.cs
server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.cs
server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.Timeline.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs
server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewSessionAnalysisReadTests.cs
docs/agent-tools/sessions/usage-and-analysis.md
docs/superpowers/reports/2026-12-27-timeline-history-antigravity.md

- Keep ListSessionTimelineAsync and existing page/query fields compatible.
  Append nullable typed revision snapshot properties (all lot facts from
  ManufacturerName through GrainState, including AlphaAcidPercent, bases,
  zero vs unknown) and optional typed correction with action, reason, old/new
  usage and revision IDs, void revision ID, plan links/detach where known.
  Snapshots enable direct diff. Do not substitute current package or mapping.
- Attach correction to affected revision(s) using scoped operation and identities,
  independent of event pagination/kind/step filters. Follow v1 Correct/Void/
  PackageSwap; validate kind, action and links against owned same-session facts,
  never guess reason from Notes or prose. Swap writes both a void event and
  a replacement; expose swap on both sides, not just Void on old. Preserve
  raw MetadataJson, handle null/unknown/malformed shapes without throwing
  or inventing facts; dispose JSON safely. Legacy null metadata: only link
  unambiguous replacements proven by operation, old void and new initial
  revision with replacement event. No unrelated events from same operation.
- UsageId event filter includes direct matches and replacement event under
  old ID via matching void revision operation (also pre-v1); retain actual
  event.UsageId. No broad operation OR. Apply before Count/Skip/Take, combine
  filters, stable CreatedAt/Id. UsageHistory stays scoped to requested usage.
  Keep IncludeVoidedUsages semantics independent of events. Push current void
  exclusion before loading histories where equivalent (§4.4), no N+1, no
  unscoped scans, no tracking. Preserve allocation order/content. Verify SQL
  translation. No other queries, writer, migrations, grants, seeds or env edits.
- Test AA 12→14 at fixed 20g with reason and no stock delta, then package
  swap, both filters and old/new links, legacy swap, invalid metadata, unrelated
  operations/events, pagination & totals, history off-page, void toggle,
  allocations, owner/session/archive isolation. Preserve viewer/cancellation.
  B SELECT-only GetScenario=sessions.timeline: Session1 UsageNullCanonical
  rev2 OpV1CorrectionEvent notes change with reason "Clarified historical
  mapping note", color 0, unchanged null canonical; ExistingCorrectedUsage
  legacy null metadata; assert filtering, denial, zero mutations/tracking.
  Report B gaps (no allocations or swap); cover in repository tests.
  Update tool card including stale timeline deferral. No other GET scenarios.
  Set BREWBOT_TEST_READ_ENV_FILE only for GET child to absolute
  .artifacts/persistent-get-databases/session-analysis-v1/.env.get-tests.local
  without exposing secrets. Do not change any file in database directories.
Behavioral TDD: add tests, run RED and record actual expected failures before
implementation (not compilation/setup); then GREEN. Follow repository style.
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
One build after final edit. In parallel with both unit projects run only this affected GET:
dotnet test server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj -c Release --no-build --filter "GetScenario=sessions.timeline" --logger trx --results-directory <unique-get> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
Existing SELECT-only profile; no admin, provisioning or writes, no other integration.
Report gaps in fixture coverage. For RED build Release -m, then same unit commands with
--filter "FullyQualifiedName~BrewSessionAnalysisReadRepositoryTests|FullyQualifiedName~BrewSessionAnalysisQueriesTests" and unique directories.
Capture stdout/stderr under .artifacts/timeline-history-605/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
Codex owns only ignored .artifacts/phase2-605-prep/ for parallel planning from committed HEAD.

## Codex review 608 — P2-TIMELINE-HISTORY-C1
Keep original scope, RED/GREEN gates, plan and report evidence. Append C1 report;
use fresh .artifacts/timeline-history-609/ and Codex prep .artifacts/phase2-609-prep/.
Correction to original premise: writer Corrections.cs:864 emits a Void event
only when replacementPackage is null. A normal swap has one replacement
event, an old void revision and a new initial revision. No writer edits.

1. BuildTimelineEventsQuery currently admits *any* replacement event in
   an old void operation, even with unrelated UsageId lacking an initial
   revision in that operation. Require scoped distinct new usage and nonvoid
   revision 1 in the operation for indirect matches, exclude ambiguous swaps
   (multiple old voids or candidate replacements); direct matches unchanged.
   Prove Count, Offset/Limit, kind + usage, SQL translation. No client paging.
2. Legacy link currently changes with filter: revById lacks previous old
   revision when only new usage is loaded (or void excluded). Resolve actual
   immediately preceding old revision via scoped set query independent of
   filters, not per-row. Enforce unambiguous operation facts on both sides
   (count ALL initial candidates, replacement events, voids, not only
   candidates matching ev.UsageId or null metadata). Unknown legacy detach
   is not false: use nullable flag. No metadata guessing.
3. Validate immediate successor, not merely greater RevisionNumber, for v1
   Correct, Void and old swap. Reject conflicting package IDs vs owned immutable
   usage IDs, contradictory explicit detach + non-null after plan line; do not
   validate historical plan against mutable current link. Preserve raw event.
   Avoid TryAdd order deciding swap vs standalone void when both present.
   Cover standalone valid Void and conflicting/skipped links, malformed data,
   ambiguous legacy, new-only legacy, and old-only void exclusion. Existing
   test called ambiguous does not construct ambiguity. Keep B GET working.
Keep implementation compact, bounded and no N+1. Do not weaken previous checks.
