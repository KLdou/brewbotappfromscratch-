# P3-REPLY-SCHEMA-C2 — Antigravity worker report

- Task: `P3-REPLY-SCHEMA-C2` (correction round `2`, branch `feat/telegram-ai`, base `0af0467`, no commits, no external calls).
- Outcome: `completed` (`tests_final=true`). All three C2 gate items reproduced RED, fixed within allowlist, and verified GREEN on unchanged final inputs (script regression, offline final gate, and full 4-thread PostgreSQL persistence verification).

## Root Causes & Fixes

1. **`scripts/verify-persistence.ps1` hardcoded `74`-table coverage check:**
   - Cause: line 148 checked `@($coverage.tables).Count -eq 74` without comparing table identity against `docs/architecture/schema/catalog.json`, rejecting the proven `75`-table schema and missing duplicate/substitution/blank/case-sensitivity checks.
   - Fix: replaced line 148 with exact, nonempty, distinct, `StringComparer.Ordinal` set comparison of `persistence-coverage.json` against `docs/architecture/schema/catalog.json` while keeping passing round-trip child and per-table proof suffix enforcement.
   - PS 5.1 JSON fix: initial green run `cd8563d0...` revealed `New-Object string[]` caused PS 5.1 `ConvertTo-Json` to wrap `passedRoundTripTestNames` as `{value:[...], Count:13}`. Switched all six output arrays to `List[string]` + `.Sort($ordinalComparer)` + `@($list.ToArray())`, added an `-is [array]` + count assertion to `test-verify-persistence-failure.ps1`, and re-ran full `verify-persistence.ps1` (`a4abe704...`).
   - Tests: `scripts/tests/test-verify-persistence-failure.ps1` AST-extracts both the child failure loop and the coverage validation `try/catch` block (exact-real-75, exact-small-2, missing, duplicate, substitution, case-substitution, blank, failed-child, missing-proof).
2. **`OwnedDatabaseRegistry.ReadEntries` / `LoadAll` concurrent removal race:**
   - Cause: `ReadEntries` caught `FileNotFoundException` inside `IOException or UnauthorizedAccessException` and marked paths deleted between `Directory.GetFiles` and `FileStream` open as `RegistryEntryUnreadable`, causing `LoadAll()` to throw during parallel PG churn (`RoleCommitted`).
   - Fix: `server/tests/BrewBotApp.TestSupport/Postgres/OwnedDatabaseRegistry.cs` catches `FileNotFoundException` separately and skips it **only** when a fresh successful directory enumeration (`Directory.GetFiles`, OS path comparer on `Path.GetFullPath`, never `File.Exists` alone) confirms the path is gone. Still-present paths, failed re-enumeration (including `DirectoryNotFoundException`), non-`FileNotFoundException` `IOException`, `UnauthorizedAccessException`, `JsonException`, and `null` JSON all fail closed with no retries. Added minimal internal seams (`beforeOpen`, `openStream`, `enumerateFiles`, internal `LoadAll` overload); preserved C1 `File.Replace` / `FileShare.Read | FileShare.Delete` overlap and cleanup semantics.
   - Tests: `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/OwnedDatabaseRegistryTests.cs` kept all 4 C1 tests and added 5 deterministic tests (removed entry skipped in `ReadEntries` & `LoadAll`, `FileNotFound` still listed fails closed, failed re-enumeration fails closed, removed sibling skipped while corrupt/locked siblings fail closed, non-`FileNotFound` `IOException` fails closed without rescan).
3. **Parallel PG job timeout budget:**
   - Updated `scripts/verify-persistence.ps1` `Wait-Job -Timeout 900` -> `1800` (and noted it in the `Concurrency:` log line). Exit, TRX, coverage, and cleanup enforcement unchanged; no checks relaxed or serialized.
4. **Docs updated:** `docs/architecture/schema/verification-telegram-reply-outbox-2026-12-30.md` updated with C2 final run record; all prior run records preserved untouched.

## Verification Evidence (logical CPUs: 16; `MaxCpuCount=0`)

- RED script (`.artifacts/p3schemac2/red-script.log`, exit `1`): failed on `exact-real-75` (`passed=False exit=1`).
- RED registry (`.artifacts/p3schemac2/red-registry/summary.json`, exit `1`): `build` exit `0` (`0`w/`0`e, `51.52s`), `focused` exit `1` (`6/9` passed, `3` failed on missing `FileNotFound` confirmation/re-enumeration).
- Code style (`dotnet csharpier format` on the 2 allowed C# files; `./scripts/check-code-style.ps1`, `.artifacts/p3schemac2/code-style.log`): exit `0` (`1981` files).
- GREEN script (`powershell.exe -NoProfile -NonInteractive -File ./scripts/tests/test-verify-persistence-failure.ps1`, `.artifacts/p3schemac2/green-script-2.log`): exit `0` (child loop + 9/9 coverage cases + JSON array check).
- Offline final (`.artifacts/p3schemac2/final/summary.json`, filter `'FullyQualifiedName~Telegram|FullyQualifiedName~OwnedDatabaseRegistry'`, `MaxParallelThreads=0`): `diff-check` exit `0`, `build` exit `0` (`0`w/`0`e, `33.66s`), `focused` exit `0` (`756/756`, `12.48s`), `app` exit `0` (`1965/1965`, `6.41s`), `infra` exit `0` (`4556/4556`, `76.93s`), `ALL_PASSED=True`.
- Full PG intermediate (`cd8563d0cb3e423d9543b16f2d9d6af2`, `.artifacts/p3schemac2/verify-persistence.log`): exit `0`, `1040.078s` (`unit` `4556/4556`, `postgres` `194/194`, `roundtrip` `13/13`, `cleanup` exit `0`). Preserved; superseded by final run after PS 5.1 JSON array fix.
- Full PG final (`./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4`, `.artifacts/persistence-verification/a4abe704e3144dd5b07ebf35019ada0a/`, log `.artifacts/p3schemac2/verify-persistence-2.log`): exit `0`, `986.317s` (worker `Environment.ProcessorCount: 16`, `unit`/`roundtrip` `MaxParallelThreads=0`, `postgres` `MaxParallelThreads=4`, timeout `1800s`):
  - `code-style`: exit `0` (`1981` files, `9.70s`); `build`: exit `0` (`0`w/`0`e, `4.36s`).
  - `unit`: exit `0`, `4556/4556`, `0` skipped (`1m 6s`).
  - `postgres`: exit `0`, `194/194`, `0` skipped (`15m 18s`).
  - `roundtrip`: exit `0`, `13/13`, `0` skipped (`8m 18s`).
  - `roundtrip-coverage.json`: exit `0`, `75/75` exact match, `0` blanks/duplicates/missing/extra/missing-proof, `passedRoundTripTestNames` array len `13`, `passed=true`.
  - `schema-comparison.json` (SHA-256 `da98c6298f3d86277f66537e14393b2318da4a392c76aafbffe83c56f6dbaf53`): PG `18.6`, Npgsql `10.0.3.0`, migration `20261230194522_TelegramReplyOutbox`, `75` tables / `1118` cols / `241` FKs / `135` UQs / `376` indexes / `668` CHECKs, `0` source/live diffs, `0` EF diffs.
  - `cleanup-report.json`: exit `0`, `HasFailures=false`, `Findings=[]`, `0` files remaining in `.artifacts/owned-test-databases`.
- `git diff --check` (allowed code/script files): exit `0`.

## Limitations & Preserved Evidence

- `postgres` 4-thread run took `15m 18s` (and `16m` in `cd8563d0...`), leaving ~`14m` headroom under the `1800s` budget; `postgres` runtime remains near the old `900s` cap.
- Unselected checks: `BrewBotApp.Get.IntegrationTests` (no GET read path changed; no persistent GET access).
- No application/schema files, earlier reports, or `.artifacts/p3-stores.md` modified. No commits or external calls.
- Prior evidence preserved: `.artifacts/persistence-verification/{08775092...,bc541f85...,5c224c7a...,cd8563d0...,a4abe704...}` and `.artifacts/p3schemac2/*`.

## Stop Confirmation

- All task file writes, builds, and commands have stopped before publishing `RESULT`.
