# Phase 2 — review priorities and the Phase 3 boundary, 2026-12-26

Baseline 65a2845; no server changes since 3b3db3e in HEAD. This is triage,
not implementation evidence or blanket deferral. Keep the remaining findings in
[the register](../../development/external-reviews.csv) and
[the detailed queue](../plans/2026-12-25-external-reviews-followup-for-codex.md).

1. BRE-12: finish #11, then #9 explicit inputs and current pre-boil measurements.
   Use corrected, selected, owner/session-scoped readings only. Explicit gravity
   wins; a volume is not a gravity reading. Do not use measured FG or substitute
   planned FG. For #10 follow the parent step, never a guessed 85 C. #12 must
   preserve at-use properties even if classification becomes possible later.
   BRE-21 #15 needs typed correction history, including older records. Verify
   GET grants separately; do not change the persistent fixture during GET runs.
2. Before accepting the workflow, verify cancellation, measurement provenance,
   replay, stock and concurrency risks against the contracts. For 997868254e11 #2,
   Terminal.cs:636–671 returns a preview without an operation ID; a boolean
   cannot prove which reservations were shown. Bind confirmation to actor,
   session/version and the actual previewed effects; recheck under the write
   locks, require a fresh preview on change. Keep this Application invariant
   separate from Telegram buttons. For 69e27540cb8b inspect Revise audit creation
   at Revisions.cs:492–505 and correction creation together: test linkage to
   actual durable IDs and replay before claiming the audit complete.
3. Slice 9: follow the 2026-12-23 reminder decision. NTF-03 acknowledges one
   owned notification, not a completed step. Check replay before stale version;
   a cancelled reminder must not be reactivated. Telegram maps an opaque callback
   to this command later. Prove missed-summary deduplication with two workers,
   time zones, obsolete reminders and the explicit grain-in start + 15 min.
4. Close against roadmap §2 examples A/B/D/E through Application, not a count of
   green unit tests. Keep unverified PostgreSQL cases explicit. No phase 3 schema,
   bot, STT or model changes as part of this review.

## 3b3db3edcb4d (current tree compared with reviewed revision)

- Settings replay risk confirmed for existing repeat_seconds > 86400: DB check
  only requires >=1; AccountWriteRepository:418–420 keeps omitted values,
  audit parser:126–133 rejects them. No claim such rows exist. Validate the
  resulting settings before writing, allow correction, preserve readable v1
  replay for previously committed values. Test 86401 + unrelated patch, repair
  to 86400, historical exact replay and unrelated actor denial.
- Hop vocabulary mismatch confirmed: BrewSessionHopForm accepts cones, whole leaf
  and plugs; BrewPlanAdaptationQueries:2153–2185 does not. Align with a shared
  parser and table-driven plan/session tests; unknown forms stay unknown.
- Packaging: current validation rejects excess precision before a new write.
  Check whether a prior successful key/hash is reproducible before adding any
  compatibility path. Never relax precision on new writes.
- Usage-input assertion at BrewActualResultBoilInputTests:196–203 loses multiplicity
  in ToHashSet. Restore count alongside identity assertions in measurement work.
- Historical TRX wording still needs evidence review. No finding marked fixed.
