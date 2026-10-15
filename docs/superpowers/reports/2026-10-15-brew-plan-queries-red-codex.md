# APP-PLAN-GET-01 — requirements-derived RED before handoff

Date: 2026-10-15. Plan: `../plans/2026-10-15-brew-plan-queries.md`.
Baseline `d11f92f7d058a67823812d67925b486eeceea4ce`; primary checkout feat/application.
Continuous session31577e17-e018-4467-8223-3612192a31a8; selected executor Luna High has not
started implementation at this evidence boundary. Codex owns contracts and tests.

Codex reviewed original requirements35–39, accepted UI/lifecycle/read-access decisions,
the October13 plan and user clarifications, actual persistence rows/FKs, existing query/DI
conventions and accepted fixed fixture data. Exact contracts/errors/SQL budgets/exclusions
are finalized in the current plan and one-record-per-file Application contracts. Historical
revision and root source identities are not forcibly equated. Equipment/water remain separate.

Tests cover service auth/validation/normalization/propagation, root current/frozen guard,
scoped DI, and fixed PostgreSQL list/detail scenarios. GET constants are independently
specified examples rather than repository-output-derived answers. Tests assert exact IDs,
selected historical snapshots, saved decimals/null/zero values, session anchor/archive,
DateOnly versus instant, owner/archive selection, stable ties, literal search, status filters,
paging/overflow, zero SQL on invalid/auth, bounded SELECTs, zero mutations, no tracking and
exclusion of out-of-scope/large entity columns. Future tool cards are in the implementer scope.

Only minimal scaffolds/DI plumbing were added so tests compile and execute the intended
interfaces. Service/repository return InvalidData("NotImplemented"); pure root guard returns
null. No intended query behavior exists in those scaffolds. They will not be committed as
completed work. Neither changed fixture data nor SQL setup failure is counted as RED.

## Build and execution

Codex ran tool restore, style format (IDE0011/IDE0009/IDE1006), CSharpier and style script, then
`dotnet build server/BrewBotApp.slnx -c Release --no-restore -m`: exit0, **0 warnings/0 errors**,
2.48 seconds MSBuild; final combined format/style/build sequence44.004 seconds. An earlier build
caught xUnit2031 in a new test; Codex used Assert.Single's predicate overload without changing
its assertion. That compile/analyzer failure is not RED evidence.

Three projects then ran concurrently, all Release/net10.0 with --no-build --no-restore,
`-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Host exposes16logical processors.
Exact filters:

- Application: `FullyQualifiedName~BrewPlanQueriesTests`.
- Infrastructure: `FullyQualifiedName~BrewPlanReadGuardTests|FullyQualifiedName~BrewPlanQueriesRegistrationTests`.
- GET: `GetScenario=plans.list|GetScenario=plans.detail`.

Commands use the corresponding csproj under server/tests, `dotnet test -c Release --framework
net10.0 --no-build --no-restore --filter <above>`, TRX/logs under ignored
`.artifacts/brew-plan-query-red/`. GET file selectors explicitly use the published ignored
`.env.get-tests.local` and existing brew-plan-v1 persistent reader; no admin, mutation,
migration, seed, provisioning or fallback. New catalog methods are registered before handoff.

| Project | Total | Expected behavioral failures | Controls passed | Skipped | TRX interval |
| --- | ---: | ---: | ---: | ---: | ---: |
| Application | 28 | 28 | 0 | 0 | 3.426s |
| Infrastructure | 16 | 11 | 5 | 0 | 1.886s |
| GET | 16 | 16 | 0 | 0 | 8.240s |
| Total | 60 | 55 | 5 | 0 | Concurrent projects |

All three test commands exited1, TRX summaries Failed with every discovered result recorded.
Application failures are14Equal,8Same,5True and1Throws assertions. Infrastructure11failures
are expected missing guard errors; 3DI and2valid-context controls pass. GET13failures explicitly
report NotImplemented and3fail expected validation/not-found equality. Both real fixture
initializations completed14-step SELECT-only preflight in6397ms; there were no missing DI,
configuration, authentication, connection or fixture setup failures. This proves executable
RED rather than compilation errors or zero discovery.

The Windows PowerShell wrapper used ErrorActionPreference=Stop and surfaced dotnet's expected
failing-test stderr as NativeCommandError before printing its own timer/counter lines. Each
test process nevertheless completed and saved a full TRX; Codex independently read all three
TRX files, verified total/result counts, no skips and failure contents, and checked no matching
dotnet process remained. Wrapper host elapsed times were not captured, so the table reports
actual TRX intervals, not invented wall times. Implementation/final wrappers should allow
expected native stderr, capture LASTEXITCODE and inspect results explicitly.

## Handoff and resources

Freeze the contract/test/plumbing hashes in native exchange after protected-file checks;
the implementation allowlist remains exactly the current plan. Raw RED evidence is retained
for acceptance, not cleaned before independent review. All older cleanup-rejected paths and
the persistent database/role/settings remain untouched. No commit of RED scaffolds, no merge,
no push. Codex will publish one bounded Luna High assignment, independently assess stopped
implementation against requirements/tests and real SELECT-only GET gates, then commit before
automatically starting the next authorized step.
