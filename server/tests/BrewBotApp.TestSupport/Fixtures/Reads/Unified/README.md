# Unified Dictionary Persistent GET Fixtures

This folder contains the reviewed and imported legacy Unified dictionary snapshot and provenance metadata used by the persistent GET read test fixtures.

## Source Information

- **Database:** `brewbotapp` (PostgreSQL 18.6)
- **Transaction:** REPEATABLE READ, READ ONLY snapshot `463248:463248:`
- **Export Date:** `2026-10-11T14:02:03.546273+00:00`
- **Source SHA-256:** `0ff77207b3dcf1858c308bc1e18fdf3053f5628563f0f584d550261f889a183b` (`unified-dictionary.source.json`)
- **Row Counts:**
  - 354 global canonical ingredients
  - 1000 raw aliases
  - 207 substitution rows
  - 0 user/private rows

## Kind Mapping

| Source Kind | Source Count | Target Canonical Kind |
| ----------- | -----------: | --------------------- |
| Malt        |           59 | Malt                  |
| Hop         |           88 | Hop                   |
| Yeast       |          199 | Yeast                 |
| Grain       |            4 | Adjunct               |
| Flakes      |            3 | Adjunct               |
| BrewingAid  |            1 | FiningOrProcessingAid |

## Invariants & Design Principles

1. **Exact Identities:** All 354 UUIDs, stable unified keys, canonical names, and timestamps are preserved from source.
2. **Provenance Preservation:** All 1000 raw aliases and original source metadata are retained in `unified-dictionary.source.json`; transfer counts, kind distributions, usage scopes, ambiguous alias details, and 207 reference substitution rows are preserved in `unified-provenance.manifest.json`.
3. **No Inferred Hierarchy:** All 354 rows have `ParentId = null` and `Description = null`. No artificial categories or parent groups are invented.
4. **Pure Loader:** `UnifiedDictionaryFixtureLoader` deterministically parses the source dataset and verifies the SHA-256 hash before use. Normal GET integration tests do not query or depend on the legacy database.
5. **Synthetic Separation:** Synthetic test fixtures (such as parent-child hierarchy tests, intentional collision rows, punctuation/injection tests) are explicitly namespaced to avoid colliding with real aliases.
