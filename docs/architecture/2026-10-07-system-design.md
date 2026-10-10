# Initial system design — 2026-10-07

Status: draft for review. This document proposes module and data boundaries; it is not a completed
PostgreSQL DDL design or an implementation assignment.

Sources: [product specification](../requirements/ai_first_homebrewing_architecture_spec.md)
and [fresh-start decisions](../decisions/2026-10-07-fresh-start.md).
The accepted [product clarifications](../decisions/2026-10-07-product-clarifications.md)
take precedence for the discussed behavior; the remaining detailed design stays a draft.
The later Web client reuses the existing UI under
[the UI decision](../decisions/2026-10-07-reuse-existing-ui.md) and
[screen data requirements](2026-10-07-ui-read-models.md).
The user-facing [database map](database-map.md) tracks relationships, column details and
proposed versus implemented status. It must evolve with every schema change.
The expanded [physical-schema proposal](2026-10-07-database-design.md) and its
[generated table register](schema/table-register.md) now provide module dictionaries,
owner/context FKs, CHECKs, indexes and browser SVGs. They remain proposed, not applied migrations.

## Runtime and project boundaries

The user confirmed one deployable application containing all layers. HTTP API, agent tools
and background adapters share Application commands/queries. The proposed EF Core foundation
is described in the [monolith design](../superpowers/specs/2026-10-07-monolith-persistence-design.md).
The user subsequently expanded the first stage to all 74 storage models/tables and Unit of Work,
without registration, HTTP API or domain workflows. The
[full persistence design](../superpowers/specs/2026-10-07-full-persistence-design.md)
supersedes the earlier two-table implementation scope.

The user approved a [repository layer as the next step](../decisions/2026-10-09-repository-layer.md)
after Database/Unit of Work completion and acceptance, before Application business workflows.
Application owns repository interfaces and its input/result contracts; Infrastructure owns
the shared base implementation, specialized repositories, EF models and mapping. Specialized
operations encapsulate database-access complexity; business rules stay in Application/Domain.
Repositories share the Unit of Work's scoped context/transaction and do not save or commit
independently. This schedules a separate bounded design/task, without expanding the existing
persistence assignment or declaring it accepted.

EF persistence models are plain DTO/POCO classes in Infrastructure with explicit FK navigations;
Domain types remain separate. Application owns the operation through IUnitOfWork, implemented
over one scoped DbContext/transaction. All trusted user identifiers (including Telegram IDs and
email) come from verified transport/session context, never from agent arguments.

The user-approved [scoped UoW contract](../superpowers/specs/2026-10-08-scoped-unit-of-work-design.md)
adds direct SaveChangesAsync and explicit BeginTransactionAsync/CommitAsync. One DI scope shares
one context across consumers; Application handlers choose save/transaction boundaries.

Use a modular .NET application with Domain, Application, Infrastructure and API boundaries in one
deployable server initially. Telegram transport, scheduled work and a later Web client reuse
Application services. PostgreSQL holds structured state. The first tester release includes a small,
versioned Markdown brewing guide with verified sources. PostgreSQL full-text search and pgvector
follow when global document retrieval is expanded.

The first executable project layout is proposed as:

```text
server/
  src/
    BrewBotApp.Domain/
    BrewBotApp.Application/
    BrewBotApp.Infrastructure/
    BrewBotApp.Api/
  tests/
    BrewBotApp.Domain.Tests/
    BrewBotApp.Application.Tests/
    BrewBotApp.IntegrationTests/
fixtures/
  calculations/
docs/
  requirements/
  decisions/
  architecture/
  planning/
```

The server solution, project files, dependency versions and test runner will be defined in the
first bounded implementation plan. There are no application projects in this repository yet.

## Module responsibilities

| Module | Responsibility | Required boundary |
| --- | --- | --- |
| Identity | Users, external identities, preferences, authorization | Internal UserId independent of Telegram IDs |
| Canonical | Ingredients, hierarchy, aliases, tags, beer styles | Global administrative writes; normal users read |
| Inventory | Physical packages, adjustments, reservations, actual consumption | Auditable quantity changes with canonical units |
| Recipes | Recipe identity, revisions, ingredients, hierarchical workflow | Revision data independent of brew adaptation |
| Equipment | Individual vessels/devices, optional limits, wattages | Dynamic selection; missing parameters remain unknown |
| Water | Source profiles, separate mash/sparge plans, treatment calculations | Typed ions/form/concentration and source snapshots |
| Planning | Adapted ingredients, equipment, water, workflow and reservations | Freeze BrewPlan when brewing starts |
| Brewing | Actual steps, additions, measurements, fermentation and result | Actual data never rewrites the plan |
| Stores and shopping | Offers, mapping, price history, package purchases and delivery | Confirmed mapping survives parser runs |
| Communication and AI | Telegram, deduplication, conversation, tool execution, notifications | Domain commands enforce mutations and ownership |
| Knowledge and sharing | Global RAG, retrieval trace, public tokens, generated assets | Exact domain facts stay in structured services |

These are logical modules in the same application. No microservice split is proposed.

## Core relationship sketch

```mermaid
erDiagram
    User ||--o{ UserIdentity : has
    User ||--|| UserSettings : configures
    User ||--o{ InventoryItem : owns
    User ||--o{ Recipe : owns
    User ||--o{ Equipment : owns
    User ||--o{ WaterProfile : owns
    User ||--o{ BrewPlan : owns
    User ||--o{ BrewSession : owns
    CanonicalIngredient o|--o{ CanonicalIngredient : parent
    CanonicalIngredient ||--o{ CanonicalIngredientTag : classified
    IngredientTag ||--o{ CanonicalIngredientTag : tags
    CanonicalIngredient o|--o{ InventoryItem : identifies
    CanonicalIngredient o|--o{ StoreOffer : maps
    Recipe ||--o{ RecipeVersion : revisions
    RecipeVersion ||--o{ RecipeIngredient : requires
    RecipeVersion ||--o{ RecipeStep : defines
    RecipeVersion ||--o{ BrewPlan : adapts
    BrewPlan ||--o{ BrewPlanRevision : versions
    BrewPlanRevision ||--o{ BrewPlanIngredient : plans
    BrewPlanRevision ||--o{ BrewPlanStep : schedules
    BrewPlanRevision ||--o{ BrewPlanEquipment : selects
    Equipment ||--o{ BrewPlanEquipment : selected
    BrewPlan ||--o{ InventoryReservation : reserves
    CanonicalIngredient o|--o{ InventoryReservation : identifies_requirement
    InventoryItem o|--o{ InventoryReservation : optionally_binds
    BrewPlan ||--o| BrewSession : runs
    BrewSession ||--o{ BrewSessionIngredientUsage : records
    BrewSession ||--o{ BrewSessionStep : executes
    BrewSession ||--o{ BrewMeasurement : measures
    InventoryItem ||--o{ InventoryTransaction : history
    InventoryItem o|--o{ BrewSessionIngredientUsage : supplies
    MeasurementDevice o|--o{ BrewMeasurement : instrument
    Store ||--o{ StoreOffer : sells
    StoreOffer ||--o{ StoreOfferHistory : changes
    ShoppingList ||--o{ ShoppingListItem : contains
```

A BrewPlan represents one intended brew and produces at most one BrewSession. Enforce uniqueness
of BrewSession.BrewPlanId. Rebrewing creates a new plan from the chosen RecipeVersion. Retrying
the same start operation returns the same session and cannot create another run.

## Shared data conventions

- Use UUID identifiers. Public sharing uses separate random, expiring tokens.
- Persist UTC `timestamptz` values. Record user timezone as an IANA timezone string.
- Distinguish optimistic `ConcurrencyVersion` from recipe `RevisionNumber`.
- User-owned roots and children have explicit `UserId`. Composite `(UserId, ParentId)` foreign
  keys reference parent `(UserId, Id)` unique constraints so children cannot cross owner boundaries.
- Persist quantities as decimal with a unit/dimension. Canonical mass is g, volume ml, temperature
  Celsius, color EBC and duration seconds; gravity/extract presentation prefers Brix.
- Select numeric precision per field and calculation range in the concrete schema. Do not copy
  the old numeric scales or convert missing values to zero by default.
- Preserve measurement raw value/unit, device/method, temperature, known observation date/time,
  corrected value/unit
  and correction method. Raw refractometer Brix during fermentation remains distinguishable.
- User settings include metric/imperial display preferences, Brix/SG density units and a default
  density instrument/method. Explicit message units/method override defaults; missing or
  contradictory context requires clarification. Persist the applied raw measurement context.
- Use typed columns for calculation inputs. JSONB is reserved for optional extension metadata,
  tool traces and immutable provenance, not primary ingredient amounts or equipment capacities.
- Archive normal domain records with history. Historical plan/session snapshots remain resolvable.

## Canonical dictionary foundation proposal

The initial dictionary has these proposed persisted records:

| Table | Fields and PostgreSQL types | Constraints |
| --- | --- | --- |
| CanonicalIngredient | Id uuid; CanonicalKey varchar(100); Type varchar(40); ParentId uuid null; Name text; Aliases text[]; Description text null; IsActive boolean; CreatedAtUtc/UpdatedAtUtc timestamptz; ConcurrencyVersion bigint | UUID PK; unique stable key; parent FK; positive version; nonblank key/name; parent cannot equal self |
| IngredientTag | Id uuid; Key varchar(100); Name text; Category text null; Description text null | UUID PK; unique nonblank key/name validation |
| CanonicalIngredientTag | CanonicalIngredientId uuid; TagId uuid | Composite PK; FK to ingredient and tag |

Ingredient Type is explicit and independent of ParentId. Application validation prevents parent
cycles and cross-type parent links. Serialize administrative hierarchy changes using a shared
transaction-scoped PostgreSQL advisory lock; ancestor validation and the update occur inside
that transaction. The bounded dictionary plan defines the shared lock identity and retry contract.

Aliases are global `text[]`, following the source recommendation. The same alias may be ambiguous
between ingredients: search must return candidates rather than silently select one. Never replace
a manually confirmed store mapping just because an alias search returns another candidate.

Dictionary migration preserves existing IDs, stable keys and aliases where valid. Review the
old IngredientKind-to-Type mapping explicitly. Legacy substitutions are inventoried as source
data and do not automatically become parent links or new substitution ratios.

BeerStyle is a separate structured reference dataset with explicit standard/version/code and
typed target ranges. Its authoritative dataset and loading task are separate from importing
the Unified ingredient dictionary.

## Brewing lifecycle

Recipe stores identity, ownership, visibility, source and revision selection. RecipeVersion stores
an immutable revision, optional targets, ingredient rows and hierarchical workflow. Editing creates
a new revision; equipment adaptation creates or edits a Draft BrewPlan.

A created BrewPlan retains a snapshot of its source recipe revision. Later recipe edits do not
refresh the snapshot, plan ingredients or reservations, including for unstarted plans. When saving
a new recipe revision, an informational reminder may identify plans based on an earlier revision;
it does not offer or trigger synchronization. Independent Draft plan edits remain a separate action.

If equipment selected for a new brew is still in use by another brew, show an informational
warning identifying the equipment and related brew. Do not block continuation or require an
extra confirmation. A fermenter is occupied from actual wort transfer into it until recorded
packaging or transfer to another vessel. A planned date alone does not release it.
Occupancy intervals for other equipment remain to be designed.

Equipment technical condition is independent of occupancy: `operational_status` is
Unknown, Serviceable, Faulty or Maintenance, with an optional `status_note`. Unknown is
the default. Application changes the condition with optimistic concurrency and domain audit.
Changing condition or archiving equipment does not close an actual occupancy interval.

BrewPlan stores adapted typed ingredients, water groups, equipment choices and planned steps.
The detailed proposal places that content in immutable BrewPlanRevision rows and children;
Draft edits create another revision, while start fixes the session to the frozen revision.
This also preserves typed inputs of earlier planning calculations.
Draft projects requirements and availability without active reservations. Transition to Planned
allocates available suitable stock atomically through Application; shortages remain explicit and
do not prevent Planned. Reservation does not reduce physical stock.
Its reservations represent canonical ingredient requirements and do not require a physical
inventory package. An ingredient without Canonical instead reserves a specifically selected
InventoryItem; matching names do not group unmapped stock. Draft plans may change; once started
the operational plan is immutable.

Starting brewing freezes the operational session snapshot in one transaction. Outstanding
requirements remain reserved until consumed, explicitly released or cancelled; starting alone
does not decrement stock. Actual ingredient addition is one application command that records
usage, selects/splits concrete packages, changes balances, updates the remaining reservation,
writes inventory transactions and records the brew event atomically and idempotently.

Physical stock shortages must be corrected before recording usage. Consuming stock reserved
for another plan requires confirmation of the affected plan and resulting deficit. Starting
with shortages is allowed after warning and confirmation, without waiving usage-time checks.
When several future plans reserve the stock, propose affecting the latest scheduled brew first,
allow a different selection and confirm before consumption. Missing/tied dates require clarification.
Different package properties require an explicit package choice; recommendations consider open
packages, opening dates and approaching expiry. Missing alpha acid permits usage with incomplete IBU.
For otherwise identical properties, automatically choose the open package over a closed one
and report the package and balance. Splitting usage across packages requires clarification.
Among otherwise identical open, unexpired packages, select the earliest best-before date;
when best-before dates match, select the package opened earlier. Missing-date and exact-tie
handling remains to be designed without treating unknown dates as known freshness facts.
Expired packages are excluded from automatic selection, including the open-package preference.
If the user explicitly selects an expired package, warn and allow actual usage without an extra
confirmation solely for expiry. Physical-stock and other domain checks still apply.

Use declared average malt extract and initial process efficiency assumptions when their actual
inputs are unknown; specific values and sources remain to be designed. Reduced actual grain
uses the same target initial gravity with a smaller calculated volume. Recalculate session
forecasts from actual ingredients without rewriting RecipeVersion, the frozen plan or measurements.

Cancellation reconciles the user's confirmed used ingredients, preserves their consumption,
releases unused reservations and records corrections for erroneous prior deductions. Cancelled
is final with respect to resuming the brew. Both Cancelled and Completed sessions permit audited
actual-usage additions/corrections, including forgotten stock usage. A confirmed Cancelled usage
correction atomically updates actual composition and stock by the usage difference, applying
the same physical-stock and affected-reservation checks. Preserve the Cancelled status, original
recipe and frozen plan.
Missing final gravity or packaged volume does not block Completed; mark missing data and leave
dependent results unavailable until inputs are supplied. Late ingredient usage need not have an
exact physical-use timestamp: link the brew/package/quantity and retain a separate audit recording
time without presenting it as the physical-use time. Measurement/step time semantics remain distinct.

Density tables and charts require the observation date, not a time of day. Accept late density
readings with a known date without asking for an hour or fabricating midnight as the observation
time. Retain the audit recording timestamp separately and preserve multiple readings on one date
as distinct observations. Exact workflow-step and reminder timing remains necessary where applicable.

The four volume checkpoints are pre-boil, post-boil, into-fermenter and packaged volume. Equipment
and recipe defaults must not overwrite actual measured values.
The default requested target volume is wort into the fermenter after brewing, cooling and transfer.
Preserve any explicitly different volume basis from an imported source.

Unknown starting water chemistry disables salt-treatment calculations and automatic pH prediction,
without blocking water-volume calculations, planning or brewing. Record actual salt/acid additions
as usage facts. Initial pH monitoring covers mash only: remind the user to measure 10–20 minutes
after actual grain addition. Compare measured pH with the applicable target range and suggest
correction and remeasurement when outside it. With unknown water chemistry, provide general
substance guidance without calculating doses. Target ranges, measurement conditions and guidance
require verified sources; their concrete values remain to be designed.

## Stores and inventory

CanonicalIngredient identifies the ingredient. StoreOffer describes a concrete offer from one
store. InventoryItem describes a user's concrete physical package. Manufacturer name, origin,
form and lot properties live on the concrete records where relevant.

Standalone inventory receipts, deductions and balance adjustments do not require a recipe,
plan, brew session or store-purchase association. Retain actor ownership, the concrete package
and an auditable quantity delta; setting a corrected balance records the difference rather than
rewriting history. These Application commands are available through Telegram in the first release;
the viewer remains read-only. A standalone inventory adjustment does not change brew actuals.
Cancelled actual-usage corrections and their stock effects use the brewing correction command.

After user confirmation, an existing standalone stock deduction for the same actual usage can
be associated with a brew without decrementing stock again. Identify the existing transaction,
ingredient package and quantity; a matching name or canonical ingredient alone does not establish
that two records represent the same usage. Audit the association and make retries idempotent
for both the stock transaction and the session usage record.

InventoryItem and actual ingredient usage may retain the original name and known properties
with a nullable CanonicalIngredientId. Mapping to an existing canonical ingredient requires
an explicit user request and confirmation; no background matching worker is planned.
Apply the confirmed canonical link to past usage from that package as well, preserving original
names, properties and quantities with an audit trail. Do not deduct stock again or rewrite recipes
or frozen plans. Unmapped reservations bind to a selected package. Exact reservation constraints
and the representation of mapping history remain to be designed.

No global commercial SKU or Manufacturer table is proposed. Preserve original commercial names.
Unmapped/NeedsReview offers cannot participate in user-facing purchase recommendations. A mapped
offer may be used without requiring a separate manual confirmation flag; that flag locks a manual
mapping against parser remapping. Confirm this reading against the final store design.

Purchasing records actual purchased packages and only those quantities enter inventory. Required
and purchased quantities stay separate. Price history records material price/stock changes;
normalized price/kg is derived, and store prices retain their original currency.

## AI, notifications and later clients

Telegram text starts after the foundational domain slice can operate without an LLM. Add identity
and incoming-message deduplication before enabling mutations through Telegram.

Tools expose typed brewing commands and queries with domain-based deferred discovery. Record
tool execution and relevant conversation context. Both text and voice are required for the first
tester release, with separately reviewed implementation tasks. Unambiguous voice input does not
require extra confirmation solely because it was spoken; domain confirmations still apply.
Summaries and retention jobs have separate tasks; do not send the complete chat history on every request.

The agent is a conversational interface to ordinary application code. Its domain role is intent
recognition, clarification, typed tool invocation and presentation of returned results. Domain and
Application code own calculations, unit conversions, defaults, package ranking, stock/reservation
checks, state transitions, atomic corrections, audit history and notification scheduling/delivery.
No accepted business rule may exist only in a prompt or rely on the model remembering it.

Tool results provide authoritative values, missing inputs, eligible choices, warnings and required
confirmations. The server validates authorization, current state and user confirmation for the
specific operation; a model-supplied confirmation flag alone is insufficient. Compound operations
belong to application workflows with appropriate transaction/idempotency guarantees rather than
model-invented sequences of independent writes. API and AI adapters call the same services.
Acceptance exercises the complete domain workflow directly without an LLM and proves invalid
tool arguments or missing confirmations cannot bypass those services.

Generic notification state is distinct from transport delivery/outbox state. Scheduled reminders,
acknowledgments, retries and corrected actual start times require persisted domain data.
After downtime, send one catch-up summary of missed reminders and clarify actual completion;
elapsed time alone does not complete workflow steps. Delivery/grouping details remain to be designed.
An unstarted plan past its scheduled brew date prompts a notification asking to reschedule or
cancel. Retain its reservations pending the answer; the scheduled date is not automatic expiry.

First-release recipes are proposed and refined through text/voice dialogue, then saved after
confirmation. External file/link import follows later. Recipe creation does not implicitly create
an operational brew plan.

Global knowledge starts with the first-release Markdown guide and verified source references;
full-text/vector retrieval and chunk-use tracing follow later. General model knowledge is allowed,
including when the guide has no applicable content. Attribute advice to the guide/file section,
the actual retrieved book/document with available reference, or general model knowledge.
For mixed answers, distinguish the basis of the relevant advice. Retrieval is not itself a source;
never invent a book, link or section or imply that general model knowledge was verified in the guide.
Exact user facts and calculations come from Application services.
Previously accepted general-knowledge answers explain brewing topics and confer no authority
over application actions, calculations or domain logic.
The Web client reuses suitable BrewBotApp layout, components, translations and charts. Its accepted
first scope is authenticated viewing through a Telegram Mini App: Recipes, Plans with actual
sessions, Ingredient inventory and Equipment. Plan/session values share a page while preserving
their identities. Login is Telegram-only, limited to the owner and selected testers by allowlist.
Domain mutations remain in Telegram/application commands.
Use dedicated Application query projections and API adapters in place of old Dexie repositories
and client-side domain calculations. Local filters and display preferences may remain local.

Database design must support owner-scoped lists/details, immutable recipe/plan/session context,
planned-versus-actual comparisons, ordered readings/events and historical cost provenance.
Inventory quantities expose total/reserved/free separately. Measurements expose raw/corrected
values with method and unit. Equipment limits can remain unknown; the UI must not substitute
the old default system silently. The detailed schema review includes the screen-to-data matrix.

Read projections are derived from the domain model; they do not require legacy-shaped tables,
a separate read database or a stored object for every React component. Add owner/filter/time
indexes for the selected queries. Viewer credentials are restricted from domain mutation endpoints
on the server. Public share projections are separately whitelisted. A disposable owner-scoped
read cache may be added; offline domain writes are outside the first viewer scope.

## Acceptance before executable implementation

The next design deliverable must cover the source specification's Section 91: concrete tables,
types, PK/FKs, unique/check constraints, indexes, archival rules, EF mappings, service/tool boundaries
and initial-schema plan. Validate those choices against examples A-E and all 15 invariants.
Include module ER diagrams and complete column dictionaries in the database map. The first
database task supplies SVG exports and a reproducible procedure to compare documentation,
EF/migrations and actual PostgreSQL catalogs. Record the implemented migration and evidence.

This initial document exposes choices for that review and does not assert those detailed
deliverables or any runtime feature are implemented. A bounded plan then names exact files,
test commands and acceptance evidence for the first executable slice.
