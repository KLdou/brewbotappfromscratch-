# PREP-PLAN-GET-01F — approved in-place fixture maintenance

Date: 2026-10-15. Continuous session: `31577e17-e018-4467-8223-3612192a31a8`.
Operator: Codex; this executes accepted tooling and does not assign new implementation or change the selected Luna High executor. Reviewed tooling commit: `ffcb15ae2089c5d0b467c9276d07d9930b0cc939`.

The user explicitly authorized the concrete maintenance operation by replying “приступай к следующему шагу” to the request naming 43 inserted rows, 5 updates, 2 SELECT grants and temporary reader LOGIN downtime. This applies to the existing database, not replacement provisioning or deletion. The native implementation exchange was reconciled DONE before execution; a separate ignored operation record preserves that history.

## Result

The command completed successfully, exit 0, in **19.260 seconds** wall time, with no recovery invocation. Database `bbget_3569b40545ab702eed6149f26a7fb217`, generation `3569b40545ab702eed6149f26a7fb217`, reader `bbgetr_3569b40545ab702eed6149f26a7fb217` are preserved. Database OID **22994392**, reader OID **22994391**, server identity and ownership nonce agree with the preimages and live reader preflight. The schema hash remains `599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b`.

Fixture profile is now **`brew-plan-v1`**, fixture hash `885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189` (previously `13f7248254f9df5d72ed3da0b165aec02c025051985a25760a2c05f5209890b8`). The explicit transaction inserted the accepted 43 rows, applied 5 guarded plan freeze timestamp/revision-reference updates, checked all 48 individual affected-row counts and immediate constraints, and verified the full candidate before committing. The only new grants are SELECT on `brew.brew_plan_step` and `brew.brew_session`. Reader LOGIN was independently restored and exercised successfully afterward. No migration, schema change, create/drop, baseline deletion, new role, connection termination or global pool clearing occurred.

The successful full 18-table reader preflight verifies the accepted exact counts and scalar hashes, including 10 plans, 12 revisions, 16 plan ingredients, 10 plan steps and 5 sessions. Unknown values, old/current revision snapshots, ownership and unrelated fixture tables remain as fixed in the accepted manifest. This is real Npgsql/PostgreSQL evidence, not an in-memory fallback or a seed-source count claim.

## Execution and independent verification

Before execution, Codex verified reviewed HEAD, stopped/DONE exchange, all 43 protected/frozen file hashes, required file existence, absence of STOP and a fresh evidence directory. Credentials were read only by the reviewed command from ignored explicit files and never printed.

```powershell
dotnet exec server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll update-brew-plan-get-fixtures --settings-file .env.get-tests.local --env-file .env --evidence-directory .artifacts/brew-plan-fixtures-01/20261015-codex-accepted-maintenance
```

The maintenance command reported successful 14-step SELECT-only reader preflights in **2141 ms** before mutation and **428 ms** after LOGIN restoration. Its exit 0 requires full locked baseline/candidate checks, per-command row counts, reader privilege/schema/provenance proof and publication completion. No manual SQL repair was needed.

Codex then independently verified byte hashes of all three published journal/registry/settings files against their exact after images, absence of the recovery marker and that the target journal changed only its fixture hash. All 20 registry entries retain their order; all unrelated entries were preserved, and only the target fixture hash changed. All other 42 protected/frozen hashes stayed unchanged. The settings hash changed intentionally as part of the authorized publication; the accepted implementation record retains its historical baseline hash.

The first ad hoc PowerShell registry audit falsely reported changed order because `@(pipeline | ConvertFrom-Json)` wrapped the root JSON array in another array on Windows PowerShell. A type/count probe reproduced the wrapper (one outer item containing 20 entries), while direct root deserialization showed identical generation order. The audit was corrected to deserialize the root directly and rerun with all property/order assertions intact. This was an audit-script defect; no application/tooling source or database repair was required.

Only two targeted GET controls were selected: positive full candidate-profile preflight with an existing exact equipment-list result, and refusal when explicitly selecting the old profile. This verifies the fixture/profile transition without rerunning unrelated client query suites. Both use only the persistent reader role. Process reader overrides were checked absent; both file-selector variables pointed to the published root `.env.get-tests.local`.

```powershell
dotnet test server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj -c Release --framework net10.0 --no-build --no-restore --filter 'FullyQualifiedName~ReadFixtureProfileReadTests|FullyQualifiedName~EquipmentListReadTests.Owner_list_has_exact_visibility_and_stable_order' --logger 'trx;LogFileName=post-maintenance-get.trx' --results-directory .artifacts/brew-plan-maintenance-run-20261015 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Exit 0: **2 passed, 0 failed, 0 skipped**; 13.001 seconds wall time, 11.786 seconds TRX interval. Positive independent 14-step SELECT-only preflight: **6555 ms**. Host and actual test worker each exposed **16 logical processors**; VSTest/xUnit concurrency settings both `0`, collection locks preserved. No source changed, so the existing final Release build from code acceptance was reused with `--no-build`. No formatting/build repetition or broad mutating/round-trip suite was needed or authorized.

Normal execution is now proven against the actual existing PostgreSQL store. Recovery was not fault-injected into the live persistent database; its failure cases remain covered by the preceding pure tests and two independent source reviews. Client BrewPlan List/Detail queries are still the next bounded implementation task; fixture preparation does not claim those scenarios exist. Their ignored preparation drafts are not yet verified RED.

## Resources, cleanup and completion

The persistent database, reader role, owned registry/journal and ignored published settings are retained for future GET checks. No disposable database/lease was created. All command-owned connections/data sources were disposed on successful completion; the immutable recovery marker was removed only after reader proof and exact metadata publication.

The six raw recovery images under `.artifacts/brew-plan-fixtures-01/20261015-codex-accepted-maintenance/` may contain credentials; they are ignored and were not copied into reports or Git. After recording the checks above, Codex attempted cleanup limited to these six verified step-owned images, the three raw execution/GET evidence files under `.artifacts/brew-plan-maintenance-run-20261015/`, and their empty owned directories. All older cleanup-rejected resources were excluded and untouched.

Automatic approval review rejected that cleanup command **before process creation**, with reason `blocked by policy`. No deletion executed, and no alternate tool/API or shell was used to retry. All nine files and both directories remain ignored: `journal.before.json`, `journal.after.json`, `registry.before.json`, `registry.after.json`, `settings.before.env`, `settings.after.env` in the recovery directory; `maintenance.log`, `get-verification.log`, `post-maintenance-get.trx` in the run directory. Recovery completion and absence of its marker were verified before the attempted cleanup; retention here is solely a cleanup limitation. Do not print or commit the retained raw images.

`git diff --check` passed. User changes to AGENTS.md, the untracked infrastructure review and external knowledge files remain untouched and excluded. This step changes no tracked source, manifests or client contracts. Only this execution report is committed; its hash and final operation status are recorded in the ignored exchange. No merge or push.
