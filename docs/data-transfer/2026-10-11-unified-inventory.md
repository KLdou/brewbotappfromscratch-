# Live Unified dictionary inventory — 2026-10-11

Status: read-only inventory/export and static seed comparison completed. No new-project
import has occurred. The user selected the entire dictionary, including non-beer yeasts.
Only dictionary rows are in scope; no legacy users, stock, recipes or history are exported.

## Actual source and exact evidence

Source: PostgreSQL 18.6, database `brewbotapp`, three public Unified-prefix base tables.
All inspection/export connections used default_transaction_read_only=on; the JSON export
used one REPEATABLE READ READ ONLY transaction, UTC timestamps and primary-ID ordering.
Snapshot `463248:463248:`, export timestamp `2026-10-11T14:02:03.546273+00:00`.

| Table | Actual rows | Principal fields/relationships |
| --- | ---: | --- |
| unified_ingredients | 354 | UUID ID, stable key/name, kind, usage scope/status, timestamps/version; all OwnerId null |
| unified_ingredient_aliases | 1000 | UUID ID, ingredient UUID FK, raw/normalized alias, source and timestamp |
| unified_ingredient_substitutions | 207 | UUID ID, source/target ingredient UUID FKs, numeric ratio, notes and timestamp |

Exact read-only export evidence is intentionally retained under ignored
`.artifacts/unified-transfer/2026-10-11-readonly-01/`:

| Artifact | Bytes | SHA-256 |
| --- | ---: | --- |
| unified-exact.json | 453957 | 0ff77207b3dcf1858c308bc1e18fdf3053f5628563f0f584d550261f889a183b |
| unified-exact.dump | 88998 | c9ccfa2e0c238e88888ed0dff1e61aaa263d3b6c7dc0c454b4b71baca1973adb |

JSON includes all raw rows plus columns/defaults, constraints/FKs and indexes. The selected
table custom-format pg_dump has its own internally consistent snapshot; it is not claimed
to share the JSON transaction snapshot. It excludes users/other tables but contains FK
definitions referring to legacy users; it is archival evidence, not a standalone restore
recipe or permission to restore the legacy schema into the new project.

Inventory checks found no user-scoped/deleted rows, empty/duplicate stable keys or canonical
names. Maximum stable-key length is 49. All SeedStatus values are Active. Substitution edges
have positive ratios, no self-links and no cross-kind endpoints. Full identifiers, original
values and source relationships remain in the exact JSON rather than a lossy sample here.

## Scope and kinds

| Source kind | Count | Proposed new kind |
| --- | ---: | --- |
| Malt | 59 | Malt |
| Hop | 88 | Hop |
| Yeast | 199 | Yeast |
| Grain | 4 | Adjunct |
| Flakes | 3 | Adjunct |
| BrewingAid | 1 | FiningOrProcessingAid |

The eight nonstandard rows are raw wheat, raw rye, roasted barley, corn grits, oat/barley/
wheat flakes and rice hulls. This explicit kind mapping remains a proposal until the
transfer design is accepted; no automatic catch-all kind/name substitution was performed.

Usage scopes: Beer 247, Cider 5, Cider+Wine 3, Kvass 2, Mead 3, Spirits 56, Wine 36,
Wine+Mead 2. Preserve this source provenance; including all 354 rows does not imply that
all yeasts are suitable for beer. The new core currently has no equivalent usage-scope
field; do not silently turn it into an unreviewed hierarchy/tag model.

## Alias ambiguity and concrete future fixtures

Two normalized aliases belong to more than one canonical row:

- `EXP 06277`: Lotus (`hop_lotus`) and Sultana (`hop_sultana`).
- `LALLEMAND WIT`: Lallemand Lalbrew Wit Belgian Wit-Style Ale
  (`yeast_lallemand_lalbrew_wit_belgian_wit_style_ale`) and Lallemand WIT
  (`yeast_lallemand_wit`).

Keep both canonical identities and every original alias; never merge names or pick the
first match. These are real ambiguity fixtures for canonical_search_ingredients, including
Limit=1 with TotalRows=2. Magnum's aliases include Hallertau Magnum, Magnum and Магнум;
Pilsner includes Pilsen, Pilsner, Pilsner Malt and Пилснер. They can supply multilingual
lookup fixtures after a deterministic transfer mapping is approved.

## Comparison with seed source

Read-only source reference:
`D:/Projects/BrewBotApp/server/src/BrewBotApp.Infrastructure/Persistence/Seed/UnifiedCatalogSeedData.cs`.
SHA-256: `8705b50a1a6b8ce6a8219108e0879789fceec06e1ef3f6e026f19c7146d184fa`.
Seeder SHA-256: `8a502f1bcf542cd376324db5bdfb51e9372c1b85951a4ed98d5792c3032dff6b`.

The retained `compare-seed.py` statically parsed all 354 literal records; no old source was
compiled or executed. `seed-comparison.json` records zero missing/extra keys and zero
name/kind/usage-scope differences; all 1000 normalized alias pairs and raw alias text match.
All 207 resolved source/target substitution pairs match actual database rows.

The static comparison uses Python uppercase for this inspected literal set, not a general
replacement for .NET OrdinalIgnoreCase/ToUpperInvariant. Actual live raw/normalized alias
values remain authoritative for transfer, regardless of the comparison's normalization.

Twenty-six substitution references in the seed cannot be resolved by the inspected legacy
lookup. They are not rows in the database and must not be invented during transfer.
Seed Category/SubtypeOrColor fields also are not columns/facts of the actual Unified tables.
They are candidates for a separately reviewed curation step, not evidence of a stored hierarchy.

## Deterministic mapping direction and remaining work

Preserve every source ingredient UUID, stable key, canonical name and raw aliases. Map kinds
explicitly as above, retain original timestamps, and initialize new optimistic concurrency
according to the new model rather than interpreting source Version as a recipe revision.
Do not parse names/seed ranges into authoritative alpha acid, extract or attenuation fields.
No prices, store offers or physical package properties exist in this source dictionary.

There is no source ParentId/hierarchy column. A faithful first transfer uses null parents;
that alone cannot provide the user's desired Base/Caramel/Aromatic common grouping. Do not
derive parents from the 207 substitutions: these are alternatives, not ancestry. Preserve
all substitution IDs/endpoints/ratios/notes in provenance until their new representation is
approved; do not imply ratio=1 is a validated brewing calculation coefficient.

Next transfer work must produce a full deterministic row/alias mapping and versioned fixture
manifest, establish the new target database explicitly and prove idempotent import and exact
counts/hashes without modifying the old database. The persistent GET harness is a separate
task using synthetic immutable owners/stock first; dictionary fixtures can be added after
mapping review through an explicit generation refresh. No application database target or
legacy import was silently created during this inventory.

A complete candidate mapping has now been generated as ignored `mapping-proposed.json`,
SHA-256 `9dc25049987186fa520d33b5f876e5708188578d84f11ae73ae01895b176918f`.
It contains all 354 target rows, all 1000 aliases with exact source provenance, and all 207
original substitution rows. Proposed target counts are Malt 59, Hop 88, Yeast 199,
Adjunct 7 and FiningOrProcessingAid 1. Maximum name/alias lengths are 56 and stable keys 49.
The retained `prepare-mapping.py` reproduces it from the exact JSON; the mapping explicitly
labels null parents/descriptions, initialized concurrency and Tracked default as new-model
mapping decisions. This is a reviewable mapping artifact, not an executed database import.

## Target clarification — 2026-10-11

The user selected the persistent GET test database as the initial import target. They also
allow storing the global dictionary in an existing new-application database, if one exists.
A subsequent read-only `pg_database` inventory found only `brewbotapp` and `postgres`
among non-template databases on the configured local server. The former is the legacy source;
the latter is a maintenance database. Neither is a new-project import target.

Do not create a separate application/reference database just for this transfer. First accept
the persistent GET harness, then add the reviewed dictionary through an explicit versioned
fixture refresh. Preserve the same canonical UUIDs and mapping artifact for a future import
into the application's own database. This does not introduce a separate cross-database
Canonical dependency into the Application or Infrastructure contracts.

The real dictionary and synthetic GET fixtures must coexist without changing imported facts.
Names and aliases such as Pilsner overlap with existing synthetic search examples. Namespace
synthetic examples or adapt those scenarios to real dictionary identities, and refresh their
expected counts together with the fixture manifest. Keep fabricated hierarchy examples
separate: imported rows retain null parents. Preserve real ambiguous aliases, including
EXP06277 and LALLEMANDWIT, rather than merging their distinct canonical ingredients.

At this checkpoint no dictionary import has run and the GET harness task is still RUNNING.
Its current assignment excludes dictionary imports; this clarification belongs to the next
bounded fixture task after the harness is stopped, reviewed and committed.

The user additionally confirmed that the persistent GET database must not be removed by
test execution or artifact cleanup. A schema change can require explicit regeneration;
ordinary GET runs continue to reuse the same ready generation. Adding dictionary fixtures
is likewise a deliberate fixture refresh, not an implicit side effect of executing a query.
Preserve ready databases and their ownership records; do not treat them as disposable leases.

## Documentation and retention

Update 2026-10-12: task DATA-UNIFIED-GET-01 completed. Loaded all 354 reviewed Unified
canonical ingredients with 1000 raw alias provenances into source-controlled test fixtures
(`server/tests/BrewBotApp.TestSupport/Fixtures/Reads/Unified/`). Replaced synthetic Pilsner and
Magnum with real canonical entities, preserved ambiguous alias search pairs (EXP 06277 / Lotus &
Sultana, LALLEMAND WIT / Belgian Wit & WIT), and cleanly namespaced synthetic fixtures to avoid
alias collisions (369 total rows in `read-fixtures.manifest.json`). Executed explicit persistent
GET database refresh (generation `3c5c2f050b5d6628d2ea6758527f1ffa`), retaining all four prior
Ready generations, with all 26 targeted GET integration tests passing against real PostgreSQL.

Codex independently accepted the corrected transfer on 2026-10-12: exact source bytes
and Git checkout preservation, all source/provenance facts, 21 affected pure checks,
the 26/26 GET TRX and all five retained database identities were verified. See the
[acceptance report](../superpowers/reports/2026-10-12-unified-get-fixtures-acceptance-codex.md)
for actual evidence, recovered unrelated edits and the blocked artifact cleanup.

Context7 resolved `/websites/postgresql_18` and queried read-only transactions/selected-table
dump behavior. Primary references: [transaction isolation](https://www.postgresql.org/docs/18/sql-set-transaction.html),
[pg_dump](https://www.postgresql.org/docs/18/app-pgdump.html) and
[dump backups](https://www.postgresql.org/docs/18/backup-dump.html).

The exact JSON/dump, SQL export/profile files and comparison outputs are retained by the
user's provenance requirement, not ordinary disposable test logs. No old database rows or
repository files were changed; no credentials appear in this report or exported dictionary.
