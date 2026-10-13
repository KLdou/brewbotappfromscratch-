# APP-REC-01: independent source review 1

Date: 2026-10-12. Primary checkout, feat/application, unchanged HEAD
49a7ca7b0d1588608ed648481447395984b954ea. RESULT 55 was claimed as REVIEWING 56 after
validating task/session/report identity and result.commands_stopped=true. Gemini's monitor is
waiting; no partial implementation was read while RUNNING. Decision: **not accepted**, correction
round 1 required before a fixture-refresh permission request or any task commit.

## Findings

1. **P1: fixture rows cannot pass the existing PostgreSQL schema.** All six rows in
   RecipeReadFixtureData.CreateRecipeSteps use Mash/Rest/Boil. The implemented
   ck_recipe_step_value_kind allows only Action, Timed, Wait, Measurement, Heating, Fermentation.
   Brewing phases belong in Name/Description, not invented Kind values. Static comparison against
   docs/architecture/schema/catalog.json identified six invalid rows. No database was provisioned
   or mutated to demonstrate this; fix fixture source, not schema/constraints. Add a meaningful
   pure guard against the actual catalog's allowed set and validate contextual owner/version FKs.

2. **P1: several GET success assertions contradict their own immutable fixtures.** The deliberately
   malformed Saved OwnerACorruptedCurrentRecipe is the most recently updated OwnerA row. Unfiltered
   OwnerA list success tests and first-page success therefore return InvalidData under the correctly
   implemented repository rule. Isolate valid success selections, add an explicit malformed-page
   failure test, and preserve the invalid-current invariant. Detail expects SourceName=Old Notes,
   whereas its selected current v2 source is Traditional Czech Recipe (Old Notes belongs to v1).
   Its global nondecreasing Position assertion is also wrong: deterministic root-then-parent order
   gives positions 1,2,1,1. Assert exact IDs, sibling ordering and parent relationships instead.

3. **P1: advertised GET contract coverage is incomplete.** There are only four list and four detail
   tests. Missing exercised assertions include explicit older version, latest candidate exclusion,
   wrong-recipe/unaccepted/missing explicit IDs, archive behavior in detail/default list, exact tied
   order/totals/HasMore/beyond-end/empty list, case/literal percent/escape/backslash/SQL-like searches,
   unknown targets/AA/kinds, every stored ingredient property, current canonical vs declared/source
   identity, inactive references, source metadata, volume/efficiency bases, relative offsets/pH/
   measurement steps and decimal precision. Several existing tests assert only nonempty collections.
   Add focused behavior tests and fixture inputs that distinguish these semantics; no mocked SQL or
   in-memory substitute counts as the later PostgreSQL gate.

4. **P1: future tool cards describe a different contract.** The list card invents TotalCount,
   top-level Limit/Offset, Id, State=Archived, CurrentRevisionNumber and top-level style/targets.
   Actual DTOs use TotalRows/Query/RecipeId, archive is ArchivedAt, visibility also includes Unlisted,
   and version properties are nested. Detail omits versionId/includeArchived and describes Metadata,
   root Targets/BeerStyle and nonexistent style Category/short source property names. Twelve links
   point to Models/*.cs instead of Models/Queries or Models/Results. Missing validation/error/unit/
   null/order/cancellation/examples must be documented from actual DTOs and spec. Catalog/card
   status prematurely says verified; real GET is pending and Codex has not accepted this task.

5. **P2: explicit projection contract needs reconciliation.** RecipeMetadata unexpectedly includes
   a complete CurrentVersion summary. The design specifies root metadata, CurrentVersionId and the
   selected Version separately. Remove that unrequested extra field; avoid fetching current style,
   targets/source when reading an older version. Project bounded root/current validity, then the
   resolved selected version, ingredients and steps (<=4 SELECTs). Explicit AsNoTracking is missing
   on all query roots despite the design requirement (current scalar projections do not themselves
   materialize tracked entities). Preserve owner predicates and the selected immutable version ID.

6. **P2: verification/report and runner scope are incomplete.** The runner acquired a ten-line
   Write-RedactedLog helper outside the assignment allowlist without first reporting the need.
   Existing runner failure paths already called this undefined function, so the focused repair is
   useful; correction scope explicitly permits that helper plus a pure failure-path check only.
   Do not broaden runner behavior or weaken preflight. README still says ten fixture tables twice,
   not thirteen, and lacks the explicit pending refresh/retention boundary. Report omits exact
   manifest-generation command, targeted selection rationale, unique evidence paths, real wall
   timings and failure logs. Two GET run directories exist, one with a build/discovery and another
   with discovery/TRX; reconcile actual attempts without inventing missing history. No repeated
   stale GET attempt is needed in C1, and no broad pure suites are requested.

## Evidence inspected

- Full actual source diff/new source, Application DTOs/access checks, repository projections,
  fixture definitions/encoders, test selections, DI and tool descriptions.
- .artifacts/recipe-read-01/application-tests.trx: 157 executed/passed, 0 failed; 23 recipe
  Application cases. .artifacts/recipe-read-01/infrastructure-tests.trx: 228 executed/passed,
  0 failed; eight recipe-specific registration/fixture cases. These are implementer executions,
  independently inspected, not Codex acceptance test executions.
- .artifacts/get-verification/08d1b4b263af4b7e840d7f2f0e95e163/results/get-tests.trx: eight
  executed/failed at fixture initialization; no scenario assertions ran. Exact common error:
  Reader role has invalid privileges on table 'beer_style' (SELECT=False, INSERT=False,
  UPDATE=False, DELETE=False, TRUNCATE=False). This is pending PostgreSQL verification, not success.
- .artifacts/get-verification/762f4983b3bf4b74a6d039baa86cfd1f/: build/discovery artifacts,
  no TRX found. Retained for reconciliation. No logs or credentials printed wholesale.
- Static Python inspection found six invalid step kinds, the current-source expectation mismatch
  and 12 nonexistent card link targets. Two early inline inspection attempts had quoting/regex/path
  errors; corrected inspections produced the findings above. They did not modify any files/DB.
- git diff --check: exit 0 (one Git CRLF-to-LF advisory for generated fixture manifest).
- User AGENTS SHA-256 remains 05BF10D1A77F0BCBA4F033681C004AA7CE655A90211F78DB678BDD861988FFEA;
  unrelated infrastructure review SHA-256 remains
  BA76E69448EFCC267A4586C22B638C2E03B09EDC65BB7B4CB84D6538CAE886A9, matching baseline-info.json.

No Codex build/test rerun or database access was needed to reject demonstrably invalid fixture/test/
documentation source. Final independent gates run after the corrected source and its actual evidence
are reviewed. No new execution artifacts were created by Codex's inline inspections. Existing raw
TRX/logs/baselines are retained for unresolved findings; cleanup must not erase their provenance.
No commit, main merge, push, executor switch, schema change or database refresh occurred.
