# APP-PLAN-GET-01/C1 — independent acceptance

Date2026-10-15; feat/application primary checkout; baseline `d11f92f7d058a67823812d67925b486eeceea4ce`.
Session31577e17-e018-4467-8223-3612192a31a8; Luna gpt-6-luna High implementation, Codex contracts,
RED tests, acceptance and commit. Implementer confirmed all writes/commands stopped before review.

Accepted: authenticated owner BrewPlan list and current/explicit-old revision detail, saved
composition/steps/targets/schedule and detail-only session reference including its exact frozen
revision and archive marker. No equipment/water expansion, calculations, bookings, stock writes,
history listing, schema change, runtime adapter, main merge or push. Future tool cards and links
are included in the same feature commit; tools never accept actor UserId.

## Requirement and diff review

Reviewed the original requirements35–39, accepted lifecycle/UI/access decisions and user answers,
exact final plan/contracts, service/repository/DI, tests, catalog and cards. The five-status
correction excludes Ready. Composition reuses scoped common access/validation and one UoW.
Owner/archive predicates run before root count/page; current revision is exact, and explicit old
revision never silently falls back or gets equated to root source recipe identity. All user-owned
revision/child/session selection is scoped in SQL. Saved properties, DateOnly/instant and
nullable-versus-zero distinctions remain intact. Ingredient kind preserves canonical identity
when mapped and saved declared kind when unmapped. Ordered child links stay within the selected
revision; session link remains rooted in its frozen context when viewing an older revision.

Projection selects only needed scalar fields before materialization; it does not fetch full
entities, current stock or out-of-scope sections. Tests verify <=2SELECT for list, <=4 for detail,
zero mutations/tracking, and zeroSQL invalid/auth input. Root-context guard and error propagation
are independently exercised rather than corrupting constrained live fixtures. Green tests were
compared with original behavior, not treated as the whole acceptance definition.

Initial executable RED:60tests,55behavioral failures,5controls,0skips, after real read-only
PostgreSQL preflight. Details and the PowerShell wrapper limitation are in the RED report.
Two independent GPT-6.1 Sol High reviewers and Codex found a valid unmapped-known-kind gap that
those original tests missed. Codex extracted the unchanged actual repository mapping into a
pure helper and added4cases: actual RED1failure(Hop became null),3controls,0skips,2.523seconds.
C1 corrected the branch and two broken tool-card anchors. Both scoped reviewer rechecks closed
all findings with no direct new breakage. Static review did not claim SQL execution evidence.

## Fresh Codex gates

After the final source edit: `dotnet tool restore`; `dotnet format style server/BrewBotApp.slnx
--diagnostics IDE0011 IDE0009 IDE1006 --no-restore`; `dotnet csharpier format .`;
`scripts/check-code-style.ps1`; `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m`.
All exit0,460files formatted/style checked. Build **0warnings/0errors**,1.35seconds MSBuild;
combined final restore/format/style/build42.833seconds wall time. Subsequent edits are report and
catalog acceptance-status text only; no source changed after this build.

Independent projects then ran concurrently with Release/net10.0, --no-build --no-restore,
`-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; collection locks preserved.
Available logical processors16, actual GET worker16.

| Project / filter | Result | Wall seconds |
| --- | --- | ---: |
| Application full project | 254passed,0failed,0skipped; exit0 | 2.901 |
| Infrastructure `FullyQualifiedName~BrewPlanReadGuardTests\|FullyQualifiedName~BrewPlanQueriesRegistrationTests\|FullyQualifiedName~BrewPlanIngredientIdentityMapperTests` | 20passed,0failed,0skipped; exit0 | 3.042 |
| GET `GetScenario=plans.list\|GetScenario=plans.detail` | 16passed,0failed,0skipped; exit0 | 13.854 |

Exact command shape for each project: `dotnet test server/tests/<project>/<project>.csproj -c
Release --framework net10.0 --no-build --no-restore [--filter <above>] --logger
'trx;LogFileName=<project>-final.trx' --results-directory .artifacts/brew-plan-query-final --
RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Full TRX counts and every one of the
16 newly cataloged GET method names were verified. Both GET fixtures passed14-step SELECT-only
preflight in6470ms against the existing `brew-plan-v1` database/reader; explicit file selectors
pointed to ignored root `.env.get-tests.local`. No admin credentials, provisioning, fixture changes,
fallback, mutating or round-trip suites were used. Shared preflight/source/schema did not change,
so unrelated GET scenarios were not selected. The earlier approved maintenance is a separate step.

`git diff --check`, new card-relative paths, protected/frozen hashes and focused staged paths are
checked before commit. User AGENTS.md changes, untracked infrastructure review, external knowledge,
accepted fixture/manifests/maintenance/settings remain unchanged and excluded. Context7 resolve
then lookup for EF scalar projections/no tracking is recorded in the plan, with main-versus-pinned
version limitation; actual compiled EF10.0.12/Npgsql10.0.3 GET checks provide runtime evidence.

## Cleanup, stop and continuation state

No new database, lease or persistent resource was created. GET fixture sessions/data sources are
disposed. Luna created no temporary evidence and stopped all task writes/commands. Root raw RED/
final logs and TRX were confined to `.artifacts/brew-plan-query-red/` and
`.artifacts/brew-plan-query-final/`. After recording evidence, cleanup succeeded: **29 enumerated
owned files and both empty directories removed**, with resolved-path, ordinary-file and exact
directory-content checks. All older cleanup-rejected resources were excluded and never retried.
Shared build outputs, durable reports and explicitly retained preparation drafts remain.

The user requested stopping at the nearest completed checkpoint due to remaining usage limits,
overriding auto-continuation for this working period. After this accepted focused commit and hash
record, **do not start another assignment**. No quota-reading tool is exposed to this controller;
it does not claim a measured remaining account allowance.

Preserve the ignored next-step drafts under `.artifacts/brew-plan-equipment-water-drafts/`.
User confirmed a **separate request for saved equipment/water sections** rather than expanding
base detail. Drafts document model/FK facts and fixture/profile gaps; they are not compiled RED
or an authorized database update. On explicit resume, reconcile those notes against this accepted
commit and plan the next bounded preparation. Main integration still awaits final user acceptance.
