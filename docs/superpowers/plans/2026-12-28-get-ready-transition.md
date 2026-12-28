# P2-GET-READY-22 — durable readiness transition

Antigravity/file feat/application 5098ed6. Read AGENTS, handoff, test-first,
architecture, database, csharp, verification and review rules. No DB, no real
settings, no real lifecycle, no staging or commits. Codex owns docs/register.
## Validate before implementation
22.1 ExternalReview/brewbot-review-d24591338d53.md:7 vs HEAD. Check callback
before SaveEntry, per-generation journal then central registry, and failure
cleanup logic independently. Test-first behavioral RED using synthetic files
and fake cleanup only. Read current authority on identity/stage precedence.
## Scope
- Production ready transition and failure decision: ReadTestDatabaseProvisioner.cs,
  if necessary new ReadProvisioningReadyTransition.cs, ReadDatabaseRegistry.cs,
  ReadCleanupCoordinator.cs within server/tests/BrewBotApp.TestSupport/Postgres/Reads.
- server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadProvisioningReadyTransitionTests.cs.
  Report docs/superpowers/reports/2026-12-28-get-ready-transition-antigravity.md:
  verdict, commands, timings, CPU, totals, cleanup and gaps.
## Contract
- Do not promote local AclConfigured to Ready on marker failure. On SaveEntry
  exception use existing authoritative durable stage + registry logic. Retain
  actual Ready including journal-only Ready ahead of central; preserve after
  settings publication failure. Only confirmed same identity non-ready may take
  existing ownership-checked cleanup and Failed on completed cleanup. Missing,
  corrupt, inconsistent or unverifiable evidence must fail closed: no cleanup or
  Failed rewrite, explicit safe diagnostic. Keep cancellation and original cause.
- Cover actual production transition and cleanup decision: callback throws before
  Ready, failure before stage write, after Ready stage before central replacement,
  unknown/foreign state, successful transition and post-Ready publish failure.
  Temporary synthetic files, deterministic local seams only. Avoid OS-specific
  share/lock assumptions and mutable global hooks. Keep registry contract, marker
  order, verified cleanup guards, no changes to reader settings or B recovery.
## Gates
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/ready221/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReadProvisioningReadyTransition'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/ready221/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReadProvisioning|FullyQualifiedName~ReadDatabaseRegistry|FullyQualifiedName~ActualResultGet'
Unique retries and preserve evidence.
Full offline Application and Infrastructure. Style at pre-commit only. Stop commands and writes.
Publish RESULT including result.report_path equal to top-level absolute report_path, lowercase
completed, message, Boolean tests_final and commands_stopped. Remove own lock; scripted wait.


## Codex correction 1 — P2-GET-READY-22-C1 (base unchanged)
After SaveEntry succeeds, treat Ready as known even if publish throws and
registry later appears stale. NEVER clean up a known Ready. Keep durable inspection
for ambiguous Save exceptions, do not weaken identity or journal checks.
Use a single production transition/failure path shared by provisioner and tests;
avoid double cleanup in outer catch, remove test-only wrapper from production.
RED: inject post-commit publishing failure and simulate same identity stale
AclConfigured view via synthetic files; assert no cleanup or Failed rewrite.
Retain existing tests; full final under ready221/final3 and focused red2 per
original plan, unique retries. No DB. Append evidence and publish RESULT then wait.
