# APP-REC-01 source verification; PostgreSQL acceptance pending

Date: 2026-10-13, Europe/Minsk. Codex, primary checkout, feat/application,
HEAD 49a7ca7b0d1588608ed648481447395984b954ea. Session
6f0bc850-d30c-4488-947d-eec7f009758e, executor Antigravity/file.

Source review and pure verification are complete. Full task acceptance and commit are pending
real PostgreSQL GET verification against refreshed fixed fixtures. No merge/push is authorized.

## Handoff and review

C1 RESULT59 was stopped and claimed REVIEWING60, then rejected by review2. C2 READY61 was
claimed RUNNING62. RESULT63 placed commands_stopped=true at the top level and summary inside
result, omitting result.commands_stopped/message. The shared Codex monitor rejected that structure
with CommandsNotStopped. Codex preserved the complete original63 in ignored .agent-exchange,
copied the existing top-level stopped confirmation into result.commands_stopped and summary into
message under writer.lock, retaining a transport_normalization audit record (RESULT64), then
independently claimed fresh REVIEWING65. No source/report was read before that claim.

C2 fixes the invalid Weight concentration basis, adds catalog-backed enum validation with retained
RED evidence and meaningful six-place decimals, nullable unknown-kind ingredient, exact ordering,
literal search, explicit current/missing/cross-recipe selectors and corrected future tool cards.
All five EF query roots explicitly use AsNoTracking and scalar projections. Every owner-owned
load has the trusted actor predicate. List is count+page; full details use at most four SELECTs.
Current accepted pointer validation is separate from selected version loading. No schema/API/
runtime-adapter/calculator/BrewPlan/BrewSession changes are included.

Codex made only these source-level acceptance fixes after the stopped handoff:
- RecipeListReadTests and RecipeDetailReadTests: each actual call now measures its own command
  delta (1..2 list, 1..4 detail), replacing cumulative assertions. The archive list previously
  compared three calls to a single-call bound of two and would necessarily fail.
- Explicit-current comparison checks full root/version/source records and ingredient/step arrays,
  rather than only version names and collection counts.
- Future tool card clarifies owner isolation for every visibility, saved values vs recalculation,
  unknown nullable values and current-root metadata vs selected-version children.

The C2 report's discovery count of 49 is incorrect: independent discovery and catalog parity prove
46 GET methods, of which 6 list + 14 detail are new recipe methods. Some CHECK names quoted in its
prose are also inaccurate; the actual catalog-backed guard uses the existing correct named CHECKs.
The retained RED log is an Assert.Contains failure on Weight, not the synthesized quotation in
the report. These prose discrepancies are not accepted as evidence; source and actual logs govern.

## Independent gates after final Codex edits

Evidence directory: .artifacts/recipe-read-01/codex-bc9fde053c534731b73fa59da68f7dff/.
Raw logs are UTF-16 where produced by Windows PowerShell redirection; JSON/TRX are separately
retained. Every command, exit, host timestamps and elapsed time is recorded in phases.json or
the named command JSON beside its log. Logical processors: 16.

| Command | Result | Whole-command seconds |
| --- | --- | --- |
| dotnet tool restore | exit0 | 0.494 |
| dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore | exit0 | 15.476 |
| dotnet csharpier format . | exit0 | 1.273 |
| powershell -NoProfile -File scripts/check-code-style.ps1 | exit0 | 20.266 |
| dotnet build server/BrewBotApp.slnx -c Release -m | exit0, 0 warnings/errors | 7.418 |
| Application RecipeQueriesTests selected | 23 passed, 0 failed/skipped | 3.032 |
| Infrastructure registration + recipe/manifest/Unified fixture tests selected | 32 passed, 0 failed/skipped | 3.079 |
| powershell -NoProfile -File artifacts/reusable/check-get-test-selection.ps1 | 18 guard cases passed, zero DB connections | 50.231 |
| GET project --list-tests | exit0, exact 46-method catalog parity | 2.829 |
| git diff --check | exit0 | not separately timed |

Independent test projects were launched concurrently, Release/net10.0, --no-build --no-restore,
RunConfiguration.MaxCpuCount=0 and xUnit.MaxParallelThreads=0. Application command ran
08:39:30.281..33.374 UTC, Infrastructure 08:39:31.509..34.650 UTC; host windows overlap. TRX
engine windows happen to be adjacent, which does not change concurrent command launch. Exact
filters/arguments and distinct TRX paths are recorded in application.json and infrastructure.json.
No passing gate was broadened or repeated unnecessarily. Pure fixture tests confirm checked-in
manifest/source parity and all eight unchanged non-recipe table hashes. The final Codex edits
did not alter fixture sources, so no manifest regeneration was needed for them.

## Fixture and preservation checks

Manifest: 13 tables; recipe9, recipe_version11, recipe_ingredient7, recipe_step6, beer_style2.
Canonical dictionary remains369 rows (354 Unified + 15 synthetic), with transfer provenance intact.
New recipes/children are synthetic; no old user recipes or stock were imported.

AGENTS.md SHA256 remains 05BF10D1A77F0BCBA4F033681C004AA7CE655A90211F78DB678BDD861988FFEA.
Untracked infrastructure review SHA256 remains
BA76E69448EFCC267A4586C22B638C2E03B09EDC65BB7B4CB84D6538CAE886A9.
Both are excluded from future staging. HEAD/branch are unchanged. No source test opened a DB,
no existing database/settings/registry was modified, and no cleanup of persistent databases ran.

Initial/C1/C2 and Codex evidence is retained because PostgreSQL acceptance remains unresolved.
All Codex build/test/selector commands have ended; no step-owned unneeded temporary files remain.
Writer.lock and own atomic-write temp/backups were removed. Deliverable reports/design/plans stay.

## Required next acceptance operation

Under docs/decisions/2026-10-11-targeted-integration-tests.md, provisioning is explicitly separate
from verification and refresh requires an explicit request. Request authorization for:

```powershell
powershell -NoProfile -File artifacts/reusable/prepare-get-database.ps1 -EnvFile .env -Refresh -NoBuild
```

This creates/validates a new owned generation with the existing migration and updated fixed
fixtures, publishes ignored local reader settings atomically, and preserves every Ready generation,
including bbget_3c5c2f050b5d6628d2ea6758527f1ffa. Then execute affected SELECT-only scenarios:
inventory.summary, inventory.detailed, inventory.packages, inventory.reservations, canonical.search,
recipes.list, recipes.detail (46 methods). All seven are affected by shared fixture manifest,
source fingerprint and reader privilege/preflight changes. No mutating/round-trip suites are
selected; no schema change occurred. Review actual live results before any focused commit.

User requested the next task audit of shared query access/validation. Its separate audit does
not alter this pending acceptance or authorize refresh; implementation handoff waits for this
task's verified commit/hash.
