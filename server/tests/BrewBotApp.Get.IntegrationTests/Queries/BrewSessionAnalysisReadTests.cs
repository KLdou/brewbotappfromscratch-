using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Recipes;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class BrewSessionAnalysisReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private static readonly Guid session1Id = Guid.Parse("00000013-0000-0000-0000-000000000001");
    private static readonly Guid session4Id = Guid.Parse("00000013-0000-0000-0000-000000000004");

    private readonly PersistentGetFixture fixture = fixture;

    [Fact]
    [Trait("GetScenario", "sessions.forecast")]
    public async Task ForecastActualCompositionAsync_reads_live_postgresql_session_and_enforces_ownership_and_archival()
    {
        var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var queries = session.GetRequiredService<IBrewSessionAnalysisQueries>();

        var res1 = await queries.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(session1Id)
        );
        Assert.True(res1.IsSuccess, $"Unexpected error: {res1.Error}");
        var forecast = Assert.IsType<BrewSessionActualForecast>(res1.Value);
        Assert.Equal(session1Id, forecast.BrewSessionId);
        Assert.Equal("Brewing", forecast.Status);
        Assert.Equal("Saved Revision 5", forecast.FrozenPlanNameSnapshot);

        var hidden4 = await queries.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(session4Id)
        );
        Assert.False(hidden4.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, hidden4.Error!.Kind);

        var foreignSession = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerB));
        var foreignQueries = foreignSession.GetRequiredService<IBrewSessionAnalysisQueries>();
        var foreignRes = await foreignQueries.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(session1Id)
        );
        Assert.False(foreignRes.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, foreignRes.Error!.Kind);

        session.Recorder.AssertZeroMutations();
        foreignSession.Recorder.AssertZeroMutations();
        Assert.Empty(session.Context.ChangeTracker.Entries());
        Assert.Empty(foreignSession.Context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "sessions.forecast.analysis")]
    public async Task Forecast_uses_latest_reference_for_late_mapped_usage_preserves_zero_color_and_enforces_isolation()
    {
        var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var repo = session.GetRequiredService<IBrewSessionAnalysisReadRepository>();
        var queries = session.GetRequiredService<IBrewSessionAnalysisQueries>();

        // Verify raw source projection on B: UsageNullCanonical rev2 (50g Malt, lot color 0, late-mapped to Pilsner rev2)
        var sourceRes = await repo.LoadForecastSourceAsync(
            ReadFixtureIds.OwnerA,
            session1Id,
            includeArchived: false
        );
        Assert.True(sourceRes.IsSuccess, $"Unexpected error: {sourceRes.Error}");
        var source = sourceRes.Value!;
        var lateUsage = Assert.Single(
            source.Usages,
            u => u.UsageId == SessionAnalysisFixtureIds.UsageNullCanonical
        );
        Assert.Equal(SessionAnalysisFixtureIds.UsageRevNullCanonicalV2, lateUsage.RevisionId);
        Assert.Equal(50m, lateUsage.Amount);
        Assert.Equal("g", lateUsage.Unit);
        Assert.Equal("Malt", lateUsage.IngredientKind);
        Assert.Null(lateUsage.CanonicalAtUseId);
        Assert.Equal(ReadFixtureIds.PilsnerMalt, lateUsage.CurrentCanonicalIngredientId);
        Assert.Equal(0m, lateUsage.ColorEbc);
        Assert.Null(lateUsage.ExtractPercent);
        Assert.Null(lateUsage.MoisturePercent);
        Assert.Equal(SessionAnalysisFixtureIds.RefPilsner2, lateUsage.ReferenceId);
        Assert.Equal(2, lateUsage.ReferenceRevisionNumber);
        Assert.Equal(81.25m, lateUsage.ReferenceExtractPercent);
        Assert.Equal("DryBasis", lateUsage.ReferenceExtractBasis);
        Assert.Equal(4.5m, lateUsage.ReferenceMoisturePercent);
        Assert.Equal(3.4m, lateUsage.ReferenceColorEbc);

        // Verify live ForecastActualCompositionAsync on unchanged Saved Revision 5:
        // zero/missing targets (TargetVolumeMl=0, TargetOgBrix=0, PlanEfficiencyPercent=0)
        // must yield null predictions, explicit diagnostics, and no inaccurate reference provenance.
        Assert.Equal(0m, source.TargetVolumeMl);
        Assert.Equal(0m, source.TargetOgBrix);
        Assert.Equal(0m, source.PlanEfficiencyPercent);

        var forecastRes = await queries.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(session1Id)
        );
        Assert.True(forecastRes.IsSuccess, $"Unexpected error: {forecastRes.Error}");
        var forecast = forecastRes.Value!;
        Assert.Equal(3, forecast.ActualUsageCount);
        Assert.Equal(2, forecast.FermentableUsageCount);
        Assert.Null(forecast.PredictedIntoFermenterMl);
        Assert.Null(forecast.PredictedPostBoilMl);
        Assert.Null(forecast.OgAtOriginalVolumeSg);
        Assert.Null(forecast.OgAtOriginalVolumeBrix);
        Assert.Null(forecast.PredictedColorEbc);
        Assert.Contains("TargetVolumeNotPositive", forecast.Diagnostics);
        Assert.Contains("SummaryVolumeUnavailable", forecast.Diagnostics);
        Assert.DoesNotContain(
            forecast.Assumptions,
            a => a.Key == $"Extract:{SessionAnalysisFixtureIds.UsageNullCanonical}"
        );
        Assert.DoesNotContain(
            forecast.Assumptions,
            a => a.Key == $"Moisture:{SessionAnalysisFixtureIds.UsageNullCanonical}"
        );
        Assert.DoesNotContain(
            forecast.Assumptions,
            a => a.Key == $"Color:{SessionAnalysisFixtureIds.UsageNullCanonical}"
        );

        // Positive provenance and exact math check on real B projection:
        // lateUsage alone with rev2 DryBasis 81.25% at 4.5% == 77.59375% AsIs (NOT rev1 78.5%).
        // Seeded Saved Revision 5 has TargetVolumeMl=0/TargetOgBrix=0/EfficiencyPercent=0, so supply positive
        // target inputs on the probe copy to verify applied provenance, zero color, volume, and OG.
        var calc = new BrewRecipeAndBatchCalculator();
        var lateOnlySource = source with
        {
            TargetVolumeMl = 25000m,
            TargetVolumeBasis = "IntoFermenter",
            TargetOgBrix = 12.5m,
            PlanEfficiencyPercent = 75m,
            PlanEfficiencyBasis = "IntoFermenter",
            Usages = [lateUsage],
        };
        var lateOnlyForecast = BrewSessionActualForecastCalculator.Compute(
            lateOnlySource,
            new BrewSessionActualForecastQuery(session1Id, PreBoilVolumeMl: 25000m),
            calc
        );

        var extractAssumption = Assert.Single(
            lateOnlyForecast.Assumptions,
            a => a.Key == $"Extract:{SessionAnalysisFixtureIds.UsageNullCanonical}"
        );
        Assert.Equal("CanonicalReference", extractAssumption.Source);
        Assert.Equal("81.25% (DryBasis)", extractAssumption.Value);
        Assert.Contains(
            $"CanonicalIngredientId={ReadFixtureIds.PilsnerMalt:D}",
            extractAssumption.Notes,
            StringComparison.Ordinal
        );
        Assert.Contains(
            $"ReferenceId={SessionAnalysisFixtureIds.RefPilsner2:D}",
            extractAssumption.Notes,
            StringComparison.Ordinal
        );
        Assert.Contains(
            (extractAssumption.Notes ?? string.Empty).Split(';'),
            token => string.Equals(token.Trim(), "ReferenceRevision=2", StringComparison.Ordinal)
        );

        var moistureAssumption = Assert.Single(
            lateOnlyForecast.Assumptions,
            a => a.Key == $"Moisture:{SessionAnalysisFixtureIds.UsageNullCanonical}"
        );
        Assert.Equal("CanonicalReference", moistureAssumption.Source);
        Assert.Equal("4.5%", moistureAssumption.Value);
        Assert.Contains(
            $"CanonicalIngredientId={ReadFixtureIds.PilsnerMalt:D}",
            moistureAssumption.Notes,
            StringComparison.Ordinal
        );
        Assert.Contains(
            $"ReferenceId={SessionAnalysisFixtureIds.RefPilsner2:D}",
            moistureAssumption.Notes,
            StringComparison.Ordinal
        );
        Assert.Contains(
            (moistureAssumption.Notes ?? string.Empty).Split(';'),
            token => string.Equals(token.Trim(), "ReferenceRevision=2", StringComparison.Ordinal)
        );

        // Known lot color 0 must NOT trigger reference color fallback
        Assert.DoesNotContain(
            lateOnlyForecast.Assumptions,
            a => a.Key == $"Color:{SessionAnalysisFixtureIds.UsageNullCanonical}"
        );
        Assert.Equal(0m, lateOnlyForecast.PredictedColorEbc);
        var expectedAsIs = 81.25m * (1m - 4.5m / 100m);
        Assert.Equal(77.59375m, expectedAsIs);
        var asIsForecast = BrewSessionActualForecastCalculator.Compute(
            lateOnlySource with
            {
                Usages =
                [
                    lateUsage with
                    {
                        ExtractPercent = expectedAsIs,
                        ExtractBasis = "AsIs",
                        MoisturePercent = null,
                        ReferenceId = null,
                        ReferenceRevisionNumber = null,
                        ReferenceExtractPercent = null,
                        ReferenceExtractBasis = null,
                        ReferenceMoisturePercent = null,
                        ReferenceColorEbc = null,
                    },
                ],
            },
            new BrewSessionActualForecastQuery(session1Id, PreBoilVolumeMl: 25000m),
            calc
        );
        var rev1Forecast = BrewSessionActualForecastCalculator.Compute(
            lateOnlySource with
            {
                Usages =
                [
                    lateUsage with
                    {
                        ExtractPercent = 78.5m,
                        ExtractBasis = "AsIs",
                        MoisturePercent = null,
                        ReferenceId = null,
                        ReferenceRevisionNumber = null,
                        ReferenceExtractPercent = null,
                        ReferenceExtractBasis = null,
                        ReferenceMoisturePercent = null,
                        ReferenceColorEbc = null,
                    },
                ],
            },
            new BrewSessionActualForecastQuery(session1Id, PreBoilVolumeMl: 25000m),
            calc
        );
        Assert.NotNull(lateOnlyForecast.PredictedIntoFermenterMl);
        Assert.Equal(asIsForecast.OgAtOriginalVolumeSg, lateOnlyForecast.OgAtOriginalVolumeSg);
        Assert.Equal(
            asIsForecast.PredictedIntoFermenterMl,
            lateOnlyForecast.PredictedIntoFermenterMl
        );
        Assert.Equal(asIsForecast.PredictedColorEbc, lateOnlyForecast.PredictedColorEbc);
        Assert.NotEqual(
            rev1Forecast.PredictedIntoFermenterMl,
            lateOnlyForecast.PredictedIntoFermenterMl
        );

        // Archive and owner denials
        var hiddenArchived = await queries.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(session4Id)
        );
        Assert.False(hiddenArchived.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, hiddenArchived.Error!.Kind);

        var foreignSession = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerB));
        var foreignQueries = foreignSession.GetRequiredService<IBrewSessionAnalysisQueries>();
        var foreignRes = await foreignQueries.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(session1Id)
        );
        Assert.False(foreignRes.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, foreignRes.Error!.Kind);

        session.Recorder.AssertZeroMutations();
        foreignSession.Recorder.AssertZeroMutations();
        Assert.Empty(session.Context.ChangeTracker.Entries());
        Assert.Empty(foreignSession.Context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "sessions.forecast.analysis")]
    public async Task Forecast_source_selects_owner_c_preboil_gravity_and_computes_selected_measurement_provenance()
    {
        var session = this.fixture.CreateSession(new TestActor(ActualResultFixtureIds.OwnerC));
        var repo = session.GetRequiredService<IBrewSessionAnalysisReadRepository>();
        var correctionService = session.GetRequiredService<IBrewMeasurementCorrectionService>();
        var queries = session.GetRequiredService<IBrewSessionAnalysisQueries>();

        var sourceRes = await repo.LoadForecastSourceAsync(
            ActualResultFixtureIds.OwnerC,
            ActualResultFixtureIds.MainSession,
            includeArchived: false
        );
        Assert.True(sourceRes.IsSuccess, $"Unexpected error: {sourceRes.Error}");
        var source = sourceRes.Value!;
        var selected = source.SelectedPreBoilGravity;
        Assert.NotNull(selected);
        Assert.Equal(ActualResultFixtureIds.MeasPreBoilGravity, selected!.MeasurementId);
        Assert.Equal(ActualResultFixtureIds.RevPreBoil1, selected.RevisionId);
        Assert.Equal(1.050m, selected.Input.RawValue);
        Assert.Equal("SG", selected.Input.RawUnit);
        Assert.Equal(20m, selected.Input.TemperatureC);
        Assert.Equal(20m, selected.Input.CalibrationTemperatureC);

        var correction = correctionService.ComputeCorrection(selected.Input, selectedOg: null);
        Assert.NotNull(correction);
        Assert.Equal("Calculated", correction!.State);
        Assert.Equal(1.050m, correction.CorrectedValue);
        Assert.Equal("SG", correction.CorrectedUnit);
        Assert.Equal("hydrometer_temp_lyons", correction.FormulaKey);

        // Live ForecastActualCompositionAsync runs read-only without errors
        var liveForecast = await queries.ForecastActualCompositionAsync(
            new BrewSessionActualForecastQuery(ActualResultFixtureIds.MainSession)
        );
        Assert.True(liveForecast.IsSuccess, $"Unexpected error: {liveForecast.Error}");

        // Verify SelectedMeasurement provenance when a fermentable is present alongside OwnerC's selected PreBoilGravity
        var probeUsage = new BrewSessionForecastUsageInput(
            Guid.NewGuid(),
            Guid.NewGuid(),
            null,
            "Probe Malt",
            null,
            4000m,
            "g",
            "Malt",
            "Grain",
            null,
            4m,
            80m,
            "AsIs",
            null,
            null,
            null,
            null,
            null,
            "Mash",
            3600,
            null,
            null,
            null
        );
        var calcForecast = BrewSessionActualForecastCalculator.Compute(
            source with
            {
                TargetVolumeMl = 25000m,
                TargetVolumeBasis = "IntoFermenter",
                TargetOgBrix = 12.5m,
                PlanEfficiencyPercent = 75m,
                PlanEfficiencyBasis = "IntoFermenter",
                Usages = [probeUsage],
            },
            new BrewSessionActualForecastQuery(ActualResultFixtureIds.MainSession),
            new BrewRecipeAndBatchCalculator(),
            correctionService
        );
        var gravAssumption = Assert.Single(calcForecast.Assumptions, a => a.Key == "BoilGravitySg");
        Assert.Equal("SelectedMeasurement", gravAssumption.Source);
        Assert.Equal("1.05 SG", gravAssumption.Value);
        Assert.Contains(
            $"MeasurementId={ActualResultFixtureIds.MeasPreBoilGravity:D}",
            gravAssumption.Notes,
            StringComparison.Ordinal
        );
        Assert.Contains(
            $"RevisionId={ActualResultFixtureIds.RevPreBoil1:D}",
            gravAssumption.Notes,
            StringComparison.Ordinal
        );
        Assert.Contains("hydrometer_temp_lyons", gravAssumption.Notes, StringComparison.Ordinal);

        session.Recorder.AssertZeroMutations();
        Assert.Empty(session.Context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "sessions.timeline")]
    public async Task ListSessionTimelineAsync_reads_typed_correction_and_legacy_null_metadata_on_session_analysis_profile()
    {
        var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var queries = session.GetRequiredService<IBrewSessionAnalysisQueries>();

        // Full timeline for OwnerA Session1
        var fullRes = await queries.ListSessionTimelineAsync(
            new BrewSessionTimelineQuery(session1Id)
        );
        Assert.True(fullRes.IsSuccess, $"Unexpected error: {fullRes.Error}");
        var full = fullRes.Value!;
        Assert.True(full.TotalEvents >= 2);
        Assert.Contains(full.Events, e => e.EventId == SessionAnalysisFixtureIds.EventV1Correction);
        Assert.Contains(
            full.Events,
            e => e.EventId == SessionAnalysisFixtureIds.EventLegacyCorrection
        );

        // Late-mapped UsageNullCanonical rev2: v1 correction notes change with reason, color 0, null canonicalAtUseId
        var lateItem = Assert.Single(
            full.UsageHistory,
            u => u.UsageId == SessionAnalysisFixtureIds.UsageNullCanonical
        );
        Assert.Equal(2, lateItem.Revisions.Count);
        var rev1 = lateItem.Revisions[0];
        var rev2 = lateItem.Revisions[1];
        Assert.Equal(0m, rev1.ColorEbc);
        Assert.Equal(0m, rev2.ColorEbc);
        Assert.Null(rev1.CanonicalAtUseId);
        Assert.Null(rev2.CanonicalAtUseId);
        Assert.Equal("Milled", rev1.GrainState);
        Assert.Equal("Milled", rev2.GrainState);
        Assert.Null(rev1.Correction);

        Assert.NotNull(rev2.Correction);
        var corr = rev2.Correction!;
        Assert.Equal("Correct", corr.Action);
        Assert.Equal(SessionAnalysisFixtureIds.OpV1CorrectionEvent, corr.OperationId);
        Assert.Equal(SessionAnalysisFixtureIds.EventV1Correction, corr.EventId);
        Assert.Equal("Clarified historical mapping note", corr.Reason);
        Assert.False(corr.ExplicitPlanLineDetach);
        Assert.Equal(SessionAnalysisFixtureIds.UsageNullCanonical, corr.BeforeUsageId);
        Assert.Equal(SessionAnalysisFixtureIds.UsageRevNullCanonical, corr.BeforeRevisionId);
        Assert.Equal(SessionAnalysisFixtureIds.UsageNullCanonical, corr.AfterUsageId);
        Assert.Equal(SessionAnalysisFixtureIds.UsageRevNullCanonicalV2, corr.AfterRevisionId);
        Assert.Null(corr.VoidRevisionId);
        Assert.NotNull(corr.MetadataJson);

        // ExistingCorrectedUsage: legacy null metadata must NOT throw or invent a correction
        var legacyItem = Assert.Single(
            full.UsageHistory,
            u => u.UsageId == SessionAnalysisFixtureIds.ExistingCorrectedUsage
        );
        Assert.All(legacyItem.Revisions, r => Assert.Null(r.Correction));
        var legacyEv = Assert.Single(
            full.Events,
            e => e.EventId == SessionAnalysisFixtureIds.EventLegacyCorrection
        );
        Assert.Null(legacyEv.MetadataJson);

        // UsageId + EventKinds filtering keeps usage history scoped and events filtered accurately
        var filteredRes = await queries.ListSessionTimelineAsync(
            new BrewSessionTimelineQuery(
                session1Id,
                UsageId: SessionAnalysisFixtureIds.UsageNullCanonical,
                EventKinds: ["IngredientUsageCorrected"]
            )
        );
        Assert.True(filteredRes.IsSuccess, $"Unexpected error: {filteredRes.Error}");
        Assert.Equal(1, filteredRes.Value!.TotalEvents);
        Assert.Equal(
            SessionAnalysisFixtureIds.EventV1Correction,
            Assert.Single(filteredRes.Value.Events).EventId
        );
        var filteredItem = Assert.Single(filteredRes.Value.UsageHistory);
        Assert.Equal(SessionAnalysisFixtureIds.UsageNullCanonical, filteredItem.UsageId);
        Assert.NotNull(filteredItem.Revisions[1].Correction);

        // IncludeVoidedUsages=false executes SQL pushdown cleanly without errors
        var nonVoidRes = await queries.ListSessionTimelineAsync(
            new BrewSessionTimelineQuery(session1Id, IncludeVoidedUsages: false)
        );
        Assert.True(nonVoidRes.IsSuccess, $"Unexpected error: {nonVoidRes.Error}");

        // Archive and cross-owner denials
        var hiddenArchived = await queries.ListSessionTimelineAsync(
            new BrewSessionTimelineQuery(session4Id)
        );
        Assert.False(hiddenArchived.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, hiddenArchived.Error!.Kind);

        var foreignSession = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerB));
        var foreignQueries = foreignSession.GetRequiredService<IBrewSessionAnalysisQueries>();
        var foreignRes = await foreignQueries.ListSessionTimelineAsync(
            new BrewSessionTimelineQuery(session1Id)
        );
        Assert.False(foreignRes.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, foreignRes.Error!.Kind);

        session.Recorder.AssertZeroMutations();
        foreignSession.Recorder.AssertZeroMutations();
        Assert.Empty(session.Context.ChangeTracker.Entries());
        Assert.Empty(foreignSession.Context.ChangeTracker.Entries());
    }
}
