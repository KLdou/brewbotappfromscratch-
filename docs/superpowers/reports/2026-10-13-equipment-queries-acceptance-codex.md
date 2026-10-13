# APP-EQUIP-GET-01 — independent acceptance

Date 2026-10-13. Session `9fd4459d-5622-4461-9329-55bf1dd8b06f`, Antigravity/file.
Primary checkout `D:/Projects/brewbotappfromscratch`, `feat/application`, baseline
`2056752233538151542694ef64dfe537d11f7e2c`. Accepted after stopped C1 RESULT107 / REVIEWING108.
User final acceptance of the feature is still pending; no main merge or push.

## Outcome and actual scope

Owner equipment list and detail now read saved equipment facts through Application and PostgreSQL.
List supports literal Name search, seven canonical kinds, four technical statuses, archive inclusion
and stable paging. Detail returns saved capacities, boil-off, notes/version, ordered physical powers
and optional saved measurement device. Every authenticated owner reads without additional read grants.
Actor comes only from trusted context; persistence independently checks owner/parent relationships.
Unknown values stay null; actual zero stays zero. No calculations, EquipmentPerformance, occupancy,
flags, schema/migration changes, domain writes, API/AI/UI runtime or unrelated query implementation.
Canonical count/list operations remain separate and unchanged.

Reviewed all new Application contracts/implementation/README, repository, scoped DI, affected harness,
Codex tests and scenario catalog, exact design/plan, tool cards and catalog. New linked future tools
list_equipment/get_equipment cover both client scenarios, DTO fields/defaults/errors/units/nulls and
archive/paging semantics. Runtime adapters remain unimplemented. The roadmap correction records that
MeasurementDevice has ArchivedAt in the existing model/schema. It does not authorize other queries.

## Test-first and independent review

Initial Codex RED: 43 Application, 3 DI and 17 real GET failures, clean compilation and successful
reader preflight. Minimal contract scaffolds were replaced; no placeholders were committed as behavior.
Original tests remained unchanged. See [RED](2026-10-13-equipment-queries-red-codex.md).

Stopped RESULT103 reported green, but source review found device fields were fetched before archive
filtering and enum normalization used lowercase equivalence rather than OrdinalIgnoreCase. Codex added
two regressions and reproduced failures on actual .NET10/PostgreSQL; see
[review](2026-10-13-equipment-queries-review-r0-codex.md). C1 corrected both and removed invented device
fallbacks (UnixEpoch/version1/empty kind), preserving required nullable behavior and the one-SELECT budget.
A separate Codex reviewer confirmed the original finding and found no remaining material C1 blocker.

C1 correctly stopped as incomplete rather than editing a frozen test: its SQL used valid unquoted
lowercase archived_at, while the Codex regex required quoted identifiers. Codex inspected the actual SQL:
three independent archive predicates and owner filters occur before materialization; device correlates
on EquipmentId. Codex amended only that regex to accept quoted/unquoted identifiers and SQL whitespace,
retaining the three-predicate threshold, DTO/null/one-command/no-write/no-tracking assertions. Original
six other frozen files and all five protected files match their locked SHA256. Amendment author/reason/
old/new hashes are recorded in ignored `.agent-exchange/equipment-c1-codex-test-amendment.json`.
This is a test-format correction against actual provider behavior, not a weakened requirement.

Actual detail SQL has one outer command with root projection, filtered power join and filtered device
subquery/join (provider uses ROW_NUMBER for FirstOrDefault). It loads no full entities, metadata or
performance. Root owner filter and composite power owner/parent join are explicit in generated SQL;
device WHERE enforces trusted owner/archive before its root ID join. It preserves required saved fields
without synthesized defaults. List uses count plus projected page; zero/beyond-end can return after
count alone. Identical predicates, UpdatedAt DESC/Id ASC, long HasMore arithmetic and cancellation are
verified. No hidden separate context, raw SQL bypass or fixture-specific production answers found.

## Independent final gates

Logical processors16, including actual GET worker16 captured in TRX. After the final C# edit:

```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1
dotnet build server/BrewBotApp.slnx -c Release --no-restore -m
```

All exit0; host times0.752/17.714/1.166/21.089/2.086 seconds.396 C# files checked/formatted.
Final build zero warnings/errors, bare `-m`. No C# edits after this build.

The following three independent projects ran concurrently, same Release/net10.0, no build/restore:

```powershell
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 --no-build --no-restore --logger 'trx;LogFileName=application.trx' --results-directory <acceptance-evidence> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~EquipmentQueriesRegistrationTests|FullyQualifiedName~RecipeQueriesRegistrationTests|FullyQualifiedName~QueryServicesRegistrationTests|FullyQualifiedName~InventoryQueriesRegistrationTests|FullyQualifiedName~InventoryPackageReservationRegistrationTests|FullyQualifiedName~CanonicalIngredientQueriesRegistrationTests' --logger 'trx;LogFileName=di.trx' --results-directory <acceptance-evidence> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'equipment.list,equipment.detail' -ReadEnvFile .env.get-tests.local -Configuration Release -NoBuild
```

All exit0, no failed/skipped tests:226 Application,17 DI,18 GET. Host times2.901/2.931/15.209 seconds.
GET runner discovery2.306s, execution10.555s, total12.956s, complete catalog coverage. Three independent
class preflights each completed the14-step SELECT-only validation in797ms; excluded from invocation budgets.
Actual GET proves list1..2 SELECT and detail1, no mutations or tracking; archived device SQL regression passes.
Only equipment.list/equipment.detail selected; no unrelated GET, mutating/round-trip or broad persistence suite.
Schema unchanged, so those deferred suites are not authorized by completion/commit.

Persistent database remains `bbget_3569b40545ab702eed6149f26a7fb217`, same read-only credentials/identity.
Equipment fixture prerequisite committed separately as2056752; live contents12 equipment/6 powers/3 devices.
Schema SHA256 `599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b`;
fixture SHA256 `13f7248254f9df5d72ed3da0b165aec02c025051985a25760a2c05f5209890b8`.
GET commands do not migrate/seed/provision/refresh or connect as admin; no fallback. Protected env SHA256
`962f577c84040e7ce5ae65c89f42cbe066bcc6b75e3619b60f682f90322de171` unchanged. Secrets not printed.

## Limits, cleanup and next preparation

- Current fixture has precise/null volumes and zero boil-off/raw offset, but no zero summary volume.
  Pure Application zero-volume test and direct nullable projection review cover preservation; real PG
  zero-volume fixture coverage is deferred, not claimed. No additional fixture mutation was performed.
- No equal-Watts pair in current fixtures; ThenBy(Id) inspected alongside actual Watts ordering. Invalid
  child-owner graphs are prevented by composite FK constraints; valid multi-owner/multi-root GET plus
  explicit predicates were verified. No invalid seed or in-memory substitute for real SQL was used.
- Maintained scenario catalog formatting restored to minimal two-space diff. Local Markdown links checked.
  Unneeded Codex formatting script removed. Gemini reports scratch SQL test/script removal; no leftovers
  in the reviewed diff. No new task-created database, role, external resource or background command remains.
- Keep selected RED/GREEN logs/TRX under ignored `.artifacts/equipment-get-01/` and GET run
  `.artifacts/get-verification/487c48f9e6ac425a89ec1ba79f1e763d` pending the user's final feature review;
  they support the extra requirement and test-amendment audit. Durable reports are in Git.
- Prior fixture maintenance recovery archive/registry/database are preserved. Its four temporary probe
  bin/obj directories remain because automatic approval review blocked recursive cleanup; see the separate
  [maintenance acceptance](2026-10-13-equipment-get-fixtures-acceptance-codex.md). This feature does not
  retry or bypass that rejection. No new cleanup failure in the equipment-query step.
- User AGENTS.md deletions and untracked infrastructure-review document remain untouched/excluded.
  BrewPlan clarification changes/drafts are a separate preparation scope, excluded from equipment commit.
  Draft tests are outside shared build inputs and are not compiled RED. User confirmed current/explicit-old
  plan revision and detail-only session link; equipment/water remain a following separate task.

Focused Conventional Commit is recorded in mailbox before DONE. No new executor assignment, feature
branch merge, push or whole-roadmap implementation is authorized by this report.
