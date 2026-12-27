using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Repositories;
using static BrewBotApp.Infrastructure.Tests.Repositories.BrewActualResultWriterTestData;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewActualResultWriterTests
{
    [Fact]
    public async Task StageAsync_positive_end_to_end_stages_calculation_corrections_and_inputs_without_saving_or_mutating_session()
    {
        var session = MakeSession(boilStepId: BoilStepId);
        var uow = CreateBaseUnitOfWork(session: session);

        var og = MakeHydrometerMeasurement("OG", 1.050m, "PostBoil", "BeforeAlcohol");
        var fg = MakeHydrometerMeasurement("FG", 1.010m, "Fermentation", "AlcoholPresent");
        var preBoil = MakeHydrometerMeasurement(
            "PreBoilGravity",
            1.050m,
            "PreBoil",
            "BeforeAlcohol"
        );
        var postVol = MakeVolumeMeasurement("PostBoilVolume", 20m, "L", "PostBoil");
        var hop = MakeUsage("Magnum", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30));

        uow.RegisterTable([og.Selection, fg.Selection, preBoil.Selection, postVol.Selection]);
        uow.RegisterTable([
            og.Measurement,
            fg.Measurement,
            preBoil.Measurement,
            postVol.Measurement,
        ]);
        uow.RegisterTable([og.Revision, fg.Revision, preBoil.Revision, postVol.Revision]);
        uow.RegisterTable([hop.Usage]);
        uow.RegisterTable([hop.Revision]);

        var writer = new BrewActualResultWriter(uow, CreateRealCalculator());
        var res = await writer.StageAsync(DefaultContext());

        Assert.True(res.IsSuccess);
        var receipt = res.Value!;
        Assert.NotEqual(Guid.Empty, receipt.CalculationId);
        Assert.Equal(5.32m, receipt.Snapshot.AbvPercent);
        Assert.Equal(41.52m, receipt.Snapshot.Ibu);
        Assert.Equal(20000m, receipt.Snapshot.PostBoilMl);

        // No SaveChanges, BeginTransaction, Remove, or session pointer mutation
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.Equal(0, uow.BeginTransactionCallCount);
        Assert.Empty(uow.RemovedEntities);
        Assert.Null(session.CurrentCalculationId);

        var calcRow = Assert.Single(uow.AddedEntities.OfType<BrewCalculationRow>());
        Assert.Equal(receipt.CalculationId, calcRow.Id);
        Assert.Equal(OwnerId, calcRow.UserId);
        Assert.Equal(PlanId, calcRow.BrewPlanId);
        Assert.Equal(PlanRevisionId, calcRow.PlanRevisionId);
        Assert.Equal(SessionId, calcRow.BrewSessionId);
        Assert.Equal("ActualResult", calcRow.Scope);
        Assert.Equal(PlanConcurrencyVersion, calcRow.PlanVersion);
        Assert.Equal(SessionConcurrencyVersion, calcRow.SessionVersion);
        Assert.Null(calcRow.CalculationPolicyId);
        Assert.Equal("1.0.0", calcRow.EngineVersion);
        Assert.Equal("asbc_balling_abv", calcRow.AbvMethod);
        Assert.Equal("1.0.0", calcRow.AbvFormulaVersion);
        Assert.Equal(5.32m, calcRow.AbvPercent);
        Assert.Equal("tinseth_ibu", calcRow.IbuMethod);
        Assert.Equal("1.0.0", calcRow.IbuFormulaVersion);
        Assert.Equal(41.52m, calcRow.Ibu);
        Assert.Equal(20000m, calcRow.PostBoilMl);
        Assert.Null(calcRow.PreBoilMl);
        Assert.Null(calcRow.IntoFermenterMl);
        Assert.Null(calcRow.PackagedMl);
        Assert.Null(calcRow.PredictedIntoFermenterMl);
        Assert.Null(calcRow.ColorEbc);
        Assert.Null(calcRow.EffectiveEfficiencyPercent);
        Assert.Null(calcRow.EffectiveEfficiencyBasis);
        Assert.Equal("Unknown", calcRow.EfficiencySource);
        Assert.Equal(BoilStepId, calcRow.BoilStepId);
        Assert.Equal(BoilStepConcurrencyVersion, calcRow.BoilStepVersion);
        Assert.Equal("Completed", calcRow.BoilStepStatus);
        Assert.Equal(BoilStartUtc, calcRow.BoilStartedAt);
        Assert.Equal(BoilEndUtc, calcRow.BoilEndedAt);
        Assert.Equal(OperationAtUtc, calcRow.CreatedAt);

        var stagedCorrections = uow.AddedEntities.OfType<MeasurementCorrectionRow>().ToList();
        Assert.Equal(4, stagedCorrections.Count);
        Assert.Equal(4, receipt.CreatedCorrectionIds.Count);
        Assert.All(stagedCorrections, c => Assert.Equal(OperationAtUtc, c.CreatedAt));

        var stagedMeasInputs = uow.AddedEntities.OfType<CalculationMeasurementInputRow>().ToList();
        Assert.Equal(4, stagedMeasInputs.Count);
        Assert.Equal(4, receipt.MeasurementInputs.Count);
        Assert.All(
            stagedMeasInputs,
            mi =>
            {
                Assert.Equal(calcRow.Id, mi.CalculationId);
                Assert.Equal(OwnerId, mi.UserId);
                Assert.Equal(SessionId, mi.BrewSessionId);
                Assert.NotNull(mi.CorrectionId);
                Assert.NotEqual(Guid.Empty, mi.CorrectionId.Value);
                Assert.Equal(OperationAtUtc, mi.CreatedAt);
            }
        );

        var stagedUsageInputs = uow.AddedEntities.OfType<CalculationUsageInputRow>().ToList();
        var usageInput = Assert.Single(stagedUsageInputs);
        Assert.Equal(calcRow.Id, usageInput.CalculationId);
        Assert.Equal(hop.Revision.Id, usageInput.UsageRevisionId);
        Assert.Equal(12m, usageInput.EffectiveAlphaAcidPercent);
        Assert.Equal("Snapshot", usageInput.EffectiveAlphaAcidPercentSource);
        Assert.Null(usageInput.EffectiveExtractAsIsPercent);
        Assert.Equal("Unknown", usageInput.EffectiveExtractAsIsPercentSource);
        Assert.Null(usageInput.EffectiveColorEbc);
        Assert.Equal("Unknown", usageInput.EffectiveColorEbcSource);
        Assert.Equal(OperationAtUtc, usageInput.CreatedAt);
    }

    [Theory]
    [InlineData("Brewing")]
    [InlineData("Fermenting")]
    [InlineData("Packaging")]
    [InlineData("Completed")]
    public async Task StageAsync_supports_active_and_completed_statuses_and_handles_empty_dataset(
        string status
    )
    {
        var uow = CreateBaseUnitOfWork(session: MakeSession(status: status, boilStepId: null));
        var writer = new BrewActualResultWriter(uow, CreateRealCalculator());

        var res = await writer.StageAsync(DefaultContext());

        Assert.True(res.IsSuccess);
        var calcRow = Assert.Single(uow.AddedEntities.OfType<BrewCalculationRow>());
        Assert.Equal("ActualResult", calcRow.Scope);
        Assert.Null(calcRow.BoilStepId);
        Assert.Contains("OG_MISSING", calcRow.MissingInputCodes);
        Assert.Contains("BOIL_STEP_MISSING", calcRow.MissingInputCodes);
        Assert.Empty(uow.AddedEntities.OfType<MeasurementCorrectionRow>());
        Assert.Empty(uow.AddedEntities.OfType<CalculationMeasurementInputRow>());
        Assert.Empty(uow.AddedEntities.OfType<CalculationUsageInputRow>());
    }

    [Fact]
    public async Task StageAsync_rejects_cancelled_archived_version_mismatch_and_invalid_operation_timestamp_with_zero_staged_rows()
    {
        // Cancelled -> Conflict
        var uowCancelled = CreateBaseUnitOfWork(session: MakeSession(status: "Cancelled"));
        var cancelledRes = await new BrewActualResultWriter(
            uowCancelled,
            CreateRealCalculator()
        ).StageAsync(DefaultContext());
        Assert.False(cancelledRes.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, cancelledRes.Error!.Kind);
        Assert.Empty(uowCancelled.AddedEntities);

        // Archived -> Conflict
        var uowArchived = CreateBaseUnitOfWork(
            session: MakeSession(archivedAt: OperationAtUtc.AddDays(-1))
        );
        var archivedRes = await new BrewActualResultWriter(
            uowArchived,
            CreateRealCalculator()
        ).StageAsync(DefaultContext());
        Assert.False(archivedRes.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, archivedRes.Error!.Kind);
        Assert.Empty(uowArchived.AddedEntities);

        // ConcurrencyVersion mismatch -> Conflict
        var uowMismatch = CreateBaseUnitOfWork(session: MakeSession(concurrencyVersion: 9));
        var mismatchRes = await new BrewActualResultWriter(
            uowMismatch,
            CreateRealCalculator()
        ).StageAsync(DefaultContext(sessionVersion: 7));
        Assert.False(mismatchRes.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, mismatchRes.Error!.Kind);
        Assert.Empty(uowMismatch.AddedEntities);

        // Non-UTC OperationAtUtc -> InvalidData
        var uowNonUtc = CreateBaseUnitOfWork();
        var nonUtcRes = await new BrewActualResultWriter(
            uowNonUtc,
            CreateRealCalculator()
        ).StageAsync(
            DefaultContext(
                operationAtUtc: new DateTimeOffset(2026, 12, 21, 15, 0, 0, TimeSpan.FromHours(3))
            )
        );
        Assert.False(nonUtcRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, nonUtcRes.Error!.Kind);
        Assert.Empty(uowNonUtc.AddedEntities);

        // Sub-microsecond OperationAtUtc -> InvalidData
        var uowSubUs = CreateBaseUnitOfWork();
        var subUsRes = await new BrewActualResultWriter(
            uowSubUs,
            CreateRealCalculator()
        ).StageAsync(DefaultContext(operationAtUtc: OperationAtUtc.AddTicks(1)));
        Assert.False(subUsRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, subUsRes.Error!.Kind);
        Assert.Empty(uowSubUs.AddedEntities);
    }

    [Fact]
    public async Task StageAsync_with_missing_or_non_timed_selected_boil_step_returns_InvalidData_before_calling_calculator()
    {
        var recorder = new RecordingActualResultCalculator(CreateRealCalculator());

        // Selected BoilStepId missing -> InvalidData without calling CALC
        var uowMissingStep = CreateBaseUnitOfWork(
            session: MakeSession(boilStepId: BoilStepId),
            steps: []
        );
        var missingRes = await new BrewActualResultWriter(uowMissingStep, recorder).StageAsync(
            DefaultContext()
        );
        Assert.False(missingRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, missingRes.Error!.Kind);
        Assert.Empty(recorder.Calls);
        Assert.Empty(uowMissingStep.AddedEntities);

        // Selected BoilStepId is non-Timed -> InvalidData without calling CALC
        var uowManualStep = CreateBaseUnitOfWork(
            session: MakeSession(boilStepId: BoilStepId),
            steps: [MakeStep(BoilStepId, kind: "Manual")]
        );
        var manualRes = await new BrewActualResultWriter(uowManualStep, recorder).StageAsync(
            DefaultContext()
        );
        Assert.False(manualRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, manualRes.Error!.Kind);
        Assert.Empty(recorder.Calls);
        Assert.Empty(uowManualStep.AddedEntities);
    }

    [Fact]
    public async Task StageAsync_honors_cancellation_before_read_and_before_staging_and_handles_calculator_failure()
    {
        var uow = CreateBaseUnitOfWork();

        // Pre-read cancellation
        using var ctsBefore = new CancellationTokenSource();
        ctsBefore.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            new BrewActualResultWriter(uow, CreateRealCalculator()).StageAsync(
                DefaultContext(),
                ctsBefore.Token
            )
        );
        Assert.Empty(uow.AddedEntities);

        // Cancellation right before staging (triggered during CALC)
        using var ctsBeforeStage = new CancellationTokenSource();
        var recorder = new RecordingActualResultCalculator(CreateRealCalculator())
        {
            OnCalculate = _ => ctsBeforeStage.Cancel(),
        };
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            new BrewActualResultWriter(uow, recorder).StageAsync(
                DefaultContext(),
                ctsBeforeStage.Token
            )
        );
        Assert.Empty(uow.AddedEntities);

        // Calculator failure -> returns failure, stages 0 rows
        var failingCalc = new RecordingActualResultCalculator(CreateRealCalculator())
        {
            Override = _ =>
                CommandResult<BrewActualResultSnapshot>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "CalcFailed")
                ),
        };
        var failRes = await new BrewActualResultWriter(uow, failingCalc).StageAsync(
            DefaultContext()
        );
        Assert.False(failRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, failRes.Error!.Kind);
        Assert.Equal("CalcFailed", failRes.Error.Field);
        Assert.Empty(uow.AddedEntities);
    }

    [Fact]
    public async Task StageAsync_forwards_exact_projection_fields_matches_receipt_to_staged_rows_and_never_mutates_previous_calculation()
    {
        var prevCalcId = DeterministicGuid("fwd-prev-calc");
        var prevCalc = new BrewCalculationRow
        {
            Id = prevCalcId,
            UserId = OwnerId,
            BrewPlanId = PlanId,
            PlanRevisionId = PlanRevisionId,
            BrewSessionId = SessionId,
            Scope = "ActualResult",
            PlanVersion = 9,
            SessionVersion = 4,
            EngineVersion = "1.0.0",
            EfficiencySource = "Unknown",
            AbvPercent = 4.99m,
            MissingInputCodes = ["OLD_CODE"],
            CreatedAt = BoilStartUtc.AddHours(-2),
        };
        var uow = CreateBaseUnitOfWork(
            session: MakeSession(boilStepId: BoilStepId, currentCalculationId: prevCalcId)
        );
        uow.RegisterTable([prevCalc]);

        var og = MakeHydrometerMeasurement(
            "OG",
            1.050m,
            "PostBoil",
            "BeforeAlcohol",
            tempC: 24.5m,
            calTempC: 15.5m,
            offset: -0.002m,
            offsetUnit: "SG"
        );
        var fg = MakeRefractometerMeasurement(
            "FG",
            6.24m,
            "Fermentation",
            "AlcoholPresent",
            wcf: 1.045m,
            offset: null,
            offsetUnit: "Brix"
        );
        var preVol = MakeVolumeMeasurement("PreBoilVolume", 0m, "ml", "PreBoil");
        var canonicalId = DeterministicGuid("canon-magnum");
        var revOccurredAt = BoilStartUtc.AddMinutes(25);
        var hop = MakeUsage(
            "Magnum",
            30m,
            "g",
            "WholeLeaf",
            12m,
            revOccurredAt,
            canonicalAtUseId: canonicalId
        );
        var hopEvent = MakeUsageEvent(
            hop.Usage.Id,
            hop.Revision.OperationId,
            BoilStepId,
            eventOccurredAt: BoilStartUtc.AddMinutes(89)
        );

        uow.RegisterTable([og.Selection, fg.Selection, preVol.Selection]);
        uow.RegisterTable([og.Measurement, fg.Measurement, preVol.Measurement]);
        uow.RegisterTable([og.Revision, fg.Revision, preVol.Revision]);
        uow.RegisterTable([hop.Usage]);
        uow.RegisterTable([hop.Revision]);
        uow.RegisterTable([hopEvent]);

        var recorder = new RecordingActualResultCalculator(CreateRealCalculator());
        var res = await new BrewActualResultWriter(uow, recorder).StageAsync(DefaultContext());

        Assert.True(res.IsSuccess);
        var facts = Assert.Single(recorder.Calls);
        var ogFact = facts.Selections.Single(s => s.Role == "OG").CurrentRevision;
        Assert.Equal(24.5m, ogFact.TemperatureC);
        Assert.Equal(15.5m, ogFact.CalibrationTemperatureC);
        Assert.Equal(-0.002m, ogFact.InstrumentOffset);
        Assert.Equal("SG", ogFact.InstrumentOffsetUnit);

        var fgFact = facts.Selections.Single(s => s.Role == "FG").CurrentRevision;
        Assert.Equal(1.045m, fgFact.WortCorrectionFactor);
        Assert.Null(fgFact.InstrumentOffset);
        Assert.Equal("Brix", fgFact.InstrumentOffsetUnit);

        var preVolFact = facts.Selections.Single(s => s.Role == "PreBoilVolume").CurrentRevision;
        Assert.Equal(0m, preVolFact.RawValue);
        Assert.Equal("ml", preVolFact.RawUnit);

        var hopFact = Assert.Single(facts.Usages);
        Assert.Equal(canonicalId, hopFact.CanonicalAtUseId);
        Assert.Equal(revOccurredAt, hopFact.OccurredAt);
        Assert.Equal(BoilStepId, hopFact.EventStepId);

        // Receipt IDs match staged rows exactly
        var receipt = res.Value!;
        var stagedCalc = Assert.Single(uow.AddedEntities.OfType<BrewCalculationRow>());
        Assert.Equal(receipt.CalculationId, stagedCalc.Id);
        Assert.Equal(0m, stagedCalc.PreBoilMl);
        Assert.Equal(
            receipt.CreatedCorrectionIds.OrderBy(x => x),
            uow.AddedEntities.OfType<MeasurementCorrectionRow>().Select(c => c.Id).OrderBy(x => x)
        );
        var stagedMiById = uow
            .AddedEntities.OfType<CalculationMeasurementInputRow>()
            .ToDictionary(x => x.Id);
        Assert.Equal(receipt.MeasurementInputs.Count, stagedMiById.Count);
        foreach (var rmi in receipt.MeasurementInputs)
        {
            var row = stagedMiById[rmi.InputId];
            Assert.Equal(rmi.Role, row.Role);
            Assert.Equal(rmi.MeasurementRevisionId, row.MeasurementRevisionId);
            Assert.Equal(rmi.CorrectionId, row.CorrectionId);
        }

        var stagedUi = Assert.Single(uow.AddedEntities.OfType<CalculationUsageInputRow>());
        var rui = Assert.Single(receipt.UsageInputs);
        Assert.Equal(rui.InputId, stagedUi.Id);
        Assert.Equal(rui.UsageRevisionId, stagedUi.UsageRevisionId);
        Assert.Equal(canonicalId, stagedUi.CanonicalAtCalculationId);

        // Previous calculation row was NOT mutated
        Assert.Equal(4.99m, prevCalc.AbvPercent);
        Assert.Equal(["OLD_CODE"], prevCalc.MissingInputCodes);
    }

    [Fact]
    public async Task StageAsync_rejects_calculator_injected_foreign_step_original_extract_canonical_or_usage_references_with_zero_staged_rows()
    {
        var realCalc = CreateRealCalculator();
        var canonicalId = DeterministicGuid("inj-canon");
        var og = MakeRefractometerMeasurement(
            "OG",
            13.00m,
            "PostBoil",
            "BeforeAlcohol",
            wcf: 1.04m
        );
        var fg = MakeRefractometerMeasurement(
            "FG",
            6.24m,
            "Fermentation",
            "AlcoholPresent",
            wcf: 1.04m
        );
        var preBoil = MakeHydrometerMeasurement("PreBoilGravity", 1.050m, "PreBoil");
        var postVol = MakeVolumeMeasurement("PostBoilVolume", 20m, "L", "PostBoil");
        var hop = MakeUsage(
            "Magnum",
            30m,
            "g",
            "WholeLeaf",
            12m,
            BoilStartUtc.AddMinutes(30),
            canonicalAtUseId: canonicalId
        );
        var voidHop = MakeUsage(
            "VoidHop",
            10m,
            "g",
            "WholeLeaf",
            10m,
            BoilStartUtc.AddMinutes(30),
            usageId: DeterministicGuid("inj-void-u"),
            revisionId: DeterministicGuid("inj-void-r"),
            isVoid: true
        );

        RepositoryTestUnitOfWork BuildUow(Guid? boilStepId = null)
        {
            var uow = CreateBaseUnitOfWork(session: MakeSession(boilStepId: boilStepId));
            uow.RegisterTable([og.Selection, fg.Selection, preBoil.Selection, postVol.Selection]);
            uow.RegisterTable([
                og.Measurement,
                fg.Measurement,
                preBoil.Measurement,
                postVol.Measurement,
            ]);
            uow.RegisterTable([og.Revision, fg.Revision, preBoil.Revision, postVol.Revision]);
            uow.RegisterTable([hop.Usage, voidHop.Usage]);
            uow.RegisterTable([hop.Revision, voidHop.Revision]);
            return uow;
        }

        var mutations = new (
            string Name,
            Guid? BoilStepId,
            Func<BrewActualResultSnapshot, BrewActualResultSnapshot> Mutate
        )[]
        {
            ("ForeignBoilStepId", BoilStepId, s => s with { BoilStepId = OtherStepId }),
            ("WrongBoilStepVersion", BoilStepId, s => s with { BoilStepVersion = 999 }),
            ("WrongBoilStepStatus", BoilStepId, s => s with { BoilStepStatus = "Active" }),
            (
                "WrongBoilStartedAt",
                BoilStepId,
                s => s with { BoilStartedAt = BoilStartUtc.AddMinutes(1) }
            ),
            (
                "WrongBoilEndedAt",
                BoilStepId,
                s => s with { BoilEndedAt = BoilEndUtc.AddMinutes(1) }
            ),
            ("InjectedBoilStepWhenNull", null, s => s with { BoilStepId = BoilStepId }),
            (
                "ForeignOriginalExtractRevisionIdOnFg",
                BoilStepId,
                s =>
                    s with
                    {
                        MeasurementInputs = s
                            .MeasurementInputs.Select(m =>
                                m.Role == "FG"
                                    ? m with
                                    {
                                        CorrectionOutcome = m.CorrectionOutcome with
                                        {
                                            OriginalExtractRevisionId = DeterministicGuid(
                                                "foreign-og-rev"
                                            ),
                                        },
                                    }
                                    : m
                            )
                            .ToArray(),
                    }
            ),
            (
                "NonNullOriginalExtractRevisionIdOnOg",
                BoilStepId,
                s =>
                    s with
                    {
                        MeasurementInputs = s
                            .MeasurementInputs.Select(m =>
                                m.Role == "OG"
                                    ? m with
                                    {
                                        CorrectionOutcome = m.CorrectionOutcome with
                                        {
                                            OriginalExtractRevisionId = og.Revision.Id,
                                        },
                                    }
                                    : m
                            )
                            .ToArray(),
                    }
            ),
            (
                "ForeignCanonicalAtCalculationId",
                BoilStepId,
                s =>
                    s with
                    {
                        UsageInputs = s
                            .UsageInputs.Select(u =>
                                u with
                                {
                                    CanonicalAtCalculationId = DeterministicGuid("foreign-canon"),
                                }
                            )
                            .ToArray(),
                    }
            ),
            (
                "NonNullIngredientReferenceId",
                BoilStepId,
                s =>
                    s with
                    {
                        UsageInputs = s
                            .UsageInputs.Select(u =>
                                u with
                                {
                                    IngredientReferenceId = DeterministicGuid("foreign-ref"),
                                }
                            )
                            .ToArray(),
                    }
            ),
            (
                "DuplicateMeasurementRole",
                BoilStepId,
                s =>
                    s with
                    {
                        MeasurementInputs =
                        [
                            .. s.MeasurementInputs.Take(3),
                            s.MeasurementInputs[0],
                        ],
                    }
            ),
            (
                "ForeignMeasurementRevision",
                BoilStepId,
                s =>
                    s with
                    {
                        MeasurementInputs = s
                            .MeasurementInputs.Select(m =>
                                m.Role == "FG"
                                    ? m with
                                    {
                                        MeasurementRevisionId = og.Revision.Id,
                                    }
                                    : m
                            )
                            .ToArray(),
                    }
            ),
            (
                "DuplicateUsageRevision",
                BoilStepId,
                s => s with { UsageInputs = [.. s.UsageInputs, s.UsageInputs.Single()] }
            ),
            (
                "InjectedVoidUsageRevision",
                BoilStepId,
                s =>
                    s with
                    {
                        UsageInputs =
                        [
                            .. s.UsageInputs,
                            new BrewActualResultUsageInput(
                                voidHop.Usage.Id,
                                voidHop.Revision.Id,
                                null,
                                null,
                                null,
                                "Unknown",
                                10m,
                                "Snapshot",
                                null,
                                "Unknown"
                            ),
                        ],
                    }
            ),
        };

        foreach (var (name, stepId, mutate) in mutations)
        {
            var uow = BuildUow(stepId);
            var recorder = new RecordingActualResultCalculator(realCalc)
            {
                Override = f =>
                {
                    var baseRes = realCalc.Calculate(f);
                    Assert.True(baseRes.IsSuccess, name);
                    return CommandResult<BrewActualResultSnapshot>.Success(mutate(baseRes.Value!));
                },
            };

            var res = await new BrewActualResultWriter(uow, recorder).StageAsync(DefaultContext());
            Assert.False(res.IsSuccess, $"Expected InvalidData for mutation '{name}'");
            Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
            Assert.Empty(uow.AddedEntities);
        }
    }

    [Fact]
    public async Task StageAsync_rejects_isolated_fg_correction_outcome_measurement_revision_mismatch_and_stages_matched_control()
    {
        var realCalc = CreateRealCalculator();
        var og = MakeRefractometerMeasurement(
            "OG",
            13.00m,
            "PostBoil",
            "BeforeAlcohol",
            wcf: 1.04m
        );
        var fg = MakeRefractometerMeasurement(
            "FG",
            6.24m,
            "Fermentation",
            "AlcoholPresent",
            wcf: 1.04m
        );
        Assert.NotEqual(og.Revision.Id, fg.Revision.Id);

        RepositoryTestUnitOfWork BuildUow()
        {
            var uow = CreateBaseUnitOfWork(session: MakeSession(boilStepId: BoilStepId));
            uow.RegisterTable([og.Selection, fg.Selection]);
            uow.RegisterTable([og.Measurement, fg.Measurement]);
            uow.RegisterTable([og.Revision, fg.Revision]);
            return uow;
        }

        // Negative case: mutate ONLY FG's CorrectionOutcome.MeasurementRevisionId to OG revision; outer FG unchanged.
        {
            var uow = BuildUow();
            var recorder = new RecordingActualResultCalculator(realCalc)
            {
                Override = f =>
                {
                    var baseRes = realCalc.Calculate(f);
                    Assert.True(baseRes.IsSuccess, $"Unexpected calc error: {baseRes.Error}");
                    var mutated = baseRes.Value! with
                    {
                        MeasurementInputs = baseRes
                            .Value.MeasurementInputs.Select(m =>
                                m.Role == "FG"
                                    ? m with
                                    {
                                        CorrectionOutcome = m.CorrectionOutcome with
                                        {
                                            MeasurementRevisionId = og.Revision.Id,
                                        },
                                    }
                                    : m
                            )
                            .ToArray(),
                    };
                    var mutatedFg = Assert.Single(mutated.MeasurementInputs, m => m.Role == "FG");
                    Assert.Equal(fg.Revision.Id, mutatedFg.MeasurementRevisionId);
                    Assert.Equal(og.Revision.Id, mutatedFg.CorrectionOutcome.MeasurementRevisionId);
                    return CommandResult<BrewActualResultSnapshot>.Success(mutated);
                },
            };

            var res = await new BrewActualResultWriter(uow, recorder).StageAsync(DefaultContext());
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
            Assert.Equal("MeasurementInputs", res.Error?.Field);
            Assert.Empty(uow.AddedEntities);
        }

        // Fresh matched positive control: stages correction and calculation input referencing the same FG revision.
        {
            var uow = BuildUow();
            var res = await new BrewActualResultWriter(uow, realCalc).StageAsync(DefaultContext());
            Assert.True(res.IsSuccess, $"Unexpected stage error: {res.Error}");

            var fgInput = Assert.Single(
                uow.AddedEntities.OfType<CalculationMeasurementInputRow>(),
                r => r.Role == "FG"
            );
            var fgCorrection = Assert.Single(
                uow.AddedEntities.OfType<MeasurementCorrectionRow>(),
                c => c.MeasurementRevisionId == fg.Revision.Id
            );
            Assert.Equal(res.Value!.CalculationId, fgInput.CalculationId);
            Assert.Equal(fg.Revision.Id, fgInput.MeasurementRevisionId);
            Assert.Equal(fgCorrection.Id, fgInput.CorrectionId);
            Assert.Equal(fg.Revision.Id, fgCorrection.MeasurementRevisionId);
        }
    }

    [Fact]
    public async Task StageAsync_rejects_calculator_reusing_existing_correction_id_of_same_revision_when_outcome_differs_with_zero_staged_rows()
    {
        var realCalc = CreateRealCalculator();
        var ogRev1 = DeterministicGuid("corr-bound-og-r1");
        var ogRev2 = DeterministicGuid("corr-bound-og-r2");
        var fgRev = DeterministicGuid("corr-bound-fg-r");

        var og = MakeRefractometerMeasurement(
            "OG",
            13.00m,
            "PostBoil",
            "BeforeAlcohol",
            wcf: 1.04m,
            revisionId: ogRev2
        );
        var fg = MakeRefractometerMeasurement(
            "FG",
            6.24m,
            "Fermentation",
            "AlcoholPresent",
            wcf: 1.04m,
            revisionId: fgRev
        );

        var mismatchedOgUnavailableId = DeterministicGuid("corr-og-unavail");
        var mismatchedOgValueId = DeterministicGuid("corr-og-val");
        var mismatchedOgFormulaVersionId = DeterministicGuid("corr-og-fver");
        var mismatchedOgUnitId = DeterministicGuid("corr-og-unit");
        var mismatchedFgOldOgRevId = DeterministicGuid("corr-fg-old-ogrev");
        var mismatchedFgOldOgBrixId = DeterministicGuid("corr-fg-old-ogbrix");

        var candidateRows = new[]
        {
            new MeasurementCorrectionRow
            {
                Id = mismatchedOgUnavailableId,
                UserId = OwnerId,
                BrewSessionId = SessionId,
                MeasurementRevisionId = ogRev2,
                FormulaKey = "refractometer_wcf",
                FormulaVersion = "1.0.0",
                State = "Unavailable",
                CorrectedValue = null,
                CorrectedUnit = null,
                UnavailableReason = "MissingWortCorrectionFactor",
                CreatedAt = BoilStartUtc,
            },
            new MeasurementCorrectionRow
            {
                Id = mismatchedOgValueId,
                UserId = OwnerId,
                BrewSessionId = SessionId,
                MeasurementRevisionId = ogRev2,
                FormulaKey = "refractometer_wcf",
                FormulaVersion = "1.0.0",
                State = "Calculated",
                CorrectedValue = 13.000m,
                CorrectedUnit = "Brix",
                CreatedAt = BoilStartUtc,
            },
            new MeasurementCorrectionRow
            {
                Id = mismatchedOgFormulaVersionId,
                UserId = OwnerId,
                BrewSessionId = SessionId,
                MeasurementRevisionId = ogRev2,
                FormulaKey = "refractometer_wcf",
                FormulaVersion = "0.9.0",
                State = "Calculated",
                CorrectedValue = 12.500m,
                CorrectedUnit = "Brix",
                CreatedAt = BoilStartUtc,
            },
            new MeasurementCorrectionRow
            {
                Id = mismatchedOgUnitId,
                UserId = OwnerId,
                BrewSessionId = SessionId,
                MeasurementRevisionId = ogRev2,
                FormulaKey = "refractometer_wcf",
                FormulaVersion = "1.0.0",
                State = "Calculated",
                CorrectedValue = 12.500m,
                CorrectedUnit = "SG",
                CreatedAt = BoilStartUtc,
            },
            new MeasurementCorrectionRow
            {
                Id = mismatchedFgOldOgRevId,
                UserId = OwnerId,
                BrewSessionId = SessionId,
                MeasurementRevisionId = fgRev,
                FormulaKey = "refractometer_terrill_cubic",
                FormulaVersion = "1.0.0",
                State = "Calculated",
                CorrectedValue = 1.01117m,
                CorrectedUnit = "SG",
                OriginalExtractRevisionId = ogRev1,
                OriginalExtractBrix = 12.500m,
                CreatedAt = BoilStartUtc,
            },
            new MeasurementCorrectionRow
            {
                Id = mismatchedFgOldOgBrixId,
                UserId = OwnerId,
                BrewSessionId = SessionId,
                MeasurementRevisionId = fgRev,
                FormulaKey = "refractometer_terrill_cubic",
                FormulaVersion = "1.0.0",
                State = "Calculated",
                CorrectedValue = 1.01117m,
                CorrectedUnit = "SG",
                OriginalExtractRevisionId = ogRev2,
                OriginalExtractBrix = 12.400m,
                CreatedAt = BoilStartUtc,
            },
        };

        var cases = new (string Name, string Role, Guid MismatchedCorrectionId)[]
        {
            ("UnavailableStateMismatch", "OG", mismatchedOgUnavailableId),
            ("CorrectedValueMismatch", "OG", mismatchedOgValueId),
            ("FormulaVersionMismatch", "OG", mismatchedOgFormulaVersionId),
            ("CorrectedUnitMismatch", "OG", mismatchedOgUnitId),
            ("FgOldOgRevisionWithSameBrix", "FG", mismatchedFgOldOgRevId),
            ("FgDifferentOriginalExtractBrix", "FG", mismatchedFgOldOgBrixId),
        };

        foreach (var (name, role, mismatchedId) in cases)
        {
            var uow = CreateBaseUnitOfWork(session: MakeSession(boilStepId: null));
            uow.RegisterTable([og.Selection, fg.Selection]);
            uow.RegisterTable([og.Measurement, fg.Measurement]);
            uow.RegisterTable([og.Revision, fg.Revision]);
            uow.RegisterTable(candidateRows);

            var recorder = new RecordingActualResultCalculator(realCalc)
            {
                Override = f =>
                {
                    var baseRes = realCalc.Calculate(f);
                    Assert.True(baseRes.IsSuccess, name);
                    var mutated = baseRes.Value! with
                    {
                        MeasurementInputs = baseRes
                            .Value.MeasurementInputs.Select(m =>
                                m.Role == role ? m with { CorrectionId = mismatchedId } : m
                            )
                            .ToArray(),
                    };
                    return CommandResult<BrewActualResultSnapshot>.Success(mutated);
                },
            };

            var res = await new BrewActualResultWriter(uow, recorder).StageAsync(DefaultContext());
            Assert.False(res.IsSuccess, $"Expected InvalidData for '{name}'");
            Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
            Assert.Equal("MeasurementInputs", res.Error.Field);
            Assert.Empty(uow.AddedEntities);
        }
    }

    [Fact]
    public async Task StageAsync_rejects_calculator_returning_forbidden_actual_result_snapshot_fields_with_zero_staged_rows()
    {
        var realCalc = CreateRealCalculator();
        var mutations = new (
            string Name,
            Func<BrewActualResultSnapshot, BrewActualResultSnapshot> Mutate
        )[]
        {
            ("PredictedIntoFermenterMl", s => s with { PredictedIntoFermenterMl = 21000m }),
            ("ColorEbc", s => s with { ColorEbc = 16m }),
            ("EfficiencySourcePolicy", s => s with { EfficiencySource = "Policy" }),
            ("EfficiencySourceLowercase", s => s with { EfficiencySource = "unknown" }),
            ("EffectiveEfficiencyPercent", s => s with { EffectiveEfficiencyPercent = 75m }),
            (
                "EffectiveEfficiencyBasis",
                s => s with { EffectiveEfficiencyBasis = "IntoFermenter" }
            ),
        };

        foreach (var (name, mutate) in mutations)
        {
            var uow = CreateBaseUnitOfWork(session: MakeSession(boilStepId: null));
            var recorder = new RecordingActualResultCalculator(realCalc)
            {
                Override = f =>
                {
                    var baseRes = realCalc.Calculate(f);
                    Assert.True(baseRes.IsSuccess, name);
                    return CommandResult<BrewActualResultSnapshot>.Success(mutate(baseRes.Value!));
                },
            };

            var res = await new BrewActualResultWriter(uow, recorder).StageAsync(DefaultContext());
            Assert.False(res.IsSuccess, $"Expected InvalidData for '{name}'");
            Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
            Assert.Equal("CalculationSnapshot", res.Error.Field);
            Assert.Empty(uow.AddedEntities);
        }
    }
}
