# APP-MES-08C-DB-C1 · Fixture Compatibility and Full Schema Verification — Antigravity Report

- **Task ID**: `APP-MES-08C-DB-C1` (correction round `1`)
- **Mailbox sequence**: claimed `READY 277` -> `RUNNING 278`
- **Session ID**: `8aed98d8-e852-46da-80f3-5577a83a63a9` (`antigravity/file`)
- **Worktree / Branch / Base HEAD**: `D:\Projects\brewbotappfromscratch` / `feat/application` / `0257bd5181e3842ee8491b59ee3c966fe66adc7a`
- **Plan**: `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-15-brew-actual-results-schema-c1.md`
- **Outcome**: `completed` — **all C1 requirements and the full `./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4` gate PASSED with exit `0`** (`2408` unit + `125` postgres + `12` roundtrip = `2545` passed, `0` failed, `0` skipped; `74/74` round-trip coverage; `0` source/EF/live schema differences on PostgreSQL 18.6; owned cleanup exit `0`, `HasFailures = false`).

## 1. Checklist Status

### Section 1 — Current Schema Coverage & Historical v1 Contract Preservation
- [x] Captured narrow C1 behavioral RED (`27` failed, `332` passed, `0` skipped, `359` total, exit `1`, elapsed `23.867s`; retained at `.artifacts/APP-MES-08C-DB-C1/red-fixture-contract-tests.log`).
- [x] Preserved v1 projections and encoder for `InitialFullSchema`; updated `BrewPlanFixtureProjectionTests` and `BrewPlanFixtureCoreTests` to validate exact 17-column v1 order against immutable `new InitialFullSchema().TargetModel` (no `JOIN`, no `SELECT *`, `AsNoTracking`, no `boil_step_id` in v1 session SQL).
- [x] Added standalone 18-column `ActualResultSessionFixtureQueries.Sessions` and `ActualResultSessionFixtureEncoder.EncodeBrewSession` (not wired into v1 profiles) and full behavioral `ActualResultFixtureContractTests` covering `ToQueryString()`, schema order with `boil_step_id` last, no `JOIN`/tracking, independent encoding, every scalar mutation (including `BoilStepId`-only), and `null` vs `Guid`.
- [x] Restored pure LF line endings per `.gitattributes` on `20261215090725_ActualResultInputs.cs`, `20261215090725_ActualResultInputs.Designer.cs`, and `BrewBotDbContextModelSnapshot.cs`; verified 0 `\r` bytes across all 5 `.cs` files in `Persistence/Migrations/` after `dotnet csharpier format .` and preserved `20261007192548_InitialFullSchema{,.Designer}.cs` untouched.
- [x] Computed exact LF `MigrationSourceSha256 = 6ea518a5729433d3ebdbf25e2ffd2fb0b11abad23fe6d4a4af15a97c43ee2919` (Ordinal-sorted across all 5 `.cs` files) and updated ONLY `migrationSourceSha256` in the 6 active v1 manifests (`read`, `brew-plan`, `brew-plan-resources`, `brew-session-detail`, `brew-measurement`, `inventory-history`), verifying byte-for-byte against `git show HEAD:<path>` that only that single field changed and all `*.pre-*.json` / `*.predecessor.*` archives remain untouched.
- [x] Updated historical byte-reconstruction tests in `BrewPlanResourcesFixtureProfileTests`, `BrewSessionDetailReadFixtureProfileTests`, `BrewMeasurementReadFixtureProfileTests`, and `InventoryHistoryReadFixtureProfileTests` to preserve v1 `b7f28b204ae12a3955d6296b5783777312a6ac81de9f4129f3cefb060aec3892`, pin the new `6ea518a5729433d3ebdbf25e2ffd2fb0b11abad23fe6d4a4af15a97c43ee2919`, and keep all archive/drift assertions intact. Added isolated `SourceMirror` drift probes for `20261215090725_ActualResultInputs.cs` and `BrewBotDbContextModelSnapshot.cs` in `ReadFixtureSourceDriftTests`.
- [x] Verified narrow GREEN (`359/359` passed, `0` failed, `0` skipped, `20.546s`) and full `BrewBotApp.Infrastructure.Tests` with `--filter "FullyQualifiedName~.Postgres."` (`1793/1793` passed, `0` failed, `0` skipped, `106.703s`, no DB access).

### Section 2 — Slice 7B/7C Seeds & Runner Queue Limit
- [x] Fixed `BrewSessionSlice7BDatabaseTests.cs` and `BrewSessionSlice7CDatabaseTests.cs` seed transactions to insert `BrewPlanRow` with `CurrentRevisionId` and null `FrozenRevisionId`/`FrozenAt`, save `BrewPlanRevisionRow`, then freeze `BrewPlanRow` via a separate `SaveChangesAsync()` before commit; also corrected invalid `BrewPlanIngredientRow.PropertyBasis = "Snapshot"` -> `"Explicit"` (matching `ck_brew_plan_ingredient_value_property_basis`) and verified initial plan/session state and versions via a fresh runtime context before acting.
- [x] Added `[ValidateSet(0, 4)] [int]$PostgresMaxParallelThreads = 0` to `scripts/verify-persistence.ps1`, passed explicitly via `Start-Job` only to the `postgres` project (keeping `unit` and `roundtrip` at `xUnit.MaxParallelThreads=0`, `RunConfiguration.MaxCpuCount=0`, bare `-m`, parallel project jobs, and unchanged timeouts/locks/cleanup), and logged the exact effective parameters.

### Section 3 — Full SchemaChanged Gate & Documentation
- [x] Updated `docs/architecture/schema/README.md` (with `-Reason SchemaChanged`, `-PostgresMaxParallelThreads 4` rationale, and removal of redundant manual cleanup from normal runs) and `docs/architecture/schema/verification-actual-result-inputs-2026-12-15.md` (with round-0 history, LF SHA-256 values, and C1 passing run `60c7646b36314b18aea73848d01fd542`).
- [x] Ran `./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4` -> exit **`0`**, `2545/2545` passed, `74/74` round-trip coverage, `0` source/EF/live diffs on PostgreSQL 18.6, owned cleanup exit `0` (`HasFailures = false`).

## 2. Files Added/Updated in C1 (On Top of Preserved Round-0 Diff)

- LF-normalized only:
  - `server/src/BrewBotApp.Infrastructure/Persistence/Migrations/20261215090725_ActualResultInputs.cs`
  - `server/src/BrewBotApp.Infrastructure/Persistence/Migrations/20261215090725_ActualResultInputs.Designer.cs`
  - `server/src/BrewBotApp.Infrastructure/Persistence/Migrations/BrewBotDbContextModelSnapshot.cs`
- TestSupport:
  - `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultSessionFixtureQueries.cs` (new)
  - `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/ActualResultSessionFixtureEncoder.cs` (new)
  - `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/read-fixtures.manifest.json` (`migrationSourceSha256` only)
  - `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-plan-fixtures.manifest.json` (`migrationSourceSha256` only)
  - `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-plan-resources-fixtures.manifest.json` (`migrationSourceSha256` only)
  - `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-session-detail-fixtures.manifest.json` (`migrationSourceSha256` only)
  - `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-measurement-fixtures.manifest.json` (`migrationSourceSha256` only)
  - `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/inventory-history-fixtures.manifest.json` (`migrationSourceSha256` only)
- Infrastructure.Tests:
  - `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultFixtureContractTests.cs` (new)
  - `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanFixtureProjectionTests.cs`
  - `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanFixtureCoreTests.cs`
  - `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadFixtureSourceDriftTests.cs`
  - `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanResourcesFixtureProfileTests.cs`
  - `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewSessionDetailReadFixtureProfileTests.cs`
  - `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewMeasurementReadFixtureProfileTests.cs`
  - `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/InventoryHistoryReadFixtureProfileTests.cs`
- Postgres.IntegrationTests & Runner & Docs:
  - `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/BrewSessionSlice7BDatabaseTests.cs`
  - `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/BrewSessionSlice7CDatabaseTests.cs`
  - `scripts/verify-persistence.ps1`
  - `docs/architecture/schema/README.md`
  - `docs/architecture/schema/verification-actual-result-inputs-2026-12-15.md`
  - `docs/superpowers/reports/2026-12-15-brew-actual-results-schema-c1-antigravity.md` (new)

Note: pre-existing working-tree modifications in `AGENTS.md`, `GEMINI.md`, `docs/agent-collaboration.md`, `docs/agent-file-protocol.md` and pre-existing untracked files were preserved untouched.

## 3. Exact Commands, CPU, Concurrency, and Results

- Logical processors: `16` (`[Environment]::ProcessorCount = 16`, test worker `Environment.ProcessorCount = 16`).

| Command | Exit | Elapsed | Result |
| --- | ---: | ---: | --- |
| `dotnet restore server/BrewBotApp.slnx --locked-mode` | 0 | — | Up-to-date |
| C1 RED: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewPlanFixtureProjectionTests\|FullyQualifiedName~BrewPlanFixtureCoreTests\|FullyQualifiedName~ReadFixtureProfileTests\|FullyQualifiedName~ActualResultFixtureContractTests" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 1 | `23.867s` | Behavioral RED: `27` failed, `332` passed, `0` skipped, `359` total (`.artifacts/APP-MES-08C-DB-C1/red-fixture-contract-tests.log`) |
| C1 Narrow GREEN: same exact command as above | 0 | `20.546s` | `359` passed, `0` failed, `0` skipped |
| Full `.Postgres.` unit suite: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 -m --no-build --no-restore --filter "FullyQualifiedName~.Postgres." -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 0 | `106.703s` | `1793` passed, `0` failed, `0` skipped |
| `python -B docs/architecture/schema/render.py` + `python -B docs/architecture/schema/render.py --check` | 0 | `0.055s` + `0.170s` | `74` tables, `1103` columns, `236` FKs, `165` extra indexes, `0` stale files |
| `dotnet tool restore` + `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` + `dotnet csharpier format .` | 0 | `0.954s` (csharpier) | Clean (`1450` files formatted); LF and `MigrationSourceSha256 = 6ea518a5729433d3ebdbf25e2ffd2fb0b11abad23fe6d4a4af15a97c43ee2919` verified on all 5 `.cs` files in `Migrations/` |
| `./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4` | **0** | **`684.441s`** | Style `0`; Build `0` (`0` warnings, `0` errors, `10.62s`); `unit` `2408/2408` (`2m 1s`, `MaxParallelThreads=0`); `postgres` `125/125` (`10m 34s`, `MaxParallelThreads=4`); `roundtrip` `12/12` (`7m 22s`, `MaxParallelThreads=0`); coverage `74/74` exit `0`; owned cleanup exit `0` (`HasFailures=false`) |
| Post-doc `python -B docs/architecture/schema/render.py` + `python -B docs/architecture/schema/render.py --check` + `git diff --check` + `git status --short --branch` | 0 | — | Verified cleanly after final doc edits (see Section 5) |

## 4. Real PostgreSQL 18.6 Evidence (`60c7646b36314b18aea73848d01fd542`)

- PostgreSQL `18.6`, Npgsql `10.0.3.0`, applied migrations: `20261007192548_InitialFullSchema`, `20261215090725_ActualResultInputs`.
- `schema-comparison.json`: `Differences = []`, `EfDifferences = []`, `74` tables, `1103` columns, `236` FKs, `133` extra UQs, `372` total indexes, `659` CHECKs.
- Source/live structural SHA-256: `3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8`.
- EF expected/actual structural SHA-256: `dc183f8fad21ccccd1edf5ca80b1ff8648640f4f55d810248b2d369ee6d08436`.
- `roundtrip-coverage.json`: `expectedTableCount = 74`, `missingPassingProofTables = []`, `passed = true`.
- `cleanup-report.json`: `{"Findings": [], "HasFailures": false}`.
- GET integration suite (`BrewBotApp.Get.IntegrationTests`): **not selected and not run** (no GET read path changed; no provision/refresh performed).

## 5. Limitations, Cleanup, and Retained Evidence

- **Limitations**: None within `APP-MES-08C-DB-C1`. Context7 MCP was not required because all EF Core 10 / Npgsql 10 / PostgreSQL 18 behavior was verified directly against repository contracts and live PostgreSQL 18.6.
- **Cleanup**: Owned test databases and roles cleaned automatically by the runner (`cleanup exit 0`, `HasFailures = false`, `Findings = []`). No cleanup failures.
- **Retained for Codex independent review**:
  - Round-0 RED: `.artifacts/APP-MES-08C-DB/red-mapping-tests.log`
  - C1 RED: `.artifacts/APP-MES-08C-DB-C1/red-fixture-contract-tests.log`
  - C1 runner log: `.artifacts/APP-MES-08C-DB-C1/verify-persistence-runner-c1.log`
  - Round-0 runner directory: `.artifacts/persistence-verification/24b8b917b32248c8b28e32ddf3b3a1d9/`
  - Final passing C1 runner directory: `.artifacts/persistence-verification/60c7646b36314b18aea73848d01fd542/`

## 6. Stop Confirmation

All task writes and commands have stopped. No credentials were printed or written to reports/Git. No staging, commits, merge, or push were performed. Ready to publish `RESULT` (`outcome = completed`, `commands_stopped = true`) and resume scripted wait.
