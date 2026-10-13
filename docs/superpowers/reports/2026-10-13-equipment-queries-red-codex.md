# APP-EQUIP-GET-01 — Codex test-first handoff

Date 2026-10-13, session `9fd4459d-5622-4461-9329-55bf1dd8b06f`, Antigravity/file.
Baseline `2056752233538151542694ef64dfe537d11f7e2c`, primary checkout `feat/application`.
Original task: owner equipment list/detail, saved volumes, physical power rows and optional measurement
device. No calculators, EquipmentPerformance, occupancy, flags, schema changes or runtime adapters.
Authoritative contract: [design](../specs/2026-10-13-equipment-queries-design.md),
[bounded plan](../plans/2026-10-13-equipment-queries.md), original requirements and accepted UI/model contracts.

Codex wrote the tests from those contracts and fixed fixture literals, not an equipment implementation.
DTOs/interfaces and query/repository classes are nonfunctional compile scaffolds returning InvalidData/RED;
they are not completed behavior and must be replaced. Production composition registrations are absent.
The GET harness temporarily registers the query to exercise behavioral assertions rather than fail at DI.
Gemini should remove that temporary query registration once production composition exists, retaining its
repository registration and actor/context ownership pattern.

Prepared/frozen files:

- Application EquipmentQueriesTests.cs and EquipmentQueryTestDoubles.cs: 43 cases, auth/cancel/validation
  precedence, all closed filters, normalization, owner/token forwarding, identity and saved zero preservation.
- Infrastructure EquipmentQueriesRegistrationTests.cs: 3 cases, production registration, trusted actor and scopes.
- GET EquipmentListReadTests.cs and EquipmentDetailReadTests.cs: 17 Facts containing explicit acceptance
  matrices (seven kinds, four statuses, literal search, archive, paging, fixed detail values, children, owner guards).
  Executed reads require at least one observed SELECT as well as the upper budget; zero writes and tracking.
  List SQL excludes children, metadata and performance; detail SQL excludes metadata/performance.

GET matrices use Facts with internal explicit cases to preserve the existing runner's exact-method discovery
and coverage checks. No runner gate was weakened. A successful first case does not bypass remaining cases.
The fixed data contains no volume-zero summary; pure Application zero-capacity preservation plus projection
review covers that boundary. Real GET covers nullable volumes, fractional values, zero boil-off and zero offset.
Do not claim PostgreSQL zero-volume coverage or silently modify the fixed fixture generation.
Power-ID tie ordering and impossible cross-owner children require explicit projection review alongside
valid multi-owner/multi-root GET cases; do not corrupt schema constraints to manufacture fixtures.

Actual RED evidence under ignored `.artifacts/equipment-get-01/codex-red-df3cbce3791040798fbe5ab6f1f63359`.
Release solution build with bare `-m`, net10.0: zero warnings/errors. Logical processors 16.
Initial build host 5.920 seconds; final matrix build host 2.002 seconds (reported 1.63 seconds).
Selected pure projects ran concurrently, Release/net10.0 `--no-build --no-restore`,
`RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`:

```powershell
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~EquipmentQueriesTests' --logger 'trx;LogFileName=application.trx' --results-directory <red-evidence> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~EquipmentQueriesRegistrationTests' --logger 'trx;LogFileName=di.trx' --results-directory <red-evidence> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

43/43 and 3/3 failed as expected; zero skips. Host 3.227 and 3.449 seconds. Failures are assertions about
required behavior and missing production registrations. They are not compilation/setup failures.

The maintained GET runner first rejected theory display names (not RED); they were represented as Facts.
On the next run discovery passed and execution started, but Windows PowerShell native stderr handling
aborted the runner on xUnit's expected failure before summary. That aborted invocation is not the RED proof.
Codex then used the exact same affected trait filter directly, without changing the runner or falling back:

```powershell
dotnet test server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'GetScenario=equipment.list|GetScenario=equipment.detail' --logger 'trx;LogFileName=get-red.trx' --results-directory <red-evidence> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

17/17 failed behaviorally, zero skipped; host 3.487 seconds. Actual reader-only PostgreSQL preflight
completed successfully for both classes (787 ms each, recorded in TRX). Failures assert required success/NotFound/owner
guard against the RED scaffold. Database/configuration is ready; no migration/seed/admin/fallback was used.
All exact GET methods are cataloged under equipment.list/equipment.detail. No other GET or mutating suite ran.

Frozen hashes are in ignored `.agent-exchange/equipment-query-red-lock.json`. If a prepared test conflicts
with a requirement, report it to Codex rather than editing expectations. Green requires full original
function, explicit projections and documented future tools, not hard-coded fixture answers.
No implementation commit or placeholder acceptance. Stop all commands/writes before RESULT.
