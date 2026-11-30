# BrewPlan resources transition guards and file recovery

`BrewPlanFixtureTransitionDefinition` defines the closed set of authorized BrewPlan persistent read-database transitions:

- `Legacy`: `baseline-v1` -> `brew-plan-v1` (`13f7248254f9df5d72ed3da0b165aec02c025051985a25760a2c05f5209890b8` -> `885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189`), `48` commands, additional tables `brew_plan_step` and `brew_session`.
- `Resources`: `brew-plan-v1` -> `brew-plan-resources-v1` (`885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189` -> `a3911c7e96d325e781cc95c1e277951673c25c45ebd4b1cc238497bc0d7f5367`), `28` commands, additional tables `brew_plan_equipment`, `brew_plan_water`, `brew_plan_water_addition`, and `water_profile`.

## Guard semantics

Public entry points on `BrewPlanFixtureUpdateGuard` retain their exact signatures and `Legacy` behavior. Internal overloads accepting `BrewPlanFixtureTransitionDefinition` select the matching transition:

- `ValidateBaseline(..., definition)` enforces the exact generation, database/role names, non-zero OIDs, server identity, ownership nonce, `Ready` stage without cleanup timestamp, schema SHA-256, source profile ID, source fixture SHA-256, and reader `LOGIN` ownership comments.
- `ValidateManifests(baseline, candidate, definition)` validates both manifests against their accepted snapshots and freshly generated profile manifests (including `SchemaSha256`, `Migrations`, `MigrationSourceSha256`, `FixtureSourceSha256`, exact table counts, and `FixtureSha256`).
- `ClassifyData(tables, definition)` for `Resources` classifies the exact 22-table state: either the `brew-plan-v1` 18-table manifest plus the four empty resource tables (empty-content SHA-256), or the accepted 22-table `brew-plan-resources-v1` manifest (including 21 `brew_plan_ingredient` rows). Mixed, partial, duplicate, or unknown states fail closed.
- `ValidateAffectedRows(rows, definition)` requires exact per-command `1` counts (`28` for `Resources`, `48` for `Legacy`).

## Recovery store semantics

`BrewPlanFixtureRecoveryStore()` defaults to `Legacy`; `internal BrewPlanFixtureRecoveryStore(BrewPlanFixtureTransitionDefinition)` selects the transition while keeping the `<generation>.brew-plan-recovery.marker` family and six durable immutable pre/postimage layout unchanged.

- Marker validation binds both `Baseline.FixtureSha256` and `TargetFixtureSha256` to the selected definition so markers from one transition are rejected by the other in both directions.
- For `Resources`, `PrepareAsync` requires an explicit `BREWBOT_TEST_READ_FIXTURE_PROFILE` entry matching `brew-plan-v1` (case-insensitive key, optional surrounding whitespace, double/single/unquoted value) and rejects missing, wrong, or duplicate keys.
- Candidate settings generation replaces only the profile value span (`brew-plan-v1` -> `brew-plan-resources-v1`), detecting BOM-marked UTF-32 LE/BE (checked before shorter overlapping BOMs), UTF-8 BOM, UTF-16 LE/BE, or unprefixed UTF-8 to match `ReadTestDatabaseSettings`, and preserving the original encoding, BOM bytes, line endings (`CRLF`/`LF`/EOF), quotes, spacing, comments, credentials, and all unrelated bytes byte-for-byte. `ValidateTransition` verifies that `settings.after.env` matches this exact transformation.

## Boundaries and limitations

This unit covers pure guard validation and synthetic-file recovery only. It is not wired into `BrewPlanReadFixtureUpdater` or the CLI, performs no PostgreSQL queries or schema/grant/fixture writes, and leaves live `brew-plan-resources-v1` verification deferred to separately approved maintenance.
