# P2-FORECAST-SOURCES-AUDIT — independent acceptance
Stopped RESULT 559, REVIEWING 560, base 210c536. Accepted discovery only,
not the proposed sequence or speculative decisions. [Audit](2026-12-24-forecast-sources-audit-antigravity.md)
and [scope](../plans/2026-12-24-forecast-sources-audit.md). Compared ed4d309aa452
with the current forecast repository (unchanged), calculator (hop form parser
extracted), validated options and current shared calculation code.

- #9 confirmed. Summary derives boiling gravity from known extract and pre-boil
  volume (3926ff); source attenuation currently null. Actual-result measurements
  are a separate path. Input decision pending. Missing attenuation alone must NOT
  imply incomplete bitterness, contrary to the combined test proposal.
- #10 confirmed. Adaptation lines 1994–2027 resolve the first usable duration
  via its own parent and nullable temperature. Actual diagnostic constant is
  MissingWhirlpoolTemperature, not MissingWhirlpoolTemp. Do not invent 85 C.
  Check real stage vocabulary; dry hopping is a use case, not necessarily a token.
- #11 confirmed; implement first. Shared batch lines 672–758 subtract loss from
  mash yield but add it back for original OG. Normalize target once to fermenter
  before the call and keep raw plan fields. Unknown loss is NOT zero. Guard
  the no-loss MashExtraction assumption at 708–718 and summary fallback too.
  No new schema required; use existing override/source loss.
- #12 confirmed. Late classification and at-use snapshots are distinct.
  Latest reference ordering verified at adaptation repository 1137–1157.
  Include actual values, basis and color in precedence tests. Mapping must
  not rewrite history. Check real mapping eligibility before assuming kind.

No executable edits, no build, tests or DB for this report. Scoped diff/status
and staged whitespace check. No executor logs to clean. Retain ignored
phase2-557-prep input draft pending #9. No finding closed by this audit.
