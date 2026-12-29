# P2-USAGE-CONTRACT-52 — BRE-04/05/06 contract and implementation gap
Base feat/application 5ce2dbd. Gemini only: AGENTS.md, GEMINI.md, handoff, architecture,
test-first, verification and review-and-cleanup. STOP applies. No commits, staging, DB or builds.
Codex owns follow-up design in ignored .artifacts/usage-52-next.md and register after RESULT.
Only edit docs/decisions/2026-12-23-phase2-usage-and-reminders.md and write
docs/superpowers/reports/2026-12-29-usage-contract-52-antigravity.md. Do not edit this plan.

- [ ] Verify c09bf88 review #1 against current BRE-06 association tests, projection and card.
  Clarify in Russian: fresh consumption checks physical stock; linking an existing debit has
  zero stock delta, checks remaining allocatable debit, not fresh stock. Preserve ownership,
  reservation and confirmation guards. Include final 30g already debited, 0 left, no double link.
- [ ] #2 user decision 2026-12-29: after future plans, if multiple sibling lines can donate
  and allocation is ambiguous, user chooses the donor line before confirming exact per-line
  amounts. No implicit GUID choice. Show both 25/15 outcomes for 10g (15/15 or 25/5).
  No partial mutation on missing choice/consent or stale proposal; present changed impacts anew.
  Separate this requirement from implemented behavior. Do not alter NTF or other policy.
- [ ] Trace Record/Correct, preview/commit, request identity, replay, DTOs, projection, tests
  and tool card; give exact affected paths and minimal follow-up proposal in report, including
  compatibility and unresolved cases. Do not implement code or claim #2 implemented.
- [ ] git diff --check -- docs/decisions/2026-12-23-phase2-usage-and-reminders.md;
  verify examples and report paths manually. Report evidence, commands, cleanup and limitations;
  tests_final=false (docs only). Stop all writes and commands then RESULT and scripted wait.
