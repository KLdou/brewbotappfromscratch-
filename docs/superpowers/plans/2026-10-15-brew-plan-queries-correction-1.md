# APP-PLAN-GET-01-C1 — preserve unmapped saved kind and tool links

Correction1 of max3, same original objective and constraints from the main queries plan.
Both independent gpt-6.1-sol High reviewers and Codex identified the P2 identity mapping defect;
contract reviewer also identified two broken catalog anchor links. R0 is not accepted despite
all original tests passing. The main plan already requires saved nullable kind when unmapped.

Valid case: CanonicalIngredientId=null, saved IngredientKind="Hop". R0 unconditionally maps
CanonicalKind and returns null as effective Identity.IngredientKind. Existing fixed unmapped
GET rows all have a saved null kind, so those tests cannot expose this valid input. Do not
modify fixtures/DB or weaken assertions. Codex mechanically extracts the unchanged broken
mapping into the actual repository-used pure `BrewPlanIngredientIdentityMapper.Create` seam,
then tests its behavior independently. No intended behavior is fixed by that extraction.

Actual executable C1 RED:4tests,1expected failure (saved Hop became null),3controls,0skips;
2.523seconds host,Release/net10.0,CPU16,CPU/xUnit0. Restore/style/formatter/style-check and
solution build passed before RED; no fixtures/database were changed. Existing frozen hashes
still match. Root tests now exercise the same pure mapper called by the real repository.

Implement the correct branch: mapped ID => canonical kind; absent canonical ID => saved declared
kind. Do not use null-coalescing that fabricates a declared fallback when a mapped canonical kind
is unknown. Keep DeclaredIngredientKind untouched. The pure helper is static, with one purpose,
so no artificial behavioral interface is required. Remove the historical scaffold/extraction
comment from final source. Root owns the new `BrewPlanIngredientIdentityMapperTests.cs`.

Fix docs/agent-tools/README.md's new #brew_plan_list / #brew_plan_get links by adding actual
matching anchors/headings in the new cards or removing the fragments. Clarify the unmapped
saved-kind branch in the detail card. No runtime adapter implementation.

Allowlist is unchanged except adding
`server/src/BrewBotApp.Infrastructure/Repositories/BrewPlanIngredientIdentityMapper.cs`.
All existing frozen tests/contracts remain unchanged. Report at
`docs/superpowers/reports/2026-10-15-brew-plan-queries-c1-luna.md` (allowed report override).

Run required formatting sequence, final Release solution build bare-m, full Application tests,
Infrastructure filter `FullyQualifiedName~BrewPlanReadGuardTests|FullyQualifiedName~BrewPlanQueriesRegistrationTests|FullyQualifiedName~BrewPlanIngredientIdentityMapperTests`,
GET only `GetScenario=plans.list|GetScenario=plans.detail`, all independent projects concurrently
Release/net10.0 --no-build --no-restore CPU/xUnit0. Reader-only existing profile, no DB writes.
No unrelated refactor, commit, push, merge, other agents or edits to root tests/protected files.
Preserve root RED evidence and all old cleanup-rejected resources. Report exact results, times,
limitations, cleanup and stopped writes/commands. Codex independently rechecks both findings
and final gates before focused commit and automatic next agreed step.
