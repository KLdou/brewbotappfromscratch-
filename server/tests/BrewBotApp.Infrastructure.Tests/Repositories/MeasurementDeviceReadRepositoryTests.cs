using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class MeasurementDeviceReadRepositoryTests
{
    private static readonly DateTimeOffset baseTime = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid ownerA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid ownerB = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");

    [Fact]
    public async Task Boundary_guards_reject_cancelled_empty_owner_and_null_query()
    {
        var uow = new RepositoryTestUnitOfWork();
        var repo = new MeasurementDeviceReadRepository(uow);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.ListDevicesAsync(ownerA, new MeasurementDeviceListQuery(), cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetDeviceDetailsAsync(ownerA, Guid.NewGuid(), false, cts.Token)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.ListDevicesAsync(Guid.Empty, new MeasurementDeviceListQuery())
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetDeviceDetailsAsync(Guid.Empty, Guid.NewGuid(), false)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetDeviceDetailsAsync(ownerA, Guid.Empty, false)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() => repo.ListDevicesAsync(ownerA, null!));
    }

    [Fact]
    public async Task ListDevicesAsync_filters_by_owner_archive_kind_status_and_orders_deterministically()
    {
        var eq1 = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");
        var eq2 = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb2");
        var eq3ArchivedParent = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb3");
        var eq4ArchivedDevice = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb4");
        var eqForeign = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb5");

        var dev1 = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc1");
        var dev2 = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc2");
        var dev3ArchivedParent = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc3");
        var dev4ArchivedDevice = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc4");
        var devForeign = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc5");

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            Equipment(eq1, ownerA, "100%_Brix", "Serviceable", null, baseTime.AddMinutes(10)),
            Equipment(eq2, ownerA, "Float Hydro", "Maintenance", null, baseTime.AddMinutes(20)),
            Equipment(
                eq3ArchivedParent,
                ownerA,
                "Old Meter",
                "Serviceable",
                baseTime.AddDays(1),
                baseTime.AddMinutes(30)
            ),
            Equipment(
                eq4ArchivedDevice,
                ownerA,
                "Old Hydro",
                "Unknown",
                null,
                baseTime.AddMinutes(40)
            ),
            Equipment(
                eqForeign,
                ownerB,
                "Foreign Brix",
                "Serviceable",
                null,
                baseTime.AddMinutes(50)
            ),
        ]);
        uow.RegisterTable([
            Device(
                dev1,
                ownerA,
                eq1,
                "Refractometer",
                -0.125m,
                "Brix",
                20m,
                1.04m,
                "Calibrated %_!",
                baseTime.AddMinutes(10),
                null
            ),
            Device(
                dev2,
                ownerA,
                eq2,
                "Hydrometer",
                0.002m,
                "SG",
                20m,
                null,
                null,
                baseTime.AddMinutes(20),
                null
            ),
            Device(
                dev3ArchivedParent,
                ownerA,
                eq3ArchivedParent,
                "PhMeter",
                null,
                null,
                null,
                null,
                null,
                baseTime.AddMinutes(30),
                null
            ),
            Device(
                dev4ArchivedDevice,
                ownerA,
                eq4ArchivedDevice,
                "Hydrometer",
                null,
                null,
                null,
                null,
                null,
                baseTime.AddMinutes(40),
                baseTime.AddDays(1)
            ),
            Device(
                devForeign,
                ownerB,
                eqForeign,
                "Refractometer",
                null,
                null,
                null,
                null,
                null,
                baseTime.AddMinutes(50),
                null
            ),
        ]);

        var repo = new MeasurementDeviceReadRepository(uow);

        var active = await repo.ListDevicesAsync(ownerA, new MeasurementDeviceListQuery());
        Assert.Equal(2, active.TotalRows);
        Assert.False(active.HasMore);
        Assert.Equal(
            new[] { dev2, dev1 },
            active.Items.Select(x => x.MeasurementDeviceId).ToArray()
        );

        var withArchived = await repo.ListDevicesAsync(
            ownerA,
            new MeasurementDeviceListQuery(IncludeArchived: true, Offset: 1, Limit: 2)
        );
        Assert.Equal(4, withArchived.TotalRows);
        Assert.True(withArchived.HasMore);
        Assert.Equal(
            new[] { dev3ArchivedParent, dev2 },
            withArchived.Items.Select(x => x.MeasurementDeviceId).ToArray()
        );

        var filteredKindAndStatus = await repo.ListDevicesAsync(
            ownerA,
            new MeasurementDeviceListQuery(
                Kind: "Hydrometer",
                EquipmentOperationalStatus: "Maintenance"
            )
        );
        Assert.Equal(dev2, Assert.Single(filteredKindAndStatus.Items).MeasurementDeviceId);

        var beyondEnd = await repo.ListDevicesAsync(
            ownerA,
            new MeasurementDeviceListQuery(Offset: 10, Limit: 5)
        );
        Assert.Equal(2, beyondEnd.TotalRows);
        Assert.Empty(beyondEnd.Items);
        Assert.False(beyondEnd.HasMore);

        // Equal UpdatedAt tie-breaker orders by MeasurementDeviceId ASC
        var idLow = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var idHigh = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        var tieUow = new RepositoryTestUnitOfWork();
        tieUow.RegisterTable([
            Equipment(eq1, ownerA, "A", "Serviceable", null, baseTime),
            Equipment(eq2, ownerA, "B", "Serviceable", null, baseTime),
        ]);
        tieUow.RegisterTable([
            Device(idHigh, ownerA, eq2, "Hydrometer", null, null, null, null, null, baseTime, null),
            Device(idLow, ownerA, eq1, "Hydrometer", null, null, null, null, null, baseTime, null),
        ]);
        var tied = await new MeasurementDeviceReadRepository(tieUow).ListDevicesAsync(
            ownerA,
            new MeasurementDeviceListQuery()
        );
        Assert.Equal(
            new[] { idLow, idHigh },
            tied.Items.Select(x => x.MeasurementDeviceId).ToArray()
        );
    }

    [Fact]
    public async Task GetDeviceDetailsAsync_enforces_ownership_and_archive_rules()
    {
        var eqActive = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");
        var eqArchivedParent = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb2");
        var devActive = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc1");
        var devArchivedParent = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc2");

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            Equipment(eqActive, ownerA, "Refracto", "Serviceable", null, baseTime),
            Equipment(
                eqArchivedParent,
                ownerA,
                "Old Meter",
                "Faulty",
                baseTime.AddDays(1),
                baseTime
            ),
        ]);
        uow.RegisterTable([
            Device(
                devActive,
                ownerA,
                eqActive,
                "Refractometer",
                -0.125m,
                "Brix",
                20m,
                1.04m,
                "Primary",
                baseTime,
                null
            ),
            Device(
                devArchivedParent,
                ownerA,
                eqArchivedParent,
                "PhMeter",
                null,
                null,
                null,
                null,
                null,
                baseTime,
                null
            ),
        ]);

        var repo = new MeasurementDeviceReadRepository(uow);

        var active = await repo.GetDeviceDetailsAsync(ownerA, devActive, includeArchived: false);
        Assert.NotNull(active);
        Assert.Equal("Refracto", active.EquipmentName);
        Assert.Equal("Brix", active.OffsetUnit);

        Assert.Null(
            await repo.GetDeviceDetailsAsync(ownerA, devArchivedParent, includeArchived: false)
        );
        var archivedVisible = await repo.GetDeviceDetailsAsync(
            ownerA,
            devArchivedParent,
            includeArchived: true
        );
        Assert.NotNull(archivedVisible);
        Assert.NotNull(archivedVisible.EquipmentArchivedAt);
        Assert.Null(archivedVisible.ArchivedAt);

        Assert.Null(await repo.GetDeviceDetailsAsync(ownerB, devActive, includeArchived: true));
    }

    [Fact]
    public void EfCore_npgsql_translates_measurement_device_list_and_detail_queries()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=synthetic")
            .Options;
        using var dbContext = new BrewBotDbContext(options);

        var listSql = MeasurementDeviceReadRepository
            .BuildListPageQueryable(
                dbContext,
                ownerA,
                new MeasurementDeviceListQuery(
                    Text: "%_!",
                    Kind: "Refractometer",
                    EquipmentOperationalStatus: "Serviceable",
                    IncludeArchived: false,
                    Offset: 0,
                    Limit: 20
                )
            )
            .ToQueryString();

        Assert.Contains("measurement_device", listSql, StringComparison.Ordinal);
        Assert.Contains("equipment", listSql, StringComparison.Ordinal);
        Assert.Contains("ILIKE", listSql, StringComparison.Ordinal);
        Assert.Contains("ESCAPE '!'", listSql, StringComparison.Ordinal);
        Assert.Contains("ORDER BY", listSql, StringComparison.Ordinal);
        Assert.Contains("LIMIT", listSql, StringComparison.Ordinal);
        Assert.Contains("archived_at IS NULL", listSql, StringComparison.Ordinal);
        Assert.DoesNotContain("user_settings", listSql, StringComparison.Ordinal);

        var detailSql = MeasurementDeviceReadRepository
            .BuildDetailQueryable(dbContext, ownerA, Guid.NewGuid(), includeArchived: false)
            .ToQueryString();

        Assert.Contains("measurement_device", detailSql, StringComparison.Ordinal);
        Assert.Contains("equipment", detailSql, StringComparison.Ordinal);
        Assert.DoesNotContain("user_settings", detailSql, StringComparison.Ordinal);
    }

    private static EquipmentRow Equipment(
        Guid id,
        Guid userId,
        string name,
        string status,
        DateTimeOffset? archivedAt,
        DateTimeOffset updatedAt
    ) =>
        new()
        {
            Id = id,
            UserId = userId,
            Kind = "MeasuringDevice",
            Name = name,
            OperationalStatus = status,
            CreatedAt = baseTime,
            UpdatedAt = updatedAt,
            ConcurrencyVersion = 1L,
            ArchivedAt = archivedAt,
        };

    private static MeasurementDeviceRow Device(
        Guid id,
        Guid userId,
        Guid equipmentId,
        string kind,
        decimal? rawOffset,
        string? offsetUnit,
        decimal? calibrationTemperatureC,
        decimal? wortCorrectionFactor,
        string? notes,
        DateTimeOffset updatedAt,
        DateTimeOffset? archivedAt
    ) =>
        new()
        {
            Id = id,
            UserId = userId,
            EquipmentId = equipmentId,
            Kind = kind,
            RawOffset = rawOffset,
            OffsetUnit = offsetUnit,
            CalibrationTemperatureC = calibrationTemperatureC,
            WortCorrectionFactor = wortCorrectionFactor,
            Notes = notes,
            CreatedAt = baseTime,
            UpdatedAt = updatedAt,
            ConcurrencyVersion = 1L,
            ArchivedAt = archivedAt,
        };
}
