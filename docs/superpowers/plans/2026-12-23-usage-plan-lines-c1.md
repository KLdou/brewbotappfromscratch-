# P2-USAGE-PLAN-LINES C1 — missing behavioral evidence
Original docs/superpowers/plans/2026-12-23-usage-plan-lines.md binding. Preserve stopped task edits.
Only edit server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsagePlanLineTests.cs,
docs/agent-tools/sessions/usage-and-analysis.md and new docs/superpowers/reports/2026-12-23-usage-plan-lines-c1-antigravity.md.
No production edits; this is additional regression coverage after RED/GREEN. If real failure, report intact.
1. Associate path currently only tested for ambiguity in new tests. Prove unique persisted line (also exact unmapped pin), explicit selected line vs competing reservation, OutsidePlan null and no fulfillment, repeated key original usage + preview; no physical stock change. Exercise selection after ambiguity with SAME unconsumed key and explicit choice. For Record also check explicit actual choice of one of two matched reserved rows after ambiguity, only chosen fulfilled.
2. Strengthen ambiguity checks for both paths to cover stock, allocations, reservation balances, versions, operations/recalc and rollback; no skipped tests. Test non-active reservation for *active* session (currently only terminal with Active), no fulfillment for Released/Cancelled. Unknown/foreign explicit line NotFound, no writes.
3. Add concrete two-hop example for both commands, explicit field types and errors for associate including OutsidePlan exclusivity and planIngredientChoices null on commit/replay. Remove ambiguous phrasing about outsidePlan omission. No future behavior claims.
Original exact gates (both projects concurrent), logs .artifacts/usage-517. No integration. Stop all writes/commands before RESULT.
Base c813b8c043a0dc79c7a55fe64703ef29957ad922. Follow AGENTS.md and GEMINI.md.
