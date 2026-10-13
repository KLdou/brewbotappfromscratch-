# APP-REC-01 final independent acceptance

Date: 2026-10-13 (Europe/Minsk). Codex, feat/application in the primary checkout.
Antigravity/file session 6f0bc850-d30c-4488-947d-eec7f009758e; stopped C2 independently reviewed.
Baseline 49a7ca7b0d1588608ed648481447395984b954ea. Accepted for a focused feature-branch commit;
this is not the user's final feature acceptance and does not authorize main merge or push.

## Delivered behavior

- IRecipeQueries.ListRecipesAsync: owner Saved recipes, current accepted version summary, literal
  case-insensitive name substring, archive option, stable paging/count/HasMore and stored targets/style.
- GetVersionAsync: owner recipe root metadata and current pointer, selected/current accepted version,
  source, concrete ingredients and hierarchical steps. Unknowns stay null; canonical identity/current
  name and declared kind/original snapshot remain distinguishable. Read-only, no calculations or
  BrewPlan/BrewSession mutations. Future tool cards updated; no runtime adapters or version-history list.
- Synthetic recipe fixtures cover accepted older/current/newer candidate, archive/proposed/corrupt
  roots, ownership, tied ordering, literal special characters, all ingredient properties/units and
  meaningful six-place decimals. All eight non-recipe table hashes remain unchanged; Unified dictionary
  and provenance remain intact. No schema/migration change or old application data import.

Source review, minor Codex assertion fixes, exact formatting/build/pure commands and earlier evidence
limitations are in 2026-10-13-recipe-read-queries-source-verification-codex.md. Its pending PostgreSQL
status is superseded by the evidence below. No source changed after that final build/test cycle;
subsequent changes are documentation and ignored administrative maintenance evidence only.

## Actual gates

Logical processors16; final build Release with bare -m, zero warnings/errors (7.418 whole-command
seconds). Mandatory tool restore, dotnet style format, CSharpier and command style guard passed.
Selected Application23/23 and Infrastructure32/32 passed, independent projects launched concurrently,
Release/net10.0/--no-build/--no-restore, RunConfiguration.MaxCpuCount=0 and xUnit.MaxParallelThreads=0.
Selection guard18/18 passed with zero DB connections. Discovery/catalog exact parity46 methods.

After the user explicitly approved a new generation, Codex executed:

```powershell
powershell -NoProfile -File artifacts/reusable/prepare-get-database.ps1 -EnvFile .env -Refresh -NoBuild
powershell -NoProfile -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'inventory.summary,inventory.detailed,inventory.packages,inventory.reservations,canonical.search,recipes.list,recipes.detail' -NoBuild
```

Provision exit0, whole-command23.265s: migration8.206s, seed2.371s, ACL0.153s, reader preflight0.676s.
Created database bbget_3569b40545ab702eed6149f26a7fb217, OID22994392, reader role
bbgetr_3569b40545ab702eed6149f26a7fb217, OID22994391. Settings published to ignored
.env.get-tests.local. The full 14-step SELECT-only identity/schema/fixture/permission preflight passed.

GET verification exit0: **46 executed, 46 passed, zero failed/skipped**, including all20 recipe cases.
TRX counters were independently parsed. Selected all seven scenarios because the shared fixture
manifest/source fingerprint and preflight table ACL requirements changed. No mutating/round-trip
integration suite was selected or executed. GET tests used the dedicated read-only role, never admin.
Whole-command15.953s; runner discovery1.843s, test host/test11.841s, runner total13.821s.
Worker processor count16; VSTest/xUnit concurrency0 settings retained with collection locks.

## Explicit previous-generation retirement

The user separately changed the instruction from deleting the previous base themselves to asking
Codex to delete it after all tests. This explicitly overrides Ready retention for this exact previous
generation only. It does not authorize deleting any other Ready generation or old application data.

After all46 GET tests passed, an ignored one-off maintenance helper:
- acquired the existing ReadLifecycleLock and matched current local settings to the new Ready generation;
- verified the administrative maintenance server's system identifier against both registry identities;
- verified live OID and exact ownership comment for old/new databases and reader roles;
- reused the existing TryCleanupGenerationAsync OID/marker/server-checked database and role cleanup;
- used a nonpooled administrative connection to postgres only, with no global pool clearing;
- confirmed old database/role absent and every other database's name/OID unchanged.

Deleted database bbget_3c5c2f050b5d6628d2ea6758527f1ffa (OID22990839) and its dedicated reader
bbgetr_3c5c2f050b5d6628d2ea6758527f1ffa (OID22990838). Both outcomes: dropped after identity verification.
All five other databases were preserved, including the new generation. Exit0, whole-command7.670s.

Historical Ready registry entries remain immutable. A separate operational receipt records the user's
explicit retirement at .artifacts/persistent-get-databases/retirements/3c5c2f050b5d6628d2ea6758527f1ffa.json.
The current Ready generation and reader settings point to the new base; normal provisioning cleanup
continues to retain Ready generations. No reusable cleanup policy/code was changed by this one-off action.
Npgsql Pooling behavior was checked with Context7 /websites/npgsql_doc and the pinned10.0.3 assemblies.

## Evidence and cleanup

Inspected before cleanup: initial/C1/C2 TRX/logs; Codex source-gate evidence
.artifacts/recipe-read-01/codex-bc9fde053c534731b73fa59da68f7dff/; provision/retirement logs and JSON in
.artifacts/recipe-read-01/pg-cae9e72a7ea94cfe94c708ce84e5342d/; GET run
.artifacts/get-verification/6c3f006675914361ac182356ff535dd2/ summary, logs and TRX.
These were temporary acceptance evidence; actual commands/results/limitations are now in durable reports.
Clean only this task family's verified directories/files, including the ignored maintenance helper and
its build outputs, before the next handoff. Preserve the new database/settings, all unrelated artifacts,
ownership registry/journals and operational retirement receipt. Cleanup outcome is recorded below.

AGENTS.md remains SHA25605BF10D1A77F0BCBA4F033681C004AA7CE655A90211F78DB678BDD861988FFEA.
Unrelated untracked infrastructure review remains
BA76E69448EFCC267A4586C22B638C2E03B09EDC65BB7B4CB84D6538CAE886A9.
Neither is staged. The next query-reuse audit is also excluded from this recipe commit's scope.

Cleanup completed successfully: removed verified task-owned .artifacts/recipe-read-01 and exactly
the three listed initial/final GET run directories. No reparse/symlink traversal was permitted;
all resolved targets were checked under this workspace's .artifacts before recursive deletion.
No cleanup failures. Operational retirement receipt and immutable ownership history retained for
future maintenance; new generation/settings and all unrelated resources preserved. All task
commands/writes have ended before final mailbox acceptance publication.
