# P3-TELEGRAM-PG — disposable PostgreSQL proof

Antigravity, feat/telegram-ai. User explicitly authorized targeted Telegram Inbox
and access tests ONLY on disposable PostgreSQL databases with cleanup only of
resources created by this run. No persistent GET, application or legacy DB; no live
Telegram. Apply handoff, verification, test-first, database, C#, review-and-cleanup.
Only new server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramInbox*.cs
and docs/superpowers/reports/2026-12-30-phase3-telegram-pg-antigravity.md. No production,
schema or shared harness edits. Test-only proof of existing behavior, no artificial RED.
Keep tests focused, share small helpers. If a real defect appears, retain failing proof
and report it, do not change production or weaken constraints.

- Existing owned fixture, real Npgsql, isolated contexts, fresh reads. Race same BotKey +
  UpdateId inserts with distinct IDs/payloads: exactly one winner, one 23505 on the exact
  uq_telegram_inbox_delivery constraint, winner body unchanged. Other bot same update allowed.
- Two independently loaded copies both TryClaim via TelegramInboxLeaseTransitions before
  competing saves: one winner, one DbUpdateConcurrencyException, persisted version/attempts
  once. Bound waits and avoid barrier deadlocks. Use winning fence, real
  TelegramIdentityReadRepository with active allowed sender to TryBind; persist, reload.
  Take over at expiry, old worker cannot replace new state; original owner preserved.
- Revoke allowance in a separate scope; same resolver must now deny. Reject with current
  fence and verify terminal state, no new claim. Cover unlinked and archived denial. No
  hand-rolled resolver or lease algorithms; no claims about end-to-end transport.

Follow exact owned runner procedure in 2026-12-29-ntf-pg.md Evidence section, replacing
filter with FullyQualifiedName~TelegramInbox and output root with .artifacts/p3tgpg/.
Only this targeted Postgres.IntegrationTests suite, Release solution build once after
last edit, no unrelated suites. Keep redacted commands, TRX, timings, exit, ownership
and finally cleanup report (check HasFailures and Findings). Never print secrets. No
global pool cleanup. Report tests_final accurately per verification.md including skipped
gates. No commits. Stop all commands and writes before RESULT; resume scripted wait.
