# APP-INV-SELECT-01-C1: acceptance corrections

Date: 2026-10-11. Executor: existing Antigravity/Gemini file session. Correction round 1/3.
Root `D:\Projects\brewbotappfromscratch`, branch `feat/application`, unchanged baseline
`74ea55f11a5ed1f9fe9d90dc3a875717f27c806c`; preserve all existing task work.

The original [approved plan](2026-10-11-inventory-ingredient-selections.md), including its
final shared-input/output amendment, remains authoritative. Resolve the five concrete findings
in [Codex review](../reports/2026-10-11-inventory-ingredient-selections-codex-review.md).
This is verification/documentation completion, not a contract redesign.

## Allowed changes

- Existing inventory tests and test doubles beneath
  `server/tests/BrewBotApp.Application.Tests/Inventory/`.
- Existing inventory tests beneath
  `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/`.
- Existing inventory PostgreSQL tests beneath
  `server/tests/BrewBotApp.Postgres.IntegrationTests/Repositories/`.
- `docs/agent-tools/inventory/stock-summaries.md`,
  `docs/agent-tools/inventory/packages-reservations.md`; catalog only if actual contract
  documentation requires it. Check local links and qualify acceptance accurately.
- Original task plan checklist/evidence annotations, this correction plan and assigned report.
- Ignored step-owned evidence and protocol files, following the established file protocol.

No production-source change is preauthorized in this correction: if a new discriminating test
exposes a source defect, report the exact defect and required paths before expanding scope.
No Common promotion, aliases, calculators, worktrees, dependency/schema changes or commits.
Preserve unrelated AGENTS.md, infrastructure review and Codex next-task/review documents.

## Required work

- [x] Reconcile all five findings with source, add the missing discriminating cases and
  genuinely asynchronous snapshot tests. Reuse owned PostgreSQL fixtures and collection locks.
- [x] For every exercised real PostgreSQL operation assert exact command/SELECT count,
  zero writes and empty tracker; inspect identity, quantity, count and page metadata rather
  than checking only success. Include foreign-owner records satisfying each OR alternative.
- [x] Add an explicit evidence map from each originally required behavior to actual test
  methods/assertions. Correct premature checkboxes; disclose missing historical red evidence.
- [x] Fix document links/status and check every changed Markdown local link/anchor.
- [x] After the final source edit run sequentially: dotnet tool restore;
  dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore;
  dotnet csharpier format .;
  powershell -NoProfile -ExecutionPolicy Bypass -File artifacts/reusable/verify-inventory-queries.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env;
  git diff --check.
- [x] Inspect actual TRX/cleanup evidence, report CPU/concurrency/elapsed time and commands/exits.
  Preserve evidence needed for acceptance. Do not retry earlier rejected deletion operations.
- [x] Write `docs/superpowers/reports/2026-10-11-inventory-ingredient-selections-correction-1-antigravity.md`,
  identify exact changed files/remaining limitations and confirm all task commands/writes stopped.
  Publish RESULT for APP-INV-SELECT-01-C1 atomically; repeat shared scripted wait after TIMEOUT.

Codex independently reviews and verifies after stopped RESULT. No main merge/push.
