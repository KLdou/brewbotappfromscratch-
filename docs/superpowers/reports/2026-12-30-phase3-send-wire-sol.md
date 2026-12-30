# P3-SEND-WIRE — Offline Telegram Bot API codec

`feat/telegram-ai` · Implementation started at `3c4a91f` · Native Sol

## Scope

- `TelegramSendMessageCodec.cs` encodes exactly `chat_id`, `text`, and disabled
  `link_preview_options` as UTF-8 JSON. It rejects invalid bot, correlation,
  private chat and text inputs without reporting their values. The worker's
  existing text validation moved unchanged to `TelegramPlainTextSendRequest`.
- The decoder confirms a send only for HTTP 200 and explicit successful evidence
  of a positive message ID bound to the expected private chat. It requires unique
  recognized properties (including escaped names), accepts unknown fields, and
  bounds parsing to 64 KiB and depth 16. Any other result is `Ambiguous` without
  response details; it is never classified for retry here.
- `TelegramSendMessageCodecTests.cs` covers wire shape, exact Unicode and escaping,
  request validation and redaction, successful and adversarial envelopes, duplicate
  keys, and malformed or oversized input. Implemented against Codex's reviewed
  [Telegram Bot API `sendMessage` contract](https://core.telegram.org/bots/api#sendmessage).

## Verification

```powershell
./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3wire/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramSendMessageCodec' -SkipFull
./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3wire/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'
```

- Codec RED: 44 passed / 6 failed / 0 skipped, 4.09 s, exit 1. The scaffold emitted
  no body, did not reject invalid requests, and did not confirm valid responses.
  Evidence: `.artifacts/p3wire/red/focused.log`; baseline build passed in 15.35 s.
- Final solution build: passed, 12.97 s, exit 0, no warnings or errors.
- Telegram focused: 636 passed / 0 failed / 0 skipped, 11.02 s, exit 0.
- Application full: 1,961 passed / 0 failed / 0 skipped, 5.54 s, exit 0.
- Infrastructure full: 4,434 passed / 0 failed / 0 skipped, 63.33 s, exit 0.
- Release, 16 logical CPUs; runner max CPU/xUnit threads set to 0. The full test
  projects ran concurrently (63.32 s wall). Both gates completed without a stop or
  timeout. CSharpier and staged/unstaged whitespace checks passed.

## Evidence and handoff

Both ignored evidence directories retain `summary.json`, environment, Git status,
step logs/exit codes/timings, and named TRX files. No HTTP adapter, token handling,
registration, credentials, logging, or live Telegram/PostgreSQL checks were added.
No database resources required cleanup. Nothing was staged or committed. Commands
and writes stopped.
