# PREP-EQUIP-GET-01-C3 — final permitted correction review

Date2026-10-13. Working session9fd4459d-5622-4461-9329-55bf1dd8b06f.
Stopped RESULT88 claimed REVIEWING89. **Not accepted. Three correction rounds exhausted.**
No live database connection/write or maintenance command was executed by Codex during this review.
Current database remains unchanged; no feature implementation commit/merge/push is permitted from
this result. A user decision is required before another implementation correction.

## Independent verification

Root Codex read actual diff/source/report; a separate native Codex reviewer independently read the
stopped source and confirmed the four material findings below. The reviewer did not edit/run tools
that access databases, build or tests. Source factories and13 predecessor content hashes remain intact.

Codex executed the exact affected7-family Infrastructure pure filter:

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~EquipmentReadFixtureTests|FullyQualifiedName~EquipmentFixtureUpdateGuardTests|FullyQualifiedName~ReadDatabaseManifestTests|FullyQualifiedName~RecipeReadFixtureTests|FullyQualifiedName~UnifiedReadFixtureTests|FullyQualifiedName~EquipmentFixtureMetadataStoreTests|FullyQualifiedName~EquipmentFixtureRecoveryTests' --logger 'trx;LogFileName=selected.trx' --results-directory <owned evidence path> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Exit0;115 passed,0 failed/skipped; test duration391ms; host wall2.6743246s; actual ProcessorCount16;
MaxCpuCount0/xUnitMaxParallelThreads0; one selected project, no independent project to parallelize.
Evidence `.artifacts/equipment-fixtures-01/codex-c3-tests-c26dd9f3eec74830819919c146303df5/` contains
tests.log and selected.trx. No integration suite selected. Passing115 tests does not satisfy the
unprotected required recovery behavior. Final style/build acceptance gates remain deferred until
the material findings are resolved, rather than presenting preliminary tests as task acceptance.

Tracked predecessor file SHA256 independently checked and matches archived baseline:
84d00211d08670f3b67e01f11c7033a1e2a5a1d8e76c8a89cddf8fbe3ac51b7a.
C3 report still transcribes a false aggregate96612d3fd3fd...; actual predecessor aggregate remains
96612d3f949a0a14cc707e4ae3d6b1cb898c38e45008c4c06cc361359c8221c9.

## Remaining material requirements

1. **Saved recovery evidence is not consulted.** Updater655-709/804-809 never reads marker
   EvidenceDirectory/StagePreimageHash/RegistryPreimageHash. MetadataStore266-348 repairs using current
   registry contents. Recovery therefore accepts changed unrelated entries or jointly altered metadata
   instead of matching the exact independently saved old/new bytes. Required: read/verify referenced
   immutable snapshots/hashes and complete only their exact reviewed transition.
2. **Successor snapshots are saved too late.** MetadataStore197-227 replaces journal/central before
   persisting complete successor files; a crash between replacements lacks reviewed successor bytes.
   Marker MetadataPrepared is published before this preparation actually occurs. Unique evidence paths
   and immutable writes remain unenforced. Required: save complete old/new bytes+hashes first, atomically
   publish their marker references/phase, then replace; reject existing/conflicting evidence.
3. **Rollback may clear marker without proving preserved baseline/read-only rights.** Updater765-778
   does not require old/old metadata for empty equipment tables. Reader helper852-903 ignores its read
   canInherit value and omits mutation ACLs, memberships, replication/bypass-RLS, current database,
   reader OID and independent reader server identity. Required: strict baseline metadata and stipulated
   SELECT-only original13 safety checks before marker deletion. Do not broaden the shared16 preflight.
4. **Fresh LOGIN restoration does not revalidate full ownership.** Normal fallback515-523 immediately
   ALTERs LOGIN; recovery fallback722-745 checks only server identity. Required: validate the same owned
   database/role OIDs and ownership markers on every new connection before any role change.

Useful C3 improvements are retained: initial recovery checks live identity, corrected old-hash argument,
metadata timestamp comparison, durable predecessor loaded from output, and manifest integrity checks.
They do not make the remaining requirements optional or justify live execution before acceptance.

## User-requested parallel policy documents

During C3 RUNNING the user explicitly requested changes to AGENTS.md: Codex reads requirements,
writes behavior-driven tests/RED first, executor implements to GREEN, independent acceptance checks
the original task, and unclear feature requirements may use a brief joint "grill me" clarification.
The original user edits were preserved. This authorized documentation delta is recorded in
`.agent-exchange/authorized-agents-test-first-policy-change.json`; the initial protected AGENTS hash
is therefore deliberately superseded, not an implementer ownership failure. GET env and user
untracked infrastructure review remain protected. New policy applies to subsequent assignments.

The separately requested BrewPlan next-step proposal is in
`docs/superpowers/plans/2026-10-13-brew-plan-queries-next-step.md`. User agreed SessionReference in
detail only. No BrewPlan source/tests/implementation were started; these documents do not expand
current fixture maintenance or authorize a fourth correction automatically.

## Cleanup and decision boundary

Retain baseline, three Codex pure reproduction directories, implementer evidence and C3 test logs/TRX
for unresolved findings. No owned temporary DB exists; persistent DB and all generations retained.
No cleanup of another step or source deletion performed. No active Codex monitor/test process remains;
Gemini writes/commands were stopped before RESULT. Preserve mailbox at a user-decision blocker.

Recommended next option, if user authorizes another round: Codex first adds failing regression tests
for these four exact behaviors, then same Gemini implements their resolution against the original
maintenance contract. This is an explicit exception to the3-round limit, not a new task-family reset.
Alternative: user authorizes Codex to repair this narrow maintenance implementation directly.
