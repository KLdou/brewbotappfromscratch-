# Brew session detail profile data implementation report (`PREP-BREW-DETAIL-01C`)

## Assignment

- **Task ID**: `PREP-BREW-DETAIL-01C` — BrewSession detail profile encoders, table manifest composition and detached SELECT projections
- **Executor**: Antigravity/Gemini (`file` transport, session `5729d5ab-4fc2-4e6d-a6ab-19c2cb93aae6`)
- **Worktree / Branch**: `D:\Projects\brewbotappfromscratch` on `feat/application`
- **Baseline Commit**: `6a2f241e0f41eae294ec7e45a3fd462ced9d9a9a`
- **Plan**: [2026-11-30-brew-session-detail-profile-data.md](../plans/2026-11-30-brew-session-detail-profile-data.md)
- **Codex RED Report**: [2026-11-30-brew-session-detail-profile-data-red-codex.md](2026-11-30-brew-session-detail-profile-data-red-codex.md)

## Implemented Changes

1. **Deterministic Physical Row Encoders** in [BrewSessionDetailFixtureEncoder.cs](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewSessionDetailFixtureEncoder.cs):
   - Implemented `EncodeOperation(DomainOperationRow)` (22 persisted columns), `EncodeStep(BrewSessionStepRow)` (20 persisted columns), `EncodeUsage(BrewIngredientUsageRow)` (13 persisted columns), and `EncodeRevision(BrewUsageRevisionRow)` (29 persisted columns) in exact physical schema order using `DeterministicRowEncoder.EncodeRow(...)`.
   - Guarded every method against a `null` row with `ArgumentNullException.ThrowIfNull(row)`.
   - Normalized non-null `ConfirmationCallbackDigest` bytes via `Convert.ToHexString(...).ToLowerInvariant()`, preserving `null` as `null` (`-1:`) and empty `byte[]` as `""` (`0:`).

2. **Candidate Table Manifest Composition** in [BrewSessionDetailFixtureProfileData.cs](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewSessionDetailFixtureProfileData.cs):
   - Implemented `ComputeTableManifests()` delegating to `Compose(...)` with `BrewPlanResourcesFixtureProfileData.ComputeTableManifests()`, combined baseline + detail operations (`ReadFixtureData.CreateOperations()` and `BrewSessionDetailFixtureData.CreateOperations()`), and `BrewSessionDetailFixtureData` steps, usages, and revisions.
   - Implemented `Compose(...)` with `ArgumentNullException.ThrowIfNull(...)` guards on all five arguments and validation of `predecessor` requiring exactly 22 distinct non-empty table names, including `domain_operation` and excluding `brew_session_step`, `brew_ingredient_usage`, and `brew_usage_revision` (throwing `ArgumentException` on invalid shapes).
   - Preserved the 21 unchanged predecessor table manifests, computed SHA-256 over UTF-8 of ordinally sorted encoded rows joined by `\n` (no trailing `\n`, lowercase hex) for the 4 updated/added tables from actual materialized inputs, and returned all 25 manifests ordered ordinally by `TableName`.

3. **Detached Scalar SELECT Projections** in [BrewSessionDetailFixtureQueries.cs](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewSessionDetailFixtureQueries.cs):
   - Implemented `Operations(BrewBotDbContext)`, `Steps(BrewBotDbContext)`, `Usages(BrewBotDbContext)`, and `Revisions(BrewBotDbContext)` returning untracked (`AsNoTracking()`) `IQueryable<T>` projections with explicit scalar `Select(row => new TRow { ... })` member initializers covering every persisted column of each single table.
   - Guarded each method against a `null` context with `ArgumentNullException.ThrowIfNull(context)` without executing queries, joining tables, filtering, or managing context lifetime.

## Files Written and Frozen Hash Verification

Only the four assigned write paths were written:

1. `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewSessionDetailFixtureEncoder.cs`
2. `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewSessionDetailFixtureProfileData.cs`
3. `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewSessionDetailFixtureQueries.cs`
4. `docs/superpowers/reports/2026-11-30-brew-session-detail-profile-data-antigravity.md`

All six frozen SHA-256 checksums matched before claim and after final verification:

| File | Verified SHA-256 |
| --- | --- |
| `docs/superpowers/plans/2026-11-30-brew-session-detail-profile-data.md` | `d0d50313d319f54ea48fd895fa8955465ab3c1a2048f4f2a0e8e2ab0aab203c0` |
| `docs/superpowers/reports/2026-11-30-brew-session-detail-profile-data-red-codex.md` | `9902815e0f1f9a3d72174775c7846d9cdf29e25721242f6bd336755c6dde55d1` |
| `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewSessionDetailFixtureProfileDataTests.cs` | `effc90ea947fb94c57bdee658f82f118e395ab81e851623039ec13f423e11f65` |
| `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewSessionDetailFixtureData.cs` | `958cb0af24cbc9fdfb3c79e9ca337d92af6f60464304085b6dff70edea9ca6b7` |
| `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/DeterministicRowEncoder.cs` | `2ca6968a32df8d178daa6cd1091bc82b6a9e9c8e7331b34f18b00d1d9a1a7dfb` |
| `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewSessionDetailFixtureBatchFactory.cs` | `0ec125e9408dd4f031a473da31183d6c7d94b560e6b7cb3acc18ed1f81d929bf` |

## Verification

- **Environment**: `16` logical processors, `Release` configuration (`net10.0`).
- **Concurrency settings**: `dotnet build -m` (bare `-m`), test execution `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

| Step | Command | Exit Code | Result & Timing |
| --- | --- | --- | --- |
| Tool restore & format style | `dotnet tool restore`; `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | `0`, `0` | Tools restored (`0.41 s`); style formatted (`18.78 s`) |
| CSharpier formatting | `dotnet csharpier format .` | `0` | Formatted 517 files in 813 ms (`1.24 s` wall time) |
| Style check | `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | `0` | Checked 517 files in 1830 ms (`21.53 s` wall time) |
| Solution build | `dotnet build server/BrewBotApp.slnx -c Release -m` | `0` | 0 Warning(s), 0 Error(s); MSBuild `00:00:07.51` (`7.90 s` wall time) |
| Pure profile-data & control tests | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests -c Release --no-build --no-restore --filter 'FullyQualifiedName~BrewSessionDetailFixtureProfileDataTests\|FullyQualifiedName~BrewSessionDetailFixtureDataTests\|FullyQualifiedName~BrewSessionDetailFixtureBatchTests\|FullyQualifiedName~BrewPlanResourcesFixtureProfileTests' --results-directory D:\Projects\brewbotappfromscratch\.artifacts\brew-session-detail-profile-data-antigravity --logger 'trx;LogFileName=profile-data-green.trx' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `0` | Total: `40`, Passed: `40`, Failed: `0`, Skipped: `0`; Duration: `5 s` (`8.70 s` wall time) |
| Diff whitespace check | `git diff --check -- server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewSessionDetailFixtureEncoder.cs server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewSessionDetailFixtureProfileData.cs server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewSessionDetailFixtureQueries.cs` | `0` | Clean |

## Scope Limitations & Targeted Integration Policy

- No SQL was executed against any PostgreSQL server and no database connection was opened; Npgsql SQL translation ran against a disconnected `BrewBotDbContext`.
- No profiles were registered, and no manifests, settings, CLI, or existing encoders/fixtures were modified.
- Under the [targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md), zero integration tests and zero database maintenance operations were selected for this step.
- No files were staged, committed, merged, or pushed.

## Cleanup and Retained Evidence

- **Deleted**: None needed (no extra step-owned temporary files created).
- **Retained**: `.artifacts/brew-session-detail-profile-data-antigravity/profile-data-green.trx` (67,193 bytes) retained for Codex independent acceptance; to be cleaned up by Codex after acceptance.
- **Cleanup failures**: None.

## Confirmation

All task writes and verification commands for `PREP-BREW-DETAIL-01C` have stopped before publishing `RESULT`.
