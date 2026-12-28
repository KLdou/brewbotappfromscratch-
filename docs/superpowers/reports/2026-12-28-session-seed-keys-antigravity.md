# P2-SEED-KEYS-89 — Implementer Report (Antigravity/Gemini)

- **Branch / Base:** `feat/application` at `b4d1a8adbc8b91eb5d40a6f4fc508772900d9dab` (`b4d1a8a`)
- **Plan:** `docs/superpowers/plans/2026-12-28-session-seed-keys.md`
- **Status:** `completed` | `tests_final=true` | `commands_stopped=true`

## Independent Finding Verdicts (at `8170b7e76aa3` & `b4d1a8a`)
- **89.1 (`ExternalReview/brewbot-review-8170b7e76aa3.md:9`) — Confirmed test-validator bug:** `ValidateSessionAnalysisBatchFkOrder` tracked operations and usages by single `Guid` sets instead of the migration's composite keys (`20261007192548_InitialFullSchema.cs:2250,2252,2255,2291,2293`): `(user_id, operation_id)` for `domain_operation`, `(user_id, brew_session_id, usage_id)` for `brew_ingredient_usage`, and `(user_id, usage_id, id)` for `brew_usage_revision`. Verified RED on legacy `brew_event` with sibling `Session2`, `domain_operation` under wrong owner `OwnerB`, and legacy `brew_event` under `OwnerB`.
- **89.2 (`ExternalReview/brewbot-review-8170b7e76aa3.md:17`) — Confirmed test-validator bug:** `ValidateSessionAnalysisBatchFkOrder` checked only usage/revision GUIDs on `UPDATE brew.brew_ingredient_usage SET current_revision_id`, ignoring the real SQL `WHERE id = @id AND user_id = @user_id AND brew_session_id = @brew_session_id AND current_revision_id IS NULL` predicate (`SessionAnalysisGetSeed.cs:311`) and never advancing the simulated pointer. Verified RED on wrong-session restore UPDATE and repeated restore UPDATE.

## Changes (Allowlist Only)
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetSeedTests.cs`:
  - Added composite key structs (`OperationKey(UserId, OperationId)`, `UsageKey(UserId, BrewSessionId, UsageId)`, `UsageRevisionFkKey(UserId, UsageId, RevisionId)`) and `CreateBaseFkKeys()` projecting base rows from `BrewSessionDetailFixtureData`.
  - Updated `ValidateSessionAnalysisBatchFkOrder` to validate all revision/event/restore composite FKs (preserving `usage_id` null semantics, immediate ordering, and existing controls), require exact 1 matching usage row with `current_revision_id IS NULL` on restore UPDATE, verify target revision composite FK `(user_id, usage_id, current_revision_id)`, and update simulated pointer state.
  - Added two negative tests (`Seed_batch_fk_order_validator_rejects_composite_fk_mismatches_on_sibling_session_and_wrong_owner`, `Seed_batch_fk_order_validator_rejects_restore_update_predicate_mismatch_and_repeated_restore`) using cloned actual batch commands. No production SQL or fixture data modified.

## Verification & Evidence
- **Host / Concurrency:** `cpu_count=16`, `Configuration=Release`, `max_cpu_count=0`, `max_parallel_threads=0`, `skip_style=true` (`dotnet csharpier format` ran on `SessionAnalysisGetSeedTests.cs` in `793ms`; pre-commit style only per plan).
- **RED (`.artifacts/seed89/red`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/seed89/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~SessionAnalysisGetSeedTests'` — `build` `EXIT=0` (`0W/0E`, `39.65s`), `focused` `EXIT=1` (`3.8s`, `5/7` passed, `2` failed: `89.1` composite FK test and `89.2` restore predicate/repeated restore test).
- **Final (`.artifacts/seed89/final`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/seed89/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~SessionAnalysisGetSeedTests'` — `ALL_PASSED=True`:
  - `diff-check`: `EXIT=0` (`0.07s`), `git-status`: `EXIT=0` (`0.07s`), `build`: `EXIT=0` (`21.4s`, `0W/0E`)
  - `focused`: `EXIT=0` (`3.42s`, `7/7`, `0` failed, `0` skipped) — `.artifacts/seed89/final/trx-focused/focused.trx`
  - `app`: `EXIT=0` (`4.35s`, `1307/1307`, `0` failed, `0` skipped) — `.artifacts/seed89/final/trx-app/app.trx`
  - `infra`: `EXIT=0` (`58.79s`, `3529/3529`, `0` failed, `0` skipped) — `.artifacts/seed89/final/trx-infra/infra.trx`
  - `CONCURRENT_WALL=60.89s`; summary at `.artifacts/seed89/final/summary.json`.

## Scope, Cleanup & Gaps
- Only `SessionAnalysisGetSeedTests.cs` modified; `.artifacts/seed89/{red,final}` preserved for Codex inspection. No DB, settings, real lifecycle, staging, or commits touched.
- Offline test-validator hardening only; live PostgreSQL seed execution remains outside this task scope.
- All task writes and commands stopped prior to `RESULT` publication.
