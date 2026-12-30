# P3-TELEGRAM-UPDATE Antigravity Report

- **Task**: `P3-TELEGRAM-UPDATE` — authenticated transport Update to quarantine
- **Plan**: [2026-12-30-phase3-telegram-update.md](../plans/2026-12-30-phase3-telegram-update.md)
- **Branch**: `feat/telegram-ai`
- **Outcome**: `completed`
- **tests_final**: `true`

## Files Created / Modified (In Scope Only)
- [TelegramPrivateTextUpdateReceiver.cs](../../../server/src/BrewBotApp.Infrastructure/Telegram/TelegramPrivateTextUpdateReceiver.cs) (new: internal singleton receiver and strict `Utf8JsonReader` parser)
- [TelegramSlashServiceCollectionExtensions.cs](../../../server/src/BrewBotApp.Infrastructure/Telegram/TelegramSlashServiceCollectionExtensions.cs) (modified: `TryAddSingleton<TelegramPrivateTextUpdateReceiver>()` in `AddTelegramSlashReads` only)
- [TelegramPrivateTextUpdateReceiverTests.cs](../../../server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramPrivateTextUpdateReceiverTests.cs) (new: offline unit tests, 115 test cases)
- [TelegramSlashScopeDatabaseTests.cs](../../../server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/TelegramSlashScopeDatabaseTests.cs) (modified: added 2 Update quarantine/replay/unsupported PG tests reusing `BuildSlashProvider`)
- [2026-12-30-phase3-telegram-update-antigravity.md](2026-12-30-phase3-telegram-update-antigravity.md) (new)

No DI activation, SDK, network, host, config, model, schema, raw payload persistence, processor dispatch, reply release, shared harness, or git commit changes were made.

## Implemented Behavior
- Internal sealed `TelegramPrivateTextUpdateReceiver(IServiceScopeFactory)` registered as singleton only via opt-in `AddTelegramSlashReads`.
- `TryReceiveAsync(string botKey, ReadOnlyMemory<byte> utf8Update, CancellationToken = default) -> Task<TelegramInboxReceiveReceipt?>` validates server `botKey` via `TelegramInboxLockedRow.ValidateBotKey` and honors cancellation before parsing and again before opening a scope.
- Synchronous strict `Utf8JsonReader` parsing (`AllowTrailingCommas = false`, `CommentHandling = Disallow`, default `MaxDepth = 64`) enforces single JSON root object with exact keys `update_id` (non-negative `Int64`, rejecting leading `-` including `-0`, floats, scientific notation, and overflow) and `message` object, rejecting trailing tokens, BOM, comments, and ambiguous multiple events.
- Interprets direct `message.message_id > 0`, `message.chat` (`id > 0`, `type == "private"` ordinal), `message.from` (`id > 0`, `is_bot` strictly `false`), positive matching `chat.id == from.id`, and direct `message.text` (non-blank, no NUL, exact whitespace preserved). Rejects duplicate decoded property names (literal and Unicode-escaped) in all four interpreted objects, malformed UTF-8 / lone surrogates in consumed strings and interpreted object property names, wrong token kinds, and all 13 excluded alternate contexts (`sender_chat`, `business_connection_id`, `sender_business_bot`, `guest_query_id`, `message_thread_id`, `direct_messages_topic`, `is_topic_message`, `ephemeral_message_id`, `receiver_user`, `edit_date`, `via_bot`, `forward_origin`, `is_from_offline`) regardless of value.
- Normal optional metadata (e.g., `date`, `entities`, names, usernames, language, `reply_to_message`, `quote`) is safely skipped via `TrySkip` and never interpreted as sender/text. Invalid/unsupported payloads return `null` with no scope and no logging.
- Valid payloads open one fresh `await using` async scope, invoke `ITelegramInboxReceiver.ReceiveAsync` once with server `botKey` and owned `TelegramInboxReceiveRequest`, dispose the scope in all outcomes, and propagate persistence errors and cancellation directly.

## Behavioral RED Evidence (Stub Returning `null`)
- Offline RED (`scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3update/red2 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramPrivateTextUpdate' -SkipFull`): `diff-check` (`0.25s`), `diff-check-staged` (`0.21s`), `git-status` (`0.22s`), `build` (`25.13s`, `0` warnings / `0` errors) exit `0`; `focused`: `Failed`, `110/115` passed (DI reflection + 109 invalid-payload null checks), `5` failed behaviorally, `0` skipped, `4.49s`, exit `1` ([focused.trx](../../../.artifacts/p3update/red2/trx-focused/focused.trx), [summary.json](../../../.artifacts/p3update/red2/summary.json)).
- Owned PG RED (`FullyQualifiedName~TelegramSlashScope`, `--no-build --no-restore`, `BREWBOT_TEST_ENV_FILE` set to repo `.env`, redacted, run `9fefe718ebb04815a5121964361acfb9`): `Failed`, `5/6` passed (4 pre-existing + unsupported update null check), `1` failed behaviorally (`Assert.NotNull()` on quarantine/replay/process test), `0` skipped, `15.557s`, exit `1` ([telegram-slash-scope-red.trx](../../../.artifacts/p3updatepg/red-9fefe718ebb04815a5121964361acfb9/trx/telegram-slash-scope-red.trx), [test.exit.txt](../../../.artifacts/p3updatepg/red-9fefe718ebb04815a5121964361acfb9/test.exit.txt)); cleanup exit `0` (`0.174s`, `HasFailures: false`, `Findings: []`, [cleanup-report.json](../../../.artifacts/p3updatepg/red-9fefe718ebb04815a5121964361acfb9/cleanup-report.json)).

## Final Verification Evidence (`tests_final=true`, No Edits After Final Build)
- **CPU / Concurrency**: `16` logical CPUs; `Release` solution build (`-m`, `0` warnings / `0` errors); `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; concurrent `Application.Tests` + `Infrastructure.Tests` wall `67.6s`.
- **Offline final gate** (`scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3update/final2 -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram'`): `diff-check` (`0.25s`), `diff-check-staged` (`0.21s`), `git-status` (`0.22s`), `build` (`36.87s`, `0` warnings / `0` errors) exit `0`; `all_passed=True`, `tests_final_candidate=True` ([summary.json](../../../.artifacts/p3update/final2/summary.json)).
  - `focused` (`Infrastructure.Tests`, `FullyQualifiedName~Telegram`): `Completed`, `491/491` passed, `0` failed, `0` skipped, `11s`, exit `0` ([focused.trx](../../../.artifacts/p3update/final2/trx-focused/focused.trx)).
  - `app` (`BrewBotApp.Application.Tests`): `Completed`, `1961/1961` passed, `0` failed, `0` skipped, `6.81s`, exit `0` ([app.trx](../../../.artifacts/p3update/final2/trx-app/app.trx)).
  - `infra` (`BrewBotApp.Infrastructure.Tests`): `Completed`, `4284/4284` passed, `0` failed, `0` skipped, `67.61s`, exit `0` ([infra.trx](../../../.artifacts/p3update/final2/trx-infra/infra.trx)).
- **Owned PG final gate** (no rebuild, `--no-build --no-restore`, `BREWBOT_TEST_ENV_FILE` set to repo `.env`, redacted, run `ce118d89b64f45e2a8909792dd863925`):
  - `dotnet test server/tests/BrewBotApp.Postgres.IntegrationTests/BrewBotApp.Postgres.IntegrationTests.csproj --filter 'FullyQualifiedName~TelegramSlashScope' --framework net10.0 -c Release --no-build --no-restore` -> `Completed`, `6/6` passed, `0` failed, `0` skipped, `15.593s`, exit `0` ([telegram-slash-scope-final.trx](../../../.artifacts/p3updatepg/final-ce118d89b64f45e2a8909792dd863925/trx/telegram-slash-scope-final.trx), [test.exit.txt](../../../.artifacts/p3updatepg/final-ce118d89b64f45e2a8909792dd863925/test.exit.txt), [test.elapsed.txt](../../../.artifacts/p3updatepg/final-ce118d89b64f45e2a8909792dd863925/test.elapsed.txt)).
  - `BrewBotApp.TestSupport.dll cleanup --report ...` (in `finally`, exact run only, no global pool cleanup) -> exit `0` (`0.210s`, `HasFailures: false`, `Findings: []`, [cleanup-report.json](../../../.artifacts/p3updatepg/final-ce118d89b64f45e2a8909792dd863925/cleanup-report.json), [cleanup.exit.txt](../../../.artifacts/p3updatepg/final-ce118d89b64f45e2a8909792dd863925/cleanup.exit.txt), [cleanup.elapsed.txt](../../../.artifacts/p3updatepg/final-ce118d89b64f45e2a8909792dd863925/cleanup.elapsed.txt)).
  - Ownership dir `.artifacts/owned-test-databases/` has `0` leftover run-owned markers (only pre-existing `resource-gates/`).

## Prior Attempts, Limitations & Confirmation
- Prior offline RED `.artifacts/p3update/red` failed to compile (15 raw-string/collection-expression syntax errors in [TelegramPrivateTextUpdateReceiverTests.cs](../../../server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramPrivateTextUpdateReceiverTests.cs)); fixed and re-run as `red2`.
- Prior offline final `.artifacts/p3update/final` failed to compile (2 errors: `Utf8JsonReader` 3-arg overload expects `ReadOnlySequence<byte>`); switched to 2-arg `ReadOnlySpan<byte>` overload and re-run as `final2`.
- In PG RED run `9fefe718ebb04815a5121964361acfb9`, the outer PowerShell script threw after `finally` cleanup due to a helper name typo (`Get-RedactedText` vs `Write-RedactedLog`); raw logs were subsequently redacted via `Write-RedactedLog` and deleted, and cleanup/TRX files were preserved.
- Skipped/unselected gates per plan: unfiltered `Postgres.IntegrationTests`, `RoundTrip.IntegrationTests`, `Get.IntegrationTests`, `BrewingCalculations.Tests`, persistent GET DB, live Telegram, and pre-commit code-style formatting (`scripts/check-code-style.ps1`).
- No source/test/build-input edits occurred after the final offline and PG gates. All task writes and commands stopped prior to publishing `RESULT`.
