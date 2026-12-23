# ER-USAGE-HISTORY — acceptance 2026-12-23

Stopped #462 reviewed against c26831f and b198a9161271. Accepted both test file changes; no production edits.

1. The writer enumerates only the two current event IDs once before activePairs. The callback observes MoveNext/MoveNextAsync, forwards disposal and cancellation, and does not re-query. All four IDs appear when the same projection explicitly includes both historical revisions. This detects overfetch even if IBU is unchanged. No production defect or artificial RED. Existing SQL translation and query count checks remain.
2. Reject consolidating MatchesCorrectionOutcome and IsExactMatch here. Compared all nine fields, ordinal comparisons and null handling. Calculator chooses a candidate; persistence independently checks untrusted output. No divergence. Sharing a predicate would also share any future erroneous relaxation.
3. Separate inherited observation confirmed: ValidateSnapshotAndStage rejects null collection only, while TryReadStringArray rejects blank and duplicate elements. Follow-up ER-ACTUAL-CODES. Older unrelated reviews retain their own dispositions.

Checked executor focused and full TRX. Codex gates on 16 logical processors (seconds, exit 0 each):
- dotnet tool restore 0.39; dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore 33.07
- dotnet csharpier format . 1.17; scripts/check-code-style.ps1 41.08; dotnet build server/BrewBotApp.slnx -c Release -m 2.77
- Infrastructure.Tests Release --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0 | PASS 2979/0/0 passed/failed/skipped | 163.32s | exit 0

No affected GET or schema; no database integration selected. Removed verified er-usage-460 and codex-usage-463 logs/TRX and directories; both absent.
