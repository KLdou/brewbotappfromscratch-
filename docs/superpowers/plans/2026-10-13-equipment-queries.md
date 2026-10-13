# Equipment queries implementation plan — APP-EQUIP-GET-01

Date: 2026-10-13. Status: bounded implementation independently accepted after C1;
see the [acceptance report](../reports/2026-10-13-equipment-queries-acceptance-codex.md).
The separate GET fixture prerequisite is accepted; user final feature acceptance remains pending.

**Goal:** owner-scoped equipment list and detail with persisted capacities, physical watts and
optional measuring device, accessible to every authenticated owner.
**Architecture:** Application interfaces/records and composed access/validation services;
Infrastructure explicit no-tracking projections through scoped IUnitOfWork; no runtime adapters.
**Stack:** SDK10.0.401, net10.0, EF10.0.12, Npgsql/provider10.0.3, xUnit2.9.3.
**Spec:** [exact DTOs, semantics and budgets](../specs/2026-10-13-equipment-queries-design.md).
The spec is required reading and defines every input/result field and validation precedence.

## Global constraints

Primary checkout `D:/Projects/brewbotappfromscratch`, ordinary `feat/application`; no worktrees.
Gemini is the only source writer while RUNNING, Codex owns independent review and commits.
No schema/models/configurations/migration/dependency changes, unrelated query optimizations,
calculators, performance, occupancy, flags, API/AI/UI runtime, plans/sessions/measurements queries.
No seed/provision/refresh/grants/admin connection in this feature task. Persistent GET is read-only.
No mutating/round-trip suites. No commit/merge/push by implementer; no main merge before final user acceptance.
Preserve dirty user AGENTS.md and untracked infrastructure review; hashes in prerequisite plan.
Task IDs are unique; correction limit3. Honor STOP; do not claim acceptance from a checklist.

## Exact file allowlist

Create under `server/src/BrewBotApp.Application/Equipment/`:

- `IEquipmentRepository.cs` (trusted-owner persistence contract), `README.md` (behavior and links).
- `Queries/IEquipmentQueries.cs`, `Queries/EquipmentQueries.cs` (public scenario + orchestration).
- `Models/Queries/EquipmentListQuery.cs`, `EquipmentDetailsQuery.cs`.
- `Models/Results/EquipmentSummary.cs`, `EquipmentPage.cs`, `EquipmentDetails.cs`,
  `EquipmentPower.cs`, `EquipmentMeasurementDevice.cs`.

Create `server/src/BrewBotApp.Infrastructure/Repositories/EquipmentRepository.cs`.
Modify `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs`: two scoped registrations only.
Create `server/tests/BrewBotApp.Application.Tests/Equipment/EquipmentQueriesTests.cs` and
`EquipmentQueryTestDoubles.cs`. Create `server/tests/BrewBotApp.Infrastructure.Tests/EquipmentQueriesRegistrationTests.cs`.
Existing registration tests may change only if ValidateOnBuild requires registering the newly added repository:
`CanonicalIngredientQueriesRegistrationTests.cs`, `InventoryPackageReservationRegistrationTests.cs`,
`InventoryQueriesRegistrationTests.cs`, `QueryServicesRegistrationTests.cs`, `RecipeQueriesRegistrationTests.cs`.
No weakening of scope/actor/DI assertions.

Modify `server/tests/BrewBotApp.Get.IntegrationTests/PersistentGetFixture.cs` to register the repository
and provide equipment query accessors matching existing session/recorder/context patterns.
Create `Queries/EquipmentListReadTests.cs` and `Queries/EquipmentDetailReadTests.cs` in that project.
Modify `artifacts/reusable/get-test-scenarios.json`: add exact discovered methods under
`equipment.list` and `equipment.detail`. Modify `artifacts/reusable/README.md`: two scenario descriptions only.
Create `docs/agent-tools/equipment-queries.md` with both future tool entries; modify catalog README to link them.
Assigned report: `docs/superpowers/reports/2026-10-13-equipment-queries-antigravity.md`.
Raw evidence: unique `.artifacts/equipment-get-01/<guid>/` (do not remove Codex planning-probe directory).
Do not modify this plan/design/roadmap during implementation; report needed contract changes to Codex.

## One bounded task

- [ ] Read AGENTS/GEMINI/collaboration/file protocol and exact design. Claim fresh READY under lock.
  Verify branch/baseline/session and user-file hashes. Inspect prepared fixture IDs and actual properties.
- [ ] Add meaningful RED pure tests with fake IEquipmentRepository, real composed access/validator.
  Cover both methods: cancellation before auth/validation/repository, Guid.Empty actor -> AuthenticationRequired,
  null query, empty detail ID, negative Offset/Limit0/201 and valid boundary200, validation precedence,
  trimmed text length200/201, whitespace->null, canonical enum normalization, all accepted enum values,
  unknown enum errors, normalized detached query, owner and token forwarding once, result/error propagation,
  no repository call for invalid inputs, constructor null dependencies. Record command/failure evidence.
- [ ] Add records/interfaces and minimal EquipmentQueries. Reuse IQueryAccessService and pagination
  validator; retain scenario-specific text/kind/status validation locally. No base handler/framework.
- [ ] Add repository explicit projections and DI. Follow exact <=2 list / <=1 detail SELECT budgets.
  Use Name-only ILIKE explicit literal escaping and same count/page predicates. Project root-only summary;
  detail projects only specified fields plus owner/archive-filtered child collection and optional subtype.
  Materialize no complete EF rows, metadata, performance or occupancy. Parent/child ownership is explicit.
  Guard empty owner before SQL. One cancellation token flows to all async EF calls.
- [ ] Add pure DI tests: host actor required, scoped query/repository, same UoW/context per scope,
  separate scopes isolated; AddBrewBotPersistence supplies repository. No database opened by DI tests.
- [ ] Add linked future tools and module README, all defaults, fields/errors/units/nulls/archiving,
  normalized query/order/page behavior and zero side effects. State runtime adapters not implemented.
- [ ] Add the exact GET cases below and catalog every discovered method, including all theory cases.
  Use fixed fixture expectations and owner actor only, no seed and no fallback. Reset recorder immediately
  before each invocation; assert SQL budget, no mutations and empty tracking after every executed read.
- [ ] Mandatory style pipeline before final source build:

```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
powershell -NoProfile -File scripts/check-code-style.ps1
dotnet build server/BrewBotApp.slnx -c Release -m
```

- [ ] After final source edit, final solution build above once with bare -m. Record actual logical CPU
  count and exact elapsed/stage/exit evidence. Independent pure projects concurrently, same Release/net10.0:

```powershell
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 --no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~EquipmentQueriesRegistrationTests|FullyQualifiedName~RecipeQueriesRegistrationTests|FullyQualifiedName~QueryServicesRegistrationTests|FullyQualifiedName~InventoryQueriesRegistrationTests|FullyQualifiedName~InventoryPackageReservationRegistrationTests|FullyQualifiedName~CanonicalIngredientQueriesRegistrationTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

- [ ] Only selected GET scenarios (new prepared active generation, ignored read settings):

```powershell
powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'equipment.list,equipment.detail' -ReadEnvFile .env.get-tests.local -Configuration Release -NoBuild
```

- [ ] `git diff --check`. Full report files/commands/results/exits/CPU/concurrency/time, actual selected
  tests, SELECT budgets and provider/database preflight proof (redacted), deferred suites, cleanup.
  Remove unneeded own artifacts, retain evidence needed for Codex. Stop every task command/write BEFORE
  RESULT completed/incomplete with commands_stopped=true and exact absolute assigned report path.
  Then scripted wait for another task; no source writes during RESULT/REVIEWING.

## GET acceptance cases (each is required)

equipment.list: ownerA isolation and ownerB successful same-name isolation; all7 kinds/all4 statuses
from fixed data; case-insensitive trimmed enum filters; text case-insensitive literal substring;
AND combination text+kind+status; `%`, `_`, `!`, backslash literal tests; default archived exclusion and
IncludeArchived inclusion; Faulty/Maintenance/Unknown preserved; stable tied UpdatedAt page1/page2,
TotalRows before paging, HasMore and beyond-end/zero-match success; saved precise summary volumes and nulls.
Existing fixtures contain no zero summary volume: preserve zero volumes with a pure Application case
and inspect the direct nullable EF projection; real GET zero cases cover boil-off and raw offset.
Do not mutate fixtures again or claim PostgreSQL zero-volume coverage from these cases.
List loads no child data, no metadata/performance/occupancy. Assert <=2 SELECT.

equipment.detail: complete ownerA kettle typed values and powers in Watts order; archived power
hidden/default and included/flagged with true; unknown kettle has null optional values and empty powers;
fermenter BoilOff=0 retained; active refractometer saved calibration and timestamps; archived measurement
subtype null by default/included with true while root stays visible; MeasuringDevice root with no
visible device has null; ownerB meter zero RawOffset/null unit retained; hidden archived root NotFound
and IncludeArchived exact successful details, with child flags; foreign root NotFound for either flag;
missing ID NotFound; root and child ownership/cross-root isolation; cancelled invocation throws.
Assert <=1 SELECT for executed detail, zero writes and tracking; invalid/auth checks zero SQL.

For the single detail projection prove actual generated SQL and command count on pinned PostgreSQL.
If translation fails or fixtures/settings are stale/missing, fail selected GET explicitly, retain evidence
and deliver stopped incomplete RESULT. Do not change the contract/budget or provision inside GET.

## Codex acceptance

Claim fresh stopped RESULT under lock before reading report/diff. Compare every DTO/tool field,
owner/archive/unknown behavior and SQL projection. Independently run final style/build and selected
pure/GET gates; do not broaden to writes. Minor fixes only; material changes go to same Gemini family
with one correction and preserved review evidence. Record durable report, clean only step-owned evidence,
focused Conventional Commit `feat: add owner equipment list and detail queries`, write hash to exchange.
Publish DONE; no other query family, main merge or push is authorized.
