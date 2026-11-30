# PREP-PLAN-RESOURCES-01F-C1 — preserve legacy behavior and exact Resources privileges

Antigravity in the primary checkout on `feat/application` at
`0fce0d288b55ae2cb010ffc15bab2f0940de959e`. This is the third correction used in the fixture family.
[Original plan](2026-11-30-plan-resources-maintenance-wiring.md)

The first result applies new privilege checks to both commands. The plan preserves Legacy normal
behavior and the previously accepted Legacy recovery flow. It also requires an exact Resources
baseline with no SELECT on any added table. The review found that `has_table_privilege` alone
allows column-level SELECT to escape the baseline proof. Context7 is unavailable in Codex.
[PostgreSQL 18 privilege functions](https://www.postgresql.org/docs/18/functions-info.html#FUNCTIONS-INFO-ACCESS-TABLE)
[Independent review and RED evidence](../reports/2026-11-30-plan-resources-maintenance-wiring-c1-red-codex.md)

## Required behavior

- Apply the new normal fresh-reader check and locked before/after/recovery ACL checks only to
  `Resources`. Use `UsesResourceGrantChecks` at those call sites. Restore Legacy recovery's
  existing fresh-reader check for absent table SELECT on `brew_plan_step` and `brew_session`
  when recovering the Legacy baseline. Preserve Legacy paths, row checks and publication order.
- In each new Resources baseline check (normal fresh reader, locked normal and recovery, and
  fresh reader after baseline recovery), refuse effective SELECT on any column of any of the
  four added tables. In each Resources candidate check under the lock, require SELECT on the
  entire table. Refuse non-read privileges and SELECT grant authority on the added tables in
  both states. Observe effective table and column privileges through the same explicit role
  and qualified table, parameterized, in the protected existing transaction or the fresh
  reader as appropriate. PostgreSQL expects a `name` or `oid` role argument. Use a `name` cast
  or the equivalent pinned typed parameter.
- Reuse the regression-tested `ValidateResourceGrantInspection` in the Resources probe path.
  A table-level SELECT proof and a column-access proof are distinct inputs. For baseline, even
  one column-level `SELECT` is a mismatch. For candidate, column-only SELECT is insufficient.
  Any write privilege or SELECT grant authority is a mismatch. Preserve bounded connections,
  exact identifier selection and recovery-before-publication behavior.

## Handoff and verification

Modify only `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanReadFixtureUpdater.cs`,
`server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanResourcesMaintenance.md`, and the new
`docs/superpowers/reports/2026-11-30-plan-resources-maintenance-wiring-c1-antigravity.md`.
Preserve all frozen test hashes, including the new disconnected ACL tests. Use the original
plan's exact style and full focused Infrastructure and GET gates. Infrastructure and the 10
`plans.detail` cases run concurrently after the Release build. Use an explicit existing
`brew-plan-v1` file and SELECT-only read preflight. Live maintenance execution, an admin
connection, changes to settings/registry/data/ACLs and other integration suites are excluded.
Keep raw logs under `.artifacts/plan-resources-maintenance-wiring-c1-antigravity/` and report
exact commands, CPU settings, timings, results, limitations and cleanup. Stop all commands
and source writes before publishing `RESULT`, then follow the same file protocol.
