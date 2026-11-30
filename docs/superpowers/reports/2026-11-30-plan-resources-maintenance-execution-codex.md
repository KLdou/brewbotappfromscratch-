# PREP-PLAN-RESOURCES-01G — approved persistent GET fixture update

2026-11-30 Europe/Minsk. Codex executed the in-place update in
`D:\Projects\brewbotappfromscratch` on `feat/application` using reviewed commit
`c75e16252341c0f3858c3c0e25e155be1bef5d97`. The user explicitly authorized this operation when
asked to add 28 fixture rows, grant the reader SELECT on four tables, and temporarily gate
new reader connections. The `01F` file exchange was stopped and `DONE` before execution.
[Accepted wiring](2026-11-30-plan-resources-maintenance-wiring-acceptance-codex.md)

## Database and result

The command exited 0 after **12.402 s** wall time. The database
`bbget_3569b40545ab702eed6149f26a7fb217`, reader role
`bbgetr_3569b40545ab702eed6149f26a7fb217`, database OID `22994392`, and reader OID `22994391`
were preserved. The schema SHA-256 remained
`599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b`.

The active profile is **`brew-plan-resources-v1`**. Its 22-table fixture SHA-256 is
`a3911c7e96d325e781cc95c1e277951673c25c45ebd4b1cc238497bc0d7f5367`; the source `brew-plan-v1`
fixture SHA-256 was `885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189`.
The locked transaction inserted 8 equipment snapshots, 2 water profiles, 8 water groups,
5 plan ingredients and 5 water-addition links. It checked all 28 affected-row results,
immediate constraints and the exact candidate manifest before commit. The four SELECT grants
were limited to `brew.brew_plan_equipment`, `brew.brew_plan_water`,
`brew.brew_plan_water_addition`, and `brew.water_profile`. The reader LOGIN was restored and
exercised through a fresh connection. The operation reported `recovered=False`.

## Execution and independent verification

Prechecks confirmed the accepted branch, stopped exchange, approved generation and identities,
exact source registry and journal state, absence of STOP and recovery markers, regular input
files, and a fresh operation evidence directory. Admin and reader credentials were consumed
only by the reviewed tooling and stayed outside output and Git.

```powershell
dotnet exec server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll `
  update-brew-plan-resources-get-fixtures --settings-file .env.get-tests.local --env-file .env `
  --evidence-directory .artifacts/brew-plan-fixtures-01/20261130-codex-plan-resources-maintenance
```

The command's 14-step SELECT-only reader preflights took 7332 ms before maintenance and 591 ms
after LOGIN restoration. The normal path is now proven on the existing PostgreSQL database.
Recovery failure cases remain covered by disconnected tests and source review. Live fault
injection and unrelated mutating integration suites were outside this operation.

Codex independently compared all three published settings/journal/registry files to their
exact after images, and all three before images to their pre-execution SHA-256 values. All 20
registry entries retain their order and membership. Only the target journal/registry fixture
hash changed. A first regex-based settings comparison gave a false mismatch. The direct audit
located the encoded profile value, constructed the expected replacement from the exact original
bytes, and compared the entire published file successfully. The recovery marker was absent.

The following tests used the published settings through both process-local GET file selectors.
No connection, generation or profile overrides were configured. Selection was limited to the
10 affected exact plan-detail cases and 2 profile controls for the alternate fixture versions.

```powershell
dotnet test server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj `
  -c Release -f net10.0 --no-build --no-restore `
  --filter 'GetScenario=plans.detail|GetScenario=fixture.profile' `
  --logger 'trx;LogFileName=post-maintenance-get.trx' `
  --results-directory .artifacts/plan-resources-maintenance-run-20261130 `
  -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Exit 0 in **13.280 s** wall time, 11.990 s TRX interval. **12 passed, zero failed or skipped.**
The positive PostgreSQL reader preflight completed 14 SELECT-only steps in 6386 ms and proved
the new profile. The plan-detail cases verified the new ordered treatment ingredient IDs.
Both alternate-profile controls passed. Host and test worker exposed 16 logical processors,
with VSTest and xUnit limits set to 0. The accepted Release build was reused unchanged.

## Cleanup and checkpoint

The persistent database, role, journal, registry and published settings are retained. Codex
verified exact step ownership and removed 12 ignored resources and their two empty directories
after recording all evidence and confirming recovery completion. Earlier retained evidence,
shared build output, and unrelated local work were preserved. Cleanup had zero failures.
All commands finished. The ignored operation record retains the before/after metadata hashes
and the report commit. `APP-PLAN-GET-02` can now derive tests from the verified live profile.
