# P3-TELEGRAM-REPLIES — plain Russian text for verified slash results

Antigravity feat/telegram-ai. Handoff, architecture, C#, test-first, verification,
review-and-cleanup. Only server/src/BrewBotApp.Infrastructure/Telegram/TelegramSlashReply*.cs
and server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramSlashReply*.cs. Report
docs/superpowers/reports/2026-12-30-phase3-telegram-replies-antigravity.md.
No new dependencies, host, DI, DB, model, external services, sending or delivery policy.

Internal pure TelegramSlashReplyFormatter.TryFormat(Guid expectedInboxId,
BrewDaySlashRouteResult? result) -> string? for already verified processor output.
No reply on empty/mismatched outer/inner correlation, NotACommand, denied/auth, unsupported
update, inconsistent variant or missing data. Unsupported slash -> concise list /status,
/timers, /stock. Query/application failures -> generic unavailable (no details).
Render only typed outcomes, never arbitrary ReplyText, errors, stack, internal IDs or traces.
Plain text only, no parse mode. No authority to deliver implied. Keep compact and readable.
- SessionSelectionRequired: ask which brew session to use. Status: localized stage,
  completed/total, current and next steps by name, remaining seconds when present,
  explicit overdue (not completion); no fabricated time. Unknown codes use neutral labels.
- Timers: UTC as-of and next due times explicitly labelled UTC, localized kind, due flag,
  distinguish forecast (virtual) from persisted reminder. Preserve order; show partial page
  and total, human empty state only for truly empty. No claims about sent notifications.
- StockDetailed: item name and exact decimal amount (stable Russian decimal separator,
  no rounding even tiny values), supplied unit, package count. No adding across units.
  Distinguish empty and partial. Never use canonical or package IDs for display.
- Normalize untrusted names/units to single-line plain text, neutralize controls/bidi,
  avoid broken Unicode. Bound output to <=4096 UTF-16 units, no sliced amounts/units or
  dangling surrogate. Omit overflowing rows with explicit truncation notice. Ensure
  dangerous line breaks cannot forge another row. No silent empty on truncation.
TDD behavioral RED -> focused tests all branches, partials and large Unicode fixtures,
correlation mismatches, no diagnostic leakage, cultures and exact amounts. Demonstrate actual
processor -> formatter using existing test patterns if possible without large duplicate harness.
scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3reply/red -FocusedProject infra
-FocusedFilter 'FullyQualifiedName~TelegramSlashReply' -SkipFull; final -Phase final
-OutDir .artifacts/p3reply/final focus FullyQualifiedName~Telegram without -SkipFull.
Report tests_final, RED, TRX, limitations, cleanup; relative links. No commits; stop all
writes and commands before RESULT. Resume scripted wait.
Prior a22b3c3: 491 focused, 1961 Application, 4284 Infrastructure, 6 PG passed; p3update
gates removed, exact PG cleanup confirmed and evidence retained.

## Correction 1

Two display issues in reviewed formatter. Add behavioral RED for each before fixing:
- Current partial stock and timer headers claim "показано: X–Y" from full input page
  even when length cap drops some or ALL rows. Preserve page range and total, but label
  it as the source page (e.g. "страница: X–Y из N") rather than claiming all shown, or
  give accurate rendered counts. Exercise nonzero offset + huge first stock row, and
  partial timers truncated by 4096. Preserve truncation marker and bounded whole rows.
- BrewSessionProgressReadRepository clamps RemainingSeconds to zero after deadline.
  Actual overdue case must say "просрочено", not "просрочено (осталось 0 с)".
  Prefer overdue flag over conflicting nonnegative remaining time. Keep non-overdue
  zero distinguishable. Exercise actual clamped case and control.
Same scope, gates and STOP rules; fresh .artifacts/p3replyc1/red and final. New report
docs/superpowers/reports/2026-12-30-phase3-telegram-replies-c1-antigravity.md.
