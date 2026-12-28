# P2-PACKAGING-583-L1 — Luna implementation report

## Outcome

- Implemented 58.3 and 1.4 only, on `feat/application` at starting `HEAD 91548f4`.
- Exact historical `500.0000004 ml` is preserved through Application normalization and request hashing. Infrastructure accepts it only after the existing operation lookup finds the matching operation and its packaging audit validates against the unchanged request. The exact audited decimal is replayed with clean rollback and no save.
- Non-replay packaging commands are checked again in Infrastructure for the normal six-decimal precision rule; invalid direct prepared commands return `InvalidRequest(Entries)` and roll back cleanly. Values rounding to zero remain invalid in Application and Infrastructure.
- Completion now emits `MissingPackagedVolume` unless a `PackagedVolume` measurement is selected; packaging batches/dates do not suppress it. Tests cover multiple dates, a positive selection, and replay retaining the original warning after a later packaging entry.

## Changed files

- `server/src/BrewBotApp.Application/BrewSessions/BrewSessionPostBrewValidation.cs`
- `server/src/BrewBotApp.Application/BrewSessions/Models/Commands/PreparedRecordBrewPackaging.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionPostBrewWriteRepository.Packaging.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionPostBrewWriteRepository.Terminal.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionPostBrewCommandsTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionPostBrewWriteReplayTests.cs`

## Correction 1 evidence

- Prepared Application packaging commands now explicitly mark the request as eligible for historical-precision replay. Infrastructure consults the marker only after a matching operation lookup and a successful exact audit/request validation; unmatched commands still pass the strict six-decimal precision guard. Infrastructure does not duplicate the full Application shape validation.
- Four public-command-to-real-repository tests cover exact replay, changed decimal under the same idempotency key (pinned-hash negative control), new key rejection without writes, and malformed-audit fail-closed behavior. The historical request hash is independently fixed in the test fixture: `358c64c7ffb620bdc6e93feb5ecbbc984cc74ec20f3636714dc922e9e1e2da08`.
- GREEN — `./scripts/run-task-gates.ps1 -OutDir .artifacts/pack583/correction1-final -Phase final -FocusedProject both -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrew|FullyQualifiedName~BrewPackaging'`: build passed (0 warnings/errors); focused Application 8/8, focused Infrastructure 83/83; full offline Application 1,340/1,340 and Infrastructure 3,570/3,570. No failed or skipped tests. Concurrent wall time: 68.82 seconds (Application 4.47 seconds, Infrastructure 66.81 seconds).
- `git diff --check` passed; no DB or migration work, staging, or commit. Final gate process stopped successfully; no other commands or writes remain active.

## Correction 2 evidence

- Restored the original positional constructor/deconstructor shape. `RequiresHistoricalPrecisionReplay` is a computed, non-positional property derived from `Entries`; `null`/malformed collection handling remains rejected by Infrastructure before a new write.
- Removed the always-true Application validation switch. Application continues forwarding the original decimal for the repository decision, while retaining the rounds-to-zero rejection. Infrastructure replays only after operation/hash/audit validation and rejects overprecision for requests without a matching operation.
- Removed duplicate Infrastructure precision helpers and per-entry temporary allocations. Added property assertions for normal precision (`false`) and historical precision (`true`).
- RED — `.artifacts/pack583/correction2-red-clean`: build passed; focused Infrastructure 49/51 passed, with exactly the two new computed-property assertions failing because the property was absent.
- GREEN — `./scripts/run-task-gates.ps1 -OutDir .artifacts/pack583/correction2-final2 -Phase final -FocusedProject both -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrew|FullyQualifiedName~BrewPackaging'`: build passed (0 warnings/errors); focused Application 8/8, focused Infrastructure 85/85; full offline Application 1,340/1,340 and Infrastructure 3,572/3,572. No failed or skipped tests. Concurrent wall time: 68.81 seconds (Application 3.99 seconds, Infrastructure 66.81 seconds).
- `git diff --check` passed. No database work, staging, or commit. All commands and writes stopped.
## Verification

- RED — `./scripts/run-task-gates.ps1 -OutDir .artifacts/pack583/red -Phase red -SkipFull -FocusedProject both -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrew|FullyQualifiedName~BrewPackaging'`: build passed; Application 6/7 passed with the expected historical-precision rejection.
- RED — `./scripts/run-task-gates.ps1 -OutDir .artifacts/pack583/red-infra -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrewWriteReplayTests'`: build passed; Infrastructure 42/44 passed with expected failures for batch-suppressed warning and direct-repository overprecision acceptance.
- GREEN — `./scripts/run-task-gates.ps1 -OutDir .artifacts/pack583/final3 -Phase final -FocusedProject both -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrew|FullyQualifiedName~BrewPackaging'`: build passed (0 warnings/errors); focused Application 8/8, focused Infrastructure 80/80; full offline Application 1,340/1,340 and Infrastructure 3,567/3,567. No failed or skipped tests.
- Runner environment: 16 logical CPUs; runner reported worker CPU as not recorded. Focused + full suite concurrent wall time: 60 seconds (Application 3.81 seconds, Infrastructure 57.97 seconds).
- `git diff --check` passed. No live DB, migrations, staging, or commit was performed.

## Cleanup and limitations

- All commands and writes stopped. Gate evidence is retained under ignored `.artifacts/pack583/` for review.
- Pre-existing unrelated untracked files were left untouched. No schema or external-review register changes were made.
- The legacy replay regression validates the exact original decimal and audit in the repository; the Application regression verifies the public command path forwards that original decimal unchanged. No live PostgreSQL replay was run.

## Codex acceptance

Replaced reflection with direct assertions and restored original file encoding. Targeted Release gate .artifacts/pack583/codex: build 0 warnings/errors and 51/51 replay tests passed.
