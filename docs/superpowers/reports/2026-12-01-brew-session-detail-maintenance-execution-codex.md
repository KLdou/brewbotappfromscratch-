# BrewSession detail persistent GET fixture transition

On 2026-12-01 Europe/Minsk, Codex ran the user-authorized transition on the existing owned persistent GET database, using reviewed commit `6918b9dd4f8b9ac8145391a3b599aeb81f660e20` on `feat/application`. The completed Antigravity exchange remained `DONE` at sequence 162. [Accepted maintenance](2026-12-01-brew-session-detail-maintenance-acceptance-codex.md) · [Runbook](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewSessionDetailMaintenance.md)

## Transition

The baseline was `brew-plan-resources-v1` with fixture SHA-256 `a3911c7e96d325e781cc95c1e277951673c25c45ebd4b1cc238497bc0d7f5367`. Checks verified the pinned checkout, absent STOP and recovery markers, regular input files, the Ready journal matching the unique registry entry, and a new evidence path. A first read-only PowerShell precheck treated the parsed registry array as one item. The corrected check found all 20 entries and the matching journal before any maintenance connection or metadata write.

```powershell
dotnet exec server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll `
  update-brew-session-detail-get-fixtures --settings-file .env.get-tests.local --env-file .env `
  --evidence-directory .artifacts/brew-plan-fixtures-01/20261201-codex-brew-session-detail-maintenance
```

The command exited 0 after **12.005 s** and reported `recovered=False`. The accepted locked transaction checked exactly one affected row for each of 24 commands, immediate constraints, and the exact 25-table candidate manifest. It applied table-level SELECT for the existing reader on `brew.brew_ingredient_usage`, `brew.brew_session_step` and `brew.brew_usage_revision`, and verified those ACLs before commit and after restoring LOGIN. The two in-command reader preflights completed 14 SELECT-only steps in 6847 ms and 635 ms.

The active profile is `brew-session-detail-v1`, fixture SHA-256 `60d0ce8119aa3a02241e1a0522ab97671d063191c421dd72cbe7aee451c42b6c`. The schema SHA-256 remains `599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b`. Database `bbget_3569b40545ab702eed6149f26a7fb217` and reader `bbgetr_3569b40545ab702eed6149f26a7fb217` were preserved with database OID `22994392` and reader OID `22994391`.

## Independent verification

Codex matched all three before images against their pre-execution hashes and all three published files against the exact after images. An independent byte comparison verified that only the reader settings profile value changed. Only the target journal and registry fixture hash changed semantically. All 20 registry entries retained membership and order. No recovery marker remained.

The read-only checks used the published settings through both process-local GET configuration selectors. They ran in the Release build already verified for the reviewed commit, with no connection, generation, or profile override. The host and test worker had 16 logical processors.

```powershell
dotnet test server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj `
  -c Release -f net10.0 --no-build --no-restore `
  --filter 'GetScenario=sessions.list|GetScenario=plans.detail|GetScenario=fixture.profile' `
  --logger 'trx;LogFileName=post-maintenance-get.trx' `
  --results-directory .artifacts/brew-session-detail-maintenance-live-codex `
  -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Exit 0 after **12.566 s**. All 19 cases passed, covering every catalogued method in the three selected scenarios. The passing cases were 6 for `sessions.list`, 10 for `plans.detail`, and 3 profile rejection controls for `fixture.profile`. The independent positive reader preflights took 6220 ms and 6221 ms. All published metadata hashes were unchanged by verification. Live fault injection and mutating or round-trip integration suites were outside this operation.

## Cleanup

Codex removed nine verified operation-owned evidence files and their two empty directories after confirming completion, including both temporary settings images. The ignored operation checkpoint preserves the six image hashes, safe execution metadata and GET counts. The persistent database, reader, published settings, journal and registry remain in use. All commands completed. There were no cleanup failures.

The verified profile is ready for the `GetSessionAsync` slice of `APP-BREW-GET-01`. [Query roadmap](../plans/2026-10-13-next-query-scenarios.md#4-фактические-варки)
