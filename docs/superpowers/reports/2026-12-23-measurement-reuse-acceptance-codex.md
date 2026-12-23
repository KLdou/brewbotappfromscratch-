# Phase 2 — measurement follow-up dispositions

Static review at 7b608e1; no executable changes or new DB run. Earlier functional evidence
remains in the 2026-12-21 brew-actual-results-commands, brew-measurement-confirmation
and brew-measurement-replay acceptance reports. Those cover a6ef7a050364 #1–7
(including the 563514c changes) and 563514cdb410 clock, replay, tracked state and collision findings.
The following closes the remaining advisory items, not by presuming implementation.

* Compatibility: no BrewMeasurementRequestHash.cs change between a6ef7a0 and 9ce6e34
  (parent of 563514c). BrewMeasurementWriteHistoryTests.cs:457 uses the historical
  ad8aea6c… Revise vector, computed independently as documented in replay acceptance,
  and compares the current request and replayed response. No claim of a frozen Record vector.
* Reject a single writer for measurement and session v1. BrewMeasurementRequestHash
  preserves exact UTC ticks while BrewSessionRequestHashWriter truncates; applying either
  rule generically would alter identity. Sharing low-level framing alone does not remove
  the versioned order and null markers, and puts persisted replay across both domains at risk.
* Keep distinct time rules: AccountCommandValidation validates an IANA patch;
  BrewMeasurementWriteValidation also resolves a system zone and checks the local day.
  Do not normalize away invalid observation precision. Server timestamps already share
  NormalizeUtcToMicroseconds across measurement writers. Reject adding a public adapter
  helper without a real adapter: the unavailable provider supplies no timestamp; the
  record-and-revise card requires microseconds and confirmation independently checks all
  three timestamps. Do not truncate evidence at verification to turn invalid data into consent.
* Schema version reading is shared. InventoryAuditJson.TryReadNullableGuid rejects empty
  GUIDs at parse time; BrewMeasurementAuditSnapshots.TryReadOptionalGuid parses nullable
  GUIDs separately from semantic checks. Reject swapping in a different legacy parser as
  a refactor. Likewise keep inventory and measurement precision separate.
* AreSnapshotsEqual now uses record equality on the sealed scalar BrewObservationSnapshot.
  Keep explicit hash field ordering separate from replacement validation and conversion to
  BrewObservationInput: the 13 required keys (including intentional nulls) are not Record
  defaults or the resolved historical snapshot. No second public correction contract.
  Keep the two saves local: revision collisions, recalculation and rollback differ from usage.
  Consequence code/text selection is covered by 32b2e8f and its differential checks.
