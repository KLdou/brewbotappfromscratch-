# P2-CANCEL-1-2 — Antigravity Report

- **Task:** `P2-CANCEL-1-2` (`feat/application` @ `938ed5a`, reviewed SHA `997868254e11` #2 / `BRE-18`)
- **Outcome:** `completed` | **`tests_final`:** `true` | **`commands_stopped`:** `true`

## Independent Verification & Implementation Summary (`1.2` P1)

- Verified against `997868254e11`, `HEAD`, BRE-18 spec, `fermentation-packaging-completion.md`, and `BrewSessionUsageConfirmation`: previously `CancelSessionAsync` accepted `ConfirmCancellation = true` directly without trusted proof and did not detect consequence drift (e.g. reservation remaining change) when `BrewSession.ConcurrencyVersion` stayed unchanged.
- **Application contracts:** Added trailing nullable `ConfirmedPreviewHash = null` to `CancelBrewSessionCommand`/`PreparedCancelBrewSession` and `CancellationPreview = null` to `CancelBrewSessionResult`; added `BrewSessionCancellationPreview`, `BrewSessionCancellationConfirmation`, `IBrewSessionCancellationConfirmationContext`, and `UnavailableBrewSessionCancellationConfirmationContext`. `BrewSessionPostBrewCommands.CancelSessionAsync` rejects malformed non-64-lower-hex digests and `preview + hash` as `InvalidRequest("ConfirmedPreviewHash")` while allowing `null` hash through for legacy v1 replay. `BrewSessionCancelRequestHash` preserves v1 hash byte-for-byte when `ConfirmedPreviewHash == null` and uses domain-separated `"BrewSessionCancel:v2"` with digest when present.
- **Infrastructure & repository:** Registered `IBrewSessionCancellationConfirmationContext` with `TryAddScoped` in `DependencyInjection.cs` and injected optional parameter in `BrewSessionPostBrewWriteRepository`. Preview runs `AsNoTracking` (preserving dirty guard) and returns canonical SHA-256 `BrewSessionCancelPreview:v1` (`PreviewHash`, `IssuedAtUtc`, `ExpiresAtUtc`, 30m UTC micros) binding owner, session/plan IDs/status/versions, explicit inputs (`Reason`, `Notes`, explicit `CancelledAt` — absence stable), non-void usages, active reservations, open equipment uses, and warnings. Confirm validates replay first (preserving legacy v1 & v2 replay without live context and key conflict precedence), verifies stale tracked entities (`VerifyCancellationFactsNotStaleAsync`), validates trusted confirmation context/actor/source (`ConversationMessageRow` `User`+`Text`/`VoiceTranscript`+session OR copied 32-byte `CallbackDigest`)/commit key/30m lifetime/fresh recomputed digest, persists confirmation fields on `DomainOperationRow`, and rechecks expiry after `SaveChangesAsync` before `CommitAsync` (disposing/rolling back transaction without `RollbackCleanAsync` on expiry).
- Synced `docs/agent-tools/sessions/fermentation-packaging-completion.md` and updated positive callers in `BrewSessionPostBrewCommandsTests`, `BrewSessionPostBrewWriteReplayTests`, `BrewSessionPostBrewAutoRecalculationTests`, and `BrewSessionSlice7CDatabaseTests` (build verified) with real preview/proof.

## Changed Files

- Application: `BrewSessionCancellationConfirmation.cs`, `IBrewSessionCancellationConfirmationContext.cs`, `UnavailableBrewSessionCancellationConfirmationContext.cs`, `Models/Results/BrewSessionCancellationPreview.cs`, `Models/Results/CancelBrewSessionResult.cs`, `Models/Commands/CancelBrewSessionCommand.cs`, `Models/Commands/PreparedCancelBrewSession.cs`, `Commands/BrewSessionCancelRequestHash.cs`, `Commands/BrewSessionPostBrewCommands.cs`
- Infrastructure: `DependencyInjection.cs`, `Repositories/BrewSessionPostBrewWriteRepository.cs`, `Repositories/BrewSessionPostBrewWriteRepository.Terminal.cs`, `Repositories/BrewSessionPostBrewWriteRepository.CancellationConfirmation.cs`
- Tests & docs: `BrewSessionPostBrewCommandsTests.cs`, `BrewSessionPostBrewWriteReplayTests.cs`, `BrewSessionPostBrewAutoRecalculationTests.cs`, `BrewSessionPostBrewCancellationConfirmationTests.cs`, `BrewSessionSlice7CDatabaseTests.cs`, `docs/agent-tools/sessions/fermentation-packaging-completion.md`

## Verification Evidence

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `MaxCpuCount=0`, `MaxParallelThreads=0`, `CONCURRENT_WALL=68.96s`.

- **RED (unchanged production):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/cancel12/red -Phase red -SkipStyle -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrew'` -> build exit 0 (46.68s, 0W/0E); focused exit 1 (10.42s, 49 passed / 2 failed / 0 skipped — direct `ConfirmCancellation = true` without proof and preview + reservation drift without session version change; TRX: `.artifacts/cancel12/red/trx-focused/focused.trx`).
- **Final retries:** `.artifacts/cancel12/final` (5 test compile errors fixed), `.artifacts/cancel12/final-2` & `final-3` (1 test fixture null string in `BuildCancellationPreview` fixed via `WriteNullableString`).
- **Final (passing):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/cancel12/final-4 -Phase final -Format -FocusedProject both -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrew'` -> exit 0, `ALL_PASSED=True`, `tests_final_candidate=True` (summary: `.artifacts/cancel12/final-4/summary.json`, env: `.artifacts/cancel12/final-4/env.txt`).
  - Style & build: `tool-restore` 0 (0.38s), `dotnet-format` 0 (35.97s), `csharpier` 0 (1.44s), `check-style` 0 (42.16s), `diff-check` 0 (0.08s), `build` 0 (18.75s, 0W/0E, includes `BrewBotApp.Postgres.IntegrationTests`).
  - `focused-app` (`BrewSessionPostBrew`): Completed, 6/6 passed, 0 failed, 0 skipped, 3.26s, exit 0 (`.artifacts/cancel12/final-4/trx-focused-app/focused-app.trx`).
  - `focused-infra` (`BrewSessionPostBrew`): Completed, 72/72 passed, 0 failed, 0 skipped, 9.9s, exit 0 (`.artifacts/cancel12/final-4/trx-focused-infra/focused-infra.trx`).
  - `app` (`Application.Tests`): Completed, 1304/1304 passed, 0 failed, 0 skipped, 4.29s, exit 0 (`.artifacts/cancel12/final-4/trx-app/app.trx`).
  - `infra` (`Infrastructure.Tests`): Completed, 3308/3308 passed, 0 failed, 0 skipped, 66.79s, exit 0 (`.artifacts/cancel12/final-4/trx-infra/infra.trx`).

## Cleanup, Limitations & Stop Confirmation

- Retained `.artifacts/cancel12/{red,final,final-2,final-3,final-4}` for Codex review. No staging, commit, push, schema, or live DB operations performed; unrelated files preserved.
- Offline verification only; `BrewSessionSlice7CDatabaseTests` build-verified without mutating live PostgreSQL per plan and targeted integration policy.
- Confirmed: all task writes and commands have stopped prior to publishing `RESULT`.

## Codex acceptance

Verified #1.2 against BRE-18 and the two RED failures (direct confirmation and reservation
drift). Reviewed replay compatibility and proof validation, final-4 exits, build, style and
TRX: focused 6 + 72, offline Application 1304 and Infrastructure 3308 passed. PostgreSQL
fixture compiled only. Track expiry during the implicit final EF flush separately with #35.2/#56.2.
