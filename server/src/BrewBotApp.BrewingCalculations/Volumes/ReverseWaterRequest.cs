using System;

namespace BrewBotApp.BrewingCalculations.Volumes;

public sealed record ReverseWaterRequest(
    VolumeCheckpoint TargetCheckpoint,
    decimal TargetVolumeMl,
    decimal GrainMassG,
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
    EquipmentProfile? EquipmentProfile = null,
    decimal? HeatingPowerWatts = null,
    decimal? HeatingStartTempC = null,
    decimal? HeatingTargetTempC = null,
    decimal? ThermalEfficiencyPercent = null
);
