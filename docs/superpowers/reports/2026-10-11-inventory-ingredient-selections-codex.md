# Inventory selection contracts: Codex acceptance

Date: 2026-10-11. Family APP-INV-SELECT-01, correction APP-INV-SELECT-01-C1.
Baseline `74ea55f11a5ed1f9fe9d90dc3a875717f27c806c`, primary checkout, feat/application.
Disposition: independently accepted after correction; final user acceptance and main merge pending.
The resulting commit hash is recorded in the ignored acceptance ledger and transport before
the next handoff, because a commit cannot contain its own hash.

## Accepted behavior and inspected change

InventoryIngredientReference is reused by all subject-list inputs and relevant result rows:
detailed Ingredient, package Ingredient (also inside cards), reservation Ingredient and common
RootIngredient. Common and detailed have distinct query/page types. Existing three handler
groups remain. OR across list entries and AND inside each pair operate within owner and
archive/status predicates; overlaps do not multiply quantities or counts. Null/empty lists
mean unrestricted subjects, malformed elements are indexed errors, max size is 100 before
deduplication. Valid unknown IDs yield no matches; IDs remain exact, without descendants.

Reviewed the complete production changes: three handlers/interfaces, all changed/new DTOs,
shared input-only validator, InventoryRepository and InventoryPredicateBuilder. Also reviewed
changed Application, Infrastructure, DI and PostgreSQL tests, existing actor/cancellation
assertions, asynchronous snapshot test doubles, tool cards and Inventory README.
The predicate builder captures values for EF parameters and projects only required properties.
Detailed uses canonical kind when linked; package uses stored kind; reservation uses canonical
kind or its plan requirement kind. Unknown output identities are preserved, not input-validated.

The first review identified documentation, provider-coverage and asynchronous snapshot gaps
([initial review](2026-10-11-inventory-ingredient-selections-codex-review.md)). Correction C1
added foreign-owner alternatives, mixed/overlapping/mismatched selections, fallback/null and
deliberately conflicting reservation kinds, paging/count assertions and count suspension.
Actual PostgreSQL assertions verify command counts, no writes and empty tracking. Package and
reservation unknown-ID tests prove absence of matches; the direct parent/leaf exclusion test
is in detailed balance. Do not describe the unknown-ID tests as independent hierarchy proof.
The same explicit equality expressions implement exact IDs in all three predicates.

Codex also corrected stale nested sorting field names and explicitly documented invalid empty
entries, duplicates and no-match semantics. All 35 local file links in the two inventory cards
and README resolve; existing catalog anchors and contract names remain valid.

## Independent verification

After the implementer's final source edit, Codex ran sequentially from the project root:

1. `dotnet tool restore` — exit 0, pinned CSharpier 1.3.0 and dotnet-ef 10.0.12.
2. `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`
   — exit 0.
3. `dotnet csharpier format .` — exit 0, 287 files, 766 ms.
4. `powershell -NoProfile -ExecutionPolicy Bypass -File artifacts/reusable/verify-inventory-queries.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env`
   — exit 0. Style gate passed; one Release solution build with bare -m, 3.25 s, zero
   warnings/errors. Independent net10.0 test projects ran concurrently with --no-build
   --no-restore, RunConfiguration.MaxCpuCount=0 and xUnit.MaxParallelThreads=0.
5. `git diff --check` — exit 0 after the final documentation edits.

Actual CPU count: 16, including test worker Environment.ProcessorCount=16. Runner elapsed
68.79 s. All three actual TRX counters inspected: Application 115, Infrastructure 160,
PostgreSQL 6; total 281 passed, zero failed or skipped. The PostgreSQL suite uses real
Npgsql/PostgreSQL with owned fixtures, not an in-memory substitute.
Independent evidence: `.artifacts/application-inventory/03b0b440428e4ec88f2872fce0c3f73e/`.
C1 evidence: `.artifacts/application-inventory/57039c58134642f6844a13daebadf83c/`.
Both owned-resource cleanup reports were inspected: Findings=[], HasFailures=false; cleanup
exits 0. Collection locks and independent owned-resource cleanup remain in the runner.

## Limits, preservation and cleanup

- Historical meaningful red-test evidence from round 0 was not retained. C1 discloses this
  limitation; neither checkboxes nor recollections are treated as verification evidence.
- The C1 report contains inaccurate source line references and some fixture/count descriptions;
  acceptance relies on actual source/assertions and inspected TRX, not that table. Its claim
  that AGENTS was untouched at HEAD does not describe the preexisting working-tree state.
- During C1 the preexisting AGENTS.md diff disappeared. Codex restored exactly its two removed
  test-performance bullets (11 lines) after writes stopped, matching the pre-task diff and
  current user-supplied instructions. AGENTS remains modified and is excluded from staging.
  The unrelated infrastructure-review document and next-task/review drafts are preserved.
- All test-owned databases were cleaned by the maintained runner. Raw evidence remains ignored
  for the already-authorized two independent Application reviews, which must assess existing
  proof without starting parallel database/build runs. No previously rejected filesystem
  deletion was retried. Unique ignored mailbox recovery backups remain for coordination audit.
- The initial mailbox claim command was rejected by automatic review (blocked by policy).
  A safer fixed-root, exclusive DeleteOnClose lock and atomic replacement without path-based
  deletion succeeded. No approval override or alternate execution tool was used.
- Future tools remain documentation only. Runtime adapter authorization/serialization is not
  implemented. No schema, dependency, calculator, alias or Cloud change is included here.

Next authorized task: promote the shared identity/validator to Common and add canonical
name/alias lookup, then run the two isolated gpt-6.1-sol reviews on one committed result.
