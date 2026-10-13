# Application Recipes Read Queries

This namespace contains the public Application contracts, queries, and repository boundaries for owner recipe read access.

## Scenarios

1. **Owner Recipe List (`IRecipeQueries.ListRecipesAsync`)**
   - Retrieves a paged list of Saved recipes owned by the current actor.
   - Filters by optional literal case-insensitive substring of `Recipe.Name` and optional archive inclusion.
   - Orders by `UpdatedAt` descending then `RecipeId` ascending.
   - Projects the current accepted version snapshot for each recipe.

2. **Accepted Recipe Version Detail (`IRecipeQueries.GetVersionAsync`)**
   - Retrieves full details for an owner's recipe.
   - When `VersionId` is omitted (`null`), resolves the current accepted version (`CurrentVersionId`).
   - When `VersionId` is explicitly provided, loads that specific accepted version of the recipe.
   - Projects root recipe metadata, current version pointer, selection flags, selected version snapshot, style, source, flattened ingredients, and hierarchical steps.

## Explicit Non-Goals & Boundaries

Basic owner read access follows the [accepted decision](../../../../docs/decisions/2026-10-13-basic-read-access.md).

- **No History-List Method**: A separate version-history listing method is explicitly excluded from this scope by user decision. Version history is not browsed via list queries; specific accepted versions are accessed by ID.
- **Actor Isolation**: Queries never accept an external `UserId`. The actor is sourced exclusively from trusted `IApplicationActorContext` via `IQueryAccessService` and requires an authenticated non-empty `UserId`. Owner reads require no discrete capability permissions.
- **Domain Mutability**: Read-only queries perform no domain state modifications, calculations, or session adaptations.
- **Unaccepted Candidates**: Candidate versions (`AcceptedAt == null`) are never exposed through these queries.

## Specifications & References

- Design Specification: [docs/superpowers/specs/2026-10-12-recipe-read-queries-design.md](../../../../docs/superpowers/specs/2026-10-12-recipe-read-queries-design.md)
- Implementation Plan: [docs/superpowers/plans/2026-10-12-recipe-read-queries.md](../../../../docs/superpowers/plans/2026-10-12-recipe-read-queries.md)
- Future Agent Tool Cards: [docs/agent-tools/recipes/list-details.md](../../../../docs/agent-tools/recipes/list-details.md)
