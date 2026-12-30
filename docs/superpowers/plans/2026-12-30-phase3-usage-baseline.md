# ER-USAGE-BASELINE — S2-140.01

Review 345d91e. No patch. Only edit server/tests/BrewBotApp.Infrastructure.Tests/
Repositories/BrewSessionUsageAutoRecalculationTests.cs and report to
docs/superpowers/reports/2026-12-30-phase3-usage-baseline-antigravity.md.
Apply test-first, csharp, verification, review-and-cleanup. No real DB,
production, migrations, shared helpers, runtime wiring or other fixtures.

Standalone association failure case 5 seeds -50 g with no matching operation
or actual debit. First add assertions demonstrating the broken baseline and
run RED before fixing the fake. Follow InventoryBalanceRepository semantics:
realistic owner-bound operation and result, valid reason, matching transaction,
package1 from 200 g v1 to 150 g v2. Preserve prior calculation and unrelated
package2. Confirm at baseline, writer entry and after durable rollback that
the original debit, operation, quantity, version and transactions persist
unchanged; association must not debit again. Assert exactly one new positive
20 g allocation at writer entry linked to the new usage and original transaction,
no tentative edits survive failure. Keep existing rollback assertions and
success control. No claim of PostgreSQL proof.

Use scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/erusage/red
-FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionUsageAutoRecalculationTests'
-SkipFull then -Phase final -OutDir .artifacts/erusage/final without -SkipFull.
Retain logs/TRX, provide tests_final evidence and stopped confirmation.
Prior slice 3f6da7a evidence reviewed and cleaned; GET results in 92f5ea0.
