using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;

namespace BrewBotApp.TestSupport.Fixtures;

public sealed class EquipmentWaterGraph
{
    private EquipmentWaterGraph(
        AppUserRow user,
        EquipmentRow equipment,
        EquipmentPowerRow power,
        EquipmentPerformanceRow performance,
        MeasurementDeviceRow device,
        WaterProfileRow water
    )
    {
        User = user;
        Equipment = equipment;
        Power = power;
        Performance = performance;
        Device = device;
        Water = water;
    }

    public AppUserRow User { get; }
    public EquipmentRow Equipment { get; }
    public EquipmentPowerRow Power { get; }
    public EquipmentPerformanceRow Performance { get; }
    public MeasurementDeviceRow Device { get; }
    public WaterProfileRow Water { get; }

    public static EquipmentWaterGraph Create()
    {
        var userId = Guid.NewGuid();
        var equipmentId = Guid.NewGuid();
        var powerId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);
        var user = new AppUserRow
        {
            Id = userId,
            DisplayName = "Equipment fixture",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var equipment = new EquipmentRow
        {
            Id = equipmentId,
            UserId = userId,
            Kind = "Kettle",
            Name = "Round trip kettle",
            OperationalStatus = "Serviceable",
            CapacityMl = 40_000m,
            WorkingMinMl = 5_000m,
            WorkingRecommendedMl = 25_000m,
            WorkingMaxMl = 35_000m,
            BoilOffMlPerHour = 3_000.125m,
            Metadata = JsonDocument.Parse(
                "{\"controller\":{\"model\":\"RT-40\"},\"calibrated\":true}"
            ),
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var power = new EquipmentPowerRow
        {
            Id = powerId,
            UserId = userId,
            EquipmentId = equipmentId,
            Watts = 2_200,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var performance = new EquipmentPerformanceRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            EquipmentId = equipmentId,
            PowerId = powerId,
            HeatingCPerSecond = 0.03125m,
            BoilOffMlPerHour = 2_999.875m,
            SampleCount = 3,
            SampleFrom = now.AddDays(-2),
            SampleTo = now.AddDays(-1),
            State = "Accepted",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var device = new MeasurementDeviceRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            EquipmentId = equipmentId,
            Kind = "Refractometer",
            RawOffset = 0.125m,
            OffsetUnit = "Brix",
            CalibrationTemperatureC = 20m,
            WortCorrectionFactor = 1.04m,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var water = new WaterProfileRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Name = "Unknown source water profile",
            CaPpm = 37.123456m,
            MgPpm = 8m,
            NaPpm = null,
            ClPpm = 42m,
            So4Ppm = 65m,
            Hco3Ppm = null,
            Ph = 7.2m,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };

        return new EquipmentWaterGraph(user, equipment, power, performance, device, water);
    }
}
