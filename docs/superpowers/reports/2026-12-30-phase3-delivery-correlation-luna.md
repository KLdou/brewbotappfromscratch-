# P3-DELIVERY-CORRELATION — internal Telegram delivery correlation

- Task: carry the validated original `snapshot.InboxId` on each internal plain-text send request. Only the two assigned Infrastructure files, the assigned worker test file, and this report were changed.
- Request contract: `CorrelationId` is required init-only and documented as internal correlation, not part of the Bot API payload or headers. The worker copies `snapshot.InboxId` directly for each send attempt. The custom `ToString()` remains redacted and no logging, DI, transport, or external call was added.
- Tests: existing success asserts the request correlation; existing redaction test asserts the inbox ID is absent from request `ToString()`; reclaim test proves attempts use lease tokens 1 and 2 while both requests retain the original inbox ID. Existing plain-text/control assertions remain.

## Verification

- RED command: `./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3corr/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramReplyDeliveryWorker' -SkipFull` — intentional focused failure, exit 1; 31 executed, 29 passed, 2 failed, 0 skipped (6.78s). Both failures observed `Guid.Empty` instead of the inbox ID in success/reclaim; build passed (17.44s). Red TRX: `.artifacts/p3corr/red/trx-focused/focused.trx`.
- Final command: `./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3corr/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'` — all passed, exit 0; Release build 12.84s (0 warnings/errors), focused Telegram 586/586 (11.85s), Application 1961/1961 (9.26s), Infrastructure 4384/4384 (71.39s); concurrent full-suite wall 71.39s. CPU count 16; max CPU and xUnit parallel threads 0.
- Final TRX: `.artifacts/p3corr/final/trx-focused/focused.trx`, `trx-app/app.trx`, and `trx-infra/infra.trx`; each completed with executed > 0 and zero failures/skips. `.artifacts/p3corr/final/summary.json` reports `all_passed=true`, `stopped=false`, `timed_out=false`.
- `git diff --check` passed. All logs, TRX, exit codes, elapsed files, and summaries remain under `.artifacts/p3corr/`; no cleanup was needed. No DB, network, or external calls. No staging or commit. `.agent-exchange/STOP` was absent. All commands completed and stopped; report write is complete.
