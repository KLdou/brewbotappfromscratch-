# Phase 2 | register and evidence corrections

Checked against 502beb8 and the reviewed revisions. These are documentation dispositions,
not new database, Linux or formatting runs.

## 0515f4ff4d8f

- Row 13: confirmed. The 8A plan (2026-12-14-brew-measurements-and-actual-results.md,
  lines 253–277) allowed a server-only fallback; 8B (selection-and-corrections,
  lines 155–165) also required root formatting. The root command succeeded in
  [8B acceptance](2026-12-14-brew-measurements-selection-and-corrections-acceptance-codex.md).
  This does not resolve the conflicting fallback. For phase 2 compare scope before/after,
  protect unrelated inputs, and if a root format risks writing outside scope, resolve
  the scope problem before running it. Never count a narrower format as a root pass.
  The root ignore already includes /Calculators/. Supersedes the old fallback for future work.
- Row 15: confirmed. The original 0515f4f note omitted three reuse proposals.
  Track hash writing, JSON/time primitives and field lists separately from defects 4–7
  under a6ef7a050364. Closing this registration correction does not close those proposals.

## b85a102111bf

- Row 19: confirmed. At b85a102 the four GET hash guards were incompatible, while cyclic
  insertion order was unverified. Both subsequently passed in the separate generation;
  see [provision acceptance](2026-12-18-brew-actual-results-get-provision-acceptance-codex.md)
  and [MES-09 follow-up](2026-12-23-external-review-get-codex.md).
- The existing ActualResultFixtureEncoderTests checks AB/BA and AB/empty, not
  A/AA or empty/single blank. Do not infer the latter from a green run.
  Decline those two extra profile cases: duplicates and blanks are invalid codes
  (502beb8), not alternate valid fixture representations. Independently, EncodeOrderedStrings
  prefixes the element count (1 vs 2, 0 vs 1) before element encoding, so these pairs
  cannot coincide. This is static evidence, not a claim of executed controls.

## e6b954a23993

- Confirmed provenance limitation. The [C4 review](2026-12-17-brew-actual-results-get-provision-c4-review-codex.md)
  describes a working copy over 347f6db, not that clean commit. No historical tree ID for
  those uncommitted bytes can be certified from the report. Do not cite it as reproducible
  evidence for the merged set of fixes. Instead use d245913, tree
  89918c62b43a947bc9dfa3f4d0ba6fb51c776f58, including the
  [C4 report](2026-12-17-brew-actual-results-get-provision-c4-antigravity.md)
  and the subsequent [independent verification](2026-12-18-brew-actual-results-get-provision-acceptance-codex.md).
  Inspect with git ls-tree -r d245913 -- server/tests and git show d245913:<path>.
  The later snapshot includes additional fixes; reject retroactive attribution to C4.
- Confirmed ambiguity. The external reviewer reported the Linux failure on c9124b5
  (first newline LF vs CRLF); local C4 evidence is Windows only. Neither establishes
  Linux execution on the corrected version. Track portability under c9124b526153.
