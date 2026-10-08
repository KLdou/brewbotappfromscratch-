# Fresh-start decisions — 2026-10-07

Status: user-approved direction; detailed system design remains a draft.

## User decisions

1. The requirements source is the specification supplied on 2026-10-06:
   `ai_first_homebrewing_architecture_spec.md`.
2. Start a completely new project with a new domain model, schema and behavioral tests.
3. Use a separate folder: `D:\Projects\brewbotappfromscratch`.
4. Transfer only Unified dictionary data, called Canonical in the new specification.
5. Old recipes, inventory, brew sessions and other application history do not need transfer.
6. Keep .NET and PostgreSQL. Review existing calculations and fixtures for selective reuse.
7. Codex designs and independently reviews; Luna was the initial bounded-task implementer.
   Executor selection is superseded by [the 2026-10-08 collaboration decision](2026-10-08-agent-collaboration.md).
8. Reuse the existing BrewBotApp UI later, potentially simplified to viewing only. Account for
   its data needs while designing the new database. Details are recorded in
   [the UI decision](2026-10-07-reuse-existing-ui.md).
9. Maintain a visual database document showing tables, columns and relationships as the project
   evolves. Use [the database map](../architecture/database-map.md) to review progress and changes;
   keep designed and implemented structures distinguishable.

## Consequences

The project has an independent Git repository. The old repository and its worktrees remain
untouched reference sources. We do not finish the old UI migration as a prerequisite for
the new application, and we do not claim the unfinished old Gear task is accepted.

The new model follows the supplied product invariants rather than preserving every old endpoint
or legacy test expectation. Existing SDK/project/package files are not copied wholesale.

UUIDs remain the proposed identifiers: the source specification expressly allows UUID primary
keys. Canonical dictionary identities and stable keys should be retained where valid; this avoids
unnecessary remapping without retaining the old relational model.

## Data-transfer boundary

The first transfer action will be a read-only inventory and export of dictionary rows and aliases.
It must compare the live data with seed sources; source files alone cannot establish what exists
in the database. Record dictionary substitutions and other relationships before deciding how they
fit the new model. A substitution is not automatically a hierarchy parent or tag.

If user-scoped Unified entries exist, classify them explicitly before any global import.
Do not silently publish them as global canonical data or import their former owners.

No data export, import, reset, drop or migration was performed when this repository was created.
The prior request to remove unused test databases and prevent leaks remains authorized work
to be planned separately against verified test ownership.

## Requirements provenance

- Original: `D:\Projects\BrewBotApp\ai_first_homebrewing_architecture_spec.md`.
- Repository copy: `docs/requirements/ai_first_homebrewing_architecture_spec.md`.
- Original SHA-256: `8bfb9fb6ea8a91ccf9452cf2ebe9f19905f38d453582b19f3d8c06cdaffc47b1`.
- Original size: 56,617 bytes.
- Copy is byte-for-byte; its Git text normalization is disabled.
- Old reference branch HEAD at preparation:
  `abe28ee42e3d990da22f8e8316eaaa82b46aacfa`.

Further product changes belong in decision documents. Keep the supplied requirements snapshot
unchanged so differences remain explicit.
