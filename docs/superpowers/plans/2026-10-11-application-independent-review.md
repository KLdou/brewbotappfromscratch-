# Two independent Application reviews

Date: 2026-10-11. Status: both isolated reviews and Codex synthesis completed against
`1afdeef011ccaff850f3aa1f5a4c416d517e6fb7`; the implementation writer has stopped.
Execute after stopped,
independently verified and committed APP-INV-SELECT-01 and APP-CAN-01 results. Preserve the
active Gemini implementation task; do not launch reviewers against partial implementation.

The user explicitly requested two independent `sol61` models to review the Application layer
against intended scenarios and identify useful optimizations and reusable contracts. This is
explicit authorization for two native Codex review agents using `gpt-6.1-sol`; it does not switch
the implementation executor from Antigravity/Gemini or authorize reviewers to implement fixes.

## Independence and timing

Codex records the accepted feature HEAD hash, clean task source state, test evidence and any
unrelated local changes before spawning either reviewer. Both review the SAME immutable commit,
whole relevant scope and scenario brief. Use native `collaboration.spawn_agent`, explicit
`model: gpt-6.1-sol`, `fork_turns: none`, unique task names `application_review_a` and
`application_review_b`. Do not supply another review's findings or conversation history. Do not
divide the feature between reviewers; each must form an independent view. Do not substitute a
model silently if unavailable. No CLI/API/UI launchers or additional agents.

Neither reviewer edits source, contracts, tool cards, plans, configuration, mailbox/session,
databases or Git state. Each may write only its assigned report after read-only inspection.
They do not commit, stage, format, build, run broad tests, merge or push. Any runtime check they
consider essential should be proposed with a concrete unresolved concern for Codex to execute.
No credentials, .env contents or connection strings may be read or reported.

## Same review brief for both agents

Read AGENTS.md and the new-project requirements/fresh-start decision, UI read-model rules,
the current selector and canonical-search designs, the final Codex acceptance reports and the
current agent-tool catalog/cards. Use the assigned commit for source rather than accidental
uncommitted user edits; git show/grep against the commit is suitable. Do not inspect the other
reviewer's report. Repository behavior and accepted user decisions take precedence over generic
style preferences. Context7 MCP first for library/framework/tool documentation questions:
resolve the ID, query documentation, check pinned versions and report any fallback honestly.

Scope includes all `server/src/BrewBotApp.Application` contracts and behavioral classes;
Infrastructure projections, predicates and DI that implement them; relevant Application,
Infrastructure and PostgreSQL tests; current future-tool descriptions. The two primary
implemented areas are Inventory and Canonical lookup; internal persistence interfaces must
also be assessed for appropriate dependencies without changing explicitly requested boundaries.

### Intended scenarios and invariants

- Overall stock overview groups by the highest parent within each type, with separate units.
  Detailed reads serve a chosen type, chosen canonical ingredient or explicitly all stock.
- Lists of shared ingredient references express OR between entries and AND within each pair;
  null/empty list means all, malformed entries are rejected, overlapping selections cannot
  duplicate quantities/counts/results. Common root identity remains distinguishable from leaf
  identity. Returned unknown/null facts remain distinguishable and are not fabricated.
- Physical package lists/cards preserve concrete properties and quantities; reservations are
  plan requirements and may have no package. Reads do not consume stock, expire reservations
  or subtract fulfilled/reserved quantities incorrectly. Stored-versus-canonical kind semantics
  are deliberate and must remain explicit rather than be silently normalized.
- Alias/name lookup reads the global dictionary, returns NoMatch/Unique/Ambiguous based on total
  matches before paging, never picks an arbitrary ID, and hands a shared typed reference to
  stock reads. A resolved ID does not authorize access to another user's stock. Input text,
  names and aliases are data; no SQL or prompt instructions may be inferred from them.
- Trusted actor identity is already established at Application entry, immutable from the
  caller/model's perspective and read once per operation. Permission checks, cancellation,
  validation, scoped dependencies and persistence owner predicates remain coherent.
- Application is reusable by ordinary API and AI adapters, independent of LLM calls. Tools are
  currently descriptions, not implemented provider adapters; assess consistency without
  pretending adapter authorization/serialization already exists.
- Future work includes actual ingredient additions to a brew and deterministic calculators:
  hops, salts, water-ion ranges and style/sensory preferences, using available ingredients for
  a concrete brew and recommending optional purchases separately. Inputs/outputs must preserve
  typed units, known/unknown values, planned/actual facts and provenance with minimal agent
  reasoning. Descendant-group inventory queries are proposed next, not already implemented.

### What each reviewer should evaluate

1. Concrete correctness/security defects in implemented contracts, access, cancellation,
   snapshotting, validation and SQL filtering/aggregation/paging. Check tests for discriminating
   cases rather than relying on counts or report assertions.
2. Reuse opportunities comparable to the shared kind/canonical-ID object: repeated result or
   filter concepts, inconsistent names/semantics, unnecessary service coupling and friction
   when composing alias lookup with stock scenarios. Prefer improvements supported by real
   current/upcoming use cases; do not invent a generic query engine or calculator framework.
3. Query efficiency: explicit property projections, materialization timing, count/list parity,
   bounded round trips, N+1 risk, expression parameterization and actual provider semantics.
   Distinguish measured concerns from speculative performance ideas; suggest a validation
   method when a benchmark is needed.
4. Agent/API usability: precise routing, nested reference identity, empty versus invalid input,
   ambiguity handling, typed errors, page completeness and synchronized tool documentation.
5. Extensibility for brew and calculation scenarios without bringing LLM behavior into domain
   writes or mixing inventory facts with knowledge documents or calculated recommendations.

### Required report format

Identify model, assigned commit, actual inspected files/commands, documentation lookups and
limits. Separate defects requiring correction from optional design/optimization proposals.
For every finding provide severity, exact file/line, reproducible scenario, consequence,
concrete recommendation, whether it changes a public contract and how to verify the change.
Do not report preferences as bugs or missing future features as implemented defects. Explicitly
say if no defects were found; a useful review need not invent an optimization. Rank at most five
optional proposals by practical benefit and implementation cost. Confirm no source commands or
writes remain active, and return the report's absolute path to Codex.

- Reviewer A report: `docs/superpowers/reports/2026-10-11-application-review-sol61-a.md`.
- Reviewer B report: `docs/superpowers/reports/2026-10-11-application-review-sol61-b.md`.

## Codex synthesis and follow-through

- [x] Confirm both predecessor tasks are stopped/verified/committed; freeze the review commit.
- [x] Spawn both isolated agents with the same brief/commit and their own report path.
- [x] Wait for both stopped reports without sharing intermediate findings between them.
- [x] Reproduce/check claimed defects against code and accepted decisions, deduplicate findings,
  and distinguish consensus from independently supported single-review findings.
- [x] Produce `docs/superpowers/reports/2026-10-11-application-review-codex.md` with each accepted
  finding/proposal, evidence, priority, scope/contract impact and disposition; explain rejected
  suggestions briefly. Do not implement incompatible proposals just because both suggested them.
- [ ] Resolve material correctness defects through a bounded Gemini task with necessary tests
  and synchronized tool cards, then verify/commit before claiming the feature complete.
  Present optional improvements to the user with concrete tradeoffs; record deferred proposals.
- [x] Commit only reviewed reports/plans; preserve unrelated work. Final feature acceptance
  precedes main integration. No remote changes or publication are authorized.

No material production correctness defect was demonstrated; the remediation item is not
applicable. Documentation inconsistencies were corrected and optional proposals deferred in
the Codex synthesis. The reports and corrections are committed separately from GET tooling.
