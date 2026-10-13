namespace BrewBotApp.Application.Equipment.Models.Results;

public sealed record EquipmentDetails(
    EquipmentSummary Equipment,
    decimal? BoilOffMlPerHour,
    string? Notes,
    long ConcurrencyVersion,
    IReadOnlyList<EquipmentPower> Powers,
    EquipmentMeasurementDevice? MeasurementDevice
);
