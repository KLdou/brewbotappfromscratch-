# Application and domain contracts

- Before designing or implementing a subsystem, reuse the relevant contract if supplied in the
  assignment or already in context. For missing or changed parts, read the relevant sections of
  [the architecture spec](../requirements/ai_first_homebrewing_architecture_spec.md) and
  [the fresh-start decision](../decisions/2026-10-07-fresh-start.md).
- Preserve Domain, Application, Infrastructure, and API boundaries; API and AI adapters call
  Application commands/queries. AI gets no arbitrary SQL/table CRUD tools. PostgreSQL stores domain
  facts; RAG stores global docs. Domain writes must work independently of an LLM.
- Domain core: separate `RecipeVersion`, `BrewPlan`, and `BrewSession` actual data; optimistic
  concurrency version != recipe revision. Canonical ingredients are global/admin-controlled;
  enforce actor ownership at service and persistence boundaries. Use canonical units, typed
  calculation fields, and preserve raw values/units/instrument/method/correction provenance. Keep
  legacy commercial product/manufacturer models out of core (`StoreOffer`/inventory hold commercial
  details).

## Client-facing contracts

- Agent tool catalog: maintain `docs/agent-tools/README.md`. Search it with `Select-String` by
  tool/domain/interface and open only the linked card (plus the sync/boundary sections only when
  adding a card or checking format rules); do not read the entire index table. Update every affected
  tool card in the same task/commit whenever a client-facing Application contract changes (inputs,
  outputs, errors, permissions, units, nullability, pagination, behavior, renames/removals, new
  scenarios); update existing adapter schemas/mappings/tests too. Otherwise describe future tools
  only. Link new cards before acceptance. Tools never accept or assign actor `UserId`.
- Read before finalizing data/read contracts (`docs/decisions/2026-10-07-reuse-existing-ui.md`,
  `docs/architecture/2026-10-07-ui-read-models.md`): model facts and provenance; expose
  screen-specific projections; no legacy Dexie objects or duplicate unit columns; distinguish
  planned/actual, raw/corrected, current/snapshot, known/unknown. Read-only browsing never mutates.
  Viewer restrictions require server authz (distinct from auth/session).
- Generate OpenAPI client types when a Web client is introduced (do not copy old schemas).
