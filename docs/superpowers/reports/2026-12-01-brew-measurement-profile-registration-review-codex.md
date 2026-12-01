# Brew measurement fixture profile registration review

Codex reviewed the stopped `PREP-MEASURE-GET-01C` result on `feat/application` against baseline `4ceb1ebc240353cef07c86d4e957bf376366b692`. The result requires one correction before acceptance. [Assignment](../plans/2026-12-01-brew-measurement-profile-registration.md) · [Antigravity report](2026-12-01-brew-measurement-profile-registration-antigravity.md)

## Findings

1. **P1. The generator checks the filename before Windows resolves the output path.** The baseline custom-output branch compares the raw basename with the protected list, then hands the path to `File.WriteAllText`. A trailing period or space leaves the raw basename different while resolving to the protected file. This applies to both the newly registered measurement manifest and the exact session-detail archive. Read-only checks confirmed that all four alternate paths resolve to the corresponding existing file on this checkout. An automated tool review blocked a proposed generator test using isolated markers, so the review evidence is the observed path resolution and the inspected write call. Use the effective output path for the protected-name check and for the write. Retain ordinal exact-name selection for nonbaseline profiles and the custom baseline output option for ordinary filenames. [Generator](../../../server/tests/BrewBotApp.TestSupport/Program.cs#L118)
2. **P2. The source-drift tests leave the fail-closed loader untested.** The mirror tests regenerate a manifest after changing source and verify the resulting fingerprint. They never call `LoadExpectedManifest` against the old output asset after the source change. The measurement profile test exercises the loader with a fresh asset, so removing the stale comparison would leave the new cases green. Add a disconnected test that loads the fresh asset, then proves that the unchanged asset is refused after a measurement fingerprint changes. Preserve the existing generation and hash checks. [Drift cases](../../../server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadFixtureSourceDriftTests.cs#L71) · [Loader](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewMeasurementReadFixtureProfile.cs#L12)

## Independent verification

All 16 executor paths match the assignment. The new archive matches the exact session-detail Git before-image. The three existing current manifests differ only in the `fixtureSourceSha256` token. The candidate contains 29 distinct tables and reproduces the reviewed data SHA-256 `ea1ea896af7f25f9d47515c43242a37ed977830c007d7d662713ed9ab89ee53a`. The registry, SELECT-only projections on the caller-owned connection, and manifest composition match the plan. The checked-in data asset and its CLI reproduction match byte-for-byte.

The executor TRX files confirm the report's two RED stages, including assertion failures for absent profile registration, source fingerprint and protected filenames. They also confirm 365 Infrastructure and 104 PostgreSQL GET passes in GREEN. Several RED failures in old profiles came from the shared registry source change before refreshing the predecessor fingerprints. Those failures are collateral to the new assertions.

Codex used SDK 10.0.401, Release / `net10.0` and 16 logical processors. Both selected suites ran concurrently with `--no-build --no-restore` and `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

| Independent gate | Result |
| --- | --- |
| `dotnet tool restore` | Exit 0, 0.452 s |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | Exit 0, 18.898 s |
| `dotnet csharpier format .` | Exit 0, 542 files, 0.923 s |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | Exit 0, 23.434 s |
| `dotnet build server/BrewBotApp.slnx -c Release -m` | Exit 0, zero warnings and errors, 3.189 s |
| Infrastructure selection from the assignment | 365 passed, zero failures or skips, TRX 35.104 s |
| All 15 persistent-read PostgreSQL GET scenarios from the assignment | Exit 0, 104 passed, zero failures, skips or missing coverage, runner 19.750 s |
| `git diff --check` | Exit 0 |

The GET check confirmed refusal of the measurement profile on the current `brew-session-detail-v1` store. The reader configuration SHA-256 matched before and after. Positive PostgreSQL verification of the 29-table dataset still depends on the separate fixture rollout. Mutating and round-trip suites were outside this review.

## Correction assignment `PREP-MEASURE-GET-01C-C1`

Antigravity uses the current primary checkout and existing result as its starting point. Retain the original task scope and add the regression tests before changing the generator. The following paths are the complete correction write scope.

- `server/tests/BrewBotApp.TestSupport/Program.cs` (`generate-manifest` branch only, including path normalization for the protection check)
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadFixtureSourceDriftTests.cs` (isolated target protection and stale loader regressions)
- `docs/superpowers/reports/2026-12-01-brew-measurement-profile-registration-c1-antigravity.md`

Exercise canonical and Windows-normalized target names for both new protected assets using temporary marker files. Assert generator refusal and byte preservation. Preserve a valid explicit custom baseline output and candidate generation to the exact candidate filename. For stale load testing reuse the copied output and source in `SourceMirror`. A filtered test host in that mirror can call the existing measurement profile loader without a database. Establish that the fresh snapshot loads, then change an encoder or query source in the mirror and assert that the unchanged bundled asset is refused by the loader. An unsupported profile or missing file does not prove the stale comparison.

Record behavior-based RED for the Windows target fix. Verify fresh and stale loader behavior and demonstrate test sensitivity to bypassing the stale comparison in an isolated test context. The production measurement profile and all current and archived asset bytes are fixed inputs for this correction. Rerun the original final style, Release build and selected Infrastructure checks. The changed generator branch and disconnected tests do not alter a live database read path, so the applicable PostgreSQL evidence is the passing 104-case run above against unchanged reader and profile code. Run any newly affected GET checks if the actual scope changes and report the reason. [Integration policy](../../decisions/2026-10-11-targeted-integration-tests.md)

Keep only evidence needed for acceptance. In manual mode return the task ID, result, absolute report path and confirmation that all task commands and writes stopped. Codex removed two owned control snapshots and retained the relevant RED and GREEN TRX files under ignored `.artifacts/` for the unresolved correction. Cleanup succeeded and all review commands stopped. The reviewed implementation is uncommitted.
