# Phase 3 — first provider-independent tools, acceptance contract

Baseline 3ef2cb8, feat/telegram-ai. Reconcile the text audit before assignment.
Sources: section 3 of docs/planning/2026-10-07-roadmap.md, docs/architecture/2026-10-07-system-design.md
318–358, docs/agent-tools/inventory/{stock-summaries,package-history,receipt}.md.
Prepare offline only. This does not authorize a live endpoint, database operation or provider.

## Boundary

Inventory is the first group, not the default set of tools for every turn.
Use a provider-independent typed port. Do not put Telegram types, JSON parsing, model clients,
retries or persistence in inventory services. Keep all existing DTOs and interfaces unchanged.
Construct task-specific typed arguments from the reviewed card, with no UserId, rights, confirmation
or key. Server supplies IApplicationActorContext and passes invocation metadata separately.
No service locator or application call by untrusted method name. No provider or SDK dependency.

## P3-INVENTORY-PORT — first implementation after audit

Allowed files only:
- server/src/BrewBotApp.Application/Communication/Tools/Inventory/{IInventoryToolAdapter,InventoryToolAdapter,InventoryReceiptArguments}.cs
- server/src/BrewBotApp.Infrastructure/DependencyInjection.cs (one scoped binding only)
- server/tests/BrewBotApp.Application.Tests/Communication/Tools/Inventory/{InventoryToolAdapterTests,RecordingInventoryServices}.cs
- docs/superpowers/reports/2026-12-30-phase3-inventory-port-antigravity.md

Expose typed GetDetailedAsync(InventoryDetailedQuery, CancellationToken),
ListPackageHistoryAsync(InventoryPackageHistoryQuery, CancellationToken) and
RecordReceiptAsync(InventoryReceiptArguments, string idempotencyKey, CancellationToken).
Return the corresponding unchanged async Application result (never shorten an error to success).
Use IInventoryQueries, IInventoryPackageQueries, IInventoryReceiptCommands and IApplicationActorContext.
Check access before executing, no duplicated validation of brewing rules. Use existing failure shapes.
InventoryReceiptArguments mirrors RecordInventoryReceiptCommand minus IdempotencyKey.
No tool schema exposes server metadata. No activation for actual Telegram writes until durable recovery.

RED first, using recording interface doubles, not a second inventory implementation. Match calls,
objects and cancellation tokens, not just replies. Freeze independently created expected values:
1. Use a nonempty canonical ID in IngredientIdentity, include an additional kind-only filter,
   nondefault archive/empty flags and a nonzero page. Exactly GetDetailedAsync, preserve order,
   returned quantities, query and HasMore. Empty filters mean all, not failure.
2. Two distinct packages for one canonical ingredient. B selected; require the actual ID B and
   nondefault pagination at ListPackageHistoryAsync. Propagate not-found for an inaccessible ID;
   do not fallback to A or infer an owner. Query failure stays failure.
3. Submit Pilsner, 1 kg, explicit canonical ID, kind and date; capture all command fields including
   stable server key. Return 1000 g from the stub with distinct operation, item and transaction IDs;
   pass through WasReplayed on replay and preserve error on failure. A replayed result from a
   double proves propagation only. Also test optional nulls and original punctuation.
4. Empty actor: neither query nor receipt service called. Read-only actor: reads work, receipt
   denied without calling the command. Pre-cancelled token: no calls. Validate trustworthy metadata
   is required before invoking a write. Do not interpret invalid quantities as a default amount.
5. Constructor injection and scoped lifetime. No changes to existing clients or registrations.

Required rules: handoff, test-first, architecture, csharp, verification, review-and-cleanup.
Use scripts/run-task-gates.ps1 with -FocusedProject app -FocusedFilter
'FullyQualifiedName~InventoryToolAdapterTests', baseline -SkipFull, final full Release.
Separate fresh subdirectories under .artifacts/p3inventoryport. No PG. Provide actual RED reason,
final TRX, summary, commands, durations, limitations and tests_final per verification.md.
No unrelated changes, commits or external calls.

## Follow-on slices, not part of port assignment

- Strict provider-neutral schema registry: explicit inventory names only, no group loaded → no
  definitions. Reject unknown or duplicate properties, model-supplied actor/key, malformed UUID
  and missing units before execution. Preserve errors and distinguish no call from failed call.
  Record proposal and actual call separately. No unbounded tool loop or exposed dispatcher.
- Scripted model and fake transport run the five pilot cases through the same handler and registry.
  A new KG clarification after a missing quantity must work without asking for the ingredient again.
  Add two-package switch, an inaccessible package, a forbidden write and a send retry.
- Gate real mutation on identity, deduplication, replay and durable delivery checks. Before live
  testing resolve provider, costs and separate database authorizations. No choosing a model,
  default spend, quota window, TTL policy or retention period here.


## Correction 1 — reproduce the fixture bytes on checkout

Initial report 2026-12-30-phase3-inventory-port-antigravity.md is incomplete.
The 364 Infrastructure failures include migration source drift after fast-forward checkout.
DependencyInjection.cs is not a migration input. ReadDatabaseManifest.HashFiles uses the
seven ordinal-sorted migration filenames and raw bytes. Independent reproduction: all LF
c13b981d728da1d183722cd654d4e3f3b2775e125563072e828ab12ba20d8986, changing only
the two 20261229113734 files and BrewBotDbContextModelSnapshot.cs to CRLF produces
the expected b2197639f7c324bc19df1847f2f9b539518e866e5b54ca4201489f0dad93e967.
Keep all manifest, test constants and migration blobs unchanged.

C1 additional scope: .gitattributes only, plus original adapter files/test paths and NEW
docs/superpowers/reports/2026-12-30-phase3-inventory-port-c1-antigravity.md.
Add three exact repo-relative text eol=crlf entries for those three .cs files in
server/src/BrewBotApp.Infrastructure/Persistence/Migrations/ with a brief rationale.
Verify all three paths clean vs HEAD before refreshing only their local worktree bytes
to CRLF via byte-preserving newline conversion. Verify git ls-files --eol and git diff
(no migration edits). Do not edit any schema, .cs contents of migrations, DB or manifest.
If any other drift occurs report it; do not weaken gates or refresh hashes.

Initial NotImplementedException RED does not demonstrate behavior. Before final, run a
negative control: temporarily omit the receipt permission guard and substitute a wrong
package ID in the adapter, confirm corresponding real test assertion failures, then
restore and verify the final gate. Do not describe this as retroactive test-first RED.
Add a test first for a real gap: reject embedded NUL and >256 UTF8 bytes after trim in
trusted receipt key before invoking service (at boundary 256 allowed, include multibyte).
Assert InvalidRequest field IdempotencyKey and zero calls; show genuine RED before fix.
Keep whitespace-only rejection and forward valid keys unchanged. Use same scripts and filters
as above under .artifacts/p3inventoryportc1. Final full Release required, no live PG.
Publish result.outcome and result.message per protocol (not status/summary); tests_final
and commands_stopped must be Boolean. Continue wait using all mandatory parameters.

## Correction 2 — committed LF migration provenance supersedes C1 CRLF workaround

C1 passed on Windows, but checkout exceptions do not match the archive or Git blobs.
Remove only C1's four appended .gitattributes lines. Restore only the three C1 migration
files to LF after checking normalized bytes equal HEAD. Leave no migration or attribute diff.
RED: original .artifacts/p3inventoryport/final on LF (364 failures); confirm one targeted
ReadDatabaseManifestTests.ReadFixtureData_builds_expected_manifest failure on LF before fix.
Independently verify migration bytes match Git. Update ONLY the active migrationSourceSha256
pins and their exact test constants (9 JSON and 5 C# files found via git grep in server/tests):
b2197639f7c324bc19df1847f2f9b539518e866e5b54ca4201489f0dad93e967
to c13b981d728da1d183722cd654d4e3f3b2775e125563072e828ab12ba20d8986
by byte substitution preserving every other byte. No history, predecessor, validation,
adapter, other edits or DB. Run full final as above under .artifacts/p3inventoryportc2/final.
Report counts, LF verification, RED and full evidence. Stop if any unexpected drift.
