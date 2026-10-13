using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class EquipmentDetailReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private readonly PersistentGetFixture fixture = fixture;

    [Fact]
    [Trait("GetScenario", "equipment.detail")]
    public async Task Kettle_detail_preserves_fields_and_orders_visible_power_rows()
    {
        foreach (var archived in new[] { false, true })
        {
            var detail = await this.ReadAsync(ReadFixtureIds.OwnerA, 1, archived);
            Assert.Equal("Fixture Kettle A", detail.Equipment.Name);
            Assert.Equal("Kettle", detail.Equipment.Kind);
            Assert.Equal("Serviceable", detail.Equipment.OperationalStatus);
            Assert.Null(detail.Equipment.StatusNote);
            Assert.Equal(40000m, detail.Equipment.CapacityMl);
            Assert.Equal(10000m, detail.Equipment.WorkingMinMl);
            Assert.Equal(25000.5m, detail.Equipment.WorkingRecommendedMl);
            Assert.Equal(35000m, detail.Equipment.WorkingMaxMl);
            Assert.Equal(30000m, detail.Equipment.FermentationMaxMl);
            Assert.Equal(2500.25m, detail.BoilOffMlPerHour);
            Assert.Equal("Primary brew kettle notes", detail.Notes);
            Assert.Equal(1, detail.ConcurrencyVersion);
            Assert.Null(detail.MeasurementDevice);
            Assert.Equal(
                archived ? new[] { 1000, 1800, 2500 } : new[] { 1000, 1800 },
                detail.Powers.Select(power => power.Watts)
            );
            Assert.Equal(
                archived ? new[] { 2, 1, 3 } : new[] { 2, 1 },
                detail.Powers.Select(power => int.Parse(power.PowerId.ToString()[^12..]))
            );
            foreach (var power in detail.Powers)
            {
                Assert.Equal(1, power.ConcurrencyVersion);
                Assert.Equal(DateTimeOffset.Parse("2026-10-11T12:00:00Z"), power.CreatedAt);
                var suffix = int.Parse(power.PowerId.ToString()[^12..]);
                Assert.Equal(power.CreatedAt.AddMinutes(suffix), power.UpdatedAt);
                Assert.Equal(
                    suffix == 3 ? power.CreatedAt.AddDays(1) : (DateTimeOffset?)null,
                    power.ArchivedAt
                );
            }
        }
    }

    [Fact]
    [Trait("GetScenario", "equipment.detail")]
    public async Task Unknown_kettle_has_null_optionals_and_empty_children()
    {
        var detail = await this.ReadAsync(ReadFixtureIds.OwnerA, 2);
        Assert.Equal("Unknown", detail.Equipment.OperationalStatus);
        Assert.Null(detail.Equipment.StatusNote);
        Assert.Null(detail.Equipment.CapacityMl);
        Assert.Null(detail.Equipment.WorkingMinMl);
        Assert.Null(detail.Equipment.WorkingRecommendedMl);
        Assert.Null(detail.Equipment.WorkingMaxMl);
        Assert.Null(detail.Equipment.FermentationMaxMl);
        Assert.Null(detail.BoilOffMlPerHour);
        Assert.Null(detail.Notes);
        Assert.Null(detail.MeasurementDevice);
        Assert.Empty(detail.Powers);
    }

    [Fact]
    [Trait("GetScenario", "equipment.detail")]
    public async Task Stored_zero_and_fault_note_are_not_replaced_by_defaults()
    {
        var detail = await this.ReadAsync(ReadFixtureIds.OwnerA, 3);
        Assert.Equal(0m, detail.BoilOffMlPerHour);
        Assert.Equal("Faulty", detail.Equipment.OperationalStatus);
        Assert.Equal("Temperature controller communication fault", detail.Equipment.StatusNote);
        Assert.Empty(detail.Powers);
        Assert.Null(detail.MeasurementDevice);
    }

    [Fact]
    [Trait("GetScenario", "equipment.detail")]
    public async Task Active_refractometer_preserves_raw_saved_calibration()
    {
        var detail = await this.ReadAsync(ReadFixtureIds.OwnerA, 7);
        var device = Assert.IsType<EquipmentMeasurementDevice>(detail.MeasurementDevice);
        Assert.Equal(ReadFixtureIds.OwnerAEquipmentDeviceRefractometer, device.MeasurementDeviceId);
        Assert.Equal("Refractometer", device.Kind);
        Assert.Equal(-0.125m, device.RawOffset);
        Assert.Equal("Brix", device.OffsetUnit);
        Assert.Equal(20m, device.CalibrationTemperatureC);
        Assert.Equal(1.04m, device.WortCorrectionFactor);
        Assert.Equal("Digital precision refractometer", device.Notes);
        Assert.Equal(1, device.ConcurrencyVersion);
        Assert.Equal(DateTimeOffset.Parse("2026-10-11T12:00:00Z"), device.CreatedAt);
        Assert.Equal(device.CreatedAt.AddMinutes(6), device.UpdatedAt);
        Assert.Null(device.ArchivedAt);
        Assert.Empty(detail.Powers);
    }

    [Fact]
    [Trait("GetScenario", "equipment.detail")]
    public async Task Archived_device_is_optional_without_hiding_active_root()
    {
        var hidden = await this.ReadAsync(ReadFixtureIds.OwnerA, 8);
        Assert.Equal("MeasuringDevice", hidden.Equipment.Kind);
        Assert.Null(hidden.Equipment.ArchivedAt);
        Assert.Null(hidden.MeasurementDevice);
        var shown = await this.ReadAsync(ReadFixtureIds.OwnerA, 8, true);
        var device = Assert.IsType<EquipmentMeasurementDevice>(shown.MeasurementDevice);
        Assert.Equal(ReadFixtureIds.OwnerAEquipmentDeviceArchived, device.MeasurementDeviceId);
        Assert.Equal("Hydrometer", device.Kind);
        Assert.Equal(DateTimeOffset.Parse("2026-10-12T12:00:00Z"), device.ArchivedAt);
        Assert.Null(device.RawOffset);
        Assert.Null(device.OffsetUnit);
        Assert.Null(device.CalibrationTemperatureC);
        Assert.Null(device.WortCorrectionFactor);
        Assert.Null(device.Notes);
    }

    [Fact]
    [Trait("GetScenario", "equipment.detail")]
    public async Task Other_owner_device_retains_zero_offset_and_unknown_unit()
    {
        var meter = await this.ReadAsync(ReadFixtureIds.OwnerB, 12);
        var device = Assert.IsType<EquipmentMeasurementDevice>(meter.MeasurementDevice);
        Assert.Equal(ReadFixtureIds.OwnerBEquipmentDeviceMeter, device.MeasurementDeviceId);
        Assert.Equal("PhMeter", device.Kind);
        Assert.Equal(0m, device.RawOffset);
        Assert.Null(device.OffsetUnit);
        Assert.Null(device.CalibrationTemperatureC);
        Assert.Null(device.WortCorrectionFactor);
        Assert.Null(device.Notes);
        Assert.Empty(meter.Powers);
        var kettle = await this.ReadAsync(ReadFixtureIds.OwnerB, 11);
        Assert.Equal(9999, Assert.Single(kettle.Powers).Watts);
        Assert.Null(kettle.MeasurementDevice);
    }

    [Fact]
    [Trait("GetScenario", "equipment.detail")]
    public async Task Archived_root_is_available_only_when_included_with_its_children()
    {
        var queries = this.fixture.EquipmentQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        recorder.Reset();
        var hidden = await queries.GetEquipmentAsync(
            new EquipmentDetailsQuery(EquipmentListReadTests.EquipmentId(10))
        );
        Assert.Equal(new QueryError(QueryFailureKind.NotFound, "EquipmentId"), hidden.Error);
        Assert.Equal(1, recorder.SelectCount);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
        var shown = await this.ReadAsync(ReadFixtureIds.OwnerA, 10, true);
        Assert.Equal(DateTimeOffset.Parse("2026-10-12T12:00:00Z"), shown.Equipment.ArchivedAt);
        Assert.Equal(new[] { 1500, 2000 }, shown.Powers.Select(power => power.Watts));
        Assert.Null(shown.Powers[0].ArchivedAt);
        Assert.NotNull(shown.Powers[1].ArchivedAt);
    }

    [Fact]
    [Trait("GetScenario", "equipment.detail")]
    public async Task Foreign_and_missing_roots_have_identical_not_found_errors()
    {
        foreach (var archived in new[] { false, true })
        {
            var queries = this.fixture.EquipmentQueriesFor(
                ReadFixtureIds.OwnerA,
                out var recorder,
                out var context
            );
            foreach (var id in new[] { 11, 12, 99 })
            {
                recorder.Reset();
                var result = await queries.GetEquipmentAsync(
                    new EquipmentDetailsQuery(EquipmentListReadTests.EquipmentId(id), archived)
                );
                Assert.Equal(
                    new QueryError(QueryFailureKind.NotFound, "EquipmentId"),
                    result.Error
                );
                Assert.Equal(1, recorder.SelectCount);
                recorder.AssertZeroMutations();
                Assert.Empty(context.ChangeTracker.Entries());
            }
        }
    }

    [Fact]
    [Trait("GetScenario", "equipment.detail")]
    public async Task Empty_owner_repository_guard_and_cancellation_execute_no_sql()
    {
        var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var repository = session.GetRequiredService<IEquipmentRepository>();
        session.Recorder.Reset();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.GetEquipmentAsync(
                Guid.Empty,
                new EquipmentDetailsQuery(ReadFixtureIds.OwnerAEquipmentKettleA)
            )
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.ListEquipmentAsync(Guid.Empty, new EquipmentListQuery())
        );
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repository.GetEquipmentAsync(
                ReadFixtureIds.OwnerA,
                new EquipmentDetailsQuery(ReadFixtureIds.OwnerAEquipmentKettleA),
                cancellation.Token
            )
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repository.ListEquipmentAsync(
                ReadFixtureIds.OwnerA,
                new EquipmentListQuery(),
                cancellation.Token
            )
        );
        Assert.Equal(0, session.Recorder.SelectCount);
        session.Recorder.AssertZeroMutations();
        Assert.Empty(session.Context.ChangeTracker.Entries());
    }

    private async Task<EquipmentDetails> ReadAsync(Guid owner, int id, bool archived = false)
    {
        var queries = this.fixture.EquipmentQueriesFor(owner, out var recorder, out var context);
        recorder.Reset();
        var result = await queries.GetEquipmentAsync(
            new EquipmentDetailsQuery(EquipmentListReadTests.EquipmentId(id), archived)
        );
        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.Equal(1, recorder.SelectCount);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
        Assert.All(
            recorder.Commands,
            command =>
            {
                Assert.DoesNotContain("equipment_performance", command);
                Assert.DoesNotContain("metadata", command);
            }
        );
        var detail = Assert.IsType<EquipmentDetails>(result.Value);
        Assert.Equal(EquipmentListReadTests.EquipmentId(id), detail.Equipment.EquipmentId);
        return detail;
    }
}
