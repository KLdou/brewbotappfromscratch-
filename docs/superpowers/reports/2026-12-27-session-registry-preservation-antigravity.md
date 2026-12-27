# P2-SESSION-REGISTRY-PRESERVATION — Antigravity Report

- Task: `P2-SESSION-REGISTRY-PRESERVATION` (sequence `761` -> `762` -> `763`)
- Branch / baseline: `feat/application` at `14e3f45`
- Outcome: `completed`
- `tests_final`: `true` (all final tests passed with explicit exit `0` on unchanged final inputs)
- Logical CPUs: `16`; build: `dotnet build server/BrewBotApp.slnx -c Release -m`; tests: concurrent `Application.Tests` + `Infrastructure.Tests` via `Start-Job` with `--no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`

## Changed files (allowlist only)

- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadDatabaseRegistry.cs` (`+28/-6`) — extracted `LoadEntriesCore(string, out bool wouldModifyCentral)` keeping the single JSON parser, validation, and reconciliation pipeline plus the existing `LoadEntries(string)` public signature unchanged. Added `internal static bool HasUnreconciledCentralChanges(string)` comparing full typed `ReadDatabaseRegistryEntry` records by generation (`StringComparer.Ordinal`), ignoring array order and JSON formatting.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/SessionAnalysisGetMaintenance.cs` (`+26`) — on the isolated create path (under lifecycle lock, after `EnsureNoExistingReadyTargetWithoutSettings`, before provisioning; reuse path unchanged), call `ReadDatabaseRegistry.HasUnreconciledCentralChanges`: wrap load/parse errors as `preflight-registry` / `RegistryLoadFailed` and fail closed with sanitized `preflight-registry` / `UnreconciledRegistryHistory` if merged entries would add or alter prior central records.
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetMaintenanceTests.cs` (`+202`) — added tests for (1) central `A` lagging at `AclConfigured` with journal `Ready` (proving `LoadEntries` still reconciles while `PrepareAsync` refuses before provisioning with unchanged bytes), (2) journal-only prior generation (proving `LoadEntries` still includes it while `PrepareAsync` refuses before provisioning with unchanged bytes), and (3) positive control with minified/reordered `registry.json` containing identical typed records.
- `docs/superpowers/reports/2026-12-27-session-registry-preservation-antigravity.md` — this report.

## Behavioral RED (before implementation edit)

- Build: `Release -m`, exit `0`, `15.27s` (`.artifacts/session-registry-preservation-761/red/build.log`, `.exit`)
- Focused `Infrastructure.Tests --filter "FullyQualifiedName~SessionAnalysisGet"`: exit `1`, `54` executed, `52` passed, `2` failed, `0` skipped, `11.17s` (`.artifacts/session-registry-preservation-761/red/test.log`, `.exit`, TRX: `.artifacts/session-registry-preservation-761/red/trx-infra/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_21_25_40_net10.0.trx`).
  - Both `Rejects_prepare_when_central_stage_lags_journal_without_repair` and `Rejects_prepare_when_journal_only_prior_generation_exists` invoked fake provisioning (`Assert.False(provisioned)` failed).

## Final gates (unchanged final inputs)

- Style/diff: `dotnet tool restore` (`0`), `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` (`0`), `dotnet csharpier format .` (`0`), `./scripts/check-code-style.ps1` (`0`), `git diff --check` (`0`); combined `78.16s` (`.artifacts/session-registry-preservation-761/final/*.log`, `*.exit`).
- Build: `dotnet build server/BrewBotApp.slnx -c Release -m` — exit `0`, `0 Warning(s) | 0 Error(s)`, `7.93s` (`.artifacts/session-registry-preservation-761/final/build.log`, `build.exit`).
- `Application.Tests` (`--no-build`, Release, concurrent): `PASS`, `1303/0/0` (executed `1303`), `4.36s`, exit `0` (`.artifacts/session-registry-preservation-761/final/test-app.log`, `test-app.exit`, `trx-app/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_21_27_45_net10.0.trx`).
- `Infrastructure.Tests` (`--no-build`, Release, concurrent): `PASS`, `3203/0/0` (executed `3203`), `200.34s`, exit `0` (`.artifacts/session-registry-preservation-761/final/test-infra.log`, `test-infra.exit`, `trx-infra/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_21_27_46_net10.0.trx`).
- `SessionAnalysisGet` focused GREEN (`--no-build`, Release): `PASS`, `54/0/0` (executed `54`), `10.39s`, exit `0` (`.artifacts/session-registry-preservation-761/final/test-focused.log`, `test-focused.exit`, `trx-focused/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_21_31_05_net10.0.trx`).
- Concurrent wall elapsed (`Application.Tests` + `Infrastructure.Tests`): `202.43s`.

## Notes, limitations, and cleanup

- Normal `LoadEntries` reconciliation, ordinary `SaveEntry` writes, reuse paths, earlier generations, fixture fingerprints, schema, and migrations are untouched.
- Offline fakes and temp fixtures only: no real settings, credentials, PostgreSQL DB, provisioning, live integration tests, or Git commits.
- Pre-existing untracked files in working tree left untouched.
- Retained for Codex review: all logs, `.exit` files, and TRX under `.artifacts/session-registry-preservation-761/`.
- All task writes and commands have stopped.

## Codex acceptance 764
Reviewed isolated create guard under lifecycle lock, lagging central and journal-only histories, typed equality and normal recovery controls. Verified Gemini tests_final=true, Release build and runner exits 0, TRX App 1303/0/0, Infra 3203/0/0, focused 54/0/0 after two RED failures. Offline fakes only; no Codex rerun.
Removed scoped session-registry-preservation-761 evidence after review.
