# Unified dictionary in persistent GET fixtures — queued implementation plan

> **For agentic workers:** Follow AGENTS.md and the file-mode single-writer protocol.
> Execute only a matching future READY assignment. Do not start from this draft, create
> worktrees, spawn workers, commit or touch an active predecessor's implementation.

**Status:** Accepted 2026-10-12 after initial implementation, correction C1 and
[independent verification](../reports/2026-10-12-unified-get-fixtures-acceptance-codex.md).
Activation followed TEST-GET-01 acceptance and commit
`0cff8f2feb964f07a1ca43a21259f1b1f9cd8a90`. Independent Application review documentation
is committed at `94a77ae4e49683311a5094fa95306d5dadfff882`. The user explicitly resumed
Gemini/file mode; the mailbox assignment pins the subsequent planning commit.

**Goal:** Load the entire inspected legacy Unified dictionary into the persistent GET test
store through an explicit fixture refresh. Do not create a production/reference database.
The user allows a future import into an existing new-application database; none existed
at the target inventory checkpoint. Preserve canonical identities for that later import.

**Basis:** [Live inventory and target clarification](../../data-transfer/2026-10-11-unified-inventory.md),
[targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md),
[persistent GET design](../specs/2026-10-11-persistent-get-tests-design.md).

## Immutable inputs and scope

Task ID: **DATA-UNIFIED-GET-01**. Mapping kinds/defaults below are reviewed and adopted
by Codex for this fixture task. No new production dictionary schema is proposed.

### Exact implementation allowlist

- Create files directly under
  `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/Unified/`: exact dictionary source JSON,
  provenance manifest JSON, typed pure loader/fixture helpers, README and an optional
  deterministic generation script. All source rows are global dictionary facts, no user rows.
- Modify `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/ReadFixtureData.cs`,
  `ReadFixtureIds.cs`, `read-fixtures.manifest.json` and
  `server/tests/BrewBotApp.TestSupport/BrewBotApp.TestSupport.csproj` (fixture content copying).
- Modify `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadDatabaseManifest.cs` ONLY
  to include the new dataset/helpers in source drift hashing. Do not change lifecycle/ACLs.
- Create `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/UnifiedReadFixtureTests.cs`;
  update `ReadDatabaseManifestTests.cs` only if fixture composition expectations require it.
- Modify existing `server/tests/BrewBotApp.Get.IntegrationTests/Queries/CanonicalSearchReadTests.cs`,
  `InventoryBalanceReadTests.cs`, `InventoryPackageReadTests.cs`,
  `InventoryReservationReadTests.cs`, and `artifacts/reusable/get-test-scenarios.json`
  only for explicit imported-vs-synthetic semantics/new tested methods.
- Update `artifacts/reusable/README.md` dataset/refresh guidance and
  `docs/data-transfer/2026-10-11-unified-inventory.md` with actual transfer results.
- Own report: `docs/superpowers/reports/2026-10-12-unified-get-fixtures-antigravity.md`.
  Checklist updates in this plan only after actual checks. Temporary evidence in ignored
  `.artifacts/unified-get-01/<unique-run>/`, never overwrite failed logs.

Accepted fixture API: `ReadFixtureData.CreateCanonicalIngredients()` feeds BOTH seed and
expected row manifests; `SeedAsync` is called only by explicit provisioning. Compose the
imported rows with separately namespaced synthetic rows here; keep IDs unique. The normal
reader validates live table digests through `ComputeLiveTableManifestsAsync`. Include every
new data/helper source in `ReadDatabaseManifest.CreateCurrent` drift hashing, without hashing
the manifest into itself. Regenerate the pinned manifest AFTER formatting and BEFORE Refresh,
then rebuild to copy it; run a pure current-source-vs-pinned check before creating resources.
Inspect actual constraints/FKs/unique indexes before adding any synthetic inventory facts.
Prefer one exact source snapshot with a deterministic pure mapping loader; a duplicated target
dataset is unnecessary if loader/provenance checks prove the reviewed mapping.

Every existing Ready store is retained: generations c1ae1a146c03bd01f55b1f890d7ba98c,
a4415b83e7a1d660b9ea8eef93f7538c, c8ac509479c91747c42eb4ca9a1f2706,
e0d9c288aa6fb662dd1a37695fc84d2f. Explicit Refresh for this dataset update is authorized.
Use `powershell -File artifacts/reusable/prepare-get-database.ps1 -EnvFile .env -Refresh
-NoBuild`, and comma-separated single-string IDs for multi-scenario PowerShell5.1 calls.
Do not run the broad inventory wrapper: target affected pure/GET projects directly.

- Exact JSON: `.artifacts/unified-transfer/2026-10-11-readonly-01/unified-exact.json`;
  SHA-256 `0ff77207b3dcf1858c308bc1e18fdf3053f5628563f0f584d550261f889a183b`.
- Reviewed mapping candidate: same directory, `mapping-proposed.json`;
  SHA-256 `9dc25049987186fa520d33b5f876e5708188578d84f11ae73ae01895b176918f`.
- Retain the exact JSON/dump and deterministic transformation provenance. Do not query
  or modify the old application to execute normal fixture preparation or GET tests.
- Transfer 354 global ingredients and 1000 raw aliases. Retain all 207 substitution
  records and source usage scopes as transfer provenance; there is no accepted target
  substitution/usage-scope contract in the new core. Do not silently discard them or
  invent production schema/tags to accommodate them in this task.
- No legacy users, recipes, packages, stock, brew history, credentials or schema.
- No production Application/Infrastructure/API contract, migration, dependency or tool-card
  changes. This is a dataset/fixture task after the harness, not another harness redesign.

## Mapping invariants

- Preserve ingredient UUID, stable key, canonical name, every original alias, original
  ingredient timestamps and active state. Preserve alias IDs, normalization, source and
  timestamps in provenance even though the new canonical row stores raw text[] aliases.
- Explicit kinds: Malt 59, Hop 88, Yeast 199, Grain 4 + Flakes 3 -> Adjunct 7,
  BrewingAid/rice hulls 1 -> FiningOrProcessingAid 1. Codex reviews this mapping before
  handoff; no fuzzy matching, catch-all replacement or name-based silent merge.
- ParentId and Description remain null because the inspected source has neither
  authoritative hierarchy nor target descriptions. Initialize new concurrency to 1 and
  DefaultStockMode to Tracked as explicit new-model choices, not inferred source facts.
- Keep all usage scopes, including non-beer yeasts. Source scope does not imply brewing
  suitability for every scenario. Do not manufacture numerical brewing properties.
- Substitution ratios/notes are archival facts, not validated calculator coefficients
  and never parent links. Unresolved seed references are not database rows to import.
- Preserve ambiguity: `EXP 06277` identifies distinct Lotus and Sultana rows;
  `LALLEMAND WIT` identifies two distinct yeast rows. Do not choose a first match.

## Coexistence with synthetic fixtures

Real names/aliases such as Pilsner overlap with current synthetic lookup examples.
Inventory fixture rows remain synthetic and owner-isolated; no actual old stock is imported.
Use real canonical IDs where this improves a realistic search-to-inventory scenario,
or namespace synthetic canonical keys/names/aliases so they cannot accidentally match
the imported dictionary. Keep synthetic hierarchy/literal-wildcard/inactive/cross-kind
fixtures separate and update their expectations together. Do not rename imported facts.

The imported dataset is flat. Preserve synthetic parent-grouping tests to prove common
aggregation behavior, but do not describe synthetic parents as an imported classification.
Record separate imported/synthetic row counts in the manifest and report so total database
counts cannot be mistaken for the exact 354-row source dictionary.

## Planned deliverables and ownership

After TEST-GET-01 acceptance, Codex pins its commit and names exact files in the assignment:

- Source-controlled, deterministic dictionary dataset and provenance manifest under
  `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/Unified/`.
- A small fixture-loading helper there, called only by explicit provisioning. Its exact
  interface follows the accepted read-fixture API; normal GET execution never imports.
- Updated immutable fixture composition and manifest under `Fixtures/Reads/`.
- Updated affected GET tests and scenario catalog only where expectations/methods change.
- Usage/provenance documentation and the assigned executor report.

Do not edit disposable test lifecycle, production repositories or current tool contracts
to make the data fit. Report a demonstrated required scope expansion before editing it.

## Implementation and verification sequence

- [x] **1. Reconcile the stopped predecessor.** Read its accepted report/commit, fixture
  manifests and APIs. Codex finalizes the assignment allowlist and mapping decisions.
- [x] **2. Produce reproducible source-controlled data.** Verify exact input hashes;
  transform only inspected source rows. Stable ordering/serialization must reproduce
  the same output bytes. Pure checks prove all IDs/keys/names/aliases and relationship
  endpoints survive, mapped counts match, and no scope or ambiguity is silently lost.
- [x] **3. Integrate into explicit fixture preparation.** Load imported rows once per
  newly provisioned generation, then compose separately named synthetic test cases.
  Update source/content manifests and synthetic collision expectations atomically in
  source. Normal reader fixtures remain SELECT-only and never depend on the old database.
- [x] **4. Add realistic read cases.** Cover Magnum/Магнум and Pilsner multilingual exact
  aliases; real ambiguous aliases with TotalRows=2 even at Limit=1; canonical-ID follow-up
  through trusted-owner inventory queries; no arbitrary first result; unsupported
  hierarchy/properties remain unknown. Preserve existing synthetic ownership/grouping,
  null, inactive, wildcard and stored-vs-canonical-kind cases.
- [x] **5. Final source gates.** Run pinned style commands, then one bare `-m` solution
  build after final source edits. Run affected pure projects concurrently with --no-build
  and the pinned concurrency flags. Record available logical CPUs and elapsed times.
- [x] **6. Explicit fixture refresh.** Use only the accepted prepare command's Refresh
  mode. Create and validate a new persistent generation; preserve all ready generations
  and their ownership records. This is an authorized dataset update, not a write-suite
  run or permission to delete a retained database. Record new/previous identities without
  secrets, imported subset counts/content hashes, actual schema match and reader ACLs.
- [x] **7. Selected GET proof.** Run only affected catalog scenarios. Fixture composition
  changes may affect all five existing IDs; select them only after tracing those effects.
  Prove real Npgsql/PostgreSQL, exact SELECT counts and empty tracking where required.
  No INSERT/UPDATE/DELETE/round-trip suite, no live corruption/mutation probes, no repeat
  performance benchmark unless a new diagnosed concern justifies it.
- [x] **8. Durable report and stopped handoff.** Report exact files/commands/exits/TRX,
  mapping/provenance hashes, source vs synthetic counts, limitations, retained databases
  and cleanup. Keep required exact exports and ready GET generations; remove only verified
  task-owned unnecessary temporary artifacts. Stop all commands/writes, then RESULT.

## Acceptance limits

This delivers realistic dictionary lookup and reusable read fixtures. It does not fill
missing grouping hierarchy, tags, water salts, style ranges, lot properties or calculator
reference values. Those need separately reviewed source data and contracts. It also does
not establish that all store offers map to these 354 ingredients.

Codex reviews the stopped diff and actual evidence, runs only unresolved targeted checks,
commits reviewed files and records the hash before another handoff. No main merge without
the user's final feature acceptance; no push or separate application database creation.
