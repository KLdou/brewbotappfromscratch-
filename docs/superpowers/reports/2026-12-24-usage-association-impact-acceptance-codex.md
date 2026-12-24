# P2-USAGE-ASSOCIATION-IMPACT — independent acceptance

Base dd01b5d, stopped RESULT 547, REVIEWING 548. See [plan](../plans/2026-12-24-usage-association-impact.md)
and [report](2026-12-24-usage-association-impact-antigravity.md).
Reviewed BRE-06 and legacy helper removal against 7B, the Dec 23 usage
decision, usage accounting findings and BRE-04/05 acceptances. No GET/schema
changes; no integration selected, no claim of PostgreSQL concurrency testing.

- ed4d309 #3 fixed across creation/correction. Association consumes capacity
  against the owner-scoped source, never stock. Preview of 15 on 20 with
  physical zero; allocate 15+5, extra 1 conflicts. Reverse and reuse 5 without
  creating physical supply or changing package version; original nine preview
  values survive audit replay. Missing or overstated reversals cannot add capacity.
- #6 fixed across usage writes. No synthetic deduction: Associate passes one
  zero delta after line, terminal and association gates. Actual tracked history
  12+10 caps at 20. Discrepancy with previous fulfillment fails closed, not a
  silent repair. Existing shortage does not justify cuts. Outside stays unbound;
  siblings and future plans are untouched. The gate rejects any cuts instead
  of treating association consent as #2 cross-plan or sibling approval.
- #1/2/4/5: retain correction and record dispositions. #9–13,15 remain open;
  no review closed. The legacy private helper chain has no remaining consumers.
- Additional Codex regression: integer net did not prove integer each rows
  (0.5 + 1.5). Validate source magnitude and each signed row, test both cases.
  Modified AssociationImpact.cs and AssociationImpactTests.cs, register, this report.
  Disregard initial executor fixture failure; orphan bypass was behavioral RED.

Independent plan gates on 16 CPUs; dotnet test project directories, Release,
--logger trx with unique results, RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0.
Infrastructure --filter FullyQualifiedName~Association_rejects_corrupt_source
RED 0/1/0 P/F/S, 15.35s exit 1 each-split-fractions accepted (usage-548/red.log).
Restore/style/CSharpier/check-code-style via powershell -NoProfile -File/diff/build -m:
all exit 0 (0.43/32.58/1.45/42.14/0.05/10.36s). Concurrent --no-build:
Application PASS 1221/0/0, 3.93s exit 0.
Infrastructure PASS 3051/0/0, 152.78s exit 0.
Removed verified step logs/TRX usage-association-next and usage-548 after
verification; next timeline draft kept for reconciliation. No cleanup failures.
