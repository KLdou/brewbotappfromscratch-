using BrewBotApp.BrewingCalculations.Volumes;

namespace BrewBotApp.Application.WaterChemistry.Models.Queries;

public sealed record WaterVolumeCalculationQuery(
    Guid? BrewPlanId = null,
    Guid? EquipmentId = null,
    VolumeCheckpoint? TargetCheckpoint = null,
    decimal? TargetVolumeMl = null,
    decimal? GrainMassG = null,
    decimal? WaterToGrainRatioMlPerG = null,
    decimal? ExplicitMashWaterMl = null,
    decimal? MaltAbsorptionMlPerG = null,
    TimeSpan? BoilDuration = null,
    decimal? BoilOffMlPerHour = null,
    decimal? MashTunDeadspaceMl = null,
    decimal? HopAbsorptionMl = null,
    decimal? KettleTrubLossMl = null,
    decimal? FermenterTrubLossMl = null,
    decimal? ThermalShrinkagePercent = null,
    decimal? HeatingPowerWatts = null,
    decimal? HeatingStartTempC = null,
    decimal? HeatingTargetTempC = null,
    decimal? ThermalEfficiencyPercent = null
);
