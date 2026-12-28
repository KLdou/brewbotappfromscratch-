# P2-AUDIT-SEARCH-56 — Luna audit report

## Scope and verdicts

- Audited base `5e32558`; working tree source/tests/config/register left unchanged. `.agent-exchange/STOP` absent at audit start.
- MAJOR-06: resolved in current code by the exact-one-audit shared parser and `finally` disposal. Regression tests cover successful profile/settings replay and duplicate-audit fail-closed behavior. Tests do not directly assert immediate document disposal; the shared implementation is the disposal proof.
- MAJOR-07: resolved in current code by the paired Application and Infrastructure NUL guards. Fix commit: `1b01f23bae2881db2b1c01d5dec3446ce7dd37e1`.
- SEC-04: no shared `PostgresLikePattern` helper exists. All eight Application-facing searches have a 200-character bound; all eight repositories manually escape the same wildcard trio and pass `!` as SQL `ESCAPE`. No classic SQL injection or unbounded Application search term was found. Residual: duplicated escape logic is a real maintenance consistency concern; wide `ILIKE '%term%'`/array scans can be expensive, but the reviewed artifacts do not establish an exploitable DoS or quantify it. Seven repository methods do not repeat the 200-character Application bound for direct Infrastructure callers; only CanonicalIngredientSearchRepository validates its query independently. Treat that as defense-in-depth at the internal persistence boundary, not an exposed API bypass in the traced Application paths.

## MAJOR-06 — Account profile/settings audit replay

- `AccountWriteRepository.UpdateProfileAsync` and `UpdateSettingsAsync` call `LoadProfileAuditSnapshotAsync` / `LoadSettingsAuditSnapshotAsync` at `AccountWriteRepository.cs:96,266`; both adapters delegate to `InventoryOperationPersistence.LoadAndParseSingleAuditAsync` at `AccountWriteRepository.cs:672-704`.
- Shared helper `InventoryOperationPersistence.cs:204-252` selects all matching audit `Details`, requires `auditRows.Count == 1` before parsing, then disposes every loaded document in `finally`. This covers parser success, invalid parse/cardinality, and thrown parser paths; duplicate rows are not silently ordered/masked.
- Fix provenance: `1b01f23bae2881db2b1c01d5dec3446ce7dd37e1` changes both Account loaders from newest-row selection to the shared single-audit parser.
- Regression evidence: `AccountWriteReplayTests.Update_profile_sets_clears_rejects_invalid_live_state_and_replays_immutably` covers profile success replay; `Update_profile_missing_archived_max_version_and_corrupt_audit_return_expected_errors` covers corrupt profile audit and duplicate profile rows; `Update_settings_creates_with_defaults_updates_aligns_device_and_replays_immutably` covers settings replay; the same corrupt/duplicate test body includes duplicate settings audit setup/assertion. Assertions require `InvalidData/IdempotencyKey` on duplicates. The duplicate test's `using` declarations own fixture cleanup, so it does not independently prove disposal occurs before method return.

## MAJOR-07 — canonical ingredient search NUL validation

- Fix provenance: commit `1b01f23bae2881db2b1c01d5dec3446ce7dd37e1` adds `query.Text.Contains('\0', StringComparison.Ordinal)` in `CanonicalIngredientQueries.SearchAsync` (`CanonicalIngredientQueries.cs:47-56`) and in repository `ValidateQuery` (`CanonicalIngredientSearchRepository.cs:64-79`); the latter rejects before query execution.
- Application regression: `CanonicalIngredientQueriesTests.SearchAsync_NullOrWhitespaceText_ReturnsInvalidRequest_Text` includes `"\0"`, `" \0 "`, and embedded `"pale\0malt"` cases, expecting structured `InvalidRequest("Text")`.
- Infrastructure regression: `CanonicalIngredientSearchRepositoryTests.Search_methods_reject_null_character_in_text_before_querying_uow` covers NUL-only and embedded NUL for both CountMatchesAsync and ListMatchesAsync; each throws before touching the UoW.

## SEC-04 — eight `ILike` search paths

| Search path | Application-side bound | Repository-side behavior |
| --- | --- | --- |
| `BeerStyleQueries.SearchStylesAsync` → `BeerStyleReadRepository` | `BeerStyleQueries.cs:11,53-63,163-193`: 200 chars, NUL rejected | `BeerStyleReadRepository.cs:120-128`: escapes `!`, `%`, `_` in that order; uses `ILike(..., "!")` for Name, Code, Description. |
| `BrewPlanQueries.ListAsync` → `BrewPlanRepository` | `BrewPlanQueries.cs:64-70`: trim, NUL reject, 200 chars | `BrewPlanRepository.cs:48-52`: same ordered escaping and explicit `!` escape. |
| `CanonicalIngredientCatalogQueries` → `CanonicalIngredientCatalogRepository` | `CanonicalIngredientCatalogQueries.cs:11,176-195`: 200 chars, NUL reject | `CanonicalIngredientCatalogRepository.cs:280-292`: same ordered escaping and explicit `!` escape for Name, CanonicalKey, Aliases. |
| `CanonicalIngredientQueries.SearchAsync` → `CanonicalIngredientSearchRepository` | `CanonicalIngredientQueries.cs:47-56`: nonempty, trimmed length <=200, NUL reject | `CanonicalIngredientSearchRepository.cs:64-74` duplicates bound/NUL validation; lines 107-115 escape and use explicit `!` for Name/Aliases. |
| `EquipmentQueries` → `EquipmentRepository` | `EquipmentQueries.cs:55-65`: trim, NUL reject, 200 chars | `EquipmentRepository.cs:55-59`: same ordered escaping and explicit `!` escape. |
| `MeasurementDeviceQueries` → `MeasurementDeviceReadRepository` | `MeasurementDeviceQueries.cs:11,57-70`: trim, NUL reject, 200 chars | `MeasurementDeviceReadRepository.cs:154-158`: same ordered escaping and explicit `!` escape for equipment Name/device Notes. |
| `RecipeQueries` → `RecipeRepository` | `RecipeQueries.cs:87-95`: trim, NUL reject, 200 chars | `RecipeRepository.cs:45-49`: same ordered escaping and explicit `!` escape. |
| `WaterProfileQueries` → `WaterProfileReadRepository` | `WaterProfileQueries.cs:110-140`, `WaterProfileValidation.cs:11`: trim, NUL reject, 200 chars | `WaterProfileReadRepository.cs:196-200`: same ordered escaping and explicit `!` escape for Name/Notes. |

All eight use EF LINQ predicates with a locally constructed pattern variable passed as the `ILike` argument; none builds SQL by string interpolation or concatenation. Escape order correctly doubles the escape character before prefixing wildcard characters, and each call supplies the matching SQL escape string `!`. No SQL `ESCAPE` mismatch or raw SQL injection path was found. The common helper/central limit recommended by SEC-04 remains absent, so future changes can drift. Existing App bounds mitigate unbounded user text, but leading/trailing `%` prevents ordinary B-tree prefix use; catalog alias arrays and Notes/Description scans may remain costly. No live PostgreSQL/query-plan or load test was run, so the DoS claim is not empirically confirmed.

## Verification and cleanup

- `./scripts/run-task-gates.ps1 -OutDir .artifacts/audit56/focused -Phase final -SkipFull -FocusedProject both -FocusedFilter 'FullyQualifiedName~AccountWriteReplayTests|FullyQualifiedName~CanonicalIngredientQueriesTests|FullyQualifiedName~CanonicalIngredientSearchRepositoryTests'` — passed; build 0 warnings/errors; Application 22/22, Infrastructure 20/20; no failed/skipped tests.
- No full suite, live database, source/test/config/register edit, staging, or commit. Gate artifacts retained at `.artifacts/audit56/focused/`. All commands and writes are stopped.
