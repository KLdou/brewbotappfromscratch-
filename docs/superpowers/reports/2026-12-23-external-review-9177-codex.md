# 9177f6df36ed — Slice 8 design review (9978682..9177f6d)

* #1–5 implemented, see 2026-12-14-brew-measurements-input-consistency-acceptance-codex.md
  §§ Проверка замечаний 8A and Воспроизведение RED: trusted proof not client hash,
  13 required replacement keys, Account/Equipment locks before Session, explicit
  selection instead of implicit OG, FG context matrix. Rechecked later persistence,
  confirmation and replay hardening (2026-12-21-brew-measurement-replay,
  2026-12-23-measurement-final-commit-guard acceptance reports).
* P3 verification adopted: same 8A report has locked restore, successful build before
  no-build tests, per-class counts and independent behavioral failures. Reuse advice
  accepted as invariants, not a demand to reuse private 7B helpers: immutable target
  replay, two-phase initialization and version discipline tested by BrewMeasurementWriteHistoryTests
  (R2 after R3 at equal time), WriteTransaction and WriteReplay tests. Precision bounds
  in BrewMeasurementValidationTests:180,260 and UTC equivalence in RequestHashTests:15.
  CommandsTests:149 supports distinct same-day observations. Postgres.IntegrationTests
  BrewMeasurementSlice8ADatabaseTests covers two keys, same key and failure between
  phases (308,389); test definitions reviewed, not a new live write run.
* #8B/C dependencies now implemented, not deferred. BrewMeasurementCorrectionServiceTests:131,185
  checks corrected OG Brix once, US fl oz → 29.57 ml and tiny volume rounding to zero.
  See 2026-12-14-brew-measurements-selection-and-corrections-acceptance-codex.md for
  SG vs Brix, precision policy and retained raw input. BrewActualResultCorrectionTests:210
  and BrewActualResultWriterCorrectionsTests:306 distinguish a changed OG revision even
  at equal value and fixed FG. Historical correction is not a new ABV input.
  2026-12-21-brew-actual-results-write-acceptance-codex.md and
  2026-12-22-brew-actual-results-read-acceptance-codex.md cover persistence, commands
  and MES-09 GET history: exact saved revision/role links and boil bounds, not today's
  selections, no latest-run substitution. No schema or read changes here.
