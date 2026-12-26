# P2-GET-ANALYSIS-PREPARE | separate session-analysis-v1 database preparation

User approved one SEPARATE persistent test GET DB only. This step implements and
unit tests offline preparation tooling. Codex alone will execute after acceptance.
Do not connect to a DB or access real settings, registry or credentials. No switch.
Read AGENTS, GEMINI, collaboration/file protocol, targeted integration policy,
the session-analysis-v1 plan/report and ReadFixtureProfiles.md. No commits.
Allowed under server/tests/BrewBotApp.TestSupport:
- Program.cs (exact command dispatch and usage only)
- Postgres/Reads/SessionAnalysisGet{Commands,Guard,Paths,Maintenance}.cs and
  Postgres/Reads/SessionAnalysisGetMaintenance.md
- Postgres/Reads/ActualResultGetGuard.cs ONLY to extract reusable explicit profile
  overload of RequireMatchingReadyRegistryEntry; preserve existing callers, tests.
Also server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGet{Command,Guard,Maintenance}Tests.cs
and docs/superpowers/reports/2026-12-26-get-analysis-prepare-antigravity.md.
Behavior / required RED tests with fake injection and dedicated temp paths:
- Only prepare-session-analysis-get --env-file ./.env (root ignored untracked .env).
  No path selection, refresh, activation or rollback; reject invalid/extra args,
  env overrides, off-root/reparse/tracked paths and collisions before side effects.
  Reuse ActualResultGetPaths root, path checks, ReadSettingsPublisher guards,
  ActualResultGetGuard and ActualResultGetReader. Fixed new target under
  .artifacts/persistent-get-databases/session-analysis-v1/.env.get-tests.local.
  Never write root .env*, active A, actual-results-v1 settings, backup, existing
  resources or prior registry entries. No broad cleanup, no new database implementation.
- Under shared ReadLifecycleLock, revalidate paths and states. Fail closed on
  unfinished registry or pending predecessor recovery. Require A actual-results-v1
  explicit/effective settings match, Ready registry with exact identity/nonce/OIDs,
  manifest and SELECT-only live preflight. Ensure bytes unchanged before/after.
  Verify fixed B profile, schema, migrations vs assembly, exact table set and
  fixture/source identity before provisioning. Never derive expected from live.
- Existing B must validate all bytes/identity/profile/registry/live in place, distinct
  generation/nonce/db/role and OIDs on same server as A, no reprovision. Reject
  target mismatch, unexpected files, unlinked Ready session-analysis generation,
  stale or ambiguous state. Never silently create a second DB after interruption.
- Only for absent B with no session-analysis generation, use TestDatabaseSettings
  from explicit root env file and ReadTestDatabaseProvisioner internal overload
  with B manifest/profile + SessionAnalysisGetSeed, A expectedServerIdentity,
  shared registry, skipBroadRecovery=true, acquireLifecycleLock=false while
  locked. PrepareAsync(refresh:true) creates only a NEW generation, requireAbsent.
  Guard against interrupted publication using exact registry state or scoped marker.
  Verify returned vs published vs registry vs live B; distinct same-server check
  and revalidate A on success. No raw SQL, no operations on any existing DB
  except SELECT checks. Retain evidence on failure, no manual drop/cleanup.
- Test new generation, reuse, all negative boundaries incl wrong admin server guard
  wiring, cancellation, lock contention, bytes changed, registry/identity mismatch,
  partial publishing, no old resource changes. No secrets/raw exception text in
  diagnostics. Document separate prepare and child-only BREWBOT_TEST_READ_ENV_FILE
  GET usage, stale state recovery and limitations. No testing actual DB in this step.
Pin B fixture SHA-256 755b9574feb8e94c649e9f5e96be7d4b5546a184fca9a205e6608543fd57911c.
Preserve 36 tables incl empty ledger. Reuse existing profile loading/matches.
Respect unrelated AGENTS.md/GEMINI.md edits; no edits to these files.
Use Context7 first for library questions. Build Release with bare -m before RED:
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --filter FullyQualifiedName~SessionAnalysisGet --logger trx --results-directory <unique-red> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0

## Gates
Use separate unique log/TRX paths under .artifacts/get-analysis-prepare-591/. Record actual
behavioral RED before implementation (not compilation/setup), exact filtered
commands and counters, then GREEN. Stop commands/writes before RESULT; scripted wait.
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
Run both next commands concurrently (separate unique results paths):
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory <unique-app> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory <unique> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
One final build after last edit. Test-only offline tooling; no production or schema changes, no integration or DB runs.
Capture stdout/stderr under .artifacts/get-analysis-prepare-591/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
