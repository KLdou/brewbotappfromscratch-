# Equipment Commands, Occupancy & Plan Matching Implementation Plan (`EQP-03`–`EQP-09`)

> **For agentic workers:** Follow strict TDD (compiling scaffolds -> verified RED -> minimal implementation -> GREEN), respect Domain/Application/Infrastructure boundaries, keep existing code intact, and follow CSharpier + IDE0011/IDE0009/IDE1006 code style rules.

- **Goal:** Implement `EQP-03`–`EQP-09` (`IEquipmentCommands`, `IEquipmentOccupancyQueries`, `IEquipmentMatchingQueries`), Infrastructure repositories, DI registrations, unit/replay tests, compiled PostgreSQL integration tests, and agent tool catalog cards.
- **Spec:** [docs/superpowers/specs/2026-12-08-equipment-commands-occupancy-matching-design.md](../specs/2026-12-08-equipment-commands-occupancy-matching-design.md)
- **Constraints:** Work only in `D:\Projects\brewbotappfromscratch` on `feat/application`; do not commit, stage, or modify schema/migrations/persistent GET fixtures; keep `BrewBotApp.Postgres.IntegrationTests` compiled only.

## Execution Steps

1. **Task 1 (RED):** Create Application contracts/models, Infrastructure repository interfaces/scaffolds, DI registrations, and full unit/replay/compiled-PG test suites; build once (`Release -m`) and record genuine `NotImplementedException` RED failures.
2. **Task 2 (GREEN):** Implement Application validation/hashes/services/evaluator, Infrastructure `EquipmentWriteLocks`, repositories, audit snapshots, and agent tool cards (`docs/agent-tools/equipment/commands.md`, `occupancy-matching.md`, `README.md`).
3. **Task 3 (Verification):** Format with `dotnet format style` and `dotnet csharpier format`, verify with `--verify-no-changes` and `csharpier check` and `git diff --check`, run single `Release -m` build, run concurrent `Application.Tests` and `Infrastructure.Tests`, write report at `docs/superpowers/reports/2026-12-08-equipment-commands-occupancy-matching-antigravity.md`, and hand back for review.
