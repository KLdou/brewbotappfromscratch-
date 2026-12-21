using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using static BrewBotApp.Infrastructure.Tests.Repositories.BrewActualResultWriterTestData;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewActualResultWriterSqlTests
{
    [Fact]
    public void All_writer_projection_queryables_translate_to_npgsql_sql_with_verified_join_and_where_clauses()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=u")
            .Options;
        using var db = new BrewBotDbContext(options);

        var sessionSql = BrewActualResultWriter
            .BuildSessionQueryable(db.Set<BrewSessionRow>(), OwnerId, SessionId)
            .ToQueryString();
        Assert.Contains("brew_session", sessionSql, StringComparison.OrdinalIgnoreCase);
        AssertWhereContains(sessionSql, "user_id", "id");
        AssertProjects(sessionSql, "boil_step_id", "current_calculation_id");
        Assert.DoesNotContain("notes", sessionSql, StringComparison.OrdinalIgnoreCase);

        var planSql = BrewActualResultWriter
            .BuildFrozenPlanChainQueryable(
                db.Set<BrewPlanRow>(),
                db.Set<BrewPlanRevisionRow>(),
                OwnerId,
                PlanId,
                PlanRevisionId
            )
            .ToQueryString();
        Assert.Contains("INNER JOIN", planSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_plan", planSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_plan_revision", planSql, StringComparison.OrdinalIgnoreCase);
        AssertProjects(planSql, "frozen_revision_id", "concurrency_version");
        AssertJoinContains(planSql, "user_id", "brew_plan_id", "id");
        AssertWhereContains(planSql, "user_id", "id");
        Assert.DoesNotContain("notes", planSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("recipe_version", planSql, StringComparison.OrdinalIgnoreCase);

        var boilStepSql = BrewActualResultWriter
            .BuildBoilStepQueryable(db.Set<BrewSessionStepRow>(), OwnerId, SessionId, BoilStepId)
            .ToQueryString();
        Assert.Contains("brew_session_step", boilStepSql, StringComparison.OrdinalIgnoreCase);
        AssertWhereContains(boilStepSql, "user_id", "brew_session_id", "id");
        AssertProjects(boilStepSql, "actual_start_at", "actual_end_at");
        Assert.DoesNotContain("notes", boilStepSql, StringComparison.OrdinalIgnoreCase);

        var prevCalcId = DeterministicGuid("sql-prev-calc");
        var prevCalcSql = BrewActualResultWriter
            .BuildPreviousCalculationQueryable(db.Set<BrewCalculationRow>(), OwnerId, prevCalcId)
            .ToQueryString();
        Assert.Contains("brew_calculation", prevCalcSql, StringComparison.OrdinalIgnoreCase);
        AssertWhereContains(prevCalcSql, "user_id", "id");
        AssertProjects(prevCalcSql, "scope");
        Assert.DoesNotContain("ORDER BY", prevCalcSql, StringComparison.OrdinalIgnoreCase);

        var prevInputsSql = BrewActualResultWriter
            .BuildPreviousCalculationMeasurementInputsQueryable(
                db.Set<CalculationMeasurementInputRow>(),
                db.Set<MeasurementRevisionRow>(),
                db.Set<MeasurementCorrectionRow>(),
                OwnerId,
                prevCalcId
            )
            .ToQueryString();
        Assert.Contains(
            "calculation_measurement_input",
            prevInputsSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains("LEFT JOIN", prevInputsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("measurement_revision", prevInputsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "measurement_correction",
            prevInputsSql,
            StringComparison.OrdinalIgnoreCase
        );
        AssertProjects(prevInputsSql, "calculation_id", "correction_id");
        AssertWhereContains(prevInputsSql, "user_id", "calculation_id");
        AssertJoinContains(
            prevInputsSql,
            "user_id",
            "brew_session_id",
            "measurement_revision_id",
            "correction_id"
        );

        var selSql = BrewActualResultWriter
            .BuildSelectionsQueryable(db.Set<BrewMeasurementSelectionRow>(), OwnerId, SessionId)
            .ToQueryString();
        Assert.Contains("brew_measurement_selection", selSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("concurrency_version", selSql, StringComparison.OrdinalIgnoreCase);
        AssertWhereContains(selSql, "user_id", "brew_session_id");

        var measIds = new HashSet<Guid> { DeterministicGuid("sql-m") };
        var revIds = new HashSet<Guid> { DeterministicGuid("sql-r") };
        var measSql = BrewActualResultWriter
            .BuildMeasurementsBatchQueryable(
                db.Set<BrewMeasurementRow>(),
                OwnerId,
                SessionId,
                measIds
            )
            .ToQueryString();
        Assert.Contains("brew_measurement", measSql, StringComparison.OrdinalIgnoreCase);
        AssertWhereContains(measSql, "user_id", "brew_session_id", "id");
        AssertProjects(measSql, "current_revision_id");

        var measRevSql = BrewActualResultWriter
            .BuildMeasurementRevisionsBatchQueryable(
                db.Set<MeasurementRevisionRow>(),
                OwnerId,
                SessionId,
                revIds
            )
            .ToQueryString();
        Assert.Contains("measurement_revision", measRevSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("instrument_offset_unit", measRevSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("wort_correction_factor", measRevSql, StringComparison.OrdinalIgnoreCase);
        AssertWhereContains(measRevSql, "user_id", "brew_session_id", "id");
        Assert.DoesNotContain("notes", measRevSql, StringComparison.OrdinalIgnoreCase);

        var corrSql = BrewActualResultWriter
            .BuildMeasurementCorrectionsBatchQueryable(
                db.Set<MeasurementCorrectionRow>(),
                OwnerId,
                SessionId,
                revIds
            )
            .ToQueryString();
        Assert.Contains("measurement_correction", corrSql, StringComparison.OrdinalIgnoreCase);
        AssertWhereContains(corrSql, "user_id", "brew_session_id", "measurement_revision_id");
        AssertProjects(corrSql, "original_extract_revision_id", "original_extract_brix");

        var usageSql = BrewActualResultWriter
            .BuildUsagesQueryable(db.Set<BrewIngredientUsageRow>(), OwnerId, SessionId)
            .ToQueryString();
        Assert.Contains("brew_ingredient_usage", usageSql, StringComparison.OrdinalIgnoreCase);
        AssertWhereContains(usageSql, "user_id", "brew_session_id");
        AssertProjects(usageSql, "current_revision_id");

        var usageRevSql = BrewActualResultWriter
            .BuildUsageRevisionsBatchQueryable(
                db.Set<BrewUsageRevisionRow>(),
                OwnerId,
                SessionId,
                revIds
            )
            .ToQueryString();
        Assert.Contains("brew_usage_revision", usageRevSql, StringComparison.OrdinalIgnoreCase);
        AssertWhereContains(usageRevSql, "user_id", "brew_session_id", "id");
        AssertProjects(usageRevSql, "alpha_acid_percent", "occurred_at");
        Assert.DoesNotContain("notes", usageRevSql, StringComparison.OrdinalIgnoreCase);

        var activeUsageRevIds = new HashSet<Guid> { DeterministicGuid("sql-ur") };
        var evtSql = BrewActualResultWriter
            .BuildUsageEventsBatchQueryable(
                db.Set<BrewEventRow>(),
                db.Set<BrewUsageRevisionRow>(),
                OwnerId,
                SessionId,
                activeUsageRevIds
            )
            .ToQueryString();
        Assert.Contains("INNER JOIN", evtSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_event", evtSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_usage_revision", evtSql, StringComparison.OrdinalIgnoreCase);
        AssertJoinContains(evtSql, "user_id", "brew_session_id", "usage_id", "operation_id");
        AssertWhereContains(evtSql, "user_id", "brew_session_id", "id");
        AssertProjects(evtSql, "step_id");
        Assert.DoesNotContain("metadata", evtSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("description", evtSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("notes", evtSql, StringComparison.OrdinalIgnoreCase);

        var stepIds = new HashSet<Guid> { OtherStepId };
        var ownedStepsSql = BrewActualResultWriter
            .BuildOwnedStepsBatchQueryable(
                db.Set<BrewSessionStepRow>(),
                OwnerId,
                SessionId,
                stepIds
            )
            .ToQueryString();
        Assert.Contains("brew_session_step", ownedStepsSql, StringComparison.OrdinalIgnoreCase);
        AssertWhereContains(ownedStepsSql, "user_id", "brew_session_id", "id");
        AssertProjects(ownedStepsSql, "brew_plan_id", "plan_revision_id");
        Assert.DoesNotContain("notes", ownedStepsSql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Materialization_count_remains_constant_between_1_and_100_usages_and_corrections()
    {
        var count1 = await RunAndCountMaterializationsAsync(
            usageCount: 1,
            correctionHistoryCount: 1
        );
        var count100 = await RunAndCountMaterializationsAsync(
            usageCount: 100,
            correctionHistoryCount: 100
        );

        Assert.True(count1 > 0);
        Assert.Equal(count1, count100);
        Assert.True(count100 <= 13);
    }

    private static void AssertProjects(string sql, params string[] columns)
    {
        var start = sql.IndexOf("SELECT ", StringComparison.OrdinalIgnoreCase);
        var end = sql.IndexOf("FROM ", StringComparison.OrdinalIgnoreCase);
        Assert.True(start >= 0 && end > start, $"Expected projection: {sql}");
        AssertColumns(sql[start..end], columns);
    }

    private static void AssertJoinContains(string sql, params string[] columns)
    {
        var start = sql.IndexOf("JOIN ", StringComparison.OrdinalIgnoreCase);
        var end = sql.IndexOf("WHERE ", StringComparison.OrdinalIgnoreCase);
        Assert.True(start >= 0 && end > start, $"Expected JOIN before WHERE: {sql}");
        AssertColumns(sql[start..end], columns);
    }

    private static void AssertWhereContains(string sql, params string[] columns)
    {
        var start = sql.IndexOf("WHERE ", StringComparison.OrdinalIgnoreCase);
        Assert.True(start >= 0, $"Expected WHERE clause: {sql}");
        AssertColumns(sql[start..], columns);
    }

    private static void AssertColumns(string clause, string[] columns)
    {
        foreach (var column in columns)
        {
            // Match a complete column name; user_id must not satisfy a check for id.
            Assert.Matches($@"\b{column}\b", clause);
        }
    }

    private static async Task<int> RunAndCountMaterializationsAsync(
        int usageCount,
        int correctionHistoryCount
    )
    {
        var inner = CreateBaseUnitOfWork(session: MakeSession(boilStepId: BoilStepId));
        var og = MakeHydrometerMeasurement("OG", 1.050m, "PostBoil", "BeforeAlcohol");
        var fg = MakeHydrometerMeasurement("FG", 1.010m, "Fermentation", "AlcoholPresent");
        var preBoil = MakeHydrometerMeasurement(
            "PreBoilGravity",
            1.050m,
            "PreBoil",
            "BeforeAlcohol"
        );
        var postVol = MakeVolumeMeasurement("PostBoilVolume", 20m, "L", "PostBoil");

        inner.RegisterTable([og.Selection, fg.Selection, preBoil.Selection, postVol.Selection]);
        inner.RegisterTable([
            og.Measurement,
            fg.Measurement,
            preBoil.Measurement,
            postVol.Measurement,
        ]);
        inner.RegisterTable([og.Revision, fg.Revision, preBoil.Revision, postVol.Revision]);

        var corrections = new List<MeasurementCorrectionRow>();
        for (var i = 0; i < correctionHistoryCount; i++)
        {
            corrections.Add(
                new MeasurementCorrectionRow
                {
                    Id = DeterministicGuid($"hist-corr:{i}"),
                    UserId = OwnerId,
                    BrewSessionId = SessionId,
                    MeasurementRevisionId = og.Revision.Id,
                    FormulaKey = "hydrometer_temp_lyons",
                    FormulaVersion = "1.0.0",
                    State = "Calculated",
                    CorrectedValue = 1.05000m,
                    CorrectedUnit = "SG",
                    CreatedAt = BoilStartUtc.AddSeconds(i),
                }
            );
        }
        inner.RegisterTable(corrections);

        var usages = new List<BrewIngredientUsageRow>();
        var revisions = new List<BrewUsageRevisionRow>();
        var events = new List<BrewEventRow>();
        for (var i = 0; i < usageCount; i++)
        {
            var (u, r) = MakeUsage(
                $"Hop{i}",
                1m,
                "g",
                "WholeLeaf",
                10m,
                BoilStartUtc.AddMinutes(30),
                usageId: DeterministicGuid($"scale-u:{i}"),
                revisionId: DeterministicGuid($"scale-r:{i}"),
                operationId: DeterministicGuid($"scale-op:{i}")
            );
            usages.Add(u);
            revisions.Add(r);
            events.Add(
                MakeUsageEvent(
                    u.Id,
                    r.OperationId,
                    BoilStepId,
                    eventId: DeterministicGuid($"scale-e:{i}")
                )
            );
        }
        inner.RegisterTable(usages);
        inner.RegisterTable(revisions);
        inner.RegisterTable(events);

        var countingUow = new CountingUnitOfWork(inner);
        var res = await new BrewActualResultWriter(countingUow, CreateRealCalculator()).StageAsync(
            DefaultContext()
        );
        Assert.True(res.IsSuccess);
        return countingUow.TotalMaterializations;
    }
}
