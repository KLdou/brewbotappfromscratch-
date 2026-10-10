# Unit of Work final verification and integration checkpoint

Date: 2026-10-10. Executor: Antigravity/file, session
`e3d4d621-e754-4edb-8b48-ec5c603c0144`.
Base: `6e4951f1214b7eef38718ce529140073aae40dc9`, branch `feat/full-persistence`.

The user accepted closing existing UoW and integrating its reviewed work into main.
Codex committed closing documents as5fdae774cd4e76fc66cd973eb749e2da090eb420 and
integrated committed main documentation as6e4951f. Production code, tests, SDK/dependencies
and scripts are unchanged relative to accepted d7a07b4. Main checkout's7 local user files
are backed up separately; do not touch that checkout.

## Exact assignment

This is verification only. Do not add, remove or simplify runtime behavior.
INF06 remains incomplete; no ownership design, INF07+, repository code or migrations.
Codex owns independent acceptance, commits, main integration and final cleanup.

Only tracked writable deliverable:
`docs/superpowers/reports/2026-10-10-unit-of-work-final-verification-antigravity.md`.
All other tracked files, including this plan, are read-only.
New temporary files only in ignored `.artifacts/uow-finalization/<new-run-guid>/`.
Preserve existing evidence and unresolved INF06 prototypes.
Do not commit, merge, push, switch branches or remove the existing worktree.

### 1. Validate and claim

Validate session/worktree/STOP, exact READY task ID and sequence. Claim RUNNING
under exclusive CreateNew writer.lock before writing the report or running gates.
Use the atomic file protocol. No agent CLI/API/UI automation or native model watcher.

### 2. Fresh verification of the integrated tree

Reuse the previously reviewed fail-closed runner:
`.artifacts/infrastructure-hardening/infra-05/run-gate-u.ps1`.
Read it before executing; copy into your own ignored run directory. Only adapt the
evidence run directory and both test filter variables to
`FullyQualifiedName~BrewBotApp.`, so ALL tests in each existing test project run.
Keep actual child exits/joins, discovery/theory multiplicity checks, namespace-aware
TRX validation, ownership capture and direct matching-server catalog verifier intact.
The catalog verifier is
`.artifacts/infrastructure-hardening/infra-04-c1/catalog-verifier/bin/Release/net10.0/CatalogVerifier.dll`.
Do not modify either retained original helper.

Run the adapted runner with a fresh32-character GUID RunId using:
`powershell -NoProfile -NonInteractive -File <own-runner.ps1> -RunId <guid>`.
Existing credentials load only from
`BREWBOT_TEST_ENV_FILE=D:/Projects/brewbotappfromscratch/.env`; never print contents.

The runner must perform one final Release build:
`dotnet build server/BrewBotApp.slnx -c Release -m`.
Then discovery with --no-build/--no-restore, and three independent test projects
concurrently with the same Release/net10.0 configuration:
Infrastructure.Tests, Postgres.IntegrationTests, RoundTrip.IntegrationTests.
Use `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`;
preserve collection locks. Record actual available CPU count (expected16), elapsed
times, all exact commands and known actual exit codes; never replace unknown with0.

Require full discovered test-name/theory-argument multiplicities to match actual TRX
results/counters, Completed summaries, zero failures/aborts/RunInfo errors. Do not
reuse yesterday's113 count as today's full-suite count or claim a filtered gate is full.

Prove real Npgsql/PostgreSQL tests, owned row-lock/atomicity behaviors and schema/model
round trips by naming passed cases and actual output. Retain existing schema checks
included by the unfiltered projects; do not claim manual catalog/model gates not run.

Always join all test/discovery children before cleanup. Capture exact run/PID/startticks,
lease/database/role/server identities and <=63-byte names. Cleanup only owned resources
using existing harness, then direct catalog absence verification on the matching server.
No global pool clearing or foreign process/database cleanup. Check STOP before starting
and at safe command boundaries. A failing or interrupted gate remains incomplete.

### 3. Report and stop

Report task ID, base/source commit, changed files, actual commands/results, full-suite
counts, CPU/concurrency/timing, fresh PostgreSQL evidence, cleanup, limitations and
retained paths/reasons. Preserve raw evidence needed for independent Codex acceptance;
remove only disposable step-owned extras. Do not delete evidence before acceptance.

State explicitly: existing base UoW behavior verified; cancellation-ignoring cleanup
ownership remains unresolved and is not fixed or proven by passing ordinary tests.
No new UoW complexity or repository behavior was introduced.

Run git diff --check and confirm only the assigned report is a tracked change.
Stop all commands/writes before RESULT with matching report_path,
outcome=completed/incomplete/blocked and commands_stopped=true. Release own lock, then
use the shared one-hour/poll10 wait procedure. Do not select another task.
