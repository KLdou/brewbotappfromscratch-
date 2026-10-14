# BrewPlan Candidate Fixture Core

## 1. Overview and Purpose

`BrewPlanReadFixtureData` and `BrewPlanFixtureIds` provide an isolated candidate dataset and complete full-field deterministic encoders for the BrewPlan read slice (BrewPlan list and detail queries with current or explicitly selected historical revisions and detail-only session references).

This utility is a pure candidate fixture dataset; it does not implement application query handlers, runtime adapters, or mutable application behavior.

## 2. Isolation and Boundary

- **Not Wired into Active Profiles:** This dataset is **not** included in the active 16-table read fixture profile or `read-fixtures.manifest.json`. Existing fixture fingerprints and manifests are completely untouched.
- **No Database Connection / Mutation:** This module performs no database connectivity, SQL execution, migrations, seeding, or cleanup. The persistent GET test database remains unmodified.
- **Deferred Live Proof:** Physical foreign key constraints, live database loading, and integration test profile registration are deferred to subsequent authorized steps.

## 3. Dataset Structure

The candidate dataset comprises 43 unique rows across 5 tables with deterministic GUIDs and fixed timestamps ($B = \text{2026-10-13T09:00:00Z}$):

| Table | Count | ID Prefix | Scope & Key Invariants |
| --- | --- | --- | --- |
| `brew_plan` | 8 | `0000000f` | P1..P7 (Owner A), P8 (Owner B). Statuses: Draft, Planned, Started, Completed, Cancelled. Schedule types: Unscheduled, Date (`Europe/Minsk`), Instant (`2026-10-13T08:00:00Z`). P7 archived at $B + 1\text{d}$. |
| `brew_plan_revision` | 10 | `00000010` | R1 (P1), R2/R3 (P2), R4/R5 (P3), R6..R9 (P4..P7), R10 (P8). R3 has known targets; R5 has legal zero-boundary targets (`0` volume, OG/FG/ABV/IBU/Color, efficiency). Others null. |
| `brew_plan_ingredient` | 10 | `00000011` | 2 per revision for (R2, R3, R4, R5, R10). Position 1. Odd: Mash, PilsnerMalt. Even: Boil, SaazHop (except I4 unmapped package, I10 unknown addition). |
| `brew_plan_step` | 10 | `00000012` | 2 per revision for (R2, R3, R4, R5, R10). Position 1. Odd: Timed. Even: Action, with ParentStepId pointing to preceding odd step. S3 mash targets, S4 zero duration. |
| `brew_session` | 5 | `00000013` | S1..S5 for P3..P7. Statuses: Brewing, Fermenting, Packaging, Completed, Cancelled. Frozen plan revision reference. S4 terminal completed/archived times; S5 cancelled. |

Every factory call constructs fresh row instances to prevent mutable cross-test side effects.
Ingredient quantities are positive, including I10's explicit `0.125 g`: the physical quantity CHECK
requires `amount > 0`. Legal zero targets, alpha-acid percentage, temperature and duration remain
separate fixture cases; missing identity and saved properties remain null.

Usage: call an individual `CreateBrewPlans()` / `CreateBrewPlanRevisions()` / ingredient / step /
session factory to obtain only the additional rows, and `ComputeAdditionalTableManifests()` to obtain
the five candidate table hashes. Future profile wiring must combine the existing base rows with these
additional rows and encode every combined BrewPlan row with the complete encoders. The candidate-only
hashes are not a manifest of that combined dataset and must not be used to validate the current database.

## 4. Deterministic Row Encoders and Table Manifests

Each row kind has a dedicated static encoder:
- `EncodeBrewPlan(BrewPlanRow row)` (19 columns)
- `EncodeBrewPlanRevision(BrewPlanRevisionRow row)` (19 columns)
- `EncodeBrewPlanIngredient(BrewPlanIngredientRow row)` (31 columns)
- `EncodeBrewPlanStep(BrewPlanStepRow row)` (20 columns)
- `EncodeBrewSession(BrewSessionRow row)` (17 columns)

All persisted scalar columns are encoded in exact physical PostgreSQL catalog order using `DeterministicRowEncoder`. Null row arguments throw `ArgumentNullException`.

`ComputeAdditionalTableManifests()` computes isolated `ReadTableManifest` records (table name, row count, SHA256 hex hash of ordinally sorted newline-separated encoded rows) for the 5 additional candidate tables without publishing them to any active registry.
