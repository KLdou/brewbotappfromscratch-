using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Queries;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.BrewMeasurements.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class BrewMeasurementDetailReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private static readonly Guid session1Id = Guid.Parse("00000013-0000-0000-0000-000000000001");
    private static readonly Guid session2Id = Guid.Parse("00000013-0000-0000-0000-000000000002");
    private static readonly Guid session4Id = Guid.Parse("00000013-0000-0000-0000-000000000004");
    private static readonly Guid session5Id = Guid.Parse("00000013-0000-0000-0000-000000000005");
    private static readonly Guid missingSessionId = Guid.Parse(
        "00000013-0000-0000-0000-000000000099"
    );
    private static readonly Guid missingMeasurementId = Guid.Parse(
        "00000036-0000-0000-0000-000000000099"
    );
    private static readonly Guid s5ActualStepId = Guid.Parse(
        "0000002e-0000-0000-0000-000000000003"
    );
    private static readonly DateOnly d13 = new(2026, 10, 13);
    private static readonly DateOnly d14 = new(2026, 10, 14);
    private static readonly DateOnly d15 = new(2026, 10, 15);

    private readonly PersistentGetFixture fixture = fixture;

    [Fact, Trait("GetScenario", "measurements.detail")]
    public async Task S2_M1_and_M2_details_preserve_revision_history_corrections_snapshots_and_selections()
    {
        var m1 = await this.GetDetailAsync(new BrewMeasurementDetailsQuery(session2Id, M(1)));
        Assert.Equal(M(1), m1.MeasurementId);
        Assert.Equal(session2Id, m1.BrewSessionId);
        Assert.Equal("Density", m1.Kind);
        Assert.Equal(R(2), m1.CurrentRevisionId);
        Assert.Equal(RecordingTime(1), m1.CreatedAt);
        Assert.Equal(RecordingTime(2), m1.UpdatedAt);

        Assert.Equal(2, m1.CurrentRevision.RevisionNumber);
        Assert.Equal(12.375m, m1.CurrentRevision.RawValue);
        Assert.Equal("IntoFermenter", m1.CurrentRevision.Stage);
        Assert.Equal("Corrected original reading", m1.CurrentRevision.Notes);
        Assert.Empty(m1.CurrentRevision.Corrections);

        Assert.Equal(2, m1.Revisions.Count);
        Assert.Equal([R(1), R(2)], m1.Revisions.Select(r => r.RevisionId));
        var r1 = m1.Revisions[0];
        Assert.Equal(1, r1.RevisionNumber);
        Assert.Equal(12.125m, r1.RawValue);
        Assert.Equal("PostBoil", r1.Stage);
        Assert.Equal(
            [
                new BrewMeasurementCorrection(
                    C(4),
                    R(1),
                    "fixture-instrument",
                    "1",
                    "Calculated",
                    12m,
                    "Brix",
                    null,
                    null,
                    null,
                    RecordingTime(1)
                ),
            ],
            r1.Corrections
        );
        Assert.Equal(m1.CurrentRevision, m1.Revisions[1]);
        Assert.Equal(
            [new BrewMeasurementSelection(S(1), "OG", RecordingTime(12), RecordingTime(12))],
            m1.Selections
        );

        var m2 = await this.GetDetailAsync(new BrewMeasurementDetailsQuery(session2Id, M(2)));
        Assert.Equal(R(3), m2.CurrentRevisionId);
        Assert.Equal(6.234567891234m, m2.CurrentRevision.RawValue);
        Assert.Equal(d14, m2.CurrentRevision.ObservedOn);
        Assert.Equal(Utc(2026, 10, 14, 5, 15), m2.CurrentRevision.ObservedAt);
        Assert.Equal("Fixture Refractometer at Use", m2.CurrentRevision.DeviceNameSnapshot);
        Assert.Equal(20.5m, m2.CurrentRevision.TemperatureC);
        Assert.Equal(-0.25m, m2.CurrentRevision.InstrumentOffset);
        Assert.Equal("Brix", m2.CurrentRevision.InstrumentOffsetUnit);
        Assert.Equal(19.5m, m2.CurrentRevision.CalibrationTemperatureC);
        Assert.Equal(1.08m, m2.CurrentRevision.WortCorrectionFactor);
        Assert.Equal(3, m2.CurrentRevision.Corrections.Count);
        Assert.Equal(
            [C(1), C(2), C(3)],
            m2.CurrentRevision.Corrections.Select(c => c.CorrectionId)
        );
        Assert.Equal(
            [new BrewMeasurementSelection(S(2), "FG", RecordingTime(13), RecordingTime(13))],
            m2.Selections
        );

        var m3 = await this.GetDetailAsync(new BrewMeasurementDetailsQuery(session2Id, M(3)));
        Assert.Equal(R(4), m3.CurrentRevisionId);
        Assert.Equal(d15, m3.CurrentRevision.ObservedOn);
        Assert.Equal(ReadFixtureIds.OwnerAEquipmentDeviceArchived, m3.CurrentRevision.DeviceId);
        Assert.Equal("Fixture Archived Hydrometer at Use", m3.CurrentRevision.DeviceNameSnapshot);
        Assert.Empty(m3.Selections);
    }

    [Fact, Trait("GetScenario", "measurements.detail")]
    public async Task Cancelled_S5_M10_and_archived_S4_M9_visibility_and_zero_value()
    {
        var m10 = await this.GetDetailAsync(new BrewMeasurementDetailsQuery(session5Id, M(10)));
        Assert.Equal("Temperature", m10.Kind);
        Assert.Equal(R(11), m10.CurrentRevisionId);
        Assert.Equal(0m, m10.CurrentRevision.RawValue);
        Assert.Equal("C", m10.CurrentRevision.RawUnit);
        Assert.Equal("Unknown", m10.CurrentRevision.Stage);
        Assert.Equal("Thermometer", m10.CurrentRevision.Method);
        Assert.Equal("Unknown", m10.CurrentRevision.FermentationContext);
        Assert.Equal(s5ActualStepId, m10.CurrentRevision.StepId);
        Assert.Equal(d13, m10.CurrentRevision.ObservedOn);
        Assert.Equal(Utc(2026, 10, 13, 9, 20), m10.CurrentRevision.ObservedAt);
        Assert.Empty(m10.Selections);

        await this.AssertNotFoundAsync(
            ReadFixtureIds.OwnerA,
            new BrewMeasurementDetailsQuery(session4Id, M(9), IncludeArchived: false)
        );

        var m9 = await this.GetDetailAsync(
            new BrewMeasurementDetailsQuery(session4Id, M(9), IncludeArchived: true)
        );
        Assert.Equal(R(10), m9.CurrentRevisionId);
        Assert.Equal(1.050m, m9.CurrentRevision.RawValue);
        Assert.Equal("SG", m9.CurrentRevision.RawUnit);
        Assert.Equal("PostBoil", m9.CurrentRevision.Stage);
        Assert.Equal(d13, m9.CurrentRevision.ObservedOn);
        Assert.Equal(Utc(2026, 10, 13, 9, 45), m9.CurrentRevision.ObservedAt);
    }

    [Fact, Trait("GetScenario", "measurements.detail")]
    public async Task Void_M7_and_unset_M8_return_not_found_in_one_select()
    {
        await this.AssertNotFoundAsync(
            ReadFixtureIds.OwnerA,
            new BrewMeasurementDetailsQuery(session2Id, M(7))
        );
        await this.AssertNotFoundAsync(
            ReadFixtureIds.OwnerA,
            new BrewMeasurementDetailsQuery(session2Id, M(8))
        );
    }

    [Fact, Trait("GetScenario", "measurements.detail")]
    public async Task Wrong_actor_missing_ids_and_wrong_session_return_not_found_in_one_select()
    {
        var cases = new[]
        {
            (ReadFixtureIds.OwnerB, new BrewMeasurementDetailsQuery(session2Id, M(1))),
            (
                ReadFixtureIds.OwnerB,
                new BrewMeasurementDetailsQuery(session4Id, M(9), IncludeArchived: true)
            ),
            (ReadFixtureIds.OwnerA, new BrewMeasurementDetailsQuery(missingSessionId, M(1))),
            (
                ReadFixtureIds.OwnerA,
                new BrewMeasurementDetailsQuery(session2Id, missingMeasurementId)
            ),
            (ReadFixtureIds.OwnerA, new BrewMeasurementDetailsQuery(session1Id, M(1))),
            (
                ReadFixtureIds.OwnerA,
                new BrewMeasurementDetailsQuery(session2Id, M(9), IncludeArchived: true)
            ),
            (ReadFixtureIds.OwnerA, new BrewMeasurementDetailsQuery(session2Id, M(10))),
        };

        foreach (var (owner, query) in cases)
        {
            await this.AssertNotFoundAsync(owner, query);
        }
    }

    [Fact, Trait("GetScenario", "measurements.detail")]
    public async Task Invalid_unauthenticated_owner_guard_and_cancelled_detail_calls_execute_no_sql()
    {
        var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var queries = session.GetRequiredService<IBrewMeasurementQueries>();

        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "query"),
            (await queries.GetMeasurementAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "BrewSessionId"),
            (
                await queries.GetMeasurementAsync(new BrewMeasurementDetailsQuery(Guid.Empty, M(1)))
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "MeasurementId"),
            (
                await queries.GetMeasurementAsync(
                    new BrewMeasurementDetailsQuery(session2Id, Guid.Empty)
                )
            ).Error
        );

        var anonymous = this.fixture.CreateSession(new TestActor(Guid.Empty));
        Assert.Equal(
            new QueryError(QueryFailureKind.AuthenticationRequired),
            (
                await anonymous
                    .GetRequiredService<IBrewMeasurementQueries>()
                    .GetMeasurementAsync(new BrewMeasurementDetailsQuery(session2Id, M(1)))
            ).Error
        );

        var repository = session.GetRequiredService<IBrewMeasurementRepository>();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.GetMeasurementAsync(
                Guid.Empty,
                new BrewMeasurementDetailsQuery(session2Id, M(1))
            )
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repository.GetMeasurementAsync(ReadFixtureIds.OwnerA, null!)
        );

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            queries.GetMeasurementAsync(null!, cancelled.Token)
        );
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.GetMeasurementAsync(Guid.Empty, null!, cancelled.Token)
        );

        foreach (var call in new[] { session, anonymous })
        {
            Assert.Empty(call.Recorder.Commands);
            call.Recorder.AssertZeroMutations();
            Assert.Empty(call.Context.ChangeTracker.Entries());
        }
    }

    private async Task<BrewMeasurementDetails> GetDetailAsync(BrewMeasurementDetailsQuery query)
    {
        var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var result = await session
            .GetRequiredService<IBrewMeasurementQueries>()
            .GetMeasurementAsync(query);
        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.InRange(session.Recorder.SelectCount, 1, 4);
        VerifyReadBoundaries(session);
        return Assert.IsType<BrewMeasurementDetails>(result.Value);
    }

    private async Task AssertNotFoundAsync(Guid owner, BrewMeasurementDetailsQuery query)
    {
        var session = this.fixture.CreateSession(new TestActor(owner));
        var result = await session
            .GetRequiredService<IBrewMeasurementQueries>()
            .GetMeasurementAsync(query);
        Assert.Equal(new QueryError(QueryFailureKind.NotFound), result.Error);
        Assert.Equal(1, session.Recorder.SelectCount);
        VerifyNoChildQueries(session);
        VerifyReadBoundaries(session);
    }

    private static void VerifyNoChildQueries(QuerySession session)
    {
        Assert.All(
            session.Recorder.Commands,
            sql =>
            {
                Assert.DoesNotContain(
                    "measurement_correction",
                    sql,
                    StringComparison.OrdinalIgnoreCase
                );
                Assert.DoesNotContain(
                    "brew_measurement_selection",
                    sql,
                    StringComparison.OrdinalIgnoreCase
                );
            }
        );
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

    private static Guid S(int number) =>
        Guid.Parse($"00000039-0000-0000-0000-{number:000000000000}");

    private static DateTimeOffset RecordingTime(int minutes) =>
        new DateTimeOffset(2026, 10, 16, 9, 0, 0, TimeSpan.Zero).AddMinutes(minutes);

    private static DateTimeOffset Utc(int year, int month, int day, int hour, int minute) =>
        new(year, month, day, hour, minute, 0, TimeSpan.Zero);
}
