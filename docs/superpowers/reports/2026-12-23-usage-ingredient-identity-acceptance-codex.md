# P2-USAGE-INGREDIENT-IDENTITY — accepted

Reviewed [stopped handoff](2026-12-23-usage-ingredient-identity-antigravity.md), writer,
helpers, corrections, tool card and all fixture/test changes against 7b608e1 and the plan.
ed4d309aa452 #7–8 resolved. The owner/plan/revision/line projection binds permission to
the ingredient; the global existence check precedes writes and owner Tracked overrides line
permission. The resolved identity reaches immutable history and replay without a stock effect.
Replacement chooses the source before reading nullable fields, rather than coalescing values.
Tests distinguish a note edit, explicit patch, missing basis, unknown AA and known AA,
including retained history, both stock effects, warnings and actual IBU becoming unavailable.
RED showed the incorrect permission and inherited 12%. The other findings remain separate.

Independent Release verification, 16 logical CPUs: tool restore 0.37s, style format 33.45s,
CSharpier 1.29s, style check 40.44s, solution build -m 4.64s; all exit 0.
Infrastructure --no-build MaxCpuCount=0 MaxParallelThreads=0 PASS 2990/0/0 154.29s exit 0.
No GET or schema changes; no integration runs per policy. Fakes do not prove PostgreSQL.
Removed task logs/TRX in usage-497 and codex-usage-500; retained plan and reports.
