using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.RoundTrip.IntegrationTests.Postgres;
using BrewBotApp.TestSupport.Fixtures;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BrewBotApp.RoundTrip.IntegrationTests.Modules;

public sealed class EquipmentWaterRoundTripTests
{
    [Fact]
    public async Task Equipment_and_water_graph_round_trips()
    {
        await using var database = await OwnedRoundTripDatabase.CreateAsync();
        var graph = EquipmentWaterGraph.Create();
        await using (var write = database.CreateContext())
        {
            await database.AssertRuntimeIdentityAsync(write);
            await new EfUnitOfWork(write, TimeProvider.System).ExecuteAsync<object?>(
                (_, _) =>
                {
                    write.AppUsers.Add(graph.User);
                    write.Set<EquipmentRow>().Add(graph.Equipment);
                    write.Set<EquipmentPowerRow>().Add(graph.Power);
                    write.Set<EquipmentPerformanceRow>().Add(graph.Performance);
                    write.Set<MeasurementDeviceRow>().Add(graph.Device);
                    write.Set<WaterProfileRow>().Add(graph.Water);
                    return Task.FromResult<object?>(null);
                }
            );
        }

        await using var read = database.CreateContext();
        await database.AssertRuntimeIdentityAsync(read);
        var equipment = await read.Set<EquipmentRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.EquipmentPowerItems)
            .Include(row => row.EquipmentPerformanceItems)
            .Include(row => row.MeasurementDeviceItem)
            .SingleAsync(row => row.Id == graph.Equipment.Id);
        Assert.Equal(40_000m, equipment.CapacityMl);
        Assert.Equal(
            "RT-40",
            equipment
                .Metadata!.RootElement.GetProperty("controller")
                .GetProperty("model")
                .GetString()
        );
        Assert.Equal(graph.Power.Id, equipment.EquipmentPowerItems.Single().Id);
        Assert.Equal(2_200, equipment.EquipmentPowerItems.Single().Watts);
        Assert.Equal(0.03125m, equipment.EquipmentPerformanceItems.Single().HeatingCPerSecond);
        Assert.Equal("Refractometer", equipment.MeasurementDeviceItem!.Kind);
        var water = await read.Set<WaterProfileRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.Water.Id);
        Assert.Equal(37.123456m, water.CaPpm);
        Assert.Null(water.NaPpm);
        Assert.Null(water.Hco3Ppm);
        Assert.Equal(7.2m, water.Ph);
        Assert.Equal(
            graph.User.Id,
            (
                await read.Set<AppUserRow>()
                    .AsNoTracking()
                    .SingleAsync(row => row.Id == graph.User.Id)
            ).Id
        );
    }
}
