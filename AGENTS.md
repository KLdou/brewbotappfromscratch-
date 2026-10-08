# Repository instructions

## Authority

- Work only in `D:\Projects\brewbotappfromscratch` for new-project assignments.
- Read `docs/requirements/ai_first_homebrewing_architecture_spec.md` and
  `docs/decisions/2026-10-07-fresh-start.md` before designing or implementing a subsystem.
- User instructions override repository documents. The system design is a draft until reviewed.
- The old project's migrations, canonical contracts, feature flags and completion plans are
  historical references, not requirements to reproduce old behavior.

## Roles and handoff

- Codex owns architecture, design documents, plans, task selection, independent acceptance
  and commits. Luna is the requested implementation model (`gpt-6-luna`).
- Assign one bounded task at a time with exact paths, contracts, exclusions, checks and report path.
- Only the implementer edits task source while running. Codex reviews after the implementer
  confirms all writes and commands have stopped. Do not inspect partial implementation.
- Luna does not commit. Codex makes a focused Conventional Commit only after actual diff review
  and the task's verification gates. Do not push, publish or change remotes without authorization.
- Keep temporary evidence under ignored `.artifacts/` or `.superpowers/`, never a root `worker/`.

## Architecture

- Preserve Domain, Application, Infrastructure and API boundaries; the API and AI adapters
  call Application commands and queries.
- AI does not receive arbitrary SQL/table CRUD tools. PostgreSQL stores domain facts; RAG stores
  global document knowledge. Domain writes must work independently of an LLM.
- Separate RecipeVersion, BrewPlan and BrewSession actual data. Optimistic concurrency versions
  are separate from recipe revision numbers.
- Canonical ingredients are global and administratively controlled. User-owned operations
  enforce actor ownership at service and persistence boundaries.
- Use canonical units and typed calculation fields. Preserve raw measurement values, units,
  instrument/method and correction provenance.
- Keep old commercial product/manufacturer models out of the new core. StoreOffer and physical
  inventory records hold concrete commercial descriptions and properties.
- Plan to reuse the old BrewBotApp UI as a simplified viewer. Read
  `docs/decisions/2026-10-07-reuse-existing-ui.md` and
  `docs/architecture/2026-10-07-ui-read-models.md` before finalizing data and read contracts.
- Design the database around domain facts and historical provenance; expose screen-specific
  read projections and adapters. Do not reproduce legacy Dexie objects or duplicate unit columns.
- Keep planned/actual, raw/corrected, current/snapshot and known/unknown values distinguishable
  in API models. Read-only browsing does not start sessions, consume stock or edit domain records.
- Viewer business-mutation restrictions require server authorization, not only hidden buttons.
  Authentication/session infrastructure is distinct from domain mutation permissions.
- Maintain `docs/architecture/database-map.md` as the visual schema entry point. Include an
  overview, module ER diagrams and a column dictionary; distinguish proposed/accepted/implemented.
- Every schema change updates diagrams and exact types, nullability/defaults, units, keys,
  constraints, indexes and FK delete rules in the same change. Acceptance includes comparison
  against actual PostgreSQL catalogs in an owned test database, not only the EF model.
- The first database task must provide browser-viewable SVG exports and a reproducible schema
  comparison/export procedure. Record migration version and verification evidence per module.

## Data transfer

- Only the Unified dictionary and its dictionary data are in the data-transfer scope.
- Inventory actual database rows before exporting; seed source files alone are not proof of
  current database contents. Include keys, names, aliases and source relationships in the inventory.
- Preserve an exact read-only export, counts, hashes and a deterministic mapping before importing.
- Do not invent hierarchy/tags from unreviewed substitutions or silently merge names.
- No old users, recipes, inventory, brew history, credentials or legacy schema are imported.
- Never modify or delete old application data as part of a new-project task.

## Tests and verification performance

- Use the maximum available logical processors/cores for tests and other tasks that support
  parallel execution, including builds, analysis and independent verification. Prefer each
  tool's automatic/all-processors setting; do not introduce fixed worker caps or inherit serial
  settings. Preserve required dependency ordering, collection locks and resource ownership.
  An inherently sequential tool does not need duplicate work to simulate parallelism; a lower
  concurrency setting requires a diagnosed conflict and a recorded reason.
- New behavioral tests follow the new specification and its examples/invariants. Reuse calculation
  fixtures only after their semantics have been checked. No legacy test-count target applies here.
- Record the actual available logical processor count, concurrency settings and elapsed time.
- Select tests for each commit, ticket or implementation step from the changed code and its
  affected dependencies. Record the selected scope and why it is sufficient. API-only or
  AI-adapter-only changes do not require PostgreSQL integration tests unless they change a
  persistence contract or a workflow whose database behavior is affected.
- Run targeted tests first. Expand to other projects or the full suite only for shared contract,
  schema/migration, dependency/configuration changes or a concrete unresolved regression risk;
  record the reason for expansion. Test-only fixes rerun the affected tests and their shared
  fixture/helper coverage. Documentation-only changes use relevant document/generator checks.
  Do not rerun unchanged passing suites solely for review, a checkpoint or commit ceremony.
- After the final source edit, build the affected projects and their dependencies once with bare
  `-m`; use a solution build when the change spans the solution. Run the selected independent
  test projects concurrently against the same configuration/framework with `--no-build`.
- For VSTest/xUnit use `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
  Preserve collection locks. A smaller limit requires a diagnosed conflict; do not inherit the
  old project's serial API exception automatically.
- Integration gates must prove real Npgsql/PostgreSQL and fail if required configuration is
  missing or malformed. Do not count an in-memory fallback as PostgreSQL proof.
- Every test-created database has an exact ownership identity and a measured name <=63 bytes.
  Cleanup attempts all owned resources independently after success and failure. Only owned pools
  may be cleared. No global pool clearing or dropping application/system/other-run databases.
- Add runner cleanup for verified owned remnants after process interruption; finally/Dispose
  alone cannot cover a killed process. Preserve evidence and report cleanup failures explicitly.

## Dependencies and style

- Pin the SDK and dependencies when the first executable slice is planned. .NET SDK 10.0.401
  is installed at project creation; no SDK configuration has yet been committed.
- Use four-space C# indentation, file-scoped namespaces and one main responsibility per file.
- Use nullable reference types and deterministic decimal persistence. Do not hide calculation
  inputs in generic JSON.
- Generate OpenAPI client types when a Web client is introduced. Do not copy old generated schemas.
- Store credentials outside Git and redact credentials from command evidence and reports.
