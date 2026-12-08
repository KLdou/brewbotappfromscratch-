using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class MeasurementDeviceReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private readonly PersistentGetFixture fixture = fixture;

    [Fact]
    [Trait("GetScenario", "measurement_device.list")]
    public async Task OwnerA_list_filters_archived_devices_by_default_and_includes_when_requested()
    {
        var queries = this.fixture.MeasurementDeviceQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var activeResult = await queries.ListDevicesAsync(new MeasurementDeviceListQuery());
        Assert.True(activeResult.IsSuccess, $"Unexpected error: {activeResult.Error}");
        Assert.Equal(1, activeResult.Value!.TotalRows);
        Assert.False(activeResult.Value.HasMore);
        var active = Assert.Single(activeResult.Value.Items);
        Assert.Equal(ReadFixtureIds.OwnerAEquipmentDeviceRefractometer, active.MeasurementDeviceId);
        Assert.Equal(ReadFixtureIds.OwnerAEquipmentRefractometer, active.EquipmentId);
        Assert.Equal("Fixture Refractometer", active.EquipmentName);
        Assert.Equal("Serviceable", active.EquipmentOperationalStatus);
        Assert.Equal("Refractometer", active.Kind);
        Assert.Equal(-0.125m, active.RawOffset);
        Assert.Equal("Brix", active.OffsetUnit);
        Assert.Equal(20m, active.CalibrationTemperatureC);
        Assert.Equal(1.04m, active.WortCorrectionFactor);
        Assert.Equal("Digital precision refractometer", active.Notes);
        Assert.Null(active.ArchivedAt);
        Assert.True(
            recorder.SelectCount <= 2,
            $"Expected <= 2 SELECTs, got {recorder.SelectCount}"
        );
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        recorder.Reset();
        var allResult = await queries.ListDevicesAsync(
            new MeasurementDeviceListQuery(IncludeArchived: true)
        );
        Assert.True(allResult.IsSuccess, $"Unexpected error: {allResult.Error}");
        Assert.Equal(2, allResult.Value!.TotalRows);
        Assert.Equal(
            new[]
            {
                ReadFixtureIds.OwnerAEquipmentDeviceRefractometer,
                ReadFixtureIds.OwnerAEquipmentDeviceArchived,
            },
            allResult.Value.Items.Select(x => x.MeasurementDeviceId).ToArray()
        );
        Assert.All(
            allResult.Value.Items,
            item =>
                Assert.NotEqual(ReadFixtureIds.OwnerBEquipmentDeviceMeter, item.MeasurementDeviceId)
        );
        Assert.True(
            recorder.SelectCount <= 2,
            $"Expected <= 2 SELECTs, got {recorder.SelectCount}"
        );
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "measurement_device.list")]
    public async Task OwnerA_list_filters_by_text_on_name_and_notes_with_escaped_wildcards()
    {
        var queries = this.fixture.MeasurementDeviceQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var byNotes = await queries.ListDevicesAsync(
            new MeasurementDeviceListQuery(Text: "Digital")
        );
        Assert.True(byNotes.IsSuccess, $"Unexpected error: {byNotes.Error}");
        Assert.Equal(1, byNotes.Value!.TotalRows);
        Assert.Equal(
            ReadFixtureIds.OwnerAEquipmentDeviceRefractometer,
            Assert.Single(byNotes.Value.Items).MeasurementDeviceId
        );
        Assert.True(recorder.SelectCount <= 2);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        recorder.Reset();
        var byName = await queries.ListDevicesAsync(
            new MeasurementDeviceListQuery(Text: "refractometer")
        );
        Assert.True(byName.IsSuccess, $"Unexpected error: {byName.Error}");
        Assert.Equal(1, byName.Value!.TotalRows);
        Assert.Equal(
            ReadFixtureIds.OwnerAEquipmentDeviceRefractometer,
            Assert.Single(byName.Value.Items).MeasurementDeviceId
        );
        Assert.True(recorder.SelectCount <= 2);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        recorder.Reset();
        var escapedWildcards = await queries.ListDevicesAsync(
            new MeasurementDeviceListQuery(Text: "%_!")
        );
        Assert.True(escapedWildcards.IsSuccess, $"Unexpected error: {escapedWildcards.Error}");
        Assert.Equal(0, escapedWildcards.Value!.TotalRows);
        Assert.Empty(escapedWildcards.Value.Items);
        Assert.Equal(1, recorder.SelectCount);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "measurement_device.list")]
    public async Task OwnerB_list_projects_stored_partial_offset_faithfully_and_handles_filters_and_paging()
    {
        var queries = this.fixture.MeasurementDeviceQueriesFor(
            ReadFixtureIds.OwnerB,
            out var recorder,
            out var context
        );

        var result = await queries.ListDevicesAsync(
            new MeasurementDeviceListQuery(
                Kind: "PhMeter",
                EquipmentOperationalStatus: "Serviceable"
            )
        );
        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.Equal(1, result.Value!.TotalRows);
        var meter = Assert.Single(result.Value.Items);
        Assert.Equal(ReadFixtureIds.OwnerBEquipmentDeviceMeter, meter.MeasurementDeviceId);
        Assert.Equal("Fixture OwnerB Meter", meter.EquipmentName);
        Assert.Equal(0m, meter.RawOffset);
        Assert.Null(meter.OffsetUnit);
        Assert.True(recorder.SelectCount <= 2);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());

        recorder.Reset();
        var beyondEnd = await queries.ListDevicesAsync(
            new MeasurementDeviceListQuery(Offset: 50, Limit: 10)
        );
        Assert.True(beyondEnd.IsSuccess);
        Assert.Equal(1, beyondEnd.Value!.TotalRows);
        Assert.Empty(beyondEnd.Value.Items);
        Assert.False(beyondEnd.Value.HasMore);
        Assert.Equal(1, recorder.SelectCount);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    [Trait("GetScenario", "measurement_device.detail")]
    public async Task Owner_detail_enforces_ownership_archive_visibility_and_single_select_budget()
    {
        var ownerAQueries = this.fixture.MeasurementDeviceQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorderA,
            out var contextA
        );

        var active = await ownerAQueries.GetDeviceDetailsAsync(
            new MeasurementDeviceDetailsQuery(ReadFixtureIds.OwnerAEquipmentDeviceRefractometer)
        );
        Assert.True(active.IsSuccess, $"Unexpected error: {active.Error}");
        Assert.Equal("Fixture Refractometer", active.Value!.EquipmentName);
        Assert.Equal("Refractometer", active.Value.Kind);
        Assert.Equal(-0.125m, active.Value.RawOffset);
        Assert.Equal("Brix", active.Value.OffsetUnit);
        Assert.Equal(1, recorderA.SelectCount);
        recorderA.AssertZeroMutations();
        Assert.Empty(contextA.ChangeTracker.Entries());

        recorderA.Reset();
        var archivedHidden = await ownerAQueries.GetDeviceDetailsAsync(
            new MeasurementDeviceDetailsQuery(ReadFixtureIds.OwnerAEquipmentDeviceArchived)
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.NotFound, "MeasurementDevice"),
            archivedHidden.Error
        );
        Assert.Equal(1, recorderA.SelectCount);

        recorderA.Reset();
        var archivedVisible = await ownerAQueries.GetDeviceDetailsAsync(
            new MeasurementDeviceDetailsQuery(
                ReadFixtureIds.OwnerAEquipmentDeviceArchived,
                IncludeArchived: true
            )
        );
        Assert.True(archivedVisible.IsSuccess);
        Assert.NotNull(archivedVisible.Value!.ArchivedAt);
        Assert.Null(archivedVisible.Value.EquipmentArchivedAt);
        Assert.Equal("Hydrometer", archivedVisible.Value.Kind);
        Assert.Equal(1, recorderA.SelectCount);

        recorderA.Reset();
        var foreignDenied = await ownerAQueries.GetDeviceDetailsAsync(
            new MeasurementDeviceDetailsQuery(
                ReadFixtureIds.OwnerBEquipmentDeviceMeter,
                IncludeArchived: true
            )
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.NotFound, "MeasurementDevice"),
            foreignDenied.Error
        );
        Assert.Equal(1, recorderA.SelectCount);
        recorderA.AssertZeroMutations();
        Assert.Empty(contextA.ChangeTracker.Entries());
    }
}
