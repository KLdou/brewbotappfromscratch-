# ER-GET-CLEANUP — S2-032.02

Antigravity, feat/telegram-ai. Handoff, C#, test-first, database, verification, review-and-cleanup.
Only server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadProvisioningReadyTransition.cs
and optional ReadProvisioningCleanupException.cs in same folder,
server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadProvisioningReadyTransitionTests.cs,
docs/superpowers/reports/2026-12-30-phase3-get-cleanup-antigravity.md.

Today an exception thrown by cleanup after verified in-flight non-Ready provisioning
failure replaces the primary error. Test first with AclConfigured temp fixture. Cover
synchronous throw and faulted task compactly. Verify one cleanup, no save/Failed rewrite,
unchanged durable stage, exact original exceptions in order. Adapt review suggestion:
typed internal AggregateException subclass with neutral fixed Message and ToString
(no inner error text in CLI output; test using sentinel strings). Keep InnerExceptions
available for protected diagnostics. Catch only around the verified non-Ready cleanup call
at ~159. No changes for Ready retention, incomplete outcomes or identity checks.
Offline only, per-test temporary files, no real registry or DB. No external patch application.
scripts/run-task-gates.ps1 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReadProvisioningReadyTransitionTests'
-Phase baseline -OutDir .artifacts/ergetcleanup/red -SkipFull then -Phase final
-OutDir .artifacts/ergetcleanup/final without -SkipFull. Report tests_final, RED and TRX evidence.
Stop all commands/writes before RESULT, no commits; resume scripted file wait.

Prior 369d297: selected /status and /timers verified; 21 focused, 1961 Application and
4032 Infrastructure passed. Removed reviewed p3chat gates.
