# P2-SESSION-REGISTRY-CLEANUP — Antigravity Report

- Task: `P2-SESSION-REGISTRY-CLEANUP` (sequence `753` -> `754` -> `755`)
- Branch / baseline: `feat/application` at `7e2dead` (reread updated rules at `7e2dead`)
- Outcome: `completed`
- `tests_final`: `true` (all final tests passed with explicit exit 0 on unchanged final inputs)
- Logical CPUs: `16`; build: `dotnet build server/BrewBotApp.slnx -c Release -m`; tests: concurrent `Application.Tests` + `Infrastructure.Tests` with `--no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`

## Changed files (allowlist only)

- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/SessionAnalysisGetGuard.cs` (`+39/-11`) — in `EnsureNoExistingReadyTargetWithoutSettings`, filter matching target manifest entries first, reject inconsistent cleanup records (`Ready` with non-null `CleanedUpAtUtc`, or `Failed`/`CleanedUp` with null `CleanedUpAtUtc`) with sanitized `preflight-registry` / `InconsistentTargetRegistryEntry`, then preserve the existing duplicate-`Ready` refusal (`ExistingReadyTargetWithoutSettings`) and `linkedGeneration` reuse check. Unrelated manifests are ignored.
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetMaintenanceTests.cs` (`+243/-4`) — added `PrepareAsync` tests for inconsistent target cleanup records (asserting no provisioning, sanitized `preflight-registry` error, and unchanged settings A, absent B/marker, unchanged registry excluding `lifecycle.lock`), control `Failed`/`CleanedUp` with valid date, unrelated manifest control, and valid duplicate-`Ready` refusal.
- `docs/superpowers/reports/2026-12-27-session-registry-cleanup-antigravity.md` — this report.

## Behavioral RED (before guard edit)

- Build: `Release -m`, exit `0`, `38.7s` (`.artifacts/session-registry-cleanup-753/red/build.log`)
- Focused `Infrastructure.Tests --filter "FullyQualifiedName~SessionAnalysisGet"`: exit `1`, `43` executed, `39` passed, `4` failed, `0` skipped, `9.47s` (`.artifacts/session-registry-cleanup-753/red/test.log`, TRX: `.artifacts/session-registry-cleanup-753/red/trx-infra/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_21_06_12_net10.0.trx`).
  - Behavioral RED: `Ready`+date, `Failed`+null, and `CleanedUp`+null all invoked fake provisioning (`Assert.False(provisioned)` failed).
  - Test-helper fix during RED->GREEN: `SnapshotDirectoryFiles` excluded `lifecycle.lock` created by `ReadLifecycleLock` during preflight (`Refuses_valid_ready_duplicate_without_settings_and_without_provisioning`).

## Final gates (unchanged final inputs)

- Style/diff: `dotnet tool restore` (`0`), `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` (`0`), `dotnet csharpier format` on the 2 allowlisted C# files (`0`), `./scripts/check-code-style.ps1` incl. `dotnet csharpier check .` (`0`), `git diff --check` (`0`); combined `79.61s` (`.artifacts/session-registry-cleanup-753/final/*.log`).
- Build: `dotnet build server/BrewBotApp.slnx -c Release -m` — exit `0`, `0 Warning(s) | 0 Error(s)`, `13.92s` (`.artifacts/session-registry-cleanup-753/final/build.log`).
- `Application.Tests` (`--no-build`, Release, concurrent): `PASS`, `1303/0/0` (executed `1303`), `4.01s`, exit `0` (`.artifacts/session-registry-cleanup-753/final-verified/test-app.log`, `.exit`, `trx-app/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_21_11_57_net10.0.trx`).
- `Infrastructure.Tests` (`--no-build`, Release, concurrent): `PASS`, `3192/0/0` (executed `3192`), `207.77s`, exit `0` (`.artifacts/session-registry-cleanup-753/final-verified/test-infra.log`, `.exit`, `trx-infra/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_21_11_59_net10.0.trx`).
- `SessionAnalysisGet` focused GREEN (`--no-build`, Release): `PASS`, `43/0/0` (executed `43`), `8.66s`, exit `0` (`.artifacts/session-registry-cleanup-753/final-verified/test-focused.log`, `.exit`, `trx-focused/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_21_15_26_net10.0.trx`).
- Concurrent wall elapsed (`Application.Tests` + `Infrastructure.Tests`): `210.03s`.

## Notes, limitations, and cleanup

- An earlier concurrent run under `.artifacts/session-registry-cleanup-753/final/` passed by TRX/logs (`1303/1303`, `3192/3192`, `SessionAnalysisGet` `43/43`) but `Start-Process` left `$p.ExitCode` blank; superseded by `final-verified/` (`Start-Job` saving `$LASTEXITCODE` to `.exit`). No source files changed between runs.
- `dotnet csharpier format` targeted the 2 allowlisted files rather than `.`; full-repo formatting was verified by `./scripts/check-code-style.ps1` (`dotnet csharpier check .`, exit `0`).
- Offline fakes and temp fixtures only: no real settings, credentials, PostgreSQL DB, provisioning, live integration tests, or Git commits.
- Pre-existing untracked files in working tree left untouched.
- Retained for Codex review: all logs, `.exit` files, and TRX under `.artifacts/session-registry-cleanup-753/`.
- All task writes and commands have stopped.

## Codex acceptance 756
Verified Gemini tests_final=true on unchanged sources. Reviewed the guard
and fake provisioner tests: all three malformed targets reached creation
on RED; lifecycle.lock alone is excluded from registry byte comparisons.
Confirmed linked reuse, unrelated manifest isolation and valid cleanup.
Verified final-verified exit files and TRX: App 1303/0/0, Infra 3192/0/0,
focused 43/0/0, all exit 0. No Codex rerun. The earlier final/ directory
only has two full-suite TRX, not a separate focused run. Actual numstat:
guard +38/-11, tests +240/-3. Offline only.
Removed scoped session-registry-cleanup-753 evidence after review.
