# P2-GET-GIT-71 — portable GET tooling checks
Antigravity/file feat/application c74c3ef. Follow AGENTS, handoff, test-first, database,
csharp, verification and review rules. No DB or real lifecycle, no settings outside temp
sandboxes, no modification of repository index/config, staging, commits or P3.
## Validate individually at reviewed SHA and HEAD
- ExternalReview/brewbot-review-2277f824107a.md:8 (71.1). Git lookup error accepted
  as untracked in ActualResultGetPaths and ReadSettingsPublisher. RED deterministic
  process result seam: tracked vs untracked vs failure after successful ignore.
  Check SessionAnalysis prepare aborts before lifecycle.lock truncation or registry
  mutation with existing sentinel bytes and GitCheckFailed. Verify publisher too.
  Share a small internal helper, preserve caller-specific errors. Require successful
  git ls-files --cached with literal path and empty stdout for untracked; any nonzero
  (including 1), start/read errors fail closed. check-ignore 1 means not ignored;
  fatal errors are not normal mismatches. ArgumentList, no shell, drain both streams
  safely and don't echo diagnostics or paths. Avoid global mutable test hooks.
  Exercise real git in isolated disposable temp repo if possible, not project index.
- ExternalReview/brewbot-review-c9124b526153.md:8 (13.1). Audit only: confirm previous
  fix d245913 across CLI, explicit serializer newline and exact bytes test. Include
  relevant test in focused. No Linux claims unless actually run, no profile edits.
## Scope
server/tests/BrewBotApp.TestSupport/Postgres/Reads/{ActualResultGetPaths.cs,
ReadSettingsPublisher.cs,new internal Git helper}; server/tests/BrewBotApp.Infrastructure.Tests/Postgres/
{new *Git*Tests.cs,SessionAnalysisGetMaintenanceTests.cs,ReadSettingsPublisherTests.cs}.
Report docs/superpowers/reports/2026-12-28-get-git-index-antigravity.md with verdicts,
commands, TRX, timings, CPU, cleanup and gaps. Codex owns register.
## Gates
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/git71/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Git|FullyQualifiedName~SessionAnalysisGetMaintenance|FullyQualifiedName~ReadSettingsPublisher'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/git71/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Git|FullyQualifiedName~SessionAnalysisGetMaintenance|FullyQualifiedName~ReadSettingsPublisher|FullyQualifiedName~ActualResultReadFixtureProfile'
Unique retries and preserve evidence.
Full offline Application and Infrastructure. Style at pre-commit only. Stop commands and writes.
Publish RESULT including result.report_path equal to top-level absolute report_path, lowercase
completed, message, Boolean tests_final and commands_stopped. Remove own lock; scripted wait.


## Codex correction 1 — P2-GET-GIT-71-C1 (base unchanged)
Keep work. ReadGitPathGuardTests.RunGit launches mutating git init/add:
isolate child process environment from inherited Git repository/index/worktree/object
and config overrides (no changes to parent environment). Test via child start-info
with synthetic overrides removed, never point to actual parent. For read-only guard
reject ambiguous inherited repository overrides or ensure intended repo; do not
silently treat alternate staged index as untracked. Replace only Path.DirectorySeparatorChar
not literal backslashes on Unix. Do not introduce Git environment changes globally.
Focused RED for isolation in git71/red2, then original final gates git71/final3.
Append evidence. Publish RESULT after commands stop then wait.


## Codex correction 2 — P2-GET-GIT-71-C2 (base unchanged)
Keep test sandbox child isolation. For actual read-only default runner only:
if GIT_INDEX_FILE is set in the inherited child environment fail closed with
GitCheckFailed BEFORE stripping it (unless proven same index). No silent fallback
to default index. Add synthetic ProcessStartInfo RED for guard mode distinct
from sandbox init/add mode (no actual process env or project index modification).
Use git71/red3 and full final git71/final4. Append evidence, RESULT then wait.
