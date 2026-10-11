# Persistent PostgreSQL GET verification — design, 2026-10-11

Status: architecture chosen by the user; implementation follows the reconciled APP-CAN-01
result through a separate assignment. [The approved policy](../../decisions/2026-10-11-targeted-integration-tests.md)
is effective now. This design adds test infrastructure, not a production database or API.

## Problem and evidence

The accepted selector verification run `03b0b440428e4ec88f2872fce0c3f73e` took 68.79 s.
The Release build took 3.25 s. Six PostgreSQL methods totaled about 7.9 s in their TRX,
while xUnit's PostgreSQL host lifecycle was about 42 s. These overlapping measurements
do not identify the exact provisioning cost; do not promise a speedup from them.
Three inventory test classes use independent `OwnedPersistenceFixture` databases, and
database creation/migration uses a server maintenance gate. Existing method setup seeds
data and therefore cannot run unchanged under a SELECT-only role.

## Chosen architecture

Keep the current disposable harness for explicit persistence/schema verification. Add a
separate persistent read-store lifecycle and a separate GET-only test project. Production
Application/Infrastructure behavior and contracts stay unchanged. A small scenario catalog
selects the affected GET tests explicitly; it never guesses that every test is required.

Normal development and Codex acceptance share this policy:

1. No affected database reads: relevant non-database checks, zero integration execution.
2. Affected reads: named GET scenarios on an existing persistent read store.
3. Schema changes or explicit user request: the relevant disposable persistence/schema
   suite at the end of the step. A commit/CI is not an additional trigger.

Initial creation of the read store is authorized by the user's request for that store.
It may apply existing migrations and insert fixtures as a separate provisioning operation.
Do not run existing mutating integration suites just because this harness is being added.

## Persistent store identity and lifecycle

Use an owned database named `bbget_<32-hex-generation>` and a reader named
`bbgetr_<32-hex-generation>`; both are under PostgreSQL's 63-byte name limit. Generate
names and secrets internally. Never accept an arbitrary existing target name for migration,
seeding or deletion. The administrative connection still targets maintenance `postgres`.

Maintain a separate ignored registry under `.artifacts/persistent-get-databases/` with
server identity, database/role names and OIDs, generation, random ownership nonce,
stage, schema/fixture fingerprints and creation time. Store an equivalent ownership
marker on the database. Do not register it as a disposable `OwnedDatabaseLease`.
No ordinary cleanup command may remove a ready persistent generation.

Provision under an exclusive short registry lock. Create the owned database, apply existing
migrations, seed a deterministic fixture set, grant reader access, close writer pools and
validate using the reader. Only after success atomically publish local read configuration.
Use ignored `.env.get-tests.local` for the read connection and the generation marker;
never print/copy connection values into logs, Git, mailbox or reports. Do not alter `.env`.
Check that the settings file is Git-ignored before writing it, and reject replacement of an
unrecognized local file. Use a same-directory atomic replacement and preserve recoverability.

Provisioning failure attempts independent cleanup of the exact database and role after
server/OID/nonce ownership verification. Preserve actionable cleanup failures and its
stage journal. Recovery is an explicit provisioning operation restricted to unfinished
owned generations; it cannot delete a ready generation or another process's resource.

If the published generation matches source schema/fixture expectations, provision is an
idempotent no-op. A stale generation fails with an explicit refresh instruction. Refresh
creates a new owned generation, validates it, then publishes settings atomically. Readers
capture settings once per run and continue using their generation. Old ready generations
are retained with their ownership record until separate, explicitly requested retirement;
there is no in-place reset, automatic retention sweep or forced disconnect of readers.

## Reader boundary and preflight

The reader is a non-owner LOGIN with NOSUPERUSER, NOCREATEDB, NOCREATEROLE, NOINHERIT,
NOREPLICATION and NOBYPASSRLS, without memberships that permit assuming another role.
Revoke PUBLIC database privileges; grant reader CONNECT, schema USAGE and SELECT on the
fixture tables/migration history it needs. Do not grant INSERT, UPDATE, DELETE, TRUNCATE,
REFERENCES, TRIGGER, CREATE, TEMP or sequence mutation rights. Revoke PUBLIC execution
on application routines and reject a write-capable SECURITY DEFINER path. Set the reader's
default_transaction_read_only as defense in depth; ACLs remain the actual boundary.

GET tests must not load administrative settings. Their fixture loads only
BREWBOT_TEST_READ_CONNECTION and BREWBOT_TEST_READ_GENERATION from process/user
configuration or an explicitly selected read env file. Reject missing/duplicate/malformed/
placeholder settings, a maintenance/application/legacy database name, unexpected role,
server/generation mismatch and elevated/write privileges. Never fall back to admin settings,
an ephemeral lease, in-memory storage, migration, seeding or automatic provisioning.

Before test methods, perform SELECT-only identity/permission/stamp checks using a separate
connection. Verify ordered migration IDs and the actual `brew` catalog structural fingerprint
against a source-controlled expected fingerprint, using read-only exporter functions rather
than the schema verifier that creates a reference schema. Verify fixture version and a
canonical ordered content hash/count manifest for fixture tables. Including source schema
and fixture manifests in a local database comment alone is insufficient drift detection.
Keep expected manifests free of server/user names, secrets, absolute local paths and OIDs.

Preflight is outside measured repository query counters. Reuse each class fixture's reader
data source across its methods; parallel classes may own separate reader pools against the
same immutable database. Record preflight cost before adding any process-wide cache.
Dispose closes its own connections only. Never clear all Npgsql pools or acquire
the disposable database maintenance gate for normal reads. Subsequent queries retain the
existing exact query counts, parameterization and empty ChangeTracker assertions.

## Immutable fixture and scenario catalog

Use stable UUIDs, explicit dates and isolated synthetic owners. Provision all scenarios
once. Extract relevant existing data setups into fixture builders; test methods consume
them through stable IDs and contain no SaveChanges, seed, migration or cleanup SQL.
Do not transfer legacy users/inventory to obtain realistic data. The separately exported
Unified dictionary is not an unreviewed dependency of the first harness version.

Preserve meaningful cases from current GET tests: owner isolation, root grouping, null
identities, canonical/stored/planned-kind differences, OR-of-AND selections, overlaps,
empty results, stable sorting, page boundaries, package details, active/past-expiry reserves,
scoped DI, alias ambiguity, literal wildcard characters, inactive matching and parent context.
Canonical scenarios are included only once the stopped alias result has been reconciled.
All tests use the real pinned Npgsql provider and execute Application/repository code.

Catalog IDs and test trait values:

| ID | Scope |
| --- | --- |
| `inventory.summary` | Common grouping and summary queries |
| `inventory.detailed` | Detailed stock, selections, ordering and paging |
| `inventory.packages` | Package list/card, filters and scoped resolution |
| `inventory.reservations` | Reservation list/card and ownership/status filters |
| `canonical.search` | Canonical exact name/alias lookup and resolved-ID inventory flow |

Use `[Trait("GetScenario", "inventory.packages")]` on each relevant method; a method may
declare several traits when it proves a cross-scenario flow. Deduplicate selected methods.
The JSON catalog also names the expected fully qualified methods per ID so TRX coverage
can be checked without starting extra discovery hosts for each scenario. Keep catalog
entries synchronized with test names; requested coverage must not silently disappear.
Shared inventory predicate/identity changes select all affected inventory scenarios;
Common promotion alone does not justify executing unrelated write suites.

The scenario catalog has no dependency on an LLM or arbitrary SQL tool. The agent selects
scenario IDs from inspected change impact and records the rationale. Unknown IDs or a
requested ID with no discovered/executed test are errors, never green empty runs.

## Runner contract

Add `artifacts/reusable/verify-get-queries.ps1` with:

```powershell
param(
    [string[]]$Scenarios = @(),
    [string]$ReadEnvFile,
    [string]$Configuration = 'Release',
    [switch]$NoBuild
)
```

An empty list returns a documented no-integration selection without opening PostgreSQL,
reading credentials, running cleanup/provisioning or starting a test host. Unknown/blank
IDs fail. Otherwise build once unless NoBuild explicitly asserts a prior matching build,
then execute only the new read test project with an OR filter of known catalog trait values,
net10.0, --no-build --no-restore and the current parallelism settings. Inspect actual TRX
test names/traits/counts, ensure every requested scenario was covered, and retain redacted
stage timings under `.artifacts/get-verification/<run-id>/`. Do not make missing prerequisites
an ignored/skipped test and do not load administrator configuration into the GET test fixture.

Existing inventory runner must stop automatically selecting the old seeded PG classes.
Its normal mode performs non-database checks and invokes the GET runner only for explicit
affected scenarios. Preserve an explicitly selected legacy persistence mode only with a
recorded UserRequested/SchemaChanged reason. `scripts/verify-persistence.ps1` likewise
requires a recorded reason before it opens a database; document all changed invocations.
Reports identify unrun mutating scopes. Direct test project execution is still possible;
agent policy applies there too, including tests whose setup writes before a SELECT assertion.

Provisioning has its own command `artifacts/reusable/prepare-get-database.ps1` with admin
env selection, Configuration, NoBuild and an explicit Refresh switch. Never invoke it
from the GET runner. Disposable cleanup remains a separate command for selected mutating
runs; normal GET execution must not perform a server-wide stale-resource scan.

## Acceptance and timing

Run pure tests of settings/selection/manifest/ownership guards without a database. Build
the solution once after final source edits, then explicitly provision the owned read store.
Execute all five read scenarios once to establish fixtures and retain the database.
Run one narrower unchanged selection a second time to measure the warmed persistent path;
this repetition is justified by the performance goal, not a routine extra acceptance loop.

Evidence must show: same database OID/generation across runs; unchanged schema/content hashes;
no DDL/DML/migrations/seeding or disposable lease allocation in GET execution; correct
reader privileges; selected scenario coverage; missing/stale config fails; empty selection
opens no connection. Log build, provision, preflight, test host/test and total elapsed times
separately. Compare with the accepted historical run cautiously because fixture/project
shape has changed; report observed values rather than a promised target.

No production schema/dependency changes and no old write suites are required for this task.
Keep the persistent store as an intentional reusable artifact; record retained identity
without credentials and separately disclose retired/unfinished generations and cleanup.

## Documentation references checked through Context7

Resolved `/websites/postgresql_18` and queried PostgreSQL 18 role/schema/default privileges.
Examples were checked against the locally inspected PostgreSQL 18.6 server. Relevant
primary documentation: [roles](https://www.postgresql.org/docs/18/sql-createrole.html),
[schema privileges](https://www.postgresql.org/docs/18/ddl-schemas.html),
[routine privileges](https://www.postgresql.org/docs/18/sql-createfunction.html) and
[default privileges](https://www.postgresql.org/docs/18/sql-alterdefaultprivileges.html).
The implementer must use Context7 first for further pinned Npgsql/EF/xUnit questions and
record missing coverage instead of claiming an unperformed lookup.
