# P2-TIMELINE-HISTORY Report (Antigravity)

- **Task:** `P2-TIMELINE-HISTORY` (BRE-21 #15 read side; session `cc8ffed1-c995-4960-a96a-1085f478f736`, base `1705a6d`)
- **Environment:** Windows 10 (build 26100), .NET SDK `10.0.401`, `16` logical CPUs; tests run concurrently with `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
- **Evidence root:** `.artifacts/timeline-history-605/` (RED, initial `final/` run, and passing `final2/` logs/TRX retained for Codex acceptance).

## Changed files (exact allowlist, 7 files + this report)
- `server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionUsageCorrection.cs` (new): typed correction DTO (`Action`, `OperationId`, `EventId`, `Reason`, `ExplicitPlanLineDetach`, `Before*`, `After*`, `VoidRevisionId`, `MetadataJson`).
- `server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionUsageRevisionSummary.cs` (+15/-1): appended optional nullable lot snapshot properties (`ManufacturerName` through `GrainState`, incl. `AlphaAcidPercent`, bases, preserving `0` vs `null`) and optional `Correction`.
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.Timeline.cs` (new): `BuildTimelineEventsQuery` (direct `UsageId` match OR `IngredientUsagePackageReplaced` via matching void-revision `OperationId`, retaining actual `event.UsageId`, no broad op OR), `BuildTimelineUsagesQuery` (SQL pushdown for `IncludeVoidedUsages == false` before loading revisions/allocations), safe `ExtractAndDisposeMetadata`, and `LoadRevisionCorrectionsAsync` (reuses already-extracted page event metadata without double-disposal, excludes loaded IDs from the follow-up query, validates v1 `Correct`/`Void`/`PackageSwap` metadata against owned same-session facts, links `PackageSwap` on both void and new initial revisions, handles unambiguous legacy `Metadata = null` swaps without guessing `Reason`, rejects unknown/malformed/foreign references without throwing).
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.cs` (+79/-51): wired `BuildTimelineEventsQuery`, `BuildTimelineUsagesQuery`, full lot snapshot projections, reused page event metadata, and `LoadRevisionCorrectionsAsync`.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs` (+748): AA `12 -> 14` at fixed `20 g` with reason and zero stock delta, history independent of event pagination/filters, `PackageSwap` both-side linkage + old/new `UsageId` event filtering (no broad op OR), legacy null-metadata swap, malformed/unknown-schema/wrong-action/foreign-revision rejection, and Npgsql SQL translation checks.
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewSessionAnalysisReadTests.cs` (+107): added `GetScenario=sessions.timeline` on **B** verifying `OwnerA` `Session1` `UsageNullCanonical` rev2 (`OpV1CorrectionEvent`, reason `"Clarified historical mapping note"`, color `0`, unchanged null `CanonicalAtUseId`), `ExistingCorrectedUsage` legacy null metadata, filtering, `IncludeVoidedUsages=false`, archive/owner denials, zero mutations/tracking.
- `docs/agent-tools/sessions/usage-and-analysis.md` (+8/-2): updated stale timeline deferral notes and documented the new `brew_session_list_timeline` history/filter contract.

## Behavioral RED (before implementation, non-behavioral scaffolds only)
- `RED_BUILD`: `dotnet build server/BrewBotApp.slnx -c Release -m` -> exit `0`, `38760 ms` (`red/build.log`)
- `RED_APP` (filter `BrewSessionAnalysisReadRepositoryTests|BrewSessionAnalysisQueriesTests`, `red/app-trx`): passed, 2/0/0 (2 total), `3002 ms`, exit `0`.
- `RED_INFRA` (same filter, `red/infra-trx`): failed, 6/3/0 (9 total), `10036 ms`, exit `1` — expected failures on missing replacement event under old `UsageId` filter (`Expected: 1, Actual: 0` and empty collection) and missing `AlphaAcidPercent` snapshot (`Expected: 12, Actual: null`).

## Defect caught and fixed before final pass
- Initial `final/` `Infrastructure.Tests` failed 2 tests (`3133/2/0`, `197537 ms`, exit `1`) with `ObjectDisposedException: JsonDocument` in in-memory `RepositoryTestUnitOfWork` because `rawEvents` disposed `BrewEventRow.Metadata` before `LoadRevisionCorrectionsAsync` re-read the same row instance. Fixed by passing already-extracted `RawCorrectionEvent`s from the page into `LoadRevisionCorrectionsAsync` and filtering `!alreadyLoadedIds.Contains(e.Id)` in the follow-up query (also avoiding redundant JSON reads on PostgreSQL).

## Final style, build, and GREEN gates (`final2/`)
- `dotnet tool restore` -> exit `0`, `437 ms` (`final2/tool-restore.log`)
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` -> exit `0`, `32785 ms` (`final2/format-style.log`)
- `dotnet csharpier format .` -> exit `0`, `1396 ms` (`final2/csharpier.log`)
- `./scripts/check-code-style.ps1` -> exit `0`, `39635 ms` (`final2/check-style.log`)
- `git diff --check` -> exit `0`, `63 ms` (`final2/diff-check.log`)
- `dotnet build server/BrewBotApp.slnx -c Release -m` -> exit `0`, `10486 ms` (`final2/final-build.log`)
- `Application.Tests` (Release, `--no-build`, `final2/app/trx`) -> passed, 1269/0/0 (1269 executed), `3525 ms`, exit `0`
- `Infrastructure.Tests` (Release, `--no-build`, `final2/infra/trx`) -> passed, 3135/0/0 (3135 executed; repository subset 9/9), `189134 ms`, exit `0`
- `GET sessions.timeline` on **B** (child-only `BREWBOT_TEST_READ_ENV_FILE=...\.artifacts\persistent-get-databases\session-analysis-v1\.env.get-tests.local`, `final2/get-b/trx`) -> passed, 1/0/0 (1 executed), `16245 ms`, exit `0`

## Fixture gaps, limitations, cleanup, and stop confirmation
- **Fixture coverage gaps on B (`session-analysis-v1`):** no `usage_ledger_allocation` rows and no `PackageSwap` event; both are covered in `BrewSessionAnalysisReadRepositoryTests` (not live PG on B).
- **Out of scope / unselected:** writer, schema, migrations, seeds, grants, env files, active A switch, and all other GET/write integration suites untouched and not run. No commits performed.
- **Cleanup:** retained `.artifacts/timeline-history-605/` (`red/`, `final/`, `final2/`) for Codex acceptance; no temp files outside `.artifacts/`.
- **All task commands and writes have stopped.**

## Codex 608 — corrections required
Style, diff and Release -m passed; independent TRX Application 1269/0/0 (4.38s), Infrastructure 3135/0/0 (189.76s), B sessions.timeline 1/0/0 (11.56s), all exit 0. Missing operation proof, legacy predecessor unstable, inconsistent links accepted; see C1 in plan.

---

## P2-TIMELINE-HISTORY-C1 (Correction Round 1)

- **Task:** `P2-TIMELINE-HISTORY-C1` (Codex review 608, session `cc8ffed1-c995-4960-a96a-1085f478f736`, same allowlist)
- **Evidence root:** `.artifacts/timeline-history-609/` (`red/` and `final/` logs + unique TRX retained for Codex acceptance).

### C1 fixes implemented
- `BrewSessionUsageCorrection.cs`: changed `ExplicitPlanLineDetach` from `bool` to `bool?` so unknown legacy/absent detach is `null`, never assumed `false`.
- `BrewSessionAnalysisReadRepository.Timeline.cs`:
  1. `BuildTimelineEventsQuery`: indirect `IngredientUsagePackageReplaced` matches now require distinct `e.UsageId != usageId`, exactly 1 void revision (belonging to `usageId`), exactly 1 non-void `RevisionNumber == 1` revision (belonging to `e.UsageId`), and exactly 1 `IngredientUsagePackageReplaced` event in the same owned session operation (pure SQL `Count`/`Any`, no client paging; direct matches unchanged).
  2. `LoadRevisionCorrectionsAsync`: counts **all** replacement events, **all** initial non-void revisions, and **all** void revisions in the operation (not only matching `ev.UsageId` or null metadata); fetches missing immediately preceding old revisions for unambiguous legacy swaps in one batched scoped set query independent of `UsageId`/`IncludeVoidedUsages` filters; emits `ExplicitPlanLineDetach = null` for legacy swaps (and when absent in v1 JSON).
  3. Validation: enforces immediate successor (`RevisionNumber == beforeRev.RevisionNumber + 1`) for v1 `Correct`, `Void`, and `PackageSwap`; fetches missing owned immutable `BrewIngredientUsageRow.InventoryItemId` in one batched query and rejects conflicting explicit `inventoryItemId` (never checking historical `planIngredientId` against mutable current link); rejects contradictory `explicitPlanLineDetach == true && after.PlanIngredientId.HasValue`; replaces `TryAdd` ordering with conflict collection (`claimsByRevId`) so any revision claimed by >1 valid correction (e.g. `Void` + `PackageSwap`) deterministically skips all linked DTOs regardless of event order while preserving raw events.
- `BrewSessionAnalysisReadRepository.cs`: passes already-projected `loadedUsageInventoryById` into `LoadRevisionCorrectionsAsync`.
- `BrewSessionAnalysisReadRepositoryTests.cs`: added 3 C1 tests covering strict indirect swap filtering (unrelated target without rev 1, two voids, two replacements, `Count`/`Offset`/`Limit`/`HasMoreEvents`, combined kind+usage, old-only void exclusion, SQL translation), filter-independent legacy swap predecessor + `ExplicitPlanLineDetach == null` + real two-void legacy ambiguity, standalone valid `Void` with mutable plan-line change, skipped rev `1->3`, wrong immutable package ID, contradictory detach, and `Void` vs `PackageSwap` conflict in both timestamp orders.
- `docs/agent-tools/sessions/usage-and-analysis.md`: updated `brew_session_list_timeline` contract for `explicitPlanLineDetach: bool?`, strict indirect matching, immediate successor/immutable package checks, and deterministic conflict skipping.

### C1 behavioral RED (before C1 implementation)
- `RED_BUILD`: `dotnet build server/BrewBotApp.slnx -c Release -m` -> exit `0`, `16253 ms` (`red/build.log`)
- `RED_APP` (filter `BrewSessionAnalysisReadRepositoryTests|BrewSessionAnalysisQueriesTests`, `red/app-trx`): passed, 2/0/0 (2 total), `2836 ms`, exit `0`.
- `RED_INFRA` (same filter, `red/infra-trx`): failed, 9/3/0 (12 total), `9788 ms`, exit `1` — all 3 new C1 tests failed for the exact 3 review findings (unrelated replacement admitted `Actual: 1` vs `Expected: 0`; missing legacy predecessor `Actual: null`; non-immediate successor `1->3` accepted).

### C1 final style, build, and GREEN gates (`final/`)
- `dotnet tool restore` -> exit `0`, `433 ms` (`final/tool-restore.log`)
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` -> exit `0`, `31756 ms` (`final/format-style.log`)
- `dotnet csharpier format .` -> exit `0`, `1496 ms` (`final/csharpier.log`)
- `./scripts/check-code-style.ps1` -> exit `0`, `40322 ms` (`final/check-style.log`)
- `git diff --check` -> exit `0`, `61 ms` (`final/diff-check.log`)
- `dotnet build server/BrewBotApp.slnx -c Release -m` -> exit `0`, `22150 ms` (`final/final-build.log`)
- `Application.Tests` (Release, `--no-build`, `final/app/trx`) -> passed, 1269/0/0 (1269 executed), `3762 ms`, exit `0`
- `Infrastructure.Tests` (Release, `--no-build`, `final/infra/trx`) -> passed, 3138/0/0 (3138 executed; repository subset 12/12), `196662 ms`, exit `0`
- `GET sessions.timeline` on **B** (child-only `BREWBOT_TEST_READ_ENV_FILE=...\.artifacts\persistent-get-databases\session-analysis-v1\.env.get-tests.local`, `final/get-b/trx`) -> passed, 1/0/0 (1 executed), `14976 ms`, exit `0`

### C1 cleanup, limitations, and stop confirmation
- No writer, DB, schema, migration, seed, grant, or env file modified; no commits performed.
- Retained `.artifacts/timeline-history-609/` for Codex acceptance; prior `.artifacts/timeline-history-605/` also untouched.
- **All task commands and writes have stopped.**

## Codex acceptance 612
Reviewed both rounds, the actual writer branches and operation-scoped SQL.
The swap writer emits the replacement event, not a second standalone void;
inconsistent dual claims are rejected. Verified C1 RED TRX 9/3/0, then
independently restored tools, ran style/format/check-code-style, diff check
and Release -m (2.40s, 0 warnings/errors), all exit 0. Concurrent Release
--no-build, 16 logical CPUs, both parallelism settings 0, independent TRX:
- Application.Tests 1269/0/0, 4.12s, exit 0.
- Infrastructure.Tests 3138/0/0, 200.17s, exit 0.
- GET sessions.timeline on B 1/0/0, 12.05s, exit 0 (typed and legacy test).
No write suites. B does not exercise actual swaps or allocations; the
repository tests and SQL translation do not replace that provider coverage.
Removed scoped evidence timeline-history-{605,608,609,612} after review.
