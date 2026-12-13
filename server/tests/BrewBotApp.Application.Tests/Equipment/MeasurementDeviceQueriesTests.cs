using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;
using BrewBotApp.Application.Equipment.Queries;

namespace BrewBotApp.Application.Tests.Equipment;

public sealed class MeasurementDeviceQueriesTests
{
    private static readonly Guid ownerA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid deviceA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var repo = new ReadRepositoryFake();
        var access = new QueryAccessService(new Actor(ownerA));
        var validator = new QueryRequestValidator();

        Assert.Throws<ArgumentNullException>(() =>
            new MeasurementDeviceQueries(null!, access, validator)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new MeasurementDeviceQueries(repo, null!, validator)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new MeasurementDeviceQueries(repo, access, null!)
        );
    }

    [Fact]
    public async Task Cancellation_precedes_authentication_and_validation()
    {
        var repo = new ReadRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.ListDevicesAsync(null!, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.GetDeviceDetailsAsync(null!, cts.Token)
        );
        Assert.Empty(repo.ListCalls);
        Assert.Empty(repo.DetailCalls);
    }

    [Fact]
    public async Task Unauthenticated_actor_precedes_validation_and_repository()
    {
        var repo = new ReadRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);

        var listResult = await sut.ListDevicesAsync(null!);
        var detailResult = await sut.GetDeviceDetailsAsync(null!);

        Assert.Equal(new QueryError(QueryFailureKind.AuthenticationRequired), listResult.Error);
        Assert.Equal(new QueryError(QueryFailureKind.AuthenticationRequired), detailResult.Error);
        Assert.Empty(repo.ListCalls);
        Assert.Empty(repo.DetailCalls);
    }

    [Fact]
    public async Task ListDevicesAsync_validates_query_pagination_and_filters()
    {
        var repo = new ReadRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "query"),
            (await sut.ListDevicesAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Offset"),
            (await sut.ListDevicesAsync(new MeasurementDeviceListQuery(Offset: -1))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Limit"),
            (await sut.ListDevicesAsync(new MeasurementDeviceListQuery(Limit: 0))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Limit"),
            (await sut.ListDevicesAsync(new MeasurementDeviceListQuery(Limit: 201))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Text"),
            (
                await sut.ListDevicesAsync(
                    new MeasurementDeviceListQuery(Text: new string('a', 201))
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Text"),
            (await sut.ListDevicesAsync(new MeasurementDeviceListQuery(Text: "bad\0text"))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Kind"),
            (await sut.ListDevicesAsync(new MeasurementDeviceListQuery(Kind: "Balance"))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "EquipmentOperationalStatus"),
            (
                await sut.ListDevicesAsync(
                    new MeasurementDeviceListQuery(EquipmentOperationalStatus: "Broken")
                )
            ).Error
        );
        Assert.Empty(repo.ListCalls);
    }

    [Fact]
    public async Task ListDevicesAsync_canonicalizes_filters_and_passes_through_repository_page()
    {
        var repo = new ReadRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        var result = await sut.ListDevicesAsync(
            new MeasurementDeviceListQuery(
                Text: "  refract  ",
                Kind: "  refractometer ",
                EquipmentOperationalStatus: " serviceable ",
                IncludeArchived: true,
                Offset: 5,
                Limit: 25
            )
        );

        Assert.True(result.IsSuccess);
        var call = Assert.Single(repo.ListCalls);
        Assert.Equal(ownerA, call.OwnerId);
        Assert.Equal("refract", call.Query.Text);
        Assert.Equal("Refractometer", call.Query.Kind);
        Assert.Equal("Serviceable", call.Query.EquipmentOperationalStatus);
        Assert.True(call.Query.IncludeArchived);
        Assert.Equal(5, call.Query.Offset);
        Assert.Equal(25, call.Query.Limit);

        repo.ListCalls.Clear();
        var maxText = new string('z', 200);
        var boundary = await sut.ListDevicesAsync(
            new MeasurementDeviceListQuery(
                Text: $"  {maxText}  ",
                Kind: "   ",
                EquipmentOperationalStatus: "  ",
                Limit: 200
            )
        );
        Assert.True(boundary.IsSuccess);
        var boundaryCall = Assert.Single(repo.ListCalls);
        Assert.Equal(maxText, boundaryCall.Query.Text);
        Assert.Null(boundaryCall.Query.Kind);
        Assert.Null(boundaryCall.Query.EquipmentOperationalStatus);
        Assert.Equal(200, boundaryCall.Query.Limit);

        repo.ListCalls.Clear();
        Assert.True(
            (await sut.ListDevicesAsync(new MeasurementDeviceListQuery(Text: "   "))).IsSuccess
        );
        Assert.Null(Assert.Single(repo.ListCalls).Query.Text);
    }

    [Fact]
    public async Task GetDeviceDetailsAsync_validates_id_maps_not_found_and_returns_details()
    {
        var repo = new ReadRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "query"),
            (await sut.GetDeviceDetailsAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "MeasurementDeviceId"),
            (await sut.GetDeviceDetailsAsync(new MeasurementDeviceDetailsQuery(Guid.Empty))).Error
        );
        Assert.Empty(repo.DetailCalls);

        Assert.Equal(
            new QueryError(QueryFailureKind.NotFound, "MeasurementDevice"),
            (await sut.GetDeviceDetailsAsync(new MeasurementDeviceDetailsQuery(deviceA))).Error
        );

        repo.DetailResult = SampleDetails(deviceA);
        var found = await sut.GetDeviceDetailsAsync(
            new MeasurementDeviceDetailsQuery(deviceA, IncludeArchived: true)
        );
        Assert.True(found.IsSuccess);
        Assert.Equal(deviceA, found.Value!.MeasurementDeviceId);
        var call = Assert.Single(repo.DetailCalls, c => c.IncludeArchived);
        Assert.Equal(ownerA, call.OwnerId);
        Assert.Equal(deviceA, call.MeasurementDeviceId);
    }

    private static MeasurementDeviceQueries CreateSut(ReadRepositoryFake repo, Guid actorId) =>
        new(repo, new QueryAccessService(new Actor(actorId)), new QueryRequestValidator());

    private static MeasurementDeviceDetails SampleDetails(Guid id)
    {
        var now = new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);
        return new MeasurementDeviceDetails(
            MeasurementDeviceId: id,
            EquipmentId: Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1"),
            EquipmentName: "Tilt",
            EquipmentKind: "MeasuringDevice",
            EquipmentOperationalStatus: "Serviceable",
            EquipmentStatusNote: null,
            EquipmentNotes: null,
            EquipmentCreatedAt: now,
            EquipmentUpdatedAt: now,
            EquipmentConcurrencyVersion: 1L,
            EquipmentArchivedAt: null,
            Kind: "Hydrometer",
            RawOffset: -0.002m,
            OffsetUnit: "SG",
            CalibrationTemperatureC: 20m,
            WortCorrectionFactor: null,
            Notes: "Calibrated in DI water",
            CreatedAt: now,
            UpdatedAt: now,
            ConcurrencyVersion: 1L,
            ArchivedAt: null
        );
    }

    private sealed class Actor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain => false;
    }

    private sealed class ReadRepositoryFake : IMeasurementDeviceReadRepository
    {
        public List<(Guid OwnerId, MeasurementDeviceListQuery Query)> ListCalls { get; } = [];
        public List<(
            Guid OwnerId,
            Guid MeasurementDeviceId,
            bool IncludeArchived
        )> DetailCalls { get; } = [];
        public MeasurementDeviceDetails? DetailResult { get; set; }

        public Task<MeasurementDevicePage> ListDevicesAsync(
            Guid ownerId,
            MeasurementDeviceListQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.ListCalls.Add((ownerId, query));
            return Task.FromResult(new MeasurementDevicePage(query, [], 0, false));
        }

        public Task<MeasurementDeviceDetails?> GetDeviceDetailsAsync(
            Guid ownerId,
            Guid measurementDeviceId,
            bool includeArchived,
            CancellationToken cancellationToken = default
        )
        {
            this.DetailCalls.Add((ownerId, measurementDeviceId, includeArchived));
            return Task.FromResult(this.DetailResult);
        }
    }
}
