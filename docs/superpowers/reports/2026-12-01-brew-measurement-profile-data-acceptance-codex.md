# Brew measurement profile data acceptance

Codex independently accepted `PREP-MEASURE-GET-01B` on 2026-12-01 in the primary checkout on `feat/application`, based on `ec525a24db7f994d33d8afb9ae9460bf9c223d5e`. Antigravity confirmed all task writes and commands had stopped before review. [Assignment](../plans/2026-12-01-brew-measurement-profile-data.md) · [Antigravity report](2026-12-01-brew-measurement-profile-data-antigravity.md)

## Diff review

The encoder and the matching four untracked projections cover the exact 56 persisted measurement fields in the reviewed physical order. The projections maintain the row's complete scalar state, including the current revision pointer and all historical, void, raw, correction and selection fields. Each SQL translation test verifies a single explicit SELECT with the PostgreSQL connection still closed.

The composed manifest has 29 sorted entries. It keeps the 24 unaffected predecessor entries, replaces the `domain_operation` digest over the complete 22-row history and adds the four measurement tables. All five counts and digests equal the independent expectations frozen in the plan. The supplied-row overload handles reordered, changed, missing, extra, duplicate and empty rows, and rejects the planned invalid predecessor shapes. Expected data tests use literal counts and digests plus explicit physical column expectations. No source corrections were required.

## Independent verification

.NET SDK 10.0.401, Release / `net10.0`, 16 logical processors. The Antigravity TRX files show the same 50 cases ran in RED and GREEN. RED contained 20 expected assertion failures in the new class, including encoder output, manifest contents and a translated but incomplete SELECT for each of the four tables. GREEN passed all 50 cases.

| Command | Result |
| --- | --- |
| `dotnet tool restore` | Exit 0, 0.345 s |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | Exit 0, 16.728 s |
| `dotnet csharpier format .` | Exit 0, 540 files, 0.949 s wall time |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | Exit 0, 540 files, 21.004 s wall time |
| `dotnet build server/BrewBotApp.slnx -c Release -m` | Exit 0, zero warnings and errors, 3.257 s wall time |
| Selected Infrastructure tests below | Exit 0, 50 passed, zero failures or skips, 7.487 s wall time |
| `git diff --check` and `git diff --cached --check` | Exit 0 |

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewMeasurementFixtureProfileDataTests|FullyQualifiedName~BrewMeasurementFixtureDataTests|FullyQualifiedName~BrewMeasurementFixtureBatchTests|FullyQualifiedName~BrewSessionDetailFixtureProfileDataTests' --results-directory .artifacts/prep-measure-get-01b --logger 'trx;LogFileName=profile-data-codex-green.trx' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Codex's run executed the same 50 test cases, including 20 new profile-data cases and 30 fixture and predecessor cases. This step added disconnected projections without an active profile caller, so zero integration scenarios were selected. Live verification of the measurement projections awaits the separately authorized fixture rollout. [Integration policy](../../decisions/2026-10-11-targeted-integration-tests.md)

## Cleanup

After checking the three task-owned TRX files, Codex removed them and their empty directory. The plan, durable reports and unrelated local files remain. No cleanup failures remain and all task commands have stopped.
