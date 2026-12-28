# P2-GET-GIT-71 — Implementer Report (Antigravity/Gemini)

- **Branch / Base:** `feat/application` at `c74c3efe969bae3be89799aaf64fdcddf19083c4` (`c74c3ef`)
- **Plan:** `docs/superpowers/plans/2026-12-28-get-git-index.md`
- **Status:** `completed` | `tests_final=true` | `commands_stopped=true`

## Independent Finding Verdicts (at Reviewed SHAs & `c74c3ef`)
- **71.1 (`ExternalReview/brewbot-review-2277f824107a.md:8`) — Confirmed production bug:** Both `ActualResultGetPaths.ValidateGitIgnoredAndUntracked` and `ReadSettingsPublisher.ValidateTargetFilePath` ran `git ls-files --error-unmatch` and checked only `ExitCode == 0`, treating any non-zero exit (including fatal Git index errors like exit `128`) as untracked. They also used string-interpolated arguments instead of `ArgumentList`, did not drain stdout/stderr safely, and treated non-`1` `check-ignore` failures as `PathNotGitIgnored`. Verified via real-git RED on an isolated temp repo with a corrupted `.git/index`.
- **13.1 (`ExternalReview/brewbot-review-c9124b526153.md:8`) — Audit only; confirmed already fixed in `d245913` and intact on `c74c3ef`:**
  - `ReadDatabaseManifest.cs:23-28,221-226` pins `crlfJsonOptions` (`NewLine = "\r\n"`) and `ToCrlfJson()`.
  - `ManifestGenerationCommand.cs:138-152` writes `manifest.ToCrlfJson()` with UTF-8 without BOM for `actual-results-v1` (and `session-analysis-v1`).
  - `ActualResultReadFixtureProfileTests.cs:256-295` (`Candidate_manifest_regenerates_byte_for_byte_from_current_source`) passed in the final focused gate (`70/70`) on Windows. No Linux execution was performed and no profile files were modified.

## Changes (Allowlist Only)
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadGitPathGuard.cs` (new `internal`): Shared Git path classifier (`CheckIgnoredAndUntracked`) with `ReadGitProcessRunner` parameter (zero global mutable hooks):
  - Runs `git check-ignore --quiet --no-index -- <relativePath>` via `ArgumentList` (no shell): `0` proceeds, `1` -> `NotIgnored`, any other exit or exception -> `GitCheckFailed`.
  - Runs `git --literal-pathspecs ls-files --cached -- <relativePath>` via `ArgumentList`: requires `ExitCode == 0` AND empty stdout for `IgnoredAndUntracked`; `ExitCode == 0` with non-empty stdout -> `Tracked`; any non-zero exit (including `1`, `128`) or start/read exception -> `GitCheckFailed`.
  - Drains stdout and stderr concurrently via `ReadToEndAsync()` before `WaitForExit()`; never echoes stderr, stdout, or paths.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultGetPaths.cs`: Delegated `ValidateGitIgnoredAndUntracked` (with `internal` overload accepting `ReadGitProcessRunner?`) to `ReadGitPathGuard`, preserving `PathNotGitIgnored`, `PathTrackedInGit`, and `GitCheckFailed`.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadSettingsPublisher.cs`: Delegated Git checks in `ValidateTargetFilePath` (with `internal` overload accepting `ReadGitProcessRunner?`) to `ReadGitPathGuard`, preserving caller-specific `InvalidOperationException` messages and failing closed on `GitCheckFailed`.
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadGitPathGuardTests.cs` (new): Covers real `git` in an isolated disposable temp repo (ignored+untracked, not-ignored, force-added tracked, and corrupt `.git/index` aborting `ActualResultGetPaths`, `ReadSettingsPublisher`, and `SessionAnalysisGetMaintenance.PrepareAsync` before truncating `lifecycle.lock` sentinel or mutating `registry.json`) plus deterministic process-seam tests for all `check-ignore` / `ls-files` exit codes (`0`, `1`, `128`, exceptions) and literal argument verification.

## Verification & Evidence
- **Host / Concurrency:** `cpu_count=16`, `Configuration=Release`, `max_cpu_count=0`, `max_parallel_threads=0`, `skip_style=true` (formatted touched C# files via `dotnet csharpier format`; pre-commit style only per plan).
- **RED (`.artifacts/git71/red`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/git71/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Git|FullyQualifiedName~SessionAnalysisGetMaintenance|FullyQualifiedName~ReadSettingsPublisher'` — `build` `EXIT=0` (`0W/0E`, `38.61s`), `focused` `EXIT=1` (`9.83s`, `50/52` passed, `2` failed on corrupt `.git/index` in `ReadGitPathGuardTests`).
- **Final 1 (`.artifacts/git71/final`):** `build` `0W/0E`, `focused` `EXIT=1` (`67/70`; `git --literal-pathspecs check-ignore` rejected `--literal-pathspecs` with exit `128` -> fixed to apply `--literal-pathspecs` only to `ls-files`).
- **Final 2 (`.artifacts/git71/final2`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/git71/final2 -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Git|FullyQualifiedName~SessionAnalysisGetMaintenance|FullyQualifiedName~ReadSettingsPublisher|FullyQualifiedName~ActualResultReadFixtureProfile'` — `ALL_PASSED=True`:
  - `diff-check`: `EXIT=0` (`0.07s`), `git-status`: `EXIT=0` (`0.07s`), `build`: `EXIT=0` (`24.28s`, `0W/0E`)
  - `focused`: `EXIT=0` (`9.46s`, `70/70`, `0` failed, `0` skipped) — `.artifacts/git71/final2/trx-focused/focused.trx`
  - `app`: `EXIT=0` (`4.44s`, `1307/1307`, `0` failed, `0` skipped) — `.artifacts/git71/final2/trx-app/app.trx`
  - `infra`: `EXIT=0` (`53.35s`, `3545/3545`, `0` failed, `0` skipped) — `.artifacts/git71/final2/trx-infra/infra.trx`
  - `CONCURRENT_WALL=55.5s`; summary at `.artifacts/git71/final2/summary.json`.

## Cleanup, Gaps & Handoff
- Disposable temp Git repos cleaned via `IDisposable`; project Git index/config untouched; `.artifacts/git71/{red,final,final2}` preserved for Codex inspection. No DB, real settings, staging, or commits touched.
- Verified on Windows only (no Linux run claimed for `13.1`); live PostgreSQL/GET integration and pre-commit style check remain outside this task scope.
- All task writes and commands stopped prior to `RESULT` publication.


---

## C1 Update (`P2-GET-GIT-71-C1`, Completed)
- **Status:** `completed` | `tests_final=true` | `commands_stopped=true`

### Changes Applied
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadGitPathGuard.cs`:
  - Replaced unconditional `.Replace('\\', '/')` with `if (Path.DirectorySeparatorChar != '/') { relativePath = relativePath.Replace(Path.DirectorySeparatorChar, '/'); }` to preserve literal backslashes on Unix.
  - Added `internal CreateGitProcessStartInfo(...)` + `StripInheritedGitOverrides(IDictionary<string, string?>)` stripping `GIT_DIR`, `GIT_WORK_TREE`, `GIT_INDEX_FILE`, `GIT_OBJECT_DIRECTORY`, `GIT_ALTERNATE_OBJECT_DIRECTORIES`, `GIT_COMMON_DIR`, `GIT_CONFIG`, `GIT_CONFIG_GLOBAL`, `GIT_CONFIG_SYSTEM`, `GIT_CONFIG_NOSYSTEM`, `GIT_CONFIG_PARAMETERS`, `GIT_CONFIG_COUNT`, and `GIT_CONFIG_KEY_*` / `GIT_CONFIG_VALUE_*` from child `ProcessStartInfo.Environment` only (zero parent-environment mutations), ensuring both read-only guard and sandbox test helper always target the intended repository/index.
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadGitPathGuardTests.cs`:
  - Wired `RunGit` to `ReadGitPathGuard.CreateGitProcessStartInfo(...)` and added `Child_git_process_start_info_strips_inherited_repo_index_worktree_object_and_config_overrides` testing synthetic override removal without pointing at the actual parent repo.

### Verification & Evidence
- **C1 RED (`.artifacts/git71/red2`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/git71/red2 -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReadGitPathGuardTests'` — `build` `EXIT=0` (`0W/0E`, `23.27s`), `focused` `EXIT=1` (`4.66s`, `5/6` passed, `1` failed on child environment isolation).
- **Final 3 (`.artifacts/git71/final3`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/git71/final3 -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Git|FullyQualifiedName~SessionAnalysisGetMaintenance|FullyQualifiedName~ReadSettingsPublisher|FullyQualifiedName~ActualResultReadFixtureProfile'` — `ALL_PASSED=True`:
  - `diff-check`: `EXIT=0` (`0.08s`), `git-status`: `EXIT=0` (`0.08s`), `build`: `EXIT=0` (`28.68s`, `0W/0E`)
  - `focused`: `EXIT=0` (`10.66s`, `71/71`, `0` failed, `0` skipped) — `.artifacts/git71/final3/trx-focused/focused.trx`
  - `app`: `EXIT=0` (`4.49s`, `1307/1307`, `0` failed, `0` skipped) — `.artifacts/git71/final3/trx-app/app.trx`
  - `infra`: `EXIT=0` (`64.18s`, `3546/3546`, `0` failed, `0` skipped) — `.artifacts/git71/final3/trx-infra/infra.trx`
  - `CONCURRENT_WALL=66.63s`; summary at `.artifacts/git71/final3/summary.json`.
- `.artifacts/git71/{red,red2,final,final2,final3}` preserved; all task writes and commands stopped prior to `RESULT` publication.


---

## C2 Update (`P2-GET-GIT-71-C2`, Completed)
- **Status:** `completed` | `tests_final=true` | `commands_stopped=true`

### Changes Applied
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadGitPathGuard.cs`:
  - Added `bool rejectInheritedIndexOverride = false` to `CreateGitProcessStartInfo(...)`.
  - When `rejectInheritedIndexOverride` is `true` (used by `RunDefaultGitProcess`), throws `InvalidOperationException` (caught by `CheckIgnoredAndUntracked` -> `ReadGitPathCheckOutcome.GitCheckFailed`) BEFORE stripping overrides if `GIT_INDEX_FILE` is set and non-empty in the inherited child environment, preventing silent fallback to the default index. Sandbox `init`/`add` mode (`rejectInheritedIndexOverride: false`) continues stripping all `GIT_*` overrides cleanly.
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadGitPathGuardTests.cs`:
  - Added `ReadOnly_guard_start_info_fails_closed_when_inherited_GIT_INDEX_FILE_is_set` covering synthetic guard mode (`rejectInheritedIndexOverride: true`) vs sandbox mode (`rejectInheritedIndexOverride: false`) without mutating process env or project index.

### Verification & Evidence
- **C2 RED (`.artifacts/git71/red3`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/git71/red3 -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReadGitPathGuardTests'` — `build` `EXIT=0` (`0W/0E`, `26.91s`), `focused` `EXIT=1` (`5.36s`, `6/7` passed, `1` failed on `GIT_INDEX_FILE` guard rejection).
- **Final 4 (`.artifacts/git71/final4`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/git71/final4 -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Git|FullyQualifiedName~SessionAnalysisGetMaintenance|FullyQualifiedName~ReadSettingsPublisher|FullyQualifiedName~ActualResultReadFixtureProfile'` — `ALL_PASSED=True`:
  - `diff-check`: `EXIT=0` (`0.08s`), `git-status`: `EXIT=0` (`0.08s`), `build`: `EXIT=0` (`26.45s`, `0W/0E`)
  - `focused`: `EXIT=0` (`10.35s`, `72/72`, `0` failed, `0` skipped) — `.artifacts/git71/final4/trx-focused/focused.trx`
  - `app`: `EXIT=0` (`4.25s`, `1307/1307`, `0` failed, `0` skipped) — `.artifacts/git71/final4/trx-app/app.trx`
  - `infra`: `EXIT=0` (`56.94s`, `3547/3547`, `0` failed, `0` skipped) — `.artifacts/git71/final4/trx-infra/infra.trx`
  - `CONCURRENT_WALL=59.14s`; summary at `.artifacts/git71/final4/summary.json`.
- `.artifacts/git71/{red,red2,red3,final,final2,final3,final4}` preserved; all task writes and commands stopped prior to `RESULT` publication.
