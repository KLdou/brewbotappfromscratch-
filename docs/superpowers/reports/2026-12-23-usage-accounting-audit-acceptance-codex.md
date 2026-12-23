# P2-USAGE-ACCOUNTING-AUDIT — discovery accepted, not implementation

Reviewed [stopped report](2026-12-23-usage-accounting-audit-antigravity.md) against ed4d309 and 796805a.
The writer, correction branches, Helpers and impact calculator support findings 1–8:
pool availability excludes siblings; return and take need joint projection; fulfillment cannot
be reversed by subtracting returned stock without remaining usage and line identity. Association
reversals affect fulfillment without returning stock. Terminal sessions must not reopen their
reservations, but other plans still count. Tie handling needs distinct plans and fresh preview proof.
Do not infer historical links from package identity alone. For #7 contradictory IDs are invalid
input; policy denial is a stock-mode conflict. For #8 unknown replacement data must stay unknown.
Snapshot parsing and timeline projections support #14–15; both require separate verification after fixes.
These are open issues, not approvals of the proposed slices or assumptions about schema or GET grants.
Forecast #9–13 needs separate analysis. #16 retains prior disposition in
[8C DB acceptance](2026-12-15-brew-actual-results-schema-acceptance-codex.md).

Documentation only: scoped plan/report review, register hash check and staged whitespace check;
no executable changes or tests, no temporary audit outputs to clean.
