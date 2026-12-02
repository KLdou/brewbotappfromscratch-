using System.Text.RegularExpressions;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Queries;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.BrewMeasurements.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class BrewMeasurementListReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private static readonly Guid session1Id = Guid.Parse("00000013-0000-0000-0000-000000000001");
    private static readonly Guid session2Id = Guid.Parse("00000013-0000-0000-0000-000000000002");
    private static readonly Guid session3Id = Guid.Parse("00000013-0000-0000-0000-000000000003");
    private static readonly Guid session4Id = Guid.Parse("00000013-0000-0000-0000-000000000004");
    private static readonly Guid session5Id = Guid.Parse("00000013-0000-0000-0000-000000000005");
    private static readonly Guid missingSessionId = Guid.Parse(
        "00000013-0000-0000-0000-000000000099"
    );
    private static readonly Guid s5ActualStepId = Guid.Parse(
        "0000002e-0000-0000-0000-000000000003"
    );

    private static readonly DateOnly d13 = new(2026, 10, 13);
    private static readonly DateOnly d14 = new(2026, 10, 14);
    private static readonly DateOnly d15 = new(2026, 10, 15);
    private static readonly DateOnly recordingDate = new(2026, 10, 16);

    private readonly PersistentGetFixture fixture = fixture;

    [Fact, Trait("GetScenario", "measurements.list")]
    public async Task S2_default_list_returns_exact_order_precision_snapshots_corrections_and_explicit_roles()
    {
        var page = await this.ListAsync(new BrewMeasurementListQuery(session2Id));

        Assert.Equal(6, page.TotalRows);
        Assert.False(page.HasMore);
        Assert.Equal(new BrewMeasurementListQuery(session2Id), page.Query);
        Assert.Equal([M(3), M(2), M(4), M(5), M(1), M(6)], page.Items.Select(x => x.MeasurementId));

        var m3 = page.Items[0];
        Assert.Equal("Density", m3.Kind);
        Assert.Equal(R(4), m3.CurrentRevisionId);
        Assert.Equal(1.011m, m3.CurrentRevision.RawValue);
        Assert.Equal("SG", m3.CurrentRevision.RawUnit);
        Assert.Equal(d15, m3.CurrentRevision.ObservedOn);
        Assert.Null(m3.CurrentRevision.ObservedAt);
        Assert.Equal("Date", m3.CurrentRevision.TimePrecision);
        Assert.Equal(ReadFixtureIds.OwnerAEquipmentDeviceArchived, m3.CurrentRevision.DeviceId);
        Assert.Equal("Fixture Archived Hydrometer at Use", m3.CurrentRevision.DeviceNameSnapshot);
        Assert.Empty(m3.SelectedRoles);
        Assert.Empty(m3.CurrentRevision.Corrections);

        var m2 = page.Items[1];
        Assert.Equal(R(3), m2.CurrentRevisionId);
        Assert.Equal(6.234567891234m, m2.CurrentRevision.RawValue);
        Assert.Equal("Brix", m2.CurrentRevision.RawUnit);
        Assert.Equal("Fermentation", m2.CurrentRevision.Stage);
        Assert.Equal("Refractometer", m2.CurrentRevision.Method);
        Assert.Equal(
            ReadFixtureIds.OwnerAEquipmentDeviceRefractometer,
            m2.CurrentRevision.DeviceId
        );
        Assert.Equal("Fixture Refractometer at Use", m2.CurrentRevision.DeviceNameSnapshot);
        Assert.Equal(20.5m, m2.CurrentRevision.TemperatureC);
        Assert.Equal(-0.25m, m2.CurrentRevision.InstrumentOffset);
        Assert.Equal("Brix", m2.CurrentRevision.InstrumentOffsetUnit);
        Assert.Equal(19.5m, m2.CurrentRevision.CalibrationTemperatureC);
        Assert.Equal(1.08m, m2.CurrentRevision.WortCorrectionFactor);
        Assert.Equal(d14, m2.CurrentRevision.ObservedOn);
        Assert.Equal(Utc(2026, 10, 14, 5, 15), m2.CurrentRevision.ObservedAt);
        Assert.Equal("Europe/Minsk", m2.CurrentRevision.ObservedTimeZone);
        Assert.Equal("Instant", m2.CurrentRevision.TimePrecision);
        Assert.Equal("AlcoholPresent", m2.CurrentRevision.FermentationContext);
        Assert.Equal(["FG"], m2.SelectedRoles);
        Assert.Equal(
            [
                new BrewMeasurementCorrection(
                    C(1),
                    R(3),
                    "fixture-fermentation-gravity",
                    "1",
                    "Calculated",
                    1.012345678912m,
                    "SG",
                    R(2),
                    12.375m,
                    null,
                    RecordingTime(25)
                ),
                new BrewMeasurementCorrection(
                    C(2),
                    R(3),
                    "fixture-fermentation-gravity",
                    "2",
                    "Calculated",
                    1.013m,
                    "SG",
                    R(2),
                    12.375m,
                    null,
                    RecordingTime(25)
                ),
                new BrewMeasurementCorrection(
                    C(3),
                    R(3),
                    "fixture-temperature",
                    "1",
                    "Unavailable",
                    null,
                    null,
                    null,
                    null,
                    "MissingReferenceTemperature",
                    RecordingTime(26)
                ),
            ],
            m2.CurrentRevision.Corrections
        );

        var m5 = page.Items[3];
        Assert.Equal("Volume", m5.Kind);
        Assert.Equal(21450.125m, m5.CurrentRevision.RawValue);
        Assert.Equal("ml", m5.CurrentRevision.RawUnit);
        Assert.Equal(["PreBoilVolume"], m5.SelectedRoles);

        var m1 = page.Items[4];
        Assert.Equal(R(2), m1.CurrentRevisionId);
        Assert.Equal(2, m1.CurrentRevision.RevisionNumber);
        Assert.Equal(12.375m, m1.CurrentRevision.RawValue);
        Assert.Equal("IntoFermenter", m1.CurrentRevision.Stage);
        Assert.Equal("Corrected original reading", m1.CurrentRevision.Notes);
        Assert.Equal(RecordingTime(1), m1.CreatedAt);
        Assert.Equal(RecordingTime(2), m1.UpdatedAt);
        Assert.Equal(["OG"], m1.SelectedRoles);
        Assert.Empty(m1.CurrentRevision.Corrections);

        var m6 = page.Items[5];
        Assert.Equal("PH", m6.Kind);
        Assert.Equal(5.31m, m6.CurrentRevision.RawValue);
        Assert.Equal("pH", m6.CurrentRevision.RawUnit);
        Assert.Equal("Mash", m6.CurrentRevision.Stage);
        Assert.Equal("PhMeter", m6.CurrentRevision.Method);
        Assert.Empty(m6.SelectedRoles);
    }

    [Fact, Trait("GetScenario", "measurements.list")]
    public async Task S2_inclusive_date_bounds_filter_observed_on_and_ignore_audit_timestamps()
    {
        var day14Only = await this.ListAsync(
            new BrewMeasurementListQuery(session2Id, ObservedFrom: d14, ObservedThrough: d14)
        );
        Assert.Equal([M(2), M(4)], day14Only.Items.Select(x => x.MeasurementId));
        Assert.Equal(2, day14Only.TotalRows);

        var days13To14 = await this.ListAsync(
            new BrewMeasurementListQuery(session2Id, ObservedFrom: d13, ObservedThrough: d14)
        );
        Assert.Equal([M(2), M(4), M(5), M(1), M(6)], days13To14.Items.Select(x => x.MeasurementId));
        Assert.Equal(5, days13To14.TotalRows);

        var from15 = await this.ListAsync(
            new BrewMeasurementListQuery(session2Id, ObservedFrom: d15)
        );
        Assert.Equal([M(3)], from15.Items.Select(x => x.MeasurementId));

        var through13 = await this.ListAsync(
            new BrewMeasurementListQuery(session2Id, ObservedThrough: d13)
        );
        Assert.Equal([M(5), M(1), M(6)], through13.Items.Select(x => x.MeasurementId));

        var auditDate = await this.ListAsync(
            new BrewMeasurementListQuery(session2Id, ObservedFrom: recordingDate),
            expectedSelectCount: 2
        );
        Assert.Empty(auditDate.Items);
        Assert.Equal(0, auditDate.TotalRows);
        Assert.False(auditDate.HasMore);
    }

    [Fact, Trait("GetScenario", "measurements.list")]
    public async Task S2_kind_and_stage_filters_trim_normalize_and_omit_unset_headers()
    {
        var density = await this.ListAsync(
            new BrewMeasurementListQuery(session2Id, Kind: " density ")
        );
        Assert.Equal("Density", density.Query.Kind);
        Assert.Equal([M(3), M(2), M(4), M(1)], density.Items.Select(x => x.MeasurementId));
        Assert.Equal(4, density.TotalRows);

        var densityFermentation = await this.ListAsync(
            new BrewMeasurementListQuery(session2Id, Kind: " density ", Stage: " fermentation ")
        );
        Assert.Equal("Density", densityFermentation.Query.Kind);
        Assert.Equal("Fermentation", densityFermentation.Query.Stage);
        Assert.Equal([M(3), M(2), M(4)], densityFermentation.Items.Select(x => x.MeasurementId));
        Assert.Equal(3, densityFermentation.TotalRows);

        var unsetKindOnly = await this.ListAsync(
            new BrewMeasurementListQuery(session2Id, Kind: "Other"),
            expectedSelectCount: 2
        );
        Assert.Empty(unsetKindOnly.Items);
        Assert.Equal(0, unsetKindOnly.TotalRows);
        Assert.False(unsetKindOnly.HasMore);

        var whitespaceNormalized = await this.ListAsync(
            new BrewMeasurementListQuery(session2Id, Kind: "   ", Stage: "\t")
        );
        Assert.Null(whitespaceNormalized.Query.Kind);
        Assert.Null(whitespaceNormalized.Query.Stage);
        Assert.Equal(6, whitespaceNormalized.TotalRows);
    }

    [Fact, Trait("GetScenario", "measurements.list")]
    public async Task S2_paging_preserves_total_has_more_and_beyond_end_budget()
    {
        var middlePage = await this.ListAsync(
            new BrewMeasurementListQuery(session2Id, Offset: 1, Limit: 2)
        );
        Assert.Equal([M(2), M(4)], middlePage.Items.Select(x => x.MeasurementId));
        Assert.Equal(6, middlePage.TotalRows);
        Assert.True(middlePage.HasMore);

        var tailPage = await this.ListAsync(
            new BrewMeasurementListQuery(session2Id, Offset: 5, Limit: 2)
        );
        Assert.Equal([M(6)], tailPage.Items.Select(x => x.MeasurementId));
        Assert.Equal(6, tailPage.TotalRows);
        Assert.False(tailPage.HasMore);

        foreach (var offset in new[] { 6, int.MaxValue })
        {
            var beyond = await this.ListAsync(
                new BrewMeasurementListQuery(session2Id, Offset: offset, Limit: 200),
                expectedSelectCount: 2
            );
            Assert.Empty(beyond.Items);
            Assert.Equal(6, beyond.TotalRows);
            Assert.False(beyond.HasMore);
        }
    }

    [Fact, Trait("GetScenario", "measurements.list")]
    public async Task Empty_archived_cancelled_and_foreign_sessions_enforce_visibility_and_zero_value()
    {
        foreach (var emptySessionId in new[] { session1Id, session3Id })
        {
            var emptyPage = await this.ListAsync(
                new BrewMeasurementListQuery(emptySessionId),
                expectedSelectCount: 2
            );
            Assert.Empty(emptyPage.Items);
            Assert.Equal(0, emptyPage.TotalRows);
            Assert.False(emptyPage.HasMore);
        }

        var cancelledPage = await this.ListAsync(new BrewMeasurementListQuery(session5Id));
        var m10 = Assert.Single(cancelledPage.Items);
        Assert.Equal(M(10), m10.MeasurementId);
        Assert.Equal("Temperature", m10.Kind);
        Assert.Equal(0m, m10.CurrentRevision.RawValue);
        Assert.Equal("C", m10.CurrentRevision.RawUnit);
        Assert.Equal("Unknown", m10.CurrentRevision.Stage);
        Assert.Equal("Thermometer", m10.CurrentRevision.Method);
        Assert.Equal("Unknown", m10.CurrentRevision.FermentationContext);
        Assert.Equal(s5ActualStepId, m10.CurrentRevision.StepId);
        Assert.Equal(d13, m10.CurrentRevision.ObservedOn);
        Assert.Equal(Utc(2026, 10, 13, 9, 20), m10.CurrentRevision.ObservedAt);

        await this.AssertNotFoundAsync(
            ReadFixtureIds.OwnerA,
            new BrewMeasurementListQuery(session4Id, IncludeArchived: false)
        );

        var archivedPage = await this.ListAsync(
            new BrewMeasurementListQuery(session4Id, IncludeArchived: true)
        );
        var m9 = Assert.Single(archivedPage.Items);
        Assert.Equal(M(9), m9.MeasurementId);
        Assert.Equal(1.050m, m9.CurrentRevision.RawValue);
        Assert.Equal("SG", m9.CurrentRevision.RawUnit);
        Assert.Equal("PostBoil", m9.CurrentRevision.Stage);
        Assert.Equal(Utc(2026, 10, 13, 9, 45), m9.CurrentRevision.ObservedAt);

        await this.AssertNotFoundAsync(
            ReadFixtureIds.OwnerB,
            new BrewMeasurementListQuery(session2Id)
        );
        await this.AssertNotFoundAsync(
            ReadFixtureIds.OwnerB,
            new BrewMeasurementListQuery(session4Id, IncludeArchived: true)
        );
        await this.AssertNotFoundAsync(
            ReadFixtureIds.OwnerA,
            new BrewMeasurementListQuery(missingSessionId, IncludeArchived: true)
        );
    }

    [Fact, Trait("GetScenario", "measurements.list")]
    public async Task Invalid_unauthenticated_owner_guard_and_cancelled_list_calls_execute_no_sql()
    {
        var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var queries = session.GetRequiredService<IBrewMeasurementQueries>();

        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "query"),
            (await queries.ListMeasurementsAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "BrewSessionId"),
            (await queries.ListMeasurementsAsync(new BrewMeasurementListQuery(Guid.Empty))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Offset"),
            (
                await queries.ListMeasurementsAsync(
                    new BrewMeasurementListQuery(session2Id, Offset: -1)
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Limit"),
            (
                await queries.ListMeasurementsAsync(
                    new BrewMeasurementListQuery(session2Id, Limit: 201)
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Kind"),
            (
                await queries.ListMeasurementsAsync(
                    new BrewMeasurementListQuery(session2Id, Kind: "Invalid")
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Stage"),
            (
                await queries.ListMeasurementsAsync(
                    new BrewMeasurementListQuery(session2Id, Stage: "Invalid")
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "ObservedThrough"),
            (
                await queries.ListMeasurementsAsync(
                    new BrewMeasurementListQuery(
                        session2Id,
                        ObservedFrom: d15,
                        ObservedThrough: d14
                    )
                )
            ).Error
        );

        var anonymous = this.fixture.CreateSession(new TestActor(Guid.Empty));
        Assert.Equal(
            new QueryError(QueryFailureKind.AuthenticationRequired),
            (
                await anonymous
                    .GetRequiredService<IBrewMeasurementQueries>()
                    .ListMeasurementsAsync(new BrewMeasurementListQuery(session2Id))
            ).Error
        );

        var repository = session.GetRequiredService<IBrewMeasurementRepository>();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.ListMeasurementsAsync(Guid.Empty, new BrewMeasurementListQuery(session2Id))
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repository.ListMeasurementsAsync(ReadFixtureIds.OwnerA, null!)
        );

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            queries.ListMeasurementsAsync(null!, cancelled.Token)
        );
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.ListMeasurementsAsync(Guid.Empty, null!, cancelled.Token)
        );

        foreach (var call in new[] { session, anonymous })
        {
            Assert.Empty(call.Recorder.Commands);
            call.Recorder.AssertZeroMutations();
            Assert.Empty(call.Context.ChangeTracker.Entries());
        }
    }

    private async Task<BrewMeasurementPage> ListAsync(
        BrewMeasurementListQuery query,
        int? expectedSelectCount = null
    )
    {
        var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var result = await session
            .GetRequiredService<IBrewMeasurementQueries>()
            .ListMeasurementsAsync(query);
        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        if (expectedSelectCount is { } exact)
        {
            Assert.Equal(exact, session.Recorder.SelectCount);
        }
        else
        {
            Assert.InRange(session.Recorder.SelectCount, 1, 5);
        }

        VerifyReadBoundaries(session);
        var page = Assert.IsType<BrewMeasurementPage>(result.Value);
        if (page.Items.Count > 0)
        {
            Assert.Contains(
                session.Recorder.Commands,
                sql => Regex.IsMatch(sql, @"(?i)\bORDER\s+BY\b.*observed_on\s+DESC")
            );
        }

        return page;
    }

    private async Task AssertNotFoundAsync(Guid owner, BrewMeasurementListQuery query)
    {
        var session = this.fixture.CreateSession(new TestActor(owner));
        var result = await session
            .GetRequiredService<IBrewMeasurementQueries>()
            .ListMeasurementsAsync(query);
        Assert.Equal(new QueryError(QueryFailureKind.NotFound), result.Error);
        Assert.Equal(1, session.Recorder.SelectCount);
        VerifyReadBoundaries(session);
    }

    private static void VerifyReadBoundaries(QuerySession session)
    {
        session.Recorder.AssertZeroMutations();
        Assert.Empty(session.Context.ChangeTracker.Entries());
        Assert.All(
            session.Recorder.Commands,
            sql =>
            {
                Assert.DoesNotMatch(
                    @"(?i)\b(?:FROM|JOIN)\s+(?:""?brew""?\.)?""?(?:measurement_device|equipment|equipment_power_mode|brew_plan|brew_plan_revision|brew_plan_ingredient|brew_plan_step|brew_session_step|brew_ingredient_usage|brew_usage_revision|brew_calculation|calculation_measurement_input|brew_event|brew_equipment_use|packaging_entry|domain_operation|recipe|recipe_version|canonical_ingredient)""?(?=\s|$)",
                    sql
                );
                foreach (var excluded in new[] { "operation_id", "concurrency_version" })
                {
                    Assert.DoesNotContain(excluded, sql, StringComparison.OrdinalIgnoreCase);
                }
            }
        );
    }

    private static Guid M(int number) =>
        Guid.Parse($"00000036-0000-0000-0000-{number:000000000000}");

    private static Guid R(int number) =>
        Guid.Parse($"00000037-0000-0000-0000-{number:000000000000}");

    private static Guid C(int number) =>
        Guid.Parse($"00000038-0000-0000-0000-{number:000000000000}");

    private static DateTimeOffset RecordingTime(int minutes) =>
        new DateTimeOffset(2026, 10, 16, 9, 0, 0, TimeSpan.Zero).AddMinutes(minutes);

    private static DateTimeOffset Utc(int year, int month, int day, int hour, int minute) =>
        new(year, month, day, hour, minute, 0, TimeSpan.Zero);
}
