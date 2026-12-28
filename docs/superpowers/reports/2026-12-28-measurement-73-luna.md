# P2 Measurement 7.3 / 7.4 / 8.5 / 8.7 audit (Luna)

Base: `4c59b74b5db2109ba8501a2b9931d0aba5d3c9c6`. Scope was read-only product audit plus existing offline test evidence. No production files, test files, live database, or PostgreSQL suite were changed/run.

## 7.3 — correction metadata, reasons, and warnings

**Mixed verdict: metadata and unavailable reasons are implemented; warning propagation is a real gap.** `BrewMeasurementCorrectionService` gets formula identity from the target metric's `Formula` first, then searches the expected target formula key, then falls back to the policy formula (`BrewMeasurementCorrectionService.cs:120-132,331-342,388-399,490-497`). It does not take an arbitrary first/last helper formula. Failure paths keep value/unit unavailable and supply stable reasons; application tests assert formula metadata and missing temperature/calibration/WCF reasons (`BrewMeasurementCorrectionServiceTests.cs:39-104,130-170,289-360`).

The correction outcome/DTO have no warning member, and the service never reads calculation warnings (`Models/Results/BrewMeasurementCorrectionOutcome.cs`, `Models/Results/BrewMeasurementCorrection.cs`, `BrewMeasurementCorrectionService.cs`). Thus a successful early-fermentation Terrill result's precision warning cannot be returned by this command, and replay has no persisted response warning to preserve. Add a correction warning contract and fresh/replay tests in a separately assigned source change; this assignment forbids production edits. Keep Brix internal/storage unit distinct from display serialization as the existing result contract requires.

## 7.4 — volume method, StepId, stage and offset

**No demonstrated product gap; one useful coverage gap.** Validation's accepted-record matrix includes Volume methods Volumetric, Other, Unknown (and null) with no StepId (`BrewMeasurementValidationTests.cs:32-86`). `BrewMeasurementCorrectionService` dispatches Volume independent of method and uses unit conversion (`BrewMeasurementCorrectionService.cs:446-527`). Existing correction assertions verify 21.45 L → 21450 ml for Volumetric and unsupported offset gives unavailable/null result (`BrewMeasurementCorrectionServiceTests.cs:238-267,316-360`). Kind=Other rejection is separate validation behavior; invalid Stage is rejected on both Record and Revise (`BrewMeasurementValidationTests.cs:467-510`).

The accepted matrix and method-independent implementation support the contract, but no correction-service assertion exercises Other and Unknown to 21450 ml. Follow-up coverage for all three methods and the 7.3 warning fix are documented in 2026-12-28-measurement-warnings-73-luna.md. Existing invalid-offset coverage does not depend on StepId. Stage controls semantic role; absence of StepId is valid for volume.

## 8.5 — immutable legacy 8A confirmed Revise replay

**Pass; evidence already exists and pins the historical sample.** `BrewMeasurementWriteHistoryTests.cs:450-478,490-573` contains a fixed synthetic legacy 8A committed Revise sample, literal v1 request hash `ad8aea6cbf56843f98a760d77f92c3b002d7ec70c41e50fc001da3f423278359`, and literal original schema-v1 confirmed audit JSON with `wasConfirmed` and `confirmedPreviewHash`; operation-level confirmation witness fields are null. It asserts the independent historical hash against the current hash implementation before replay, then exercises the real public repository replay and verifies the original revision/audit observation, `WasReplayed`, and zero saves/commits. This does not derive the expected value from the current serializer.

Production replay checks exactly one committed operation/history row and validates its snapshot (`BrewMeasurementWriteRepository.History.cs:16-88`). Legacy confirmation acceptance is narrowly limited to a Revise with non-null audit preview hash and all operation confirmation witness fields empty (`:95-130`); malformed/mismatched audit evidence fails closed. Existing same-version confirmed replay and audit-corruption tests are also in `BrewMeasurementWriteReplayTests.cs:488-578`.

## 8.7 — locking, committed state, races

**Sequential replay/lock behavior is covered; PostgreSQL same-key race proof is absent from inspected tests.** `BrewMeasurementWriteRepository.cs:396-438` acquires the owner/key idempotency advisory lock before lookup, only treats `Committed` as replayable, then validates the expected request hash/kind/target and committed timestamp before returning stored history. Offline replay tests assert lock order, replay after session cancellation, changed-intent conflict, and corrupt-audit rejection (`BrewMeasurementWriteReplayTests.cs:86-173`); this is serial fake-UoW evidence, not concurrency proof.

I found no same-key concurrent BrewMeasurement test. Existing race handling around a synthetic commit exception is a conflict mapping test (`BrewMeasurementWriteReplayTests.cs:195-207`), not two callers racing through PostgreSQL. Review's different-key race remains a distinct scenario and should stay unchanged. Missing live scenarios should be added only in the PG suite in a separate task: (1) same transaction updates settings+calibration; (2) two independently committed changes with observed-order assertions; (3) barrier-coordinated identical same-key/same-intent calls yielding two successes, same operation/revision, one replay, one revision/event/audit and one version increment. No live database test was run here.

## Verification / boundaries

The only changed path is this report. Existing focused offline suites are run separately in the final gate with `-SkipFull` because this is report-only. No DB, PG suite, stage, commit, configuration, or mailbox actions were performed. All shell commands completed; no running sessions remain.
