# PREP-PLAN-GET-01C — independent acceptance

Codex accepts the bounded profile-selection/verification implementation on `feat/application`,
primary checkout, working session `31577e17-e018-4467-8223-3612192a31a8`. It prepares the candidate
18-table dataset; it does not implement BrewPlan Application queries or provision that dataset.

## Requirement and source review

Reviewed actual settings/publisher/constructor/preflight/generator diffs and new profile, fingerprint
and scalar projection sources against the accepted C contract, baseline models and fixture composition.
Closed profile IDs keep null-only baseline default; exact malformed values reject before DB access.
Expected manifest/profile/settings tuples are checked before opening the reader. Baseline six-key
publication and fixed baseline/predecessor assets remain unchanged. Candidate verification uses all
106 scalar assignments, no tracking/navigation loading, and caller-owned Npgsql connection.
The documented data query count is21 (16 compatibility queries +5 full projections).

Both requested independent `gpt-6.1-sol` reviewers inspected the Oct13/14 code range from
`49a7ca7b0d1588608ed648481447395984b954ea` through `eb1a1f9c68ffd071a2fdc9b4c47d88c12fe9219d`
plus this stopped diff: [security](2026-10-14-two-day-code-review-gpt61-security.md) and
[performance/use cases](2026-10-14-two-day-code-review-gpt61-performance.md).
They found no concrete client owner-disclosure/N+1/query-budget defect. Their current-source and
profile-value findings were reproduced by Codex RED and fixed by Luna HIGH. Codex additionally
protected legacy baseline arbitrary output paths and made the permitted trivial case-insensitive
protected filename fix after another RED reproduction. No tests were weakened or skipped.
Reviewers' stopped rechecks confirm no remaining C source findings. Equipment evidence junction and
GET diagnostic redaction findings are separately bounded by `AUDIT-GET-SAFETY-01`; acceptance here
does not declare those previously committed tooling findings resolved.

## Fresh verification after final source edit

All commands executed in the primary checkout. Actual logical processors16; VSTest MaxCpuCount0,
xUnit MaxParallelThreads0; collection locks preserved. Final independent stages, each exit0:

| Gate | Host elapsed | Result |
| --- | ---: | --- |
| `dotnet tool restore` |0.382s| Pinned tools |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` |17.400s| Clean |
| `dotnet csharpier format .` |1.311s| Clean |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` |22.571s| Clean |
| `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` |2.610s|0 warnings/errors |
| Infrastructure selected tests |10.486s|369 passed,0 failed/skipped |
| GET selected tests |14.398s|65 passed,0 failed/skipped |

Independent test projects ran concurrently, Release/net10.0 `--no-build --no-restore`.
Exact commands (logger/results paths below identify retained temporary evidence):

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~ReadFixtureProfileTests|FullyQualifiedName~BrewPlanFixtureProjectionTests|FullyQualifiedName~ReadTestDatabaseSettingsTests|FullyQualifiedName~ReadDatabaseManifestTests|FullyQualifiedName~ReadRegistryPathTests|FullyQualifiedName~BrewPlanFixtureProfileDataTests|FullyQualifiedName~BrewPlanFixtureCoreTests|FullyQualifiedName~RecipeReadFixtureTests|FullyQualifiedName~EquipmentReadFixtureTests|FullyQualifiedName~UnifiedReadFixtureTests|FullyQualifiedName~ReadFixtureSourceDriftTests|FullyQualifiedName~ReadFixtureProfileEnvironmentTests' --logger 'trx;LogFileName=final-infrastructure.trx' --results-directory .artifacts/read-fixture-profiles/codex-c1-acceptance-9d6dd1469403435e84cd8d87cc5cd979 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'GetScenario=inventory.summary|GetScenario=inventory.detailed|GetScenario=inventory.packages|GetScenario=inventory.reservations|GetScenario=canonical.search|GetScenario=recipes.list|GetScenario=recipes.detail|GetScenario=equipment.list|GetScenario=equipment.detail|GetScenario=fixture.profile' --logger 'trx;LogFileName=final-get.trx' --results-directory .artifacts/read-fixture-profiles/codex-c1-acceptance-9d6dd1469403435e84cd8d87cc5cd979 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

All18 protected/frozen hashes match (including recorded Codex added-test amendment), projection
assignment inspection106 direct matching fields, `git diff --check` clean. Final TRX counters were
read directly, not inferred from report checkboxes. Earlier independent C/C1 stages also passed,
but final numbers above supersede them after the filename edit. RED details remain in
[C](2026-10-14-brew-plan-read-profiles-red-codex.md) and
[C1](2026-10-14-brew-plan-read-profiles-c1-red-codex.md).

## Limits and cleanup

GET used only the persistent read-only role on `bbget_3569b40545ab702eed6149f26a7fb217`, preserving
actual ignored settings, reader identity and existing data. No admin connection, provision/refresh,
migration/seed/grants/create/drop, fallback, pool clearing, mutating or round-trip suite was run.
Current GET proves baseline behavior plus incompatible-profile refusal; successful candidate live
materialization/full18-table hashes remains pending separately authorized preparation/maintenance.

Tests removed their own isolated mirrors/settings. After acceptance, root attempted cleanup of
verified C-owned raw logs/TRX/mirrors and redundant drafts under ignored artifacts. Automatic approval
review rejected the entire command with **`blocked by policy` before execution**. No root cleanup
ran and no workaround was attempted. Retained: the11 C/C1 evidence/test directories under
`.artifacts/read-fixture-profiles/`, standalone source-drift repro script and two redundant ignored
regression drafts. They are retained because that cleanup was rejected, not as required deliverables.
Durable source/tests/manifests/plans/reports are preserved. Other task resources, earlier
cleanup-rejected equipment build directories and all databases were untouched. This recorded cleanup
limitation does not change observed verification or authorize deleting those resources later.

Focused commit includes only reviewed C files and the two requested review reports; the separate
audit plan, user AGENTS deletions and untracked infrastructure review remain unstaged. Commit hash is
recorded in ignored native exchange before the next assignment. No main merge or push. All commands
and source/reviewer writes were stopped before acceptance.
