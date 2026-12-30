# P3-TELEGRAM-IDENTITY — resolve an existing sender, read only

Antigravity, feat/telegram-ai. Follow AGENTS.md and handoff, architecture, database, test-first,
C#, verification, review-and-cleanup rules. Scope: new TelegramIdentity* (or ITelegramIdentity*)
files only under server/src/BrewBotApp.Application/Communication/Telegram,
server/src/BrewBotApp.Infrastructure/Repositories and
server/tests/BrewBotApp.Infrastructure.Tests/Repositories, plus the assigned report.

## Boundary

Internal transport port for a trusted Telegram sender (positive Int64, not chat, display name,
message text, model input or a caller-selected owner). Not a public tool or webhook verifier.
Use spec §68 and schema module 01-identity. Return only linked UserId + IdentityId or null;
no distinguishable rejection reasons. No creation, rights grants, DI, schema changes, SDK,
inbox, logging of personal data or changes to existing reminder code.

Resolve via real EF and existing persistence conventions: invalid input short-circuits;
one async no-tracking scalar projection query per valid call with cancellation. Require exact
Telegram provider and invariant canonical decimal external ID, active identity and linked active
user with nonempty IDs, and current Allowed for this same numeric sender. Reject ambiguity.
Never authorize via admin, ChangedByUserId or stored chat; no cache, no error-as-success.

## TDD and evidence

Start with a failing linked-user assertion against a minimal denying stub. Cover invalid numbers,
large sender, unrelated owners, null/different chat, wrong provider, noncanonical keys, archived
records, absent/revoked/unrelated allowance, unlinked and ambiguous cases, cancellation and
no tracking/writes. Exercise implementation offline and verify actual Npgsql translation via
ToQueryString (filters, joins/projection, bounded results). No external calls or DB connections.

Use scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3identity/red
-FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramIdentity' -SkipFull;
final same focus -Phase final -OutDir .artifacts/p3identity/final without -SkipFull.
Record evidence per verification.md including RED assertion, final TRX counts and paths in
docs/superpowers/reports/2026-12-30-phase3-telegram-identity-antigravity.md.
No commit. Stop writes and commands before RESULT, continue file wait.

Prior acceptance: 451d4f4, 141 focused / 1877 Application / 3784 Infrastructure passed;
removed temporary .artifacts/p3slash, kept durable report.
