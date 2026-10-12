# TEST-GET-01 — Codex acceptance

Accepted on 2026-10-12 after stopped C3 source review. The original and C1 reports remain
historical; their unsupported completion claims are superseded by the actual C2/C3 corrections
and this acceptance. No main merge or push. Current implementation executor is again
Antigravity/file by the user's explicit resumption; Luna C3 stopped before that switch.

## Result and independent review

Persistent immutable GET fixtures are provisioned explicitly, with dedicated non-owner reader
roles. Normal GET verification loads reader-only settings, validates independent identity,
schema/source/content and effective privileges with SELECT, and never provisions or cleans a
database. Empty selection opens no database. Selected stale/missing configuration fails.
Mutation suites require an explicit UserRequested/SchemaChanged reason; none were run here.

Reviewed the actual registry, lifecycle, cleanup decision and SQL boundary, settings parser and
publisher, preflight, source/content manifests, seed composition, tests, scenario catalog,
PowerShell runners and project wiring. Ready journals/central records reconcile conservatively;
Ready cannot become Failed/CleanedUp; ambiguous/unmarked resources are retained and cleanup
outcomes are independent. Effective ACL checks include column privileges, routines, membership,
ownership and PostgreSQL18 MAINTAIN. Settings publication is confined to an ignored dedicated
file and rejects reparse targets. No production contract or schema changed.

Codex made one trivial final correction inside C3 acceptance: SaveEntry must not clear an
already-observed OID when transitioning to Failed. Two new regression cases failed before the
fix (actual TRX total2/failed2), then passed after two guard conditions were added. README now
correctly distinguishes first setup with Refresh from reuse without Refresh. Historical
executor reports were not rewritten to claim these later fixes.

## Verification actually observed

- Codex ran the prescribed tool restore/style format/CSharpier/style checker after the last
  source edit: 327 files formatted/checked. Final `dotnet build server/BrewBotApp.slnx -c Release
  -m`: exit0, warnings0/errors0, 2.65s. No further C# edit followed.
- Codex ran `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj
  -c Release --framework net10.0 --no-build --no-restore --filter
  'FullyQualifiedName~ReadDatabaseManifestTests|FullyQualifiedName~ReadDatabaseRegistryTests|FullyQualifiedName~ReadLifecycleLockTests|FullyQualifiedName~ReadRegistryPathTests|FullyQualifiedName~ReadTestDatabaseSettingsTests'
  --logger 'trx;LogFileName=root-pure.trx' --results-directory .artifacts/get-verification/root-final/pure
  -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`: exit0, 49 passed, zero failed/skipped;
  reported test duration645ms, command elapsed6.951s. Host/GET worker logical CPUs16.
- Independently parsed actual final GET TRX and summaries: canonical8/8 (C3 run
  a8ec0a143f9c4bd2a91724dc6b989f53, tests9.120s/total11.449s), remaining four families18/18
  (C2 run c9645ebc9e4f43db93552ad4235245d0, tests9.439s/total11.361s). Union is exactly25
  unique passed methods, all25 catalog methods covered; alias-flow method has two traits.
  CPU16, missing coverage empty, no skipped tests. No unnecessary GET repeat after the
  final registry-only guard edit. C3 pure/GET ran concurrently after its build.
- Inspected the actual selection guard log:17/17, including nested PowerShell5.1 multi-ID
  invocation and missing discovery. No repeated guard benchmark by Codex.
- Actual successful explicit setup log: migration6628ms, seed1364ms, ACL48ms, full reader
  preflight467ms. No comparable speedup claim is justified by these measurements.
- Codex independently queried PostgreSQL catalogs through psql with read-only session options,
  bounded timeouts and restored process environment. All four Ready DB/role OIDs, server
  identity and full markers match; all14 cleaned generations have both resources absent.
  This maintenance metadata audit is separate from the reader-only GET test path. The first
  audit script selected zero entries due PowerShell array handling and was inconclusive; the
  corrected script asserted exactly4 entries before validating each.
- `git diff --check`: exit0. Real PostgreSQL proof comes from Npgsql GET runs and catalogs,
  not an in-memory fallback. No old application data was modified or imported.

## Persistent resources

| Generation | Database OID | Reader role OID |
| --- | --- | --- |
| c1ae1a146c03bd01f55b1f890d7ba98c | 22951805 | 22951804 |
| a4415b83e7a1d660b9ea8eef93f7538c | 22955356 | 22955355 |
| c8ac509479c91747c42eb4ca9a1f2706 | 22969551 | 22969550 |
| e0d9c288aa6fb662dd1a37695fc84d2f | 22987290 | 22987289 |

All remain retained. Active settings point to the last generation. Keep ignored
`.env.get-tests.local` and `.artifacts/persistent-get-databases/` as operational state.
Exact Unified exports/mapping under `.artifacts/unified-transfer/2026-10-11-readonly-01/`
remain explicitly retained; actual dictionary import is still a separate queued task.

## Evidence integrity, limitations and cleanup

Windows denied creation of an actual directory symlink; the final-path reparse-attribute
guard was exercised through a pure boundary, not claimed as a live symlink test. Four C2
failed-refresh raw logs were overwritten by the implementer and cannot be recovered.
Their summary is explicitly secondary evidence; missing timings/stack traces are not counted
as verified. The final successful setup, final test TRX and catalog facts were inspected.
These historical evidence limitations are disclosed rather than hidden behind passing counts.

Before cleanup Codex recorded these actual evidence SHA256 values:

| Evidence | SHA256 |
| --- | --- |
| Root pure49 TRX | 2c3f21dcb4e2093e6d7dfe3d045677ae50df8b5dad2bb0553fd0fd19ff362058 |
| Root red2 TRX | a1b677f6f6f1f9409dbddfeb94133e4d45c22b6cad8f8ebfef54085bcc1f78e4 |
| Root final build log | 0a1197608c648df08a67c48d96e03182b8d7ed60ee750b46d5e6f0f24202d360 |
| Canonical final8 TRX | 2bb247298b089def827f8994328d9be85c8c85f8a1a83f0f8cb1bcca56fc0570 |
| Remaining18 TRX | 0c5c9c2bd1f5c1f9ca500a044af9c9becf910a96974426e766bb88b3a450e927 |

Acceptance cleanup is recorded below after execution. Preserve unrelated AGENTS user edits,
the infrastructure review and all durable reports. No database/role deletion is part of root
acceptance cleanup. This accepts the targeted local harness, not deployment/cloud readiness.

Cleanup result: the automatic command review rejected the planned native PowerShell removal
of the verified step-owned `.artifacts/get-verification/` and
`.artifacts/persistent-get-acceptance/` directories with `blocked by policy`, before execution.
No alternate deletion was attempted. These temporary artifacts remain, together with the
deliberately retained operational registry, settings and exact Unified exports. This cleanup
failure does not imply database deletion or a failed GET gate; it remains a disclosed local
housekeeping item. Other artifact directories were not deleted because ownership was not
established for this acceptance step.
