# Phase 2 | measurement persistence guards and correction row mapping
Reviews a8c535b52942 #3-4 and c7b7fcad30d3 #4 confirmed at reviewed revisions and dccdffa.
Authority: docs/superpowers/specs/2026-12-14-brew-measurements-and-actual-results-design.md,
accepted history/replay and writer rules. Follow AGENTS.md GEMINI.md.
Allowlist under server/src/BrewBotApp.Infrastructure/Repositories/:
BrewActualResultWriter.Inputs.cs, BrewMeasurementWriteRepository.Corrections.cs,
MeasurementCorrectionRowFactory.cs (new internal static pure helper),
BrewMeasurementWriteRepository.Revisions.cs (record equality only).
Under server/tests/BrewBotApp.Infrastructure.Tests/Repositories/:
BrewMeasurementWriteSqlTranslationTests.cs, BrewActualResultWriterCorrectionsTests.cs,
BrewMeasurementWriteCorrectionTests.cs, BrewMeasurementWriteHistoryTests.cs.
Report docs/superpowers/reports/2026-12-23-measurement-persistence-guards-antigravity.md.
1. Test-first extract existing SELECT guard unchanged and demonstrate behavioral RED:
last unaliased confirmation_callback_digest and confirmation_source_message_id at end
of list before FROM incl newline and quoted identifiers. Then fix shared assertion
for both history and evidence SQL. Keep alias and comma controls, length/IS NULL/GUID
comparisons permitted; test direct projections caught vs legitimate derived fields.
Do not expose raw evidence. No SQL or query production edits.
2. Preserve narrow distinct typed sources for snapshot construction; replace hand-written
AreSnapshotsEqual comparison with sealed BrewObservationSnapshot record value equality
after checking equivalence of all 19 fields incl nullable timestamp, calibration, offset
unit, device, notes. Preserve UTC conversion, null/error and ordering behavior.
3. Share pure outcome -> MeasurementCorrectionRow construction across both paths,
explicit ID/owner/session/time plus outcome; no new GUID in factory. Preserve both
revision identity checks in writer, DTO creation, caller-owned registration and audit.
Prove actual available and unavailable correction values, reason, identity, OG provenance,
formula and creation time via public behavior. Retain mismatch rejection. For refactoring,
baseline green plus characterization then green; never fake RED or weaken checks.
No schema, tool, behavior, UoW, unrelated changes, commits or integration runs.
Base 65feff4501adf26f6c3eea69ad9c12c18fb573b7. Follow AGENTS.md and GEMINI.md. Final gates:
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory <unique> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
One final build after last edit. No affected GET or schema, no integration or DB runs.
Capture stdout/stderr under .artifacts/guards-477/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
