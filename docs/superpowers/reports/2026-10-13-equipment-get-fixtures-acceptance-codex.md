# Equipment GET fixture maintenance — independent acceptance

Date: 2026-10-13. Task family PREP-EQUIP-GET-01; final correction C5.
Session `9fd4459d-5622-4461-9329-55bf1dd8b06f`, Antigravity/file, primary checkout,
`feat/application`, baseline `d16e43c6792904f5b50bd53e56f3601ad4949be4`.

Accepted: bounded existing-generation maintenance and recovery tooling, synthetic equipment fixtures,
and SELECT-only verification. APP-EQUIP-GET-01 list/detail functionality is a separate next assignment.
The user explicitly authorized updating the current database, C4 and C5; no C6 was assigned.

## Source and requirement review

Reviewed original maintenance objective, current-generation decision, frozen Codex tests, actual updater
caller, metadata store, recovery guards and fixture/manifests. C5 stopped all commands/writes before
RESULT98. Its relative report path resolved to the assigned report; Codex archived the raw exchange,
normalized the path and copied summary to message before REVIEWING99. Session/executor unchanged.

C5 adds a zero-write validated recovery boundary before ALTER, uses actual reader identity/privileges,
derives baseline from archived old metadata, removes premature MetadataPrepared publication and the
markerless compatibility path, and refuses evidence-directory/bootstrap drift before mutation.
Recovery preserves immutable identity fields and validates exact old/new archived bytes.

Codex then added 16 focused tests: 15 actual behavioral failures and one positive control. Small direct
review fixes cross-check marker identity/pinned transition/original LOGIN against the saved baseline,
retain/revalidate the complete rollback context before marker deletion, and create/flush archive files
without overwriting an existing file. Original assertions were retained. The Bootstrap test amendment
was made by Codex after stopped handoff; it is recorded separately from the original C5 hash lock in
ignored `.agent-exchange/c5-codex-test-amendment.json`. It is not implementer drift.
The other frozen tests and fixture sources were preserved. A separate read-only reviewer found no
remaining deterministic blocker in this flow. Green tests were checked against the actual caller.

Context7: resolved Npgsql to `/websites/npgsql_doc`, then queried transactions/basic usage for pinned
Npgsql 10.0.3. Documentation states commands on the active connection participate in its transaction;
the corpus is not patch-specific. Actual provider behavior was exercised by authorized maintenance.

## Verification

Logical processors: 16. All commands exit 0 unless the deliberate RED is stated.
After the last source edit, Codex ran:

```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1
dotnet build server/BrewBotApp.slnx -c Release --no-restore -m
```

Host elapsed seconds respectively: 1.012, 16.324, 1.305, 19.449, 7.296.
Final build: zero errors and warnings, bare `-m`.

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~EquipmentReadFixtureTests|FullyQualifiedName~EquipmentFixtureUpdateGuardTests|FullyQualifiedName~ReadDatabaseManifestTests|FullyQualifiedName~RecipeReadFixtureTests|FullyQualifiedName~UnifiedReadFixtureTests|FullyQualifiedName~EquipmentFixtureMetadataStoreTests|FullyQualifiedName~EquipmentFixtureRecoveryTests|FullyQualifiedName~EquipmentFixtureRecoveryEvidenceTests|FullyQualifiedName~EquipmentFixtureRecoverySafetyTests|FullyQualifiedName~EquipmentFixtureRecoveryBootstrapTests' --logger 'trx;LogFileName=final-selected.trx' --results-directory <acceptance-evidence> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

228 passed, zero failed/skipped; host elapsed 5.033 seconds. Only affected pure test families selected.
No broad integration, mutating/round-trip suite or fault injection against the persistent database.
Crash/rollback cases are covered by pure evidence/guard tests; no claim of live crash testing.

Before mutation, a binary-reference probe opened the actual reader connection and invoked the actual
reader sampler/rollback guard: 13 readable original tables, restricted role, independent ownership and
schema identity valid. Probe build+execution: 3.814 seconds. It used no administrator connection.

Codex then executed the already authorized maintenance once (host elapsed 1.890 seconds):

```powershell
dotnet exec server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll update-equipment-get-fixtures --env-file .env --settings-file .env.get-tests.local --previous-manifest server/tests/BrewBotApp.TestSupport/Fixtures/Reads/equipment-fixtures.predecessor.manifest.json --evidence-directory <unique-absolute-maintenance-path>
```

Success: 12 equipment, 6 power rows, 3 measurement devices. No retry/recovery needed. No schema changes,
migration, create/drop, other-generation cleanup or credential changes. A second independent reader-only
probe ran the 14-step SELECT preflight (783 ms), read all 16 table content hashes and explicit equipment
counts, compared every original 13 table manifest with the predecessor, and verified unchanged env bytes.
Probe build+execution: 3.886 seconds. All checks passed, without admin/fallback.

Database `bbget_3569b40545ab702eed6149f26a7fb217`; database OID 22994392, reader OID 22994391.
Schema SHA256 `599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b` unchanged.
Fixture SHA256 changed only from `96612d3f949a0a14cc707e4ae3d6b1cb898c38e45008c4c06cc361359c8221c9`
to `13f7248254f9df5d72ed3da0b165aec02c025051985a25760a2c05f5209890b8`.
Compared all 20 registry entries: other 19 unchanged; target only fixtureSha256 changed, preserving
CreatedAt, Ready, OIDs, nonce, server, role and generation. Live recovery marker absent. Archived evidence
marker remains deliberately as audit evidence. Reader env SHA256 unchanged:
`962f577c84040e7ce5ae65c89f42cbe066bcc6b75e3619b60f682f90322de171`.

## Cleanup and retained resources

Automatic approval review rejected removal of the four verified step-owned reader-proof/after-proof
bin/obj directories with `blocked by policy`, including an explicit LiteralPath attempt. Cleanup is
therefore incomplete: these ignored local outputs remain; no deletion workaround was used.
Durable reports and selected RED/GREEN
logs/TRX are retained in ignored step evidence for audit of the additional user-authorized corrections.
The maintenance archive is deliberately retained at
`.artifacts/equipment-fixtures-01/maintenance-0ca4b878c17b433aa56cdf491550bd7c`: old/new metadata,
exact predecessor bytes and archived marker are the recovery/audit chain for the preserved database.
Persistent registry and all Ready databases are retained. No database deletion or global pool clearing.
Future query drafts remain outside build inputs for the next assignment. Unrelated user AGENTS.md
deletions and untracked infrastructure review remain untouched and excluded from this commit.
The four retained temporary directories are the cleanup failure for this step; no active task commands remain.
