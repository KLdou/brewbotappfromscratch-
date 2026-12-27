# P2-SESSION-TARGET-PATHS — Antigravity Report

- Task: `P2-SESSION-TARGET-PATHS` (sequence `757` -> `758` -> `759`)
- Branch / baseline: `feat/application` at `93ea385`
- Outcome: `completed`
- `tests_final`: `true` (all final tests passed with explicit exit `0` on unchanged final inputs)
- Logical CPUs: `16`; build: `dotnet build server/BrewBotApp.slnx -c Release -m`; tests: concurrent `Application.Tests` + `Infrastructure.Tests` via `Start-Job` with `--no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`

## Changed files (allowlist only)

- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/SessionAnalysisGetPaths.cs` (`+10/-1`) — in `EnsureNoUnexpectedFilesInTargetDirectory`, reject a regular file at `TargetDirectoryB` (`File.Exists(fullTargetDir)`) with `target-dir` / `UnexpectedTargetDirectoryFile`, and switch the canonical-filename allowlist comparer from `StringComparer.OrdinalIgnoreCase` to `StringComparer.Ordinal`. Preserved missing/empty/canonical behavior and all other path/recovery/Git/reparse checks.
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetGuardTests.cs` (`+61`) — added tests for regular file at `TargetDirectoryB`, wrong-case `.ENV.GET-TESTS.LOCAL` / `.env.Get-Tests.local` / `OPERATION-STATE.JSON` / `Operation-State.json` (each tested alone via directory enumeration), and positive controls (missing, empty, settings only, recovery state only, both canonical files).
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetMaintenanceTests.cs` (`+81`) — added `PrepareAsync` tests verifying regular file in place of `TargetDirectoryB` and wrong-case `.ENV.GET-TESTS.LOCAL` both fail at `target-dir` / `UnexpectedTargetDirectoryFile` before provisioning with settings A, target bytes, and registry unchanged (excluding `lifecycle.lock`).
- `docs/superpowers/reports/2026-12-27-session-target-paths-antigravity.md` — this report.

## Behavioral RED (before path fix)

- Build: `Release -m`, exit `0`, `15.48s` (`.artifacts/session-target-paths-757/red/build.log`, `.exit`)
- Focused `Infrastructure.Tests --filter "FullyQualifiedName~SessionAnalysisGet"`: exit `1`, `51` executed, `44` passed, `7` failed, `0` skipped, `10.16s` (`.artifacts/session-target-paths-757/red/test.log`, `.exit`, TRX: `.artifacts/session-target-paths-757/red/trx-infra/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_21_17_47_net10.0.trx`).
  - All 5 `SessionAnalysisGetGuardTests` negative cases threw no exception; `Rejects_regular_file_in_place_of_target_directory_before_provisioning` invoked fake provisioning; `Rejects_wrong_case_target_settings_file_before_provisioning` fell through `target-dir` to `validate-existing-b`.

## Final gates (unchanged final inputs)

- Style/diff: `dotnet tool restore` (`0`), `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` (`0`), `dotnet csharpier format .` (`0`), `./scripts/check-code-style.ps1` (`0`), `git diff --check` (`0`); combined `79.44s` (`.artifacts/session-target-paths-757/final/*.log`, `*.exit`).
- Build: `dotnet build server/BrewBotApp.slnx -c Release -m` — exit `0`, `0 Warning(s) | 0 Error(s)`, `3.65s` (`.artifacts/session-target-paths-757/final/build.log`, `build.exit`).
- `Application.Tests` (`--no-build`, Release, concurrent): `PASS`, `1303/0/0` (executed `1303`), `4.66s`, exit `0` (`.artifacts/session-target-paths-757/final/test-app.log`, `test-app.exit`, `trx-app/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_21_19_44_net10.0.trx`).
- `Infrastructure.Tests` (`--no-build`, Release, concurrent): `PASS`, `3200/0/0` (executed `3200`), `209.89s`, exit `0` (`.artifacts/session-target-paths-757/final/test-infra.log`, `test-infra.exit`, `trx-infra/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_21_19_46_net10.0.trx`).
- `SessionAnalysisGet` focused GREEN (`--no-build`, Release): `PASS`, `51/0/0` (executed `51`), `9.25s`, exit `0` (`.artifacts/session-target-paths-757/final/test-focused.log`, `test-focused.exit`, `trx-focused/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_21_23_14_net10.0.trx`).
- Concurrent wall elapsed (`Application.Tests` + `Infrastructure.Tests`): `212.04s`.

## Notes, limitations, and cleanup

- On case-insensitive Windows, `PrepareAsync` checks `EnsureNoOwnRecoveryState` before `EnsureNoUnexpectedFilesInTargetDirectory`, so wrong-case `Operation-State.json` / `OPERATION-STATE.JSON` are tested directly via `EnsureNoUnexpectedFilesInTargetDirectory()` in `SessionAnalysisGetGuardTests`, while regular-file B dir and wrong-case `.ENV.GET-TESTS.LOCAL` are also exercised end-to-end through `PrepareAsync`.
- Offline fakes and temp fixtures only: no real settings, credentials, PostgreSQL DB, provisioning, live integration tests, or Git commits.
- Pre-existing untracked files in working tree left untouched.
- Retained for Codex review: all logs, `.exit` files, and TRX under `.artifacts/session-target-paths-757/`.
- All task writes and commands have stopped.

## Codex acceptance 760
Reviewed the file-vs-directory check, ordinal name allowlist, sentinel
and no-provision controls, exact names and empty/missing paths. Verified
Gemini tests_final=true, final build and runner exits 0, current TRX
Application 1303/0/0, Infrastructure 3200/0/0, focused 51/0/0 after
7 RED failures. Offline fixtures only, no Codex rerun.
Removed scoped session-target-paths-757 evidence after review.
