# Canonical Catalog & Beer Styles Queries Design (`DIC-02`–`DIC-05`)

- **Date:** 2026-12-08
- **Branch:** `feat/application`
- **Workstream:** Application & Infrastructure Slice 3 (Global Dictionary Reads)

## 1. Scope & Intent Coverage

- **In Scope:**
  - `DIC-02` Canonical ingredient card & hierarchy (`ICanonicalIngredientCatalogQueries.GetDetailsAsync`)
  - `DIC-03` Browse/filter canonical ingredients by `Kind`, `TagKeys`, `Text`, `ParentId`, `IncludeInactive` (`ICanonicalIngredientCatalogQueries.BrowseAsync`)
  - `DIC-04` Search/filter beer styles by `Text`, `Standard`, `StandardVersion`, `Code`, `IncludeInactive` (`IBeerStyleQueries.SearchStylesAsync`)
  - `DIC-05` Beer style card with standard/version/revision, sensory ranges, and mineral water targets (`IBeerStyleQueries.GetStyleDetailsAsync`)
  - Live persistent GET verification on `canonical.detail`, `canonical.browse`, `beer_style.search`, `beer_style.detail`.
- **Out of Scope:**
  - Modifications to existing `ICanonicalIngredientQueries.SearchAsync` (`DIC-01`, `DIC-06`).
  - Administrative write commands for global dictionary tables.
  - Database schema changes or persistent GET fixture changes.

## 2. Authoritative References

- [User Command Catalog](../../planning/2026-10-09-user-command-catalog.md) (`DIC-02`–`DIC-05`)
- [Dictionary Schema Module](../../architecture/schema/modules/02-dictionary.md) (`canonical_ingredient`, `ingredient_tag`, `canonical_ingredient_tag`, `beer_style`)
- [Targeted Integration Policy](../../decisions/2026-10-11-targeted-integration-tests.md)

## 3. Contracts & Query Rules

### 3.1 Canonical Ingredient Vocabularies & Validation
- `Kind` vocabulary (`OrdinalIgnoreCase` canonicalized): `"Malt"`, `"Hop"`, `"Yeast"`, `"WaterAddition"`, `"Adjunct"`, `"FiningOrProcessingAid"`, `"Other"`.
- `GetDetailsAsync(CanonicalIngredientDetailsQuery)`:
  - Enforces `CancellationToken` -> `IQueryAccessService.CheckAccess` (`AuthenticationRequired`) -> non-null `query` -> `CanonicalIngredientId != Guid.Empty` (`InvalidRequest("CanonicalIngredientId")`).
  - Returns `QueryFailureKind.NotFound("CanonicalIngredient")` if not found or `(!IncludeInactive && !IsActive)`.
  - Builds `Parent`, `Ancestors` (ordered root -> direct parent, guarded against cycles via `HashSet<Guid>`), and `Children` (`Name ASC, Id ASC`, excluding self and filtered by `IncludeInactive` — while preserving inactive ancestor provenance above an active child like `Saaz -> InactiveNobleHops`!).
  - Budget: `1 SELECT` when not found; `<= 2 SELECT` when found on root nodes (queries direct children only without loading same-kind siblings) and on normal same-`Kind` trees (with defensive per-hop fallback only for malformed cross-kind parent chains).
- `BrowseAsync(CanonicalIngredientBrowseQuery)`:
  - Checks `CancellationToken` -> auth -> `query != null` -> `ValidatePagination(Offset, Limit)` (`Limit` `1..200`, `Offset >= 0`) -> optional `Kind` -> optional `TagKeys` (`<= 20` keys checked before deduplication; no null/empty/`'\0'`/`> 100` element at `TagKeys[i]`; trimmed and deduplicated case-sensitively (`Ordinal`) preserving order) -> optional `Text` (`<= 200`, no `'\0'`, whitespace -> `null`) -> optional `ParentId != Guid.Empty`.
  - When `TagKeys` is `null` or empty, does **not** touch `canonical_ingredient_tag` or `ingredient_tag` (preserving compatibility with `inventory-history-v1` read grants). When `TagKeys` is provided, matches ingredients linked to **any** provided `ingredient_tag.key` (case-sensitive **OR** via `EXISTS`, preventing row duplication).
  - `Text` uses escaped `EF.Functions.ILike(..., pattern, "!")` across `Name`, `CanonicalKey`, and `Aliases.Any(alias => EF.Functions.ILike(alias, pattern, "!"))`.
  - Ordering (`Name ASC, Id ASC`), `Skip`, and `Take` run before `.Select(...)` (with outer `ORDER BY Name, Id` preserved after `LEFT JOIN` to parent). `HasMore = (long)Offset + Items.Count < TotalRows`. `Aliases` and `TagKeys` are exposed as immutable read-only lists.

### 3.2 Beer Styles Queries & Units
- `SearchStylesAsync(BeerStyleSearchQuery)`:
  - Checks `CancellationToken` -> auth -> `query != null` -> `ValidatePagination(Offset, Limit)` (`Limit` `1..200`, `Offset >= 0`) -> `Text` (`<= 200`, no `'\0'`, whitespace -> `null`) -> `Standard`/`StandardVersion`/`Code` (`<= 100`, no `'\0'`, whitespace -> `null`).
  - `Standard`, `StandardVersion`, and `Code` filters match case-insensitively (`ToLower() == ...`). `Text` uses escaped `EF.Functions.ILike(..., pattern, "!")` across `Name`, `Code`, and `Description`.
  - Ordering: `Standard ASC, StandardVersion ASC, Code ASC, Name ASC, Id ASC` before `.Select(...)`.
- `GetStyleDetailsAsync(BeerStyleDetailsQuery)`:
  - Enforces non-empty `BeerStyleId`, returns `NotFound("BeerStyle")` if missing or `(!IncludeInactive && !IsActive)`.
  - Exposes typed `BeerStyleRange(Min, Max)` ranges (`OgBrix` / `FgBrix` in `°Brix`, `AbvPercent` in `%`, `Ibu` in `IBU`, `ColorEbc` in `EBC`, mineral `WaterTargets` in `ppm`, and `ChlorideSulfatePreference` `'Malt' | 'Balanced' | 'Hop'`). Unknown values stay `null`.
