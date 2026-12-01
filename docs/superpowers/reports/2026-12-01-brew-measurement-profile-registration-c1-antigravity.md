# Brew measurement fixture profile registration correction C1 report (`PREP-MEASURE-GET-01C-C1`)

## Assignment

- **Task ID**: `PREP-MEASURE-GET-01C-C1` — Correction round `1` for `PREP-MEASURE-GET-01C` (P1 effective-path protection check and P2 disconnected stale-loader regression)
- **Executor**: Antigravity/Gemini
- **Worktree / Branch**: `D:\Projects\brewbotappfromscratch` on `feat/application`
- **Baseline Commit**: `4ceb1ebc240353cef07c86d4e957bf376366b692`
- **Review / Plan**: [2026-12-01-brew-measurement-profile-registration-review-codex.md](2026-12-01-brew-measurement-profile-registration-review-codex.md) · [2026-12-01-brew-measurement-profile-registration.md](../plans/2026-12-01-brew-measurement-profile-registration.md)

## Implemented Changes

1. **P1 Fix — Effective-Path Protected Filename Check & Write** in [Program.cs](../../../server/tests/BrewBotApp.TestSupport/Program.cs#L116-L174) (`generate-manifest` branch only):
   - Retained exact ordinal filename validation (`targetFileName = Path.GetFileName(targetPath)`) for nonbaseline profiles so `--fixture-profile` continues to require the exact canonical filename.
   - Resolved `effectiveTargetPath` via `Path.GetFullPath(...)` before checking `protectedManifestFileNames`, extracted `effectiveTargetFileName = Path.GetFileName(effectiveTargetPath)`, ran the case-insensitive protected-target check against `effectiveTargetFileName`, and passed `effectiveTargetPath` to `File.WriteAllText(...)` and console output.
   - Preserves custom ordinary baseline output paths (`legacy-custom-manifest.json`), exact candidate manifest generation (`brew-measurement-fixtures.manifest.json`), and refusal of canonical, case-variant, and Windows-normalized (trailing `.` / space) protected targets.

2. **P2 & P1 Behavioral Regression Tests** in [ReadFixtureSourceDriftTests.cs](../../../server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadFixtureSourceDriftTests.cs#L170-L470):
   - Added `Baseline_generator_refuses_canonical_and_windows_normalized_protected_targets` (`10` Theory cases covering canonical, trailing `.`, trailing space, and uppercase + trailing `.` / space aliases for `brew-measurement-fixtures.manifest.json` and `brew-session-detail-fixtures.pre-measurement.manifest.json`), writing temporary marker bytes at the canonical path and asserting generator refusal and exact byte preservation.
   - Added `Candidate_generator_refuses_windows_normalized_target_and_preserves_canonical_file` (`3` Theory cases for `brew-measurement-v1` with trailing `.` / space / uppercase + `.`), asserting refusal and canonical marker byte preservation.
   - Added `Measurement_profile_loader_accepts_fresh_asset_and_refuses_unchanged_asset_after_source_drift` (`2` Theory cases for `Fixtures/Reads/BrewMeasurementFixtureEncoder.cs` and `Postgres/Reads/BrewMeasurementFixtureQueries.cs`), reusing `SourceMirror` and an isolated filtered `dotnet test` host (`BrewMeasurementReadFixtureProfileTests.Current_manifest_preserves_observed_drift_and_requires_explicit_inputs`) without a database: establishes that the fresh snapshot loads (`Passed: 1`, Exit `0`), modifies the mirror source while leaving the mirror's bundled manifest unchanged, and asserts refusal (`Failed: 1`, Exit `!= 0`) with `"The BrewMeasurement fixture snapshot is stale."` and without `"FileNotFoundException"` or `"unsupported"`.
   - Updated `SourceMirror.CopyDirectory` to skip `.artifacts` subdirectories when copying `AppContext.BaseDirectory`, preventing nested test artifact duplication.

## Fixed Inputs & Unchanged Assets

Verified SHA-256 hashes after final formatting, build, and tests match the pre-C1 assets byte-for-byte:

| File | SHA-256 |
| --- | --- |
| `.env.get-tests.local` | `4eabd3fcd12a7a8ace669d2adc6ac730839b54004fedea86e17d4482af7a6e89` |
| `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-measurement-fixtures.manifest.json` | `d090321137eb4fde4d9299388e07040c0cb89c2fdd48dfebd2d63d475f175ad4` |
| `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-session-detail-fixtures.pre-measurement.manifest.json` | `5a003ce9022cc28a4b43a62f651898ae613fc1c264eb90e634597fa4c72b0312` |
| `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-session-detail-fixtures.manifest.json` | `75352eef122b87754c6b77b7015b6a68d28e91645261d997f1cee4c4901c0407` |
| `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-plan-resources-fixtures.manifest.json` | `2a53e0b38c5786796f128526c4a2b87be8718d015f3e811fa57c6a220911da47` |
| `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-plan-fixtures.manifest.json` | `bed60bb029a491fd10b502560bf0a77dc799139143e162d6fe74acff541e8cfa` |
| `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/read-fixtures.manifest.json` | `9761bfb36da88413654cae9825a562d8ca0fbff2f05a370f495b70b714b755c3` |

## Changed Files Within C1 Allowlist

All 3 files match Codex's complete C1 write scope:

1. `server/tests/BrewBotApp.TestSupport/Program.cs` (`generate-manifest` branch only)
2. `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadFixtureSourceDriftTests.cs`
3. `docs/superpowers/reports/2026-12-01-brew-measurement-profile-registration-c1-antigravity.md`

Pre-existing task and user changes from `PREP-MEASURE-GET-01C` and prior workspace state were preserved untouched; nothing was staged, committed, merged, or pushed.

## Verification

- **Environment**: .NET SDK `10.0.401`, `16` logical processors (`[Environment]::ProcessorCount`), `Release` configuration (`net10.0`).
- **Concurrency settings**: `dotnet build -m` (bare `-m`); test runs used `--no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
- **Context7 MCP limitation**: Context7 MCP tools were not available in this session's toolset; `.NET 10` `Path.GetFullPath` / `File.WriteAllText` Windows path normalization behavior was verified directly against the pinned `.NET 10.0.401` runtime and behavioral tests.

### Stage 1: Behavioral RED Evidence (before editing `Program.cs`)

1. `dotnet build server/BrewBotApp.slnx -c Release -m` -> Exit `0` (`0` Warning(s), `0` Error(s), `00:00:10.14`).
2. `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~ReadFixtureSourceDriftTests' --logger 'trx;LogFileName=drift-red.trx' --results-directory .artifacts\prep-measure-get-01c\c1-red -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` -> Exit `1` (Duration `52 s`, TRX `54.321 s`): Total `56`, Executed `56`, Passed `48`, Failed `8`, Skipped `0`.
   - All `8` Windows-normalized protected-target cases (trailing `.`, trailing space, and uppercase + trailing `.` / space for `brew-measurement-fixtures.manifest.json` and `brew-session-detail-fixtures.pre-measurement.manifest.json`) failed `Assert.NotEqual(0, result.ExitCode)` (`Expected: Not 0, Actual: 0`), proving the raw-filename check allowed overwriting the protected canonical markers.
   - Both new `Measurement_profile_loader_accepts_fresh_asset_and_refuses_unchanged_asset_after_source_drift` cases passed against the active stale check.

### Stage 2: Isolated Stale-Bypass Sensitivity Evidence

1. Copied `Directory.Build.props`, `Directory.Packages.props`, `global.json`, `.editorconfig`, `server/BrewBotApp.slnx`, `server/src`, `server/tests/BrewBotApp.TestSupport`, and `server/tests/BrewBotApp.Infrastructure.Tests` into `.artifacts/prep-measure-get-01c/c1-sensitivity` (leaving all repository files untouched) and patched `BrewMeasurementReadFixtureProfile.LoadExpectedManifest()` in that isolated copy to return `LoadCandidateSnapshot()` without comparing against `GenerateCurrentExpectedManifest()`.
2. `dotnet test .artifacts\prep-measure-get-01c\c1-sensitivity\server\tests\BrewBotApp.Infrastructure.Tests\BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 -m --filter 'FullyQualifiedName~Measurement_profile_loader_accepts_fresh_asset_and_refuses_unchanged_asset_after_source_drift' --logger 'trx;LogFileName=sensitivity.trx' --results-directory .artifacts\prep-measure-get-01c\c1-sensitivity\results -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` -> Exit `1` (Duration `13 s`, TRX `17.807 s`): Total `2`, Executed `2`, Passed `0`, Failed `2`, Skipped `0`.
   - Both `measurement-encoder` and `measurement-query` failed on `Assert.NotEqual(0, stale.ExitCode)` (`Expected: Not 0, Actual: 0`), proving test sensitivity to bypassing the stale comparison.

### Stage 3: Final Style, Release Build, and GREEN Verification (after final source edit)

| Gate | Command | Exit Code | Result & Timing |
| --- | --- | --- | --- |
| Tool restore | `dotnet tool restore` | `0` | Restored `dotnet-ef` `10.0.12`, `csharpier` `1.3.0` (`0.407 s`) |
| Analyzer style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | `0` | Clean (`19.591 s`) |
| Formatter | `dotnet csharpier format .` | `0` | `627` files formatted cleanly (`549 ms` tool, `0.97 s` wrapper) |
| Style check | `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | `0` | Checked `627` files (`2210 ms` / `23.562 s`; re-verified after cleanup: `2305 ms`) |
| Final Release build | `dotnet build server/BrewBotApp.slnx -c Release -m` | `0` | `0` Warning(s), `0` Error(s); MSBuild `00:00:04.53` (`4.938 s` wrapper) |
| Infrastructure tests (concurrent) | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewMeasurement\|FullyQualifiedName~BrewSessionDetail\|FullyQualifiedName~BrewPlanResourcesFixtureProfileTests\|FullyQualifiedName~ReadFixtureProfile\|FullyQualifiedName~ReadFixtureSourceDriftTests' --logger 'trx;LogFileName=infra-c1-green.trx' --results-directory .artifacts\prep-measure-get-01c\c1-green -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `0` | Discovered `--list-tests`: `380`; Total `380`, Executed `380`, Passed `380`, Failed `0`, Skipped `0` (`50 s` test run, `52.414 s` TRX, `53.892 s` wrapper). `ReadFixtureSourceDriftTests` `56/56`, `BrewMeasurementReadFixtureProfileTests` `18/18`. |
| Whitespace / diff check | `git diff --check` | `0` | Clean |

## Limitations & Targeted Integration Scope

- Under the [targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md) and the `PREP-MEASURE-GET-01C-C1` assignment, no GET integration suite or mutating/round-trip suite was run in C1 because only the CLI generator (`Program.cs`) and disconnected `ReadFixtureSourceDriftTests` changed; live database read paths, `ReadFixtureProfiles`, `BrewMeasurementReadFixtureProfile`, and all manifests remained unchanged. Applicable PostgreSQL evidence remains the `104/104` GET pass across all `15` scenarios recorded in [Codex's review](2026-12-01-brew-measurement-profile-registration-review-codex.md).

## Cleanup and Retained Evidence

- **Deleted**:
  - `.artifacts/prep-measure-get-01c/c1-probe/` (initial filtered test-host probe directory)
  - `.artifacts/prep-measure-get-01c/c1-green/drift-green.trx` (superseded by full `infra-c1-green.trx`)
  - `.artifacts/prep-measure-get-01c/c1-sensitivity/` (isolated copied source/build tree removed after `dotnet build-server shutdown`; `Test-Path` confirmed `False`)
  - All `SourceMirror` directories created during C1 test runs self-cleaned via `SourceMirror.Dispose()`.
- **Retained** (for Codex independent acceptance; all ignored under `.artifacts/prep-measure-get-01c/`):
  - `.artifacts/prep-measure-get-01c/c1-red/drift-red.trx` — Stage 1 behavioral RED evidence (`48` passed, `8` expected P1 failures)
  - `.artifacts/prep-measure-get-01c/c1-sensitivity-trx/sensitivity.trx` — isolated stale-bypass sensitivity evidence (`0` passed, `2` expected failures)
  - `.artifacts/prep-measure-get-01c/c1-green/infra-c1-green.trx` — final GREEN verification TRX (`380/380` passed)
  - Pre-existing `PREP-MEASURE-GET-01C` evidence directories (`red-a/`, `red-b/`, `green/`, `codex-review/`) were preserved untouched.
- **Cleanup failures**: None.

## Confirmation

All task commands and file writes for `PREP-MEASURE-GET-01C-C1` have stopped.
