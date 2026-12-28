using BrewBotApp.Application.BrewMeasurements.Models.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewActualResultReadRepositoryTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-0000-0000-0000-000000000001");
    private static readonly Guid otherOwnerId = Guid.Parse("11111111-0000-0000-0000-000000000002");
    private static readonly Guid planId = Guid.Parse("22222222-0000-0000-0000-000000000001");
    private static readonly Guid otherPlanId = Guid.Parse("22222222-0000-0000-0000-000000000002");
    private static readonly Guid planRevId = Guid.Parse("33333333-0000-0000-0000-000000000001");
    private static readonly Guid otherPlanRevId = Guid.Parse(
        "33333333-0000-0000-0000-000000000002"
    );
    private static readonly Guid sessionId = Guid.Parse("44444444-0000-0000-0000-000000000001");
    private static readonly Guid otherSessionId = Guid.Parse(
        "44444444-0000-0000-0000-000000000002"
    );
    private static readonly Guid calcEarlierId = Guid.Parse("55555555-0000-0000-0000-000000000001");
    private static readonly Guid calcLaterId = Guid.Parse("55555555-0000-0000-0000-000000000002");
    private static readonly Guid calcForecastId = Guid.Parse(
        "55555555-0000-0000-0000-000000000003"
    );
    private static readonly Guid calcPlanId = Guid.Parse("55555555-0000-0000-0000-000000000004");
    private static readonly Guid policyId = Guid.Parse("66666666-0000-0000-0000-000000000001");
    private static readonly Guid boilStepId = Guid.Parse("77777777-0000-0000-0000-000000000001");
    private static readonly Guid measId1 = Guid.Parse("88888888-0000-0000-0000-000000000001");
    private static readonly Guid measId2 = Guid.Parse("88888888-0000-0000-0000-000000000002");
    private static readonly Guid revId1 = Guid.Parse("88888888-0000-0000-0000-000000000011");
    private static readonly Guid revId2 = Guid.Parse("88888888-0000-0000-0000-000000000012");
    private static readonly Guid corrId1 = Guid.Parse("88888888-0000-0000-0000-000000000021");
    private static readonly Guid corrId2 = Guid.Parse("88888888-0000-0000-0000-000000000022");
    private static readonly Guid inputM1 = Guid.Parse("88888888-0000-0000-0000-000000000031");
    private static readonly Guid inputM2 = Guid.Parse("88888888-0000-0000-0000-000000000032");
    private static readonly Guid usageId1 = Guid.Parse("99999999-0000-0000-0000-000000000001");
    private static readonly Guid usageRevId1 = Guid.Parse("99999999-0000-0000-0000-000000000011");
    private static readonly Guid inputU1 = Guid.Parse("99999999-0000-0000-0000-000000000021");
    private static readonly Guid inputU2 = Guid.Parse("99999999-0000-0000-0000-000000000022");
    private static readonly DateTimeOffset t0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Boundary_guards_reject_null_uow_empty_owner_null_query_and_cancellation()
    {
        Assert.Throws<ArgumentNullException>(() => new BrewActualResultReadRepository(null!));

        var repo = new BrewActualResultReadRepository(new RepositoryTestUnitOfWork());
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetCurrentAsync(ownerId, new BrewActualResultCurrentQuery(sessionId), cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.ListHistoryAsync(ownerId, new BrewActualResultHistoryQuery(sessionId), cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetDetailsAsync(
                ownerId,
                new BrewActualResultDetailsQuery(sessionId, calcEarlierId),
                cts.Token
            )
        );

        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetCurrentAsync(Guid.Empty, new BrewActualResultCurrentQuery(sessionId))
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.ListHistoryAsync(Guid.Empty, new BrewActualResultHistoryQuery(sessionId))
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetDetailsAsync(
                Guid.Empty,
                new BrewActualResultDetailsQuery(sessionId, calcEarlierId)
            )
        );

        await Assert.ThrowsAsync<ArgumentNullException>(() => repo.GetCurrentAsync(ownerId, null!));
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.ListHistoryAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() => repo.GetDetailsAsync(ownerId, null!));
    }

    [Fact]
    public async Task Two_actual_results_pointer_controls_current_for_earlier_forecast_and_null()
    {
        // Case (a): pointer points to earlier ActualResult while later ActualResult exists
        var uowA = CreateTwoActualResultsUow(pointerId: calcEarlierId);
        var repoA = new BrewActualResultReadRepository(uowA);

        var curA = await repoA.GetCurrentAsync(
            ownerId,
            new BrewActualResultCurrentQuery(sessionId)
        );
        Assert.True(curA.IsSuccess);
        Assert.NotNull(curA.Value!.Result);
        Assert.Equal(calcEarlierId, curA.Value.Result!.CalculationId);
        Assert.True(curA.Value.Result.IsCurrent);

        var histA = await repoA.ListHistoryAsync(
            ownerId,
            new BrewActualResultHistoryQuery(sessionId)
        );
        Assert.True(histA.IsSuccess);
        Assert.Equal(2, histA.Value!.TotalRows);
        Assert.False(histA.Value.HasMore);
        Assert.Equal([calcLaterId, calcEarlierId], histA.Value.Items.Select(x => x.CalculationId));
        Assert.False(histA.Value.Items[0].IsCurrent);
        Assert.True(histA.Value.Items[1].IsCurrent);

        var detLaterA = await repoA.GetDetailsAsync(
            ownerId,
            new BrewActualResultDetailsQuery(sessionId, calcLaterId)
        );
        Assert.True(detLaterA.IsSuccess);
        Assert.False(detLaterA.Value!.IsCurrent);

        // Case (b): pointer points to ActualForecast -> current Result is null, both ActualResults in history with IsCurrent=false
        var uowB = CreateTwoActualResultsUow(pointerId: calcForecastId);
        var repoB = new BrewActualResultReadRepository(uowB);

        var curB = await repoB.GetCurrentAsync(
            ownerId,
            new BrewActualResultCurrentQuery(sessionId)
        );
        Assert.True(curB.IsSuccess);
        Assert.Equal(sessionId, curB.Value!.BrewSessionId);
        Assert.Null(curB.Value.Result);

        var histB = await repoB.ListHistoryAsync(
            ownerId,
            new BrewActualResultHistoryQuery(sessionId)
        );
        Assert.True(histB.IsSuccess);
        Assert.Equal(2, histB.Value!.TotalRows);
        Assert.Equal([calcLaterId, calcEarlierId], histB.Value.Items.Select(x => x.CalculationId));
        Assert.All(histB.Value.Items, x => Assert.False(x.IsCurrent));

        var detForecast = await repoB.GetDetailsAsync(
            ownerId,
            new BrewActualResultDetailsQuery(sessionId, calcForecastId)
        );
        Assert.Equal(new QueryError(QueryFailureKind.NotFound), detForecast.Error);

        // Case (c): pointer is null -> current Result is null, both ActualResults in history with IsCurrent=false
        var uowC = CreateTwoActualResultsUow(pointerId: null);
        var repoC = new BrewActualResultReadRepository(uowC);

        var curC = await repoC.GetCurrentAsync(
            ownerId,
            new BrewActualResultCurrentQuery(sessionId)
        );
        Assert.True(curC.IsSuccess);
        Assert.Equal(sessionId, curC.Value!.BrewSessionId);
        Assert.Null(curC.Value.Result);

        var histC = await repoC.ListHistoryAsync(
            ownerId,
            new BrewActualResultHistoryQuery(sessionId)
        );
        Assert.True(histC.IsSuccess);
        Assert.Equal(2, histC.Value!.TotalRows);
        Assert.All(histC.Value.Items, x => Assert.False(x.IsCurrent));
    }

    [Theory]
    [InlineData("empty-guid")]
    [InlineData("missing-row")]
    [InlineData("foreign-owner")]
    [InlineData("wrong-session")]
    [InlineData("null-session")]
    [InlineData("wrong-plan")]
    [InlineData("wrong-plan-revision")]
    [InlineData("plan-scope")]
    [InlineData("unknown-scope")]
    [InlineData("forecast-wrong-session")]
    [InlineData("forecast-wrong-plan-revision")]
    public async Task GetCurrent_corrupted_non_null_pointer_returns_InvalidData_CurrentCalculationId(
        string scenario
    )
    {
        var uow = new RepositoryTestUnitOfWork();
        var pointerId = scenario == "empty-guid" ? Guid.Empty : calcEarlierId;

        uow.RegisterTable([CreateSession(sessionId, ownerId, planId, planRevId, pointerId)]);

        if (scenario != "empty-guid" && scenario != "missing-row")
        {
            var calc = CreateCalc(
                calcEarlierId,
                scenario == "foreign-owner" ? otherOwnerId : ownerId,
                scenario == "wrong-plan" ? otherPlanId : planId,
                scenario is "wrong-plan-revision" or "forecast-wrong-plan-revision"
                    ? otherPlanRevId
                    : planRevId,
                scenario switch
                {
                    "wrong-session" or "forecast-wrong-session" => otherSessionId,
                    "null-session" => null,
                    _ => sessionId,
                },
                scenario switch
                {
                    "plan-scope" => "Plan",
                    "unknown-scope" => "BogusScope",
                    "forecast-wrong-session" or "forecast-wrong-plan-revision" => "ActualForecast",
                    _ => "ActualResult",
                },
                t0
            );
            uow.RegisterTable([calc]);
        }

        var repo = new BrewActualResultReadRepository(uow);
        var result = await repo.GetCurrentAsync(
            ownerId,
            new BrewActualResultCurrentQuery(sessionId)
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidData, "CurrentCalculationId"),
            result.Error
        );
    }

    [Fact]
    public async Task GetDetails_wrong_context_or_scope_returns_NotFound_and_history_excludes_mismatched_rows()
    {
        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([CreateSession(sessionId, ownerId, planId, planRevId, null)]);

        var foreignCalc = CreateCalc(
            Guid.NewGuid(),
            otherOwnerId,
            planId,
            planRevId,
            sessionId,
            "ActualResult",
            t0
        );
        var wrongSessionCalc = CreateCalc(
            Guid.NewGuid(),
            ownerId,
            planId,
            planRevId,
            otherSessionId,
            "ActualResult",
            t0
        );
        var wrongPlanCalc = CreateCalc(
            Guid.NewGuid(),
            ownerId,
            otherPlanId,
            planRevId,
            sessionId,
            "ActualResult",
            t0
        );
        var wrongRevCalc = CreateCalc(
            Guid.NewGuid(),
            ownerId,
            planId,
            otherPlanRevId,
            sessionId,
            "ActualResult",
            t0
        );
        var planScopeCalc = CreateCalc(calcPlanId, ownerId, planId, planRevId, null, "Plan", t0);
        var forecastCalc = CreateCalc(
            calcForecastId,
            ownerId,
            planId,
            planRevId,
            sessionId,
            "ActualForecast",
            t0
        );

        uow.RegisterTable([
            foreignCalc,
            wrongSessionCalc,
            wrongPlanCalc,
            wrongRevCalc,
            planScopeCalc,
            forecastCalc,
        ]);

        var repo = new BrewActualResultReadRepository(uow);
        var hist = await repo.ListHistoryAsync(
            ownerId,
            new BrewActualResultHistoryQuery(sessionId)
        );
        Assert.True(hist.IsSuccess);
        Assert.Equal(0, hist.Value!.TotalRows);
        Assert.Empty(hist.Value.Items);
        Assert.False(hist.Value.HasMore);

        foreach (
            var id in new[]
            {
                foreignCalc.Id,
                wrongSessionCalc.Id,
                wrongPlanCalc.Id,
                wrongRevCalc.Id,
                planScopeCalc.Id,
                forecastCalc.Id,
            }
        )
        {
            var det = await repo.GetDetailsAsync(
                ownerId,
                new BrewActualResultDetailsQuery(sessionId, id)
            );
            Assert.Equal(new QueryError(QueryFailureKind.NotFound), det.Error);
        }
    }

    [Fact]
    public async Task Preserves_distinct_summary_OgBrix_vs_correction_OriginalExtractBrix_unavailable_state_and_stored_optionals()
    {
        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([CreateSession(sessionId, ownerId, planId, planRevId, calcEarlierId)]);

        var calc = CreateCalc(
            calcEarlierId,
            ownerId,
            planId,
            planRevId,
            sessionId,
            "ActualResult",
            t0
        );
        calc.CalculationPolicyId = policyId;
        calc.OgBrix = 13.003m;
        calc.FgBrix = null;
        calc.ColorEbc = 14.5m;
        calc.EffectiveEfficiencyPercent = 72.4m;
        calc.EffectiveEfficiencyBasis = "Brewhouse";
        calc.EfficiencySource = "Measured";
        calc.PredictedIntoFermenterMl = 21000m;
        calc.BoilStepId = boilStepId;
        calc.BoilStepVersion = 4;
        calc.BoilStepStatus = "Completed";
        calc.BoilStartedAt = t0;
        calc.BoilEndedAt = t0.AddMinutes(60);
        calc.MissingInputCodes = ["FG_CORRECTION_UNAVAILABLE"];
        uow.RegisterTable([calc]);

        var revFg = CreateMeasurementRevision(
            revId1,
            measId1,
            ownerId,
            sessionId,
            1,
            6.24m,
            "Brix"
        );
        var revLegacy = CreateMeasurementRevision(
            revId2,
            measId2,
            ownerId,
            sessionId,
            1,
            1.052m,
            "SG"
        );
        uow.RegisterTable([revFg, revLegacy]);

        var corrFg = new MeasurementCorrectionRow
        {
            Id = corrId1,
            UserId = ownerId,
            BrewSessionId = sessionId,
            MeasurementRevisionId = revId1,
            OriginalExtractRevisionId = revId2,
            OriginalExtractBrix = 13.004m,
            FormulaKey = "refractometer_fg_novotny",
            FormulaVersion = "1.0.0",
            State = "Unavailable",
            CorrectedValue = null,
            CorrectedUnit = null,
            UnavailableReason = "WCF_MISSING",
            CreatedAt = t0.AddMinutes(5),
        };
        uow.RegisterTable([corrFg]);

        // Seed inputs out of ID order to verify stable ordering by Id ascending
        uow.RegisterTable([
            new CalculationMeasurementInputRow
            {
                Id = inputM2,
                UserId = ownerId,
                CalculationId = calcEarlierId,
                BrewSessionId = sessionId,
                MeasurementRevisionId = revId2,
                CorrectionId = null,
                Role = null,
                CreatedAt = t0,
            },
            new CalculationMeasurementInputRow
            {
                Id = inputM1,
                UserId = ownerId,
                CalculationId = calcEarlierId,
                BrewSessionId = sessionId,
                MeasurementRevisionId = revId1,
                CorrectionId = corrId1,
                Role = "FG",
                CreatedAt = t0,
            },
        ]);

        var repo = new BrewActualResultReadRepository(uow);
        var res = await repo.GetCurrentAsync(ownerId, new BrewActualResultCurrentQuery(sessionId));

        Assert.True(res.IsSuccess);
        var details = res.Value!.Result!;
        Assert.Equal(policyId, details.CalculationPolicyId);
        Assert.Equal(13.003m, details.OgBrix);
        Assert.Null(details.FgBrix);
        Assert.Equal(14.5m, details.ColorEbc);
        Assert.Equal(72.4m, details.EffectiveEfficiencyPercent);
        Assert.Equal("Brewhouse", details.EffectiveEfficiencyBasis);
        Assert.Equal("Measured", details.EfficiencySource);
        Assert.Equal(21000m, details.PredictedIntoFermenterMl);
        Assert.Equal(boilStepId, details.BoilStepId);
        Assert.Equal(4, details.BoilStepVersion);
        Assert.Equal("Completed", details.BoilStepStatus);

        Assert.Equal(2, details.MeasurementInputs.Count);
        Assert.Equal([inputM1, inputM2], details.MeasurementInputs.Select(x => x.InputId));

        var fgInput = details.MeasurementInputs[0];
        Assert.Equal("FG", fgInput.Role);
        Assert.NotNull(fgInput.Correction);
        Assert.Equal("Unavailable", fgInput.Correction!.State);
        Assert.Null(fgInput.Correction.CorrectedValue);
        Assert.Null(fgInput.Correction.CorrectedUnit);
        Assert.Equal("WCF_MISSING", fgInput.Correction.UnavailableReason);
        Assert.Equal(13.004m, fgInput.Correction.OriginalExtractBrix);
        Assert.Equal(revId2, fgInput.Correction.OriginalExtractRevisionId);

        var legacyInput = details.MeasurementInputs[1];
        Assert.Null(legacyInput.Role);
        Assert.Null(legacyInput.Correction);
    }

    [Theory]
    [InlineData("input-empty-id")]
    [InlineData("input-foreign-owner")]
    [InlineData("input-wrong-session")]
    [InlineData("missing-revision")]
    [InlineData("foreign-revision")]
    [InlineData("invalid-revision-number")]
    [InlineData("empty-correction-id")]
    [InlineData("missing-correction")]
    [InlineData("foreign-correction")]
    [InlineData("correction-wrong-revision")]
    public async Task Corrupted_measurement_inputs_return_InvalidData_without_partial_snapshot(
        string scenario
    )
    {
        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([CreateSession(sessionId, ownerId, planId, planRevId, calcEarlierId)]);
        uow.RegisterTable([
            CreateCalc(calcEarlierId, ownerId, planId, planRevId, sessionId, "ActualResult", t0),
        ]);

        var input = new CalculationMeasurementInputRow
        {
            Id = scenario == "input-empty-id" ? Guid.Empty : inputM1,
            UserId = scenario == "input-foreign-owner" ? otherOwnerId : ownerId,
            CalculationId = calcEarlierId,
            BrewSessionId = scenario == "input-wrong-session" ? otherSessionId : sessionId,
            MeasurementRevisionId = revId1,
            CorrectionId = scenario switch
            {
                "empty-correction-id" => Guid.Empty,
                "missing-correction" or "foreign-correction" or "correction-wrong-revision" =>
                    corrId1,
                _ => null,
            },
            Role = "OG",
            CreatedAt = t0,
        };
        uow.RegisterTable([input]);

        if (scenario != "missing-revision")
        {
            uow.RegisterTable([
                CreateMeasurementRevision(
                    revId1,
                    measId1,
                    scenario == "foreign-revision" ? otherOwnerId : ownerId,
                    sessionId,
                    scenario == "invalid-revision-number" ? 0 : 1,
                    1.050m,
                    "SG"
                ),
            ]);
        }

        if (scenario is "foreign-correction" or "correction-wrong-revision")
        {
            uow.RegisterTable([
                new MeasurementCorrectionRow
                {
                    Id = corrId1,
                    UserId = scenario == "foreign-correction" ? otherOwnerId : ownerId,
                    BrewSessionId = sessionId,
                    MeasurementRevisionId =
                        scenario == "correction-wrong-revision" ? revId2 : revId1,
                    FormulaKey = "hydrometer_temp_lyons",
                    FormulaVersion = "1.0.0",
                    State = "Calculated",
                    CorrectedValue = 1.050m,
                    CorrectedUnit = "SG",
                    CreatedAt = t0,
                },
            ]);
        }

        var repo = new BrewActualResultReadRepository(uow);
        var cur = await repo.GetCurrentAsync(ownerId, new BrewActualResultCurrentQuery(sessionId));
        var det = await repo.GetDetailsAsync(
            ownerId,
            new BrewActualResultDetailsQuery(sessionId, calcEarlierId)
        );

        var expected = new QueryError(QueryFailureKind.InvalidData, "MeasurementInputs");
        Assert.Equal(expected, cur.Error);
        Assert.Equal(expected, det.Error);
    }

    [Theory]
    [InlineData("input-empty-id")]
    [InlineData("input-foreign-owner")]
    [InlineData("input-wrong-session")]
    [InlineData("missing-revision")]
    [InlineData("foreign-revision")]
    [InlineData("invalid-revision-number")]
    public async Task Corrupted_usage_inputs_return_InvalidData_without_partial_snapshot(
        string scenario
    )
    {
        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([CreateSession(sessionId, ownerId, planId, planRevId, calcEarlierId)]);
        uow.RegisterTable([
            CreateCalc(calcEarlierId, ownerId, planId, planRevId, sessionId, "ActualResult", t0),
        ]);

        uow.RegisterTable([
            new CalculationUsageInputRow
            {
                Id = scenario == "input-empty-id" ? Guid.Empty : inputU1,
                UserId = scenario == "input-foreign-owner" ? otherOwnerId : ownerId,
                CalculationId = calcEarlierId,
                BrewSessionId = scenario == "input-wrong-session" ? otherSessionId : sessionId,
                UsageRevisionId = usageRevId1,
                CreatedAt = t0,
                EffectiveExtractAsIsPercentSource = "Unknown",
                EffectiveAlphaAcidPercentSource = "Unknown",
                EffectiveColorEbcSource = "Unknown",
            },
        ]);

        if (scenario != "missing-revision")
        {
            uow.RegisterTable([
                new BrewUsageRevisionRow
                {
                    Id = usageRevId1,
                    UserId = scenario == "foreign-revision" ? otherOwnerId : ownerId,
                    UsageId = usageId1,
                    BrewSessionId = sessionId,
                    RevisionNumber = scenario == "invalid-revision-number" ? 0 : 1,
                    OriginalName = "Magnum",
                    Amount = 30m,
                    Unit = "g",
                    IngredientKind = "Hop",
                    Form = "WholeLeaf",
                    AlphaAcidPercent = 12m,
                    OccurredAt = t0.AddMinutes(10),
                    IsVoid = false,
                    CreatedAt = t0,
                },
            ]);
        }

        var repo = new BrewActualResultReadRepository(uow);
        var cur = await repo.GetCurrentAsync(ownerId, new BrewActualResultCurrentQuery(sessionId));
        var det = await repo.GetDetailsAsync(
            ownerId,
            new BrewActualResultDetailsQuery(sessionId, calcEarlierId)
        );

        var expected = new QueryError(QueryFailureKind.InvalidData, "UsageInputs");
        Assert.Equal(expected, cur.Error);
        Assert.Equal(expected, det.Error);
    }

    [Fact]
    public async Task Paging_beyond_end_with_max_offset_does_not_overflow_and_archive_visibility_is_enforced()
    {
        var uow = new RepositoryTestUnitOfWork();
        var archivedSession = CreateSession(sessionId, ownerId, planId, planRevId, calcEarlierId);
        archivedSession.ArchivedAt = t0.AddHours(2);
        uow.RegisterTable([archivedSession]);
        uow.RegisterTable([
            CreateCalc(calcEarlierId, ownerId, planId, planRevId, sessionId, "ActualResult", t0),
        ]);

        var repo = new BrewActualResultReadRepository(uow);

        Assert.Equal(
            new QueryError(QueryFailureKind.NotFound),
            (await repo.GetCurrentAsync(ownerId, new BrewActualResultCurrentQuery(sessionId))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.NotFound),
            (
                await repo.ListHistoryAsync(ownerId, new BrewActualResultHistoryQuery(sessionId))
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.NotFound),
            (
                await repo.GetDetailsAsync(
                    ownerId,
                    new BrewActualResultDetailsQuery(sessionId, calcEarlierId)
                )
            ).Error
        );

        var page = await repo.ListHistoryAsync(
            ownerId,
            new BrewActualResultHistoryQuery(
                sessionId,
                IncludeArchived: true,
                Offset: int.MaxValue,
                Limit: 50
            )
        );
        Assert.True(page.IsSuccess);
        Assert.Equal(1, page.Value!.TotalRows);
        Assert.Empty(page.Value.Items);
        Assert.False(page.Value.HasMore);
    }

    [Fact]
    public async Task Ef_core_sql_translation_succeeds_for_all_actual_result_read_queries()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused_sql_test;Username=u")
            .Options;
        await using var db = new BrewBotDbContext(options);

        var historySql = db.Set<BrewCalculationRow>()
            .AsNoTracking()
            .Where(c =>
                c.UserId == ownerId
                && c.BrewSessionId == sessionId
                && c.BrewPlanId == planId
                && c.PlanRevisionId == planRevId
                && c.Scope == "ActualResult"
            )
            .OrderByDescending(c => c.CreatedAt)
            .ThenByDescending(c => c.Id)
            .Skip(0)
            .Take(50)
            .Select(c => new
            {
                c.Id,
                c.CreatedAt,
                c.AbvPercent,
                c.Ibu,
                c.MissingInputCodes,
            })
            .ToQueryString();

        var measSql = db.Set<CalculationMeasurementInputRow>()
            .AsNoTracking()
            .Where(i => i.CalculationId == calcEarlierId)
            .OrderBy(i => i.Id)
            .Select(i => new
            {
                i.Id,
                i.UserId,
                i.BrewSessionId,
                i.CalculationId,
                i.MeasurementRevisionId,
                i.CorrectionId,
                i.Role,
                Revision = db.Set<MeasurementRevisionRow>()
                    .Where(r =>
                        r.UserId == ownerId
                        && r.BrewSessionId == sessionId
                        && r.Id == i.MeasurementRevisionId
                    )
                    .Select(r => new
                    {
                        r.Id,
                        r.MeasurementId,
                        r.RawValue,
                        r.RawUnit,
                    })
                    .FirstOrDefault(),
                Correction = i.CorrectionId == null
                    ? null
                    : db.Set<MeasurementCorrectionRow>()
                        .Where(c =>
                            c.UserId == ownerId
                            && c.BrewSessionId == sessionId
                            && c.MeasurementRevisionId == i.MeasurementRevisionId
                            && c.Id == i.CorrectionId
                        )
                        .Select(c => new
                        {
                            c.Id,
                            c.FormulaKey,
                            c.State,
                            c.CorrectedValue,
                        })
                        .FirstOrDefault(),
            })
            .ToQueryString();

        var usageSql = db.Set<CalculationUsageInputRow>()
            .AsNoTracking()
            .Where(i => i.CalculationId == calcEarlierId)
            .OrderBy(i => i.Id)
            .Select(i => new
            {
                i.Id,
                i.UserId,
                i.BrewSessionId,
                i.CalculationId,
                i.UsageRevisionId,
                Revision = db.Set<BrewUsageRevisionRow>()
                    .Where(r =>
                        r.UserId == ownerId
                        && r.BrewSessionId == sessionId
                        && r.Id == i.UsageRevisionId
                    )
                    .Select(r => new
                    {
                        r.Id,
                        r.UsageId,
                        r.Amount,
                        r.Unit,
                        r.OccurredAt,
                    })
                    .FirstOrDefault(),
            })
            .ToQueryString();

        Assert.Contains("SELECT", historySql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SELECT", measSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SELECT", usageSql, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Dependent_fg_correction_referencing_different_og_revision_returns_InvalidData_for_current_and_details(
        bool reversedInputOrder
    )
    {
        var ogRev1Id = Guid.Parse("88888888-0000-0000-0000-000000000101");
        var ogRev2Id = Guid.Parse("88888888-0000-0000-0000-000000000102");
        var fgRevId = Guid.Parse("88888888-0000-0000-0000-000000000103");
        var fgCorrId = Guid.Parse("88888888-0000-0000-0000-000000000121");

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([CreateSession(sessionId, ownerId, planId, planRevId, calcEarlierId)]);
        uow.RegisterTable([
            CreateCalc(calcEarlierId, ownerId, planId, planRevId, sessionId, "ActualResult", t0),
        ]);
        uow.RegisterTable([
            CreateMeasurementRevision(ogRev1Id, measId1, ownerId, sessionId, 1, 12.0m, "Brix"),
            CreateMeasurementRevision(ogRev2Id, measId1, ownerId, sessionId, 2, 13.0m, "Brix"),
            CreateMeasurementRevision(fgRevId, measId2, ownerId, sessionId, 1, 6.2m, "Brix"),
        ]);
        uow.RegisterTable([
            new MeasurementCorrectionRow
            {
                Id = fgCorrId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                MeasurementRevisionId = fgRevId,
                OriginalExtractRevisionId = ogRev1Id, // points to R1 while explicit OG input is R2
                OriginalExtractBrix = 12.0m,
                FormulaKey = "refractometer_fg_novotny",
                FormulaVersion = "1.0.0",
                State = "Calculated",
                CorrectedValue = 2.5m,
                CorrectedUnit = "Brix",
                CreatedAt = t0.AddMinutes(5),
            },
        ]);

        var ogInputId = reversedInputOrder ? inputM2 : inputM1;
        var fgInputId = reversedInputOrder ? inputM1 : inputM2;
        uow.RegisterTable([
            new CalculationMeasurementInputRow
            {
                Id = ogInputId,
                UserId = ownerId,
                CalculationId = calcEarlierId,
                BrewSessionId = sessionId,
                MeasurementRevisionId = ogRev2Id,
                CorrectionId = null,
                Role = "OG",
                CreatedAt = t0,
            },
            new CalculationMeasurementInputRow
            {
                Id = fgInputId,
                UserId = ownerId,
                CalculationId = calcEarlierId,
                BrewSessionId = sessionId,
                MeasurementRevisionId = fgRevId,
                CorrectionId = fgCorrId,
                Role = "FG",
                CreatedAt = t0,
            },
        ]);

        var repo = new BrewActualResultReadRepository(uow);
        var cur = await repo.GetCurrentAsync(ownerId, new BrewActualResultCurrentQuery(sessionId));
        var det = await repo.GetDetailsAsync(
            ownerId,
            new BrewActualResultDetailsQuery(sessionId, calcEarlierId)
        );

        var expected = new QueryError(QueryFailureKind.InvalidData, "MeasurementInputs");
        Assert.False(cur.IsSuccess);
        Assert.Null(cur.Value);
        Assert.Equal(expected, cur.Error);
        Assert.False(det.IsSuccess);
        Assert.Null(det.Value);
        Assert.Equal(expected, det.Error);
        Assert.Empty(uow.AddedEntities);
        Assert.Empty(uow.RemovedEntities);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.Equal(0, uow.BeginTransactionCallCount);
        Assert.Equal(0, uow.CommitCallCount);
    }

    [Theory]
    [InlineData("missing-og")]
    [InlineData("ambiguous-explicit-og")]
    [InlineData("non-og-explicit-role-matches-id")]
    [InlineData("empty-dependency-id")]
    [InlineData("self-reference")]
    [InlineData("non-fg-role-with-dependency")]
    [InlineData("legacy-null-missing-referenced-og")]
    [InlineData("explicit-og-r2-plus-null-r1-mismatch")]
    public async Task Malformed_original_extract_dependencies_return_InvalidData_without_partial_result(
        string scenario
    )
    {
        var ogRev1Id = Guid.Parse("88888888-0000-0000-0000-000000000201");
        var ogRev2Id = Guid.Parse("88888888-0000-0000-0000-000000000202");
        var fgRevId = Guid.Parse("88888888-0000-0000-0000-000000000203");
        var fgCorrId = Guid.Parse("88888888-0000-0000-0000-000000000221");
        var inputM3 = Guid.Parse("88888888-0000-0000-0000-000000000033");

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([CreateSession(sessionId, ownerId, planId, planRevId, calcEarlierId)]);
        uow.RegisterTable([
            CreateCalc(calcEarlierId, ownerId, planId, planRevId, sessionId, "ActualResult", t0),
        ]);
        uow.RegisterTable([
            CreateMeasurementRevision(ogRev1Id, measId1, ownerId, sessionId, 1, 12.0m, "Brix"),
            CreateMeasurementRevision(ogRev2Id, measId1, ownerId, sessionId, 2, 13.0m, "Brix"),
            CreateMeasurementRevision(fgRevId, measId2, ownerId, sessionId, 1, 6.2m, "Brix"),
        ]);

        var depTarget = scenario switch
        {
            "empty-dependency-id" => Guid.Empty,
            "self-reference" => fgRevId,
            _ => ogRev1Id,
        };

        uow.RegisterTable([
            new MeasurementCorrectionRow
            {
                Id = fgCorrId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                MeasurementRevisionId = fgRevId,
                OriginalExtractRevisionId = depTarget,
                OriginalExtractBrix = 12.0m,
                FormulaKey = "refractometer_fg_novotny",
                FormulaVersion = "1.0.0",
                State = "Calculated",
                CorrectedValue = 2.5m,
                CorrectedUnit = "Brix",
                CreatedAt = t0.AddMinutes(5),
            },
        ]);

        var inputs = new List<CalculationMeasurementInputRow>();
        switch (scenario)
        {
            case "missing-og":
            case "empty-dependency-id":
            case "self-reference":
                inputs.Add(
                    new CalculationMeasurementInputRow
                    {
                        Id = inputM1,
                        UserId = ownerId,
                        CalculationId = calcEarlierId,
                        BrewSessionId = sessionId,
                        MeasurementRevisionId = fgRevId,
                        CorrectionId = fgCorrId,
                        Role = "FG",
                        CreatedAt = t0,
                    }
                );
                break;

            case "ambiguous-explicit-og":
                inputs.AddRange([
                    new CalculationMeasurementInputRow
                    {
                        Id = inputM1,
                        UserId = ownerId,
                        CalculationId = calcEarlierId,
                        BrewSessionId = sessionId,
                        MeasurementRevisionId = ogRev1Id,
                        CorrectionId = null,
                        Role = "OG",
                        CreatedAt = t0,
                    },
                    new CalculationMeasurementInputRow
                    {
                        Id = inputM2,
                        UserId = ownerId,
                        CalculationId = calcEarlierId,
                        BrewSessionId = sessionId,
                        MeasurementRevisionId = ogRev2Id,
                        CorrectionId = null,
                        Role = "OG",
                        CreatedAt = t0,
                    },
                    new CalculationMeasurementInputRow
                    {
                        Id = inputM3,
                        UserId = ownerId,
                        CalculationId = calcEarlierId,
                        BrewSessionId = sessionId,
                        MeasurementRevisionId = fgRevId,
                        CorrectionId = fgCorrId,
                        Role = "FG",
                        CreatedAt = t0,
                    },
                ]);
                break;

            case "non-og-explicit-role-matches-id":
                inputs.AddRange([
                    new CalculationMeasurementInputRow
                    {
                        Id = inputM1,
                        UserId = ownerId,
                        CalculationId = calcEarlierId,
                        BrewSessionId = sessionId,
                        MeasurementRevisionId = ogRev1Id,
                        CorrectionId = null,
                        Role = "PreBoilGravity",
                        CreatedAt = t0,
                    },
                    new CalculationMeasurementInputRow
                    {
                        Id = inputM2,
                        UserId = ownerId,
                        CalculationId = calcEarlierId,
                        BrewSessionId = sessionId,
                        MeasurementRevisionId = fgRevId,
                        CorrectionId = fgCorrId,
                        Role = "FG",
                        CreatedAt = t0,
                    },
                ]);
                break;

            case "non-fg-role-with-dependency":
                inputs.AddRange([
                    new CalculationMeasurementInputRow
                    {
                        Id = inputM1,
                        UserId = ownerId,
                        CalculationId = calcEarlierId,
                        BrewSessionId = sessionId,
                        MeasurementRevisionId = ogRev1Id,
                        CorrectionId = null,
                        Role = "OG",
                        CreatedAt = t0,
                    },
                    new CalculationMeasurementInputRow
                    {
                        Id = inputM2,
                        UserId = ownerId,
                        CalculationId = calcEarlierId,
                        BrewSessionId = sessionId,
                        MeasurementRevisionId = fgRevId,
                        CorrectionId = fgCorrId,
                        Role = "PreBoilGravity",
                        CreatedAt = t0,
                    },
                ]);
                break;

            case "legacy-null-missing-referenced-og":
                inputs.AddRange([
                    new CalculationMeasurementInputRow
                    {
                        Id = inputM1,
                        UserId = ownerId,
                        CalculationId = calcEarlierId,
                        BrewSessionId = sessionId,
                        MeasurementRevisionId = ogRev2Id,
                        CorrectionId = null,
                        Role = null,
                        CreatedAt = t0,
                    },
                    new CalculationMeasurementInputRow
                    {
                        Id = inputM2,
                        UserId = ownerId,
                        CalculationId = calcEarlierId,
                        BrewSessionId = sessionId,
                        MeasurementRevisionId = fgRevId,
                        CorrectionId = fgCorrId,
                        Role = null,
                        CreatedAt = t0,
                    },
                ]);
                break;

            case "explicit-og-r2-plus-null-r1-mismatch":
                inputs.AddRange([
                    new CalculationMeasurementInputRow
                    {
                        Id = inputM1,
                        UserId = ownerId,
                        CalculationId = calcEarlierId,
                        BrewSessionId = sessionId,
                        MeasurementRevisionId = ogRev1Id,
                        CorrectionId = null,
                        Role = null,
                        CreatedAt = t0,
                    },
                    new CalculationMeasurementInputRow
                    {
                        Id = inputM2,
                        UserId = ownerId,
                        CalculationId = calcEarlierId,
                        BrewSessionId = sessionId,
                        MeasurementRevisionId = ogRev2Id,
                        CorrectionId = null,
                        Role = "OG",
                        CreatedAt = t0,
                    },
                    new CalculationMeasurementInputRow
                    {
                        Id = inputM3,
                        UserId = ownerId,
                        CalculationId = calcEarlierId,
                        BrewSessionId = sessionId,
                        MeasurementRevisionId = fgRevId,
                        CorrectionId = fgCorrId,
                        Role = "FG",
                        CreatedAt = t0,
                    },
                ]);
                break;
        }

        uow.RegisterTable(inputs);

        var repo = new BrewActualResultReadRepository(uow);
        var cur = await repo.GetCurrentAsync(ownerId, new BrewActualResultCurrentQuery(sessionId));
        var det = await repo.GetDetailsAsync(
            ownerId,
            new BrewActualResultDetailsQuery(sessionId, calcEarlierId)
        );

        var expected = new QueryError(QueryFailureKind.InvalidData, "MeasurementInputs");
        Assert.False(cur.IsSuccess, $"Expected current failure for {scenario}");
        Assert.Null(cur.Value);
        Assert.Equal(expected, cur.Error);
        Assert.False(det.IsSuccess, $"Expected details failure for {scenario}");
        Assert.Null(det.Value);
        Assert.Equal(expected, det.Error);
        Assert.Empty(uow.AddedEntities);
        Assert.Empty(uow.RemovedEntities);
        Assert.Equal(0, uow.SaveChangesCallCount);
    }

    [Theory]
    [InlineData("explicit-matching-ids-different-brix")]
    [InlineData("explicit-matching-ids-reversed-order")]
    [InlineData("independent-fg-no-dependency")]
    [InlineData("legacy-all-null-roles-matching-id")]
    public async Task Valid_original_extract_dependency_controls_succeed_for_current_and_details(
        string scenario
    )
    {
        var ogRevId = Guid.Parse("88888888-0000-0000-0000-000000000301");
        var fgRevId = Guid.Parse("88888888-0000-0000-0000-000000000302");
        var fgCorrId = Guid.Parse("88888888-0000-0000-0000-000000000321");

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([CreateSession(sessionId, ownerId, planId, planRevId, calcEarlierId)]);
        var calc = CreateCalc(
            calcEarlierId,
            ownerId,
            planId,
            planRevId,
            sessionId,
            "ActualResult",
            t0
        );
        calc.OgBrix = 12.500m; // intentionally different from correction OriginalExtractBrix (12.750m)
        uow.RegisterTable([calc]);
        uow.RegisterTable([
            CreateMeasurementRevision(ogRevId, measId1, ownerId, sessionId, 1, 12.5m, "Brix"),
            CreateMeasurementRevision(fgRevId, measId2, ownerId, sessionId, 1, 6.1m, "Brix"),
        ]);

        var hasDep = scenario != "independent-fg-no-dependency";
        uow.RegisterTable([
            new MeasurementCorrectionRow
            {
                Id = fgCorrId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                MeasurementRevisionId = fgRevId,
                OriginalExtractRevisionId = hasDep ? ogRevId : null,
                OriginalExtractBrix = hasDep ? 12.750m : null,
                FormulaKey = hasDep ? "refractometer_fg_novotny" : "hydrometer_temp_lyons",
                FormulaVersion = "1.0.0",
                State = "Calculated",
                CorrectedValue = 2.4m,
                CorrectedUnit = "Brix",
                CreatedAt = t0.AddMinutes(5),
            },
        ]);

        var isLegacyNull = scenario == "legacy-all-null-roles-matching-id";
        var reversed = scenario == "explicit-matching-ids-reversed-order";
        uow.RegisterTable([
            new CalculationMeasurementInputRow
            {
                Id = reversed ? inputM2 : inputM1,
                UserId = ownerId,
                CalculationId = calcEarlierId,
                BrewSessionId = sessionId,
                MeasurementRevisionId = ogRevId,
                CorrectionId = null,
                Role = isLegacyNull ? null : "OG",
                CreatedAt = t0,
            },
            new CalculationMeasurementInputRow
            {
                Id = reversed ? inputM1 : inputM2,
                UserId = ownerId,
                CalculationId = calcEarlierId,
                BrewSessionId = sessionId,
                MeasurementRevisionId = fgRevId,
                CorrectionId = fgCorrId,
                Role = isLegacyNull ? null : "FG",
                CreatedAt = t0,
            },
        ]);

        var repo = new BrewActualResultReadRepository(uow);
        var cur = await repo.GetCurrentAsync(ownerId, new BrewActualResultCurrentQuery(sessionId));
        var det = await repo.GetDetailsAsync(
            ownerId,
            new BrewActualResultDetailsQuery(sessionId, calcEarlierId)
        );

        Assert.True(cur.IsSuccess, $"Expected current success for {scenario}: {cur.Error}");
        Assert.NotNull(cur.Value?.Result);
        Assert.True(det.IsSuccess, $"Expected details success for {scenario}: {det.Error}");
        Assert.NotNull(det.Value);
        Assert.Equal(2, cur.Value!.Result!.MeasurementInputs.Count);
        Assert.Equal(2, det.Value!.MeasurementInputs.Count);
        Assert.Empty(uow.AddedEntities);
        Assert.Empty(uow.RemovedEntities);
        Assert.Equal(0, uow.SaveChangesCallCount);
    }

    private static RepositoryTestUnitOfWork CreateTwoActualResultsUow(Guid? pointerId)
    {
        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([CreateSession(sessionId, ownerId, planId, planRevId, pointerId)]);
        uow.RegisterTable([
            CreateCalc(calcEarlierId, ownerId, planId, planRevId, sessionId, "ActualResult", t0),
            CreateCalc(
                calcLaterId,
                ownerId,
                planId,
                planRevId,
                sessionId,
                "ActualResult",
                t0.AddMinutes(10)
            ),
            CreateCalc(
                calcForecastId,
                ownerId,
                planId,
                planRevId,
                sessionId,
                "ActualForecast",
                t0.AddMinutes(20)
            ),
            CreateCalc(calcPlanId, ownerId, planId, planRevId, null, "Plan", t0.AddMinutes(-10)),
        ]);
        return uow;
    }

    private static BrewSessionRow CreateSession(
        Guid id,
        Guid userId,
        Guid brewPlanId,
        Guid planRevisionId,
        Guid? currentCalcId
    ) =>
        new()
        {
            Id = id,
            UserId = userId,
            BrewPlanId = brewPlanId,
            PlanRevisionId = planRevisionId,
            Status = "Fermenting",
            CurrentCalculationId = currentCalcId,
            StartedAt = t0,
            CreatedAt = t0,
            UpdatedAt = t0,
            ConcurrencyVersion = 1,
        };

    private static BrewCalculationRow CreateCalc(
        Guid id,
        Guid userId,
        Guid brewPlanId,
        Guid planRevisionId,
        Guid? brewSessionId,
        string scope,
        DateTimeOffset createdAt
    ) =>
        new()
        {
            Id = id,
            UserId = userId,
            BrewPlanId = brewPlanId,
            PlanRevisionId = planRevisionId,
            BrewSessionId = brewSessionId,
            Scope = scope,
            PlanVersion = 1,
            SessionVersion = brewSessionId.HasValue ? 1 : null,
            EngineVersion = "1.0.0",
            EfficiencySource = "Unknown",
            MissingInputCodes = [],
            CreatedAt = createdAt,
        };

    private static MeasurementRevisionRow CreateMeasurementRevision(
        Guid id,
        Guid measurementId,
        Guid userId,
        Guid brewSessionId,
        int revisionNumber,
        decimal rawValue,
        string rawUnit
    ) =>
        new()
        {
            Id = id,
            UserId = userId,
            MeasurementId = measurementId,
            BrewSessionId = brewSessionId,
            RevisionNumber = revisionNumber,
            RawValue = rawValue,
            RawUnit = rawUnit,
            Stage = "Fermentation",
            Method = "Refractometer",
            ObservedOn = new DateOnly(2026, 12, 15),
            ObservedAt = t0,
            ObservedTimeZone = "UTC",
            TimePrecision = "Minute",
            FermentationContext = "AlcoholPresent",
            IsVoid = false,
            CreatedAt = t0,
        };
}
