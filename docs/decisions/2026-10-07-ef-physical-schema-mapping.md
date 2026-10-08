# EF runtime relationships and the physical schema ? 2026-10-07

Status: Codex implementation ruling within the approved full-persistence scope.
The PostgreSQL catalog contract and product behavior remain unchanged.

## Reason

EF Core 10 principal keys cannot contain nulls during tracking and alternate-key properties are
readonly keys. Three catalog UNIQUE tuples intentionally include nullable context:
`brew_plan(user_id,id,frozen_revision_id)`,
`brew_ingredient_usage(user_id,inventory_item_id,id)`, and
`brew_calculation(user_id,brew_session_id,id)`.
Forcing these columns required or replacing unknowns with sentinel IDs would violate the schema.
EF [requires every relationship to target a key](https://learn.microsoft.com/en-us/ef/core/modeling/relationships/foreign-and-principal-keys);
[nullable alternate keys remain unsupported](https://github.com/dotnet/efcore/issues/4415).

## Decision

Preserve every physical column, UNIQUE constraint, FK tuple/name/action, index and nullability
exactly in migrations and actual PostgreSQL. For the six physical FKs below, runtime EF navigation
uses the existing stable non-null owner/id key. All other relationships retain their full tuple.
The manifest records the exact physical constraint and its runtime relationship, including aliases.
No runtime-only reduced FK or extra index may appear in PostgreSQL.

| Dependent and physical columns | Principal | Runtime dependent columns -> principal columns |
| --- | --- | --- |
| operation_stock_line(user_id,inventory_item_id,existing_usage_id) | brew_ingredient_usage | (user_id,existing_usage_id) -> (user_id,id) |
| usage_ledger_allocation(user_id,inventory_item_id,usage_id) | brew_ingredient_usage | (user_id,usage_id) -> (user_id,id) |
| brew_session(user_id,brew_plan_id,plan_revision_id) | brew_plan | (user_id,brew_plan_id) -> (user_id,id) |
| brew_session(user_id,id,current_calculation_id) | brew_calculation | (user_id,current_calculation_id) -> (user_id,id) |
| calculation_usage_input(user_id,brew_session_id,calculation_id) | brew_calculation | (user_id,calculation_id) -> (user_id,id) |
| calculation_measurement_input(user_id,brew_session_id,calculation_id) | brew_calculation | (user_id,calculation_id) -> (user_id,id) |

The frozen-plan constraint shares the existing owner-plan relationship: one Plan navigation
and inverse optional Session, with two physical constraints explicitly mapped to it in the manifest.
Other exceptional inverse navigations are collections unless a source UNIQUE covers the actual
runtime FK columns. In particular current calculation has a collection inverse; its reduced
runtime FK is not a declared UNIQUE. Optional existing_usage_id/current_calculation_id remain optional.
A manifest must distinguish physical and runtime cardinality rather than inventing a new UNIQUE.

Use HasAlternateKey only for non-null runtime principal keys. Other UNIQUE declarations use
unique-index runtime metadata and explicit physical UNIQUE migration operations, preserving one
constraint backing index and suppressing duplicate index operations. This avoids making ordinary
mutable business fields readonly EF keys. All representation substitutions are an exact allowlist;
unknown differences fail model/schema verification.

The first EF-generated migration is reviewed/adjusted by exact constraint name: suppress reduced
runtime FK/index operations; create original full nullable UNIQUE and full physical FK operations;
replace runtime-only uniqueness index operations with catalog UNIQUE operations. Record this mapping
in deterministic generated metadata and the migration snapshot. No-op migration generation must
produce no operations. Future schema migrations must review the physical manifest and run the
source/EF/live catalog verifier; a plain EF diff alone is insufficient for these declarations.
Do not replace the complete migration pipeline or use EF 11-only migration APIs.

## Consequences and acceptance

Normal Include/explicit loading and tracking work on valid saved rows. Full PostgreSQL constraints
prove owner/context equality. Assigning an exceptional navigation sets its runtime owner/id columns;
Application/fixtures explicitly set the remaining context columns. An invalid unsaved graph can
temporarily have a runtime reference before PostgreSQL rejects its context. EF graphs are storage
objects and are never an external authorization contract.

Acceptance includes nullable draft plan/unknown stock usage/plan-scope calculation insert-read;
freezing a plan through an ordinary tracked update; six fresh-context navigation loads and inverses;
existing-target wrong-owner/context rejection; and exact physical catalog absence of reduced FKs,
extra indexes or shadow columns. Final table counts remain 74/1096/234/132/163.

## Expression-index representation (2026-10-08)

Two catalog indexes have SQL expressions that EF10 cannot represent as property indexes:
`ix_canonical_ingredient_name_prefix` on `lower(name) text_pattern_ops`, and
`ix_store_offer_name` on `(store_id, lower(original_name) text_pattern_ops)`.
Preserve both exact physical indexes in the frozen migration and live catalog comparison;
record their absence from runtime EF index metadata in the exact representation manifest.
Do not introduce computed/shadow columns or approximate their expressions with plain columns.
All other extra indexes, including DESC keys and distinct named indexes sharing property tuples,
remain mapped faithfully.

Diagnostic counts: 74 PK, 50 runtime alternate principal keys, 82 physical non-principal UNIQUE
constraints represented by runtime unique indexes, 161 ordinary extra runtime indexes and
2 physical-only expression indexes. Thus243 runtime indexes and369 physical indexes including
PK/UNIQUE backing indexes. Exact named sets and definitions, not these counts, decide acceptance.
The earlier245 runtime-index estimate included the two expression indexes and is superseded.

## Initial migration rendering (2026-10-08)

The initial EF scaffold keeps its normal Migration/Designer/ModelSnapshot lifecycle and migrationID.
Its Up/Down operations are frozen source-rendered SQL declarations for the complete initial physical
schema, rather than individual scaffold operations patched one at a time. This is an accepted concrete
way to preserve the full physical constraint/index contract and cycle ordering; no EF migration services
or pipeline are replaced. The frozen source is reviewed and tested against an independently rendered
reference and a complete EF/source contract comparison. Normal generation never rewrites this migration.
Future migrations still require explicit physical-manifest review and source/EF/live verification.
