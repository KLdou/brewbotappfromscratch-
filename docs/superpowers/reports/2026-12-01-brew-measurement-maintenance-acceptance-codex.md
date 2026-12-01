# Brew measurement maintenance acceptance

Codex accepted `PREP-MEASURE-GET-01D` on `feat/application` from `6a8a178d968d782a351b2e29bd72e88ea5401526`. Gemini published the stopped result at sequence 165 in file session `f640ff85-181b-406d-af6d-f43a41948874`. Codex claimed `REVIEWING` at sequence 166 before reading the implementation and report. [Plan](../plans/2026-12-01-brew-measurement-maintenance.md) · [Antigravity report](2026-12-01-brew-measurement-maintenance-antigravity.md)

## Independent review

- The TestSupport entry point recognizes the exact measurement maintenance command and reuses argument validation and error redaction. The new closed definition selects the accepted batch and covers 29 locked tables. A comparison against the baseline confirmed that the batch implements the shared factory interface with identical SQL, bindings and order. The updater collects the individual affected-row results, requires 51 ones and rejects a vector whose sum is 51 with wrong individual results.
- The source compares the unchanged 25 session-detail facts and four empty measurement tables. The independently encoded eight-operation digest matches the committed source manifest. The tests change previously omitted operation fields, permute input order, and reject partial, changed, duplicate, missing and extra facts. The protected manifests and archives matched the baseline bytes, including the measurement candidate and its predecessor archive. The text-normalized baseline manifest matched after newline normalization.
- For normal execution, fresh source proof and strict source ACL checks precede evidence creation and the LOGIN gate. Locked baseline rows and ACLs precede DML. The transaction verifies the 51 commands, grants table SELECT on precisely the four new tables, checks effective table and column privileges, forces immediate constraints and verifies exact candidate rows before commit. After LOGIN restoration, fresh reader and ACL proof precede metadata publication.
- The recovery route validates six immutable images and live metadata before opening a connection. Locked rows and corresponding ACLs determine which images to publish. That route returns before the normal batch and fixture grants. The synthetic cases exercise byte-preserving settings changes, both classifications, partial publication, changed evidence, foreign live files and marker retention on failed or cancelled reader proof. [Runbook](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewMeasurementMaintenance.md)
- The new CLI tests and the existing session-detail tests replace the process-wide `Console.Error`. Eight disconnected repetitions passed before isolation, but the interceptors can overlap when xUnit runs both classes in parallel. Codex isolated the new CLI class in a nonparallel xUnit collection. The other collections retain their parallel settings. Codex also corrected the final digit of the candidate file SHA-256 in the executor report against the actual bytes.

## Verification

Codex inspected the executor TRX files and verified all three hashes. The recorded RED compiled and ran 965 cases with 73 failures and 892 passing controls. The missing command returned 2 instead of the expected 1, the unsupported classifier failed the expected exception assertion, and the scaffold did not accept valid source recovery images. The failed tests belong to the three new classes. Existing controls passed.

Independent gates ran with SDK 10.0.401, Release / `net10.0` and 16 logical processors. The two test filters ran sequentially to avoid concurrent temporary files in the source mirror, both with `--no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

| Gate | Independent result |
| --- | --- |
| `dotnet tool restore` | Exit 0, 0.421 s |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | Exit 0, 19.813 s |
| `dotnet csharpier format server` | Exit 0, 543 files, 1.227 s |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | Exit 1, 24.738 s, all 160 formatting findings in the separate `Calculators/` project |
| Solution diagnostics with `--verify-no-changes` | Exit 0, 18.074 s |
| `dotnet csharpier check server` | Exit 0, 543 files, 2.369 s |
| `dotnet build server/BrewBotApp.slnx -c Release -m` | Exit 0, zero warnings/errors, 9.617 s |
| Maintenance filter in the plan | Exit 0, 965 passed, zero failures or skips, 23.609 s |
| Source-drift filter in the plan | Exit 0, 56 passed, zero failures or skips, 46.850 s |
| `git diff --check` | Exit 0 |

The independent maintenance TRX SHA-256 was `3aba6f02b6e0156497577b51ccf1c226dce111c58aa9aa182de36c1a3093d0d6`. The source-drift TRX SHA-256 was `3cc986b0751dcc298cd677d285bdb8c66a7b98bf712c812f5e3b7f3d5b9190cd`.

The new command changes no active database read path prior to rollout. Zero GET and mutating integration scenarios were selected. Live PostgreSQL execution, per-command affected-row proof and the positive measurement reader check await separately authorized rollout. [Targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md)

## Cleanup

Codex removed 12 task-owned logs and TRX files and three verified empty artifact directories with explicit paths. Automatic tool review blocked the combined cleanup commands, and exact-path cleanup succeeded. All task commands and writes stopped. The focused change excludes the user's pre-existing policy edits and independent calculator project.
