# APP-EQUIP-GET-01 — stopped RESULT103 independent review

Date 2026-10-13; REVIEWING104; baseline2056752233538151542694ef64dfe537d11f7e2c.
Not accepted yet. Gemini reports225 Application/17 DI/17 GET green; Codex source review and new
behavioral regressions found two gaps. No new implementation commit. Correction round1 follows.

1. EquipmentRepository detail projects all optional device fields before owner/archive filtering,
   which happens after FirstOrDefaultAsync. Default GET therefore fetches archived device calibration
   and Notes before hiding it. Required single SQL projection must filter device owner/parent/archive
   before materialization. Composite FK/nav joins currently enforce owner/parent; no cross-owner leak
   is claimed. Preserve the one-SELECT budget and direct nullable field projection.
2. EquipmentQueries CanonicalizeKind/CanonicalizeStatus use ToLowerInvariant, not the contracted
   OrdinalIgnoreCase comparator. On actual .NET10, Kelvin-sign `Kettle` lowercases to `kettle` but is
   not ordinal-ignore-case equal to `Kettle`; current code incorrectly accepts it. Use exact ordinal
   case-insensitive matching against canonical vocabulary for both filters.

Remove device fallback values (`string.Empty`, UnixEpoch, concurrency1) in the corrected projection;
required persisted columns should come directly from a matched device, optional fields retain null.
These fallbacks are unreachable for a valid non-null device row but contradict the no-invented-values
contract and obscure the projection invariant. Do not introduce speculative InvalidData policies.

A separate read-only Codex reviewer confirmed the pre-materialization finding and checked DTOs,
ownership/nav constraints, paging, cancellation, DI and nullable projections. Its Unicode hypothesis
was verified by Codex through the actual .NET10 test, rather than accepted without execution.
Tool card also needs exact trim/blank=null for both filters, query-null errors and precedence,
explicit null≠zero/rawOffset-with-null-unit semantics, expected successful example and untrusted notes.

Codex prepared two additional tests without changing the original frozen5:

- EquipmentProjectionReadTests.Default_detail_filters_all_three_archive_levels_before_materialization:
  actual reader-only GET against active fixed generation, succeeds through preflight/DTO but fails
  required SQL archive predicates for root/power/device. One failure, zero skips.
- EquipmentFilterComparisonTests.Unicode_kelvin_sign_is_not_an_ordinal_case_variant_of_kettle:
  runtime OrdinalIgnoreCase precondition passes, then actual required InvalidRequest assertion fails
  because current query accepts the unknown spelling. One failure, zero skips.

Evidence `.artifacts/equipment-get-01/codex-c1-red-5180f3308c434ead995b9eab7a463a00`.
Clean Release solution build with `--no-restore -m`, then selected GET regression Release/net10.0
`--no-build --no-restore --filter FullyQualifiedName~EquipmentProjectionReadTests`, TRXprojection-red.
Clean Application test-project build after the second test, then selected pure regression with
`--filter FullyQualifiedName~EquipmentFilterComparisonTests`, TRXcomparison-red. Both actual test
commands use `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, processors16.
Exact host times/exits in ignored build-summary/test-summary/comparison-summary files. No unrelated
GET or mutating/round-trip suite, database write, fixture update or runtime adapter implementation.

Codex extended the scenario catalog with the new exact GET method. Freeze both new tests together
with the original five in equipment-query-c1-red-lock.json. If SQL translation uses an equivalent
archive expression the textual predicate assertion cannot recognize, report that concrete SQL to
Codex for requirement-based review; do not weaken/change it silently. Final acceptance still includes
independent review of owner/parent predicates and actual SQL, beyond counting predicates.

Remaining source/tests/fixtures and unrelated user files preserved. RED evidence is retained for the
bounded correction. Task commands/writes stopped before publishing C1 READY.
