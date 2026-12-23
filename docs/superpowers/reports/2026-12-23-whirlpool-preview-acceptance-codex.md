# R1 items 5–6 — Codex acceptance, 2026-12-23

Accepted ER-R1-WHIRLPOOL and correction ER-R1-WHIRLPOOL-C1 after stopped results
437 and 441. Reviewed the findings against 1b01f23 and base bc7ae0a, the plan,
both Antigravity reports, implementation, tests and both agent tool cards.

- Item 5: scaling and summary failures now yield Unavailable inside a successful
  query with distinct diagnostics. No stale targets or invented linear results;
  original quantities survive failed scaling and overall factors are unknown.
  Incomplete results without errors remain Partial. Checked real 101 °C rejection
  and valid 80/100 °C boundaries. The original 20 L to 25 L test expected Success,
  but BrewRecipeAndBatchCalculator (3622–3642, 3830) explicitly returns Partial
  with HopScalingLinearFallbackWarning when boil gravity is missing for IBU
  compensation. The corrected test also requires the warning.
- Item 6: both previews use HopStepTiming. Explicit duration wins, otherwise
  inherit the parent duration or subtract the offset. For 600 s, offsets
  500/600 yield 100/0 s. Offset 700 is invalid: try the next eligible step or
  report MissingHopWhirlpoolTime. Never borrow temperature from a rejected
  step; distinguish missing temperature from missing time.
- Verified RED evidence in TRX: 101 °C falsely succeeded, 700 s lacked diagnostics,
  and C1 exposed Success instead of Partial. Reviewed the final GREEN run below.

## Independent gates

16 logical processors. Exit 0 for dotnet tool restore (0.53 s),
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
(32.28 s), dotnet csharpier format . (1.24 s), scripts/check-code-style.ps1 (40.15 s),
git diff --check and dotnet build server/BrewBotApp.slnx -c Release -m
(2.55 s, 0 warnings/errors).

dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory <run-directory> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0

Application PASS 1173 passed / 0 failed / 0 skipped, 3.68 s, exit 0.

No database read path or schema changed. No GET or mutating integration suite selected.
Removed verified .artifacts/er-r1-whirlpool, er-r1-whirlpool-c1 and
er-r1-whirlpool-accept-codex evidence directories; no cleanup failures.
Retained the plan, reports and original external submission (outside Git).

## Register closure

Items 1–4 accepted in b8bf587, 7cb835d and bc7ae0a (see register).
Items 5–6 accepted here. No outstanding R1 findings. Optional reuse suggestions:

- Do not consolidate the audit loaders in InventoryOperationPersistence (202),
  EquipmentWriteRepository (1026) and RecipeWriteRepository (1685) as a defect fix.
  Generic loading or limiting retrieval to two rows would need separate replay and
  disposal verification; no demonstrated defect requires this refactor.
- No authorization discrepancy in VerifyActiveUserAsync in EquipmentWriteRepository
  (930) and MeasurementDeviceWriteRepository (576): equivalent owner projections
  and NotFound/Conflict handling. Shared extraction is not a correctness fix.
- InventoryReservationShortfallCalculator (70–117) clamps per package for a
  before/after correction. That differs from the agreed pool-wide deficit rule
  for matching, adaptation, coverage and confirmation. Reject reuse there.
