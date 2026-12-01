using System;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Volumes;
using Xunit;

namespace BrewBotApp.BrewingCalculations.Tests.Volumes;

public sealed class BrewVolumeAndEquipmentCalculatorTests
{
    private readonly BrewVolumeAndEquipmentCalculator calculator = new();

    [Fact]
    public void NullRequests_ThrowArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => this.calculator.CalculateForwardVolumes(null!));
        Assert.Throws<ArgumentNullException>(() =>
            this.calculator.CalculateReverseWaterRequirements(null!)
        );
        Assert.Throws<ArgumentNullException>(() =>
            this.calculator.CheckEquipmentConstraints(null!)
        );
        Assert.Throws<ArgumentNullException>(() => this.calculator.EstimateHeatingTime(null!));
    }

    // Reference: Standard volumetric brewing mass balance (Palmer / BeerSmith) & Green Bay Rackers 0.67 ml/g displacement
    [Fact]
    public void CalculateForwardVolumes_FullKnownInputs_MatchesReferenceCheckpoints()
    {
        ForwardVolumeRequest request = new(
            MashWaterMl: 15000m,
            SpargeWaterMl: 14000m,
            GrainMassG: 5000m,
            MaltAbsorptionMlPerG: 0.8m,
            BoilDuration: TimeSpan.FromMinutes(60),
            BoilOffMlPerHour: 3000m,
            MashTunDeadspaceMl: 500m,
            HopAbsorptionMl: 200m,
            KettleTrubLossMl: 1000m,
            FermenterTrubLossMl: 1200m,
            ThermalShrinkagePercent: 4.0m
        );

        CalculationResult<BrewVolumeData> result = this.calculator.CalculateForwardVolumes(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.Empty(result.Errors);
        Assert.Empty(result.MissingInputs);
        Assert.NotNull(result.Data);

        Assert.Equal(29000.00m, result.Data.TotalWaterMl.Value);
        Assert.Equal(15000.00m, result.Data.MashWaterMl.Value);
        Assert.Equal(14000.00m, result.Data.SpargeWaterMl.Value);
        Assert.Equal(18350.00m, result.Data.MashTotalVolumeWithGrainMl.Value);
        Assert.Equal(4000.00m, result.Data.GrainAbsorptionMl.Value);
        Assert.Equal(24500.00m, result.Data.PreBoilMl.Value);
        Assert.Equal(3000.00m, result.Data.BoilOffMl.Value);
        Assert.Equal(21500.00m, result.Data.PostBoilHotMl.Value);
        Assert.Equal(20640.00m, result.Data.PostBoilMl.Value);
        Assert.Equal(19440.00m, result.Data.IntoFermenterMl.Value);
        Assert.Equal(18240.00m, result.Data.PackagedMl.Value);

        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "volume_balance_forward" && f.FormulaVersion == "1.0.0"
        );
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "mash_displacement_palmer" && f.FormulaVersion == "1.0.0"
        );
    }

    // Reference: Exact algebraic inverse of the forward reference vector
    [Fact]
    public void CalculateReverseWaterRequirements_RoundTripFromPackaged_RecoversExactForwardVolumes()
    {
        ReverseWaterRequest request = new(
            TargetCheckpoint: VolumeCheckpoint.Packaged,
            TargetVolumeMl: 18240m,
            GrainMassG: 5000m,
            WaterToGrainRatioMlPerG: 3.0m,
            MaltAbsorptionMlPerG: 0.8m,
            BoilDuration: TimeSpan.FromMinutes(60),
            BoilOffMlPerHour: 3000m,
            MashTunDeadspaceMl: 500m,
            HopAbsorptionMl: 200m,
            KettleTrubLossMl: 1000m,
            FermenterTrubLossMl: 1200m,
            ThermalShrinkagePercent: 4.0m
        );

        CalculationResult<BrewVolumeData> result =
            this.calculator.CalculateReverseWaterRequirements(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.Empty(result.Errors);
        Assert.Empty(result.MissingInputs);
        Assert.NotNull(result.Data);

        Assert.Equal(29000.00m, result.Data.TotalWaterMl.Value);
        Assert.Equal(15000.00m, result.Data.MashWaterMl.Value);
        Assert.Equal(14000.00m, result.Data.SpargeWaterMl.Value);
        Assert.Equal(18350.00m, result.Data.MashTotalVolumeWithGrainMl.Value);
        Assert.Equal(24500.00m, result.Data.PreBoilMl.Value);
        Assert.Equal(21500.00m, result.Data.PostBoilHotMl.Value);
        Assert.Equal(20640.00m, result.Data.PostBoilMl.Value);
        Assert.Equal(19440.00m, result.Data.IntoFermenterMl.Value);
        Assert.Equal(18240.00m, result.Data.PackagedMl.Value);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "volume_balance_reverse" && f.FormulaVersion == "1.0.0"
        );
    }

    [Fact]
    public void CalculateReverseWaterRequirements_TargetIntoFermenterWithoutFermenterTrub_SucceedsAndMarksPackagedUnavailable()
    {
        ReverseWaterRequest request = new(
            TargetCheckpoint: VolumeCheckpoint.IntoFermenter,
            TargetVolumeMl: 19440m,
            GrainMassG: 5000m,
            WaterToGrainRatioMlPerG: 3.0m,
            MaltAbsorptionMlPerG: 0.8m,
            BoilDuration: TimeSpan.FromMinutes(60),
            BoilOffMlPerHour: 3000m,
            MashTunDeadspaceMl: 500m,
            HopAbsorptionMl: 200m,
            KettleTrubLossMl: 1000m,
            FermenterTrubLossMl: null,
            ThermalShrinkagePercent: 4.0m
        );

        CalculationResult<BrewVolumeData> result =
            this.calculator.CalculateReverseWaterRequirements(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.Empty(result.MissingInputs);
        Assert.NotNull(result.Data);
        Assert.Equal(29000.00m, result.Data.TotalWaterMl.Value);
        Assert.Equal(15000.00m, result.Data.MashWaterMl.Value);
        Assert.Equal(14000.00m, result.Data.SpargeWaterMl.Value);
        Assert.Equal(MetricStatus.Unavailable, result.Data.PackagedMl.Status);
        Assert.Null(result.Data.PackagedMl.Value);
    }

    [Fact]
    public void CalculateForwardVolumes_MissingBoilOffAndShrinkage_ReturnsPartialWithUpstreamCalculatedAndMissingInputs()
    {
        ForwardVolumeRequest request = new(
            MashWaterMl: 15000m,
            SpargeWaterMl: 14000m,
            GrainMassG: 5000m,
            MaltAbsorptionMlPerG: 0.8m,
            BoilDuration: TimeSpan.FromMinutes(60),
            BoilOffMlPerHour: null,
            MashTunDeadspaceMl: 500m,
            HopAbsorptionMl: 0m,
            KettleTrubLossMl: 1000m,
            FermenterTrubLossMl: 1000m,
            ThermalShrinkagePercent: null
        );

        CalculationResult<BrewVolumeData> result = this.calculator.CalculateForwardVolumes(request);

        Assert.Equal(CalculationStatus.Partial, result.Status);
        Assert.Empty(result.Errors);
        Assert.NotNull(result.Data);

        // Upstream metrics remain Calculated
        Assert.Equal(MetricStatus.Calculated, result.Data.PreBoilMl.Status);
        Assert.Equal(24500.00m, result.Data.PreBoilMl.Value);
        Assert.Equal(MetricStatus.Calculated, result.Data.MashTotalVolumeWithGrainMl.Status);
        Assert.Equal(18350.00m, result.Data.MashTotalVolumeWithGrainMl.Value);

        // Downstream metrics dependent on unknown boil-off/shrinkage are Unavailable (never silently 0)
        Assert.Equal(MetricStatus.Unavailable, result.Data.PostBoilHotMl.Status);
        Assert.Null(result.Data.PostBoilHotMl.Value);
        Assert.Equal(MetricStatus.Unavailable, result.Data.PostBoilMl.Status);
        Assert.Null(result.Data.PostBoilMl.Value);
        Assert.Equal(MetricStatus.Unavailable, result.Data.IntoFermenterMl.Status);
        Assert.Null(result.Data.IntoFermenterMl.Value);

        CalculationDiagnostic missingBoilOff = Assert.Single(
            result.MissingInputs,
            d => d.Code == DiagnosticCodes.MissingBoilOffRate
        );
        Assert.Equal(nameof(ForwardVolumeRequest.BoilOffMlPerHour), missingBoilOff.Field);
        Assert.False(string.IsNullOrWhiteSpace(missingBoilOff.RecommendedQuestion));
        Assert.Contains(
            result.MissingInputs,
            d => d.Code == DiagnosticCodes.MissingThermalShrinkage
        );
    }

    [Fact]
    public void CalculateForwardVolumes_ZeroGrainAndNoBoil_DoesNotRequireAbsorptionOrBoilOffRate()
    {
        ForwardVolumeRequest request = new(
            MashWaterMl: 0m,
            SpargeWaterMl: 20000m,
            GrainMassG: 0m,
            MaltAbsorptionMlPerG: null,
            BoilDuration: TimeSpan.Zero,
            BoilOffMlPerHour: null,
            MashTunDeadspaceMl: 0m,
            HopAbsorptionMl: 0m,
            KettleTrubLossMl: 500m,
            FermenterTrubLossMl: 500m,
            ThermalShrinkagePercent: 0m
        );

        CalculationResult<BrewVolumeData> result = this.calculator.CalculateForwardVolumes(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(0.00m, result.Data.GrainAbsorptionMl.Value);
        Assert.Equal(0.00m, result.Data.BoilOffMl.Value);
        Assert.Equal(20000.00m, result.Data.PreBoilMl.Value);
        Assert.Equal(19500.00m, result.Data.IntoFermenterMl.Value);
        Assert.Equal(19000.00m, result.Data.PackagedMl.Value);
        Assert.DoesNotContain(result.FormulasUsed, f => f.FormulaKey == "mash_displacement_palmer");
        Assert.DoesNotContain(
            result.Assumptions,
            a => a.ParameterName == "GrainDisplacementFactor"
        );
    }

    [Fact]
    public void CheckEquipmentConstraints_OnlyPostBoilProvided_ChecksMaximumAndRecommendedKettleLimits()
    {
        EquipmentProfile profile = new(
            MinimumWorkingMl: 10000m,
            RecommendedWorkingMl: 24000m,
            MaximumWorkingMl: 27000m
        );

        CalculationResult<EquipmentCheckData> maxExceeded =
            this.calculator.CheckEquipmentConstraints(
                new EquipmentCheckRequest(profile, PostBoilHotMl: 28000m)
            );

        Assert.Equal(CalculationStatus.Success, maxExceeded.Status);
        Assert.NotNull(maxExceeded.Data);
        Assert.False(maxExceeded.Data.IsWithinLimits);
        Assert.Contains(
            maxExceeded.Data.Violations,
            v =>
                v.Code == DiagnosticCodes.KettleCapacityExceeded
                && v.Checkpoint == nameof(BrewVolumeData.PostBoilHotMl)
                && v.DeltaMl == 1000m
        );

        CalculationResult<EquipmentCheckData> recExceeded =
            this.calculator.CheckEquipmentConstraints(
                new EquipmentCheckRequest(profile, PostBoilMl: 25500m)
            );

        Assert.Equal(CalculationStatus.Success, recExceeded.Status);
        Assert.NotNull(recExceeded.Data);
        Assert.False(recExceeded.Data.IsWithinLimits);
        Assert.Contains(
            recExceeded.Data.Violations,
            v =>
                v.Code == DiagnosticCodes.KettleRecommendedVolumeExceeded
                && v.Checkpoint == nameof(BrewVolumeData.PostBoilMl)
                && v.DeltaMl == 1500m
        );
    }

    [Fact]
    public void CalculateForwardVolumes_NegativeResultingPreBoil_ReturnsInvalidInputWithoutException()
    {
        ForwardVolumeRequest request = new(
            MashWaterMl: 3000m,
            SpargeWaterMl: 0m,
            GrainMassG: 5000m,
            MaltAbsorptionMlPerG: 0.8m,
            BoilDuration: TimeSpan.FromMinutes(60),
            BoilOffMlPerHour: 3000m,
            MashTunDeadspaceMl: 500m,
            HopAbsorptionMl: 0m,
            KettleTrubLossMl: 0m,
            FermenterTrubLossMl: 0m,
            ThermalShrinkagePercent: 4m
        );

        CalculationResult<BrewVolumeData> result = this.calculator.CalculateForwardVolumes(request);

        Assert.Equal(CalculationStatus.InvalidInput, result.Status);
        Assert.Null(result.Data);
        CalculationDiagnostic error = Assert.Single(result.Errors);
        Assert.Equal(DiagnosticCodes.NegativeCalculatedVolume, error.Code);
        Assert.Equal(nameof(BrewVolumeData.PreBoilMl), error.Field);
    }

    [Fact]
    public void CalculateReverseWaterRequirements_MissingWaterToGrainRatio_StillCalculatesTotalWaterAndReturnsPartial()
    {
        ReverseWaterRequest request = new(
            TargetCheckpoint: VolumeCheckpoint.PreBoil,
            TargetVolumeMl: 24500m,
            GrainMassG: 5000m,
            WaterToGrainRatioMlPerG: null,
            ExplicitMashWaterMl: null,
            MaltAbsorptionMlPerG: 0.8m,
            MashTunDeadspaceMl: 500m
        );

        CalculationResult<BrewVolumeData> result =
            this.calculator.CalculateReverseWaterRequirements(request);

        Assert.Equal(CalculationStatus.Partial, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(MetricStatus.Calculated, result.Data.TotalWaterMl.Status);
        Assert.Equal(29000.00m, result.Data.TotalWaterMl.Value);
        Assert.Equal(MetricStatus.Unavailable, result.Data.MashWaterMl.Status);
        Assert.Equal(MetricStatus.Unavailable, result.Data.SpargeWaterMl.Status);
        Assert.Contains(
            result.MissingInputs,
            m => m.Code == DiagnosticCodes.MissingWaterToGrainRatio
        );
    }

    [Fact]
    public void CalculateReverseWaterRequirements_MashWaterExceedsTotalWater_ReturnsInvalidInput()
    {
        ReverseWaterRequest request = new(
            TargetCheckpoint: VolumeCheckpoint.PreBoil,
            TargetVolumeMl: 12000m,
            GrainMassG: 5000m,
            WaterToGrainRatioMlPerG: 4.0m,
            MaltAbsorptionMlPerG: 0.8m,
            MashTunDeadspaceMl: 500m
        );

        CalculationResult<BrewVolumeData> result =
            this.calculator.CalculateReverseWaterRequirements(request);

        Assert.Equal(CalculationStatus.InvalidInput, result.Status);
        Assert.Contains(
            result.Errors,
            e =>
                e.Code == DiagnosticCodes.NegativeCalculatedVolume
                && e.Field == nameof(BrewVolumeData.SpargeWaterMl)
        );
    }

    [Fact]
    public void CheckEquipmentConstraints_OverflowAndUnderflow_ReturnsStructuredViolationsAndWarnings()
    {
        EquipmentProfile profile = new(
            MinimumWorkingMl: 10000m,
            RecommendedWorkingMl: 25000m,
            MaximumWorkingMl: 28000m,
            MaximumMashTunMl: 18000m,
            MaximumFermentationMl: 22000m
        );

        EquipmentCheckRequest overflowRequest = new(
            Equipment: profile,
            MashTotalVolumeWithGrainMl: 19500m,
            PreBoilMl: 30000m,
            PostBoilHotMl: 26000m,
            IntoFermenterMl: 23500m
        );

        CalculationResult<EquipmentCheckData> overflowResult =
            this.calculator.CheckEquipmentConstraints(overflowRequest);

        Assert.Equal(CalculationStatus.Success, overflowResult.Status);
        Assert.NotNull(overflowResult.Data);
        Assert.False(overflowResult.Data.IsWithinLimits);
        Assert.Equal(3, overflowResult.Data.Violations.Count);
        Assert.Contains(
            overflowResult.Data.Violations,
            v => v.Code == DiagnosticCodes.MashTunCapacityExceeded && v.DeltaMl == 1500m
        );
        Assert.Contains(
            overflowResult.Data.Violations,
            v => v.Code == DiagnosticCodes.KettleCapacityExceeded && v.DeltaMl == 2000m
        );
        Assert.Contains(
            overflowResult.Data.Violations,
            v => v.Code == DiagnosticCodes.FermenterCapacityExceeded && v.DeltaMl == 1500m
        );
        Assert.Contains(
            overflowResult.Warnings,
            w => w.Code == DiagnosticCodes.KettleCapacityExceeded
        );

        EquipmentCheckRequest underflowAndRecommendedRequest = new(
            Equipment: profile,
            PreBoilMl: 26500m,
            PostBoilHotMl: 9000m
        );

        CalculationResult<EquipmentCheckData> underflowResult =
            this.calculator.CheckEquipmentConstraints(underflowAndRecommendedRequest);

        Assert.Equal(CalculationStatus.Success, underflowResult.Status);
        Assert.NotNull(underflowResult.Data);
        Assert.Contains(
            underflowResult.Data.Violations,
            v => v.Code == DiagnosticCodes.KettleRecommendedVolumeExceeded && v.DeltaMl == 1500m
        );
        Assert.Contains(
            underflowResult.Data.Violations,
            v => v.Code == DiagnosticCodes.KettleBelowMinimumWorkingVolume && v.DeltaMl == -1000m
        );
    }

    [Fact]
    public void CheckEquipmentConstraints_ConflictingProfileLimits_ReturnsInvalidInput()
    {
        EquipmentProfile invalidProfile = new(
            MinimumWorkingMl: 25000m,
            RecommendedWorkingMl: 20000m,
            MaximumWorkingMl: 18000m
        );

        CalculationResult<EquipmentCheckData> result = this.calculator.CheckEquipmentConstraints(
            new EquipmentCheckRequest(invalidProfile, PreBoilMl: 15000m)
        );

        Assert.Equal(CalculationStatus.InvalidInput, result.Status);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.ConflictingInputs);
    }

    // Reference: Q = m * c_p * deltaT (c_p = 4.184 J/(g*C)), 20 L from 20C to 100C @ 2000W, 85% efficiency
    [Fact]
    public void EstimateHeatingTime_WithPowerAndEfficiency_MatchesThermodynamicReference()
    {
        HeatingTimeRequest request = new(
            VolumeMl: 20000m,
            StartTempC: 20.0m,
            TargetTempC: 100.0m,
            HeatingPowerWatts: 2000m,
            ThermalEfficiencyPercent: 85.0m
        );

        CalculationResult<HeatingTimeData> result = this.calculator.EstimateHeatingTime(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.Empty(result.Errors);
        Assert.Empty(result.MissingInputs);
        Assert.NotNull(result.Data);

        Assert.Equal(6694.40m, result.Data.RequiredEnergyKilojoules.Value);
        Assert.Equal(3347.20m, result.Data.TheoreticalMinimumSeconds.Value);
        Assert.Equal(TimeSpan.FromTicks(33_472_000_000L), result.Data.TheoreticalMinimumDuration);
        Assert.Equal(3937.88m, result.Data.EstimatedHeatingSeconds.Value);
        Assert.Equal(TimeSpan.FromTicks(39_378_800_000L), result.Data.EstimatedHeatingDuration);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "heating_time_thermodynamic" && f.FormulaVersion == "1.0.0"
        );
    }

    [Fact]
    public void EstimateHeatingTime_UnknownThermalEfficiency_ReturnsPartialWithNullEstimatedAndTheoreticalLowerBound()
    {
        HeatingTimeRequest request = new(
            VolumeMl: 20000m,
            StartTempC: 20.0m,
            TargetTempC: 100.0m,
            HeatingPowerWatts: 2000m,
            ThermalEfficiencyPercent: null
        );

        CalculationResult<HeatingTimeData> result = this.calculator.EstimateHeatingTime(request);

        Assert.Equal(CalculationStatus.Partial, result.Status);
        Assert.Empty(result.Errors);
        Assert.NotNull(result.Data);

        Assert.Equal(MetricStatus.Calculated, result.Data.RequiredEnergyKilojoules.Status);
        Assert.Equal(6694.40m, result.Data.RequiredEnergyKilojoules.Value);
        Assert.Equal(MetricStatus.Calculated, result.Data.TheoreticalMinimumSeconds.Status);
        Assert.Equal(3347.20m, result.Data.TheoreticalMinimumSeconds.Value);
        Assert.NotNull(result.Data.TheoreticalMinimumDuration);

        // Real predicted duration MUST remain null when efficiency is unknown
        Assert.Equal(MetricStatus.Unavailable, result.Data.EstimatedHeatingSeconds.Status);
        Assert.Null(result.Data.EstimatedHeatingSeconds.Value);
        Assert.Null(result.Data.EstimatedHeatingDuration);

        Assert.Contains(
            result.MissingInputs,
            m => m.Code == DiagnosticCodes.MissingThermalEfficiency
        );
        Assert.Contains(result.Warnings, w => w.Code == DiagnosticCodes.HeatingTimeLowerBoundOnly);
    }

    [Fact]
    public void EstimateHeatingTime_UnknownPower_ReturnsPartialWithEnergyOnlyAndMissingPower()
    {
        HeatingTimeRequest request = new(
            VolumeMl: 20000m,
            StartTempC: 20.0m,
            TargetTempC: 100.0m,
            HeatingPowerWatts: null,
            ThermalEfficiencyPercent: 85m
        );

        CalculationResult<HeatingTimeData> result = this.calculator.EstimateHeatingTime(request);

        Assert.Equal(CalculationStatus.Partial, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(6694.40m, result.Data.RequiredEnergyKilojoules.Value);
        Assert.Null(result.Data.TheoreticalMinimumSeconds.Value);
        Assert.Null(result.Data.EstimatedHeatingSeconds.Value);
        Assert.Contains(result.MissingInputs, m => m.Code == DiagnosticCodes.MissingHeatingPower);
    }

    [Fact]
    public void EstimateHeatingTime_TargetLowerThanStart_ReturnsInvalidInput()
    {
        HeatingTimeRequest request = new(
            VolumeMl: 20000m,
            StartTempC: 80m,
            TargetTempC: 20m,
            HeatingPowerWatts: 2000m,
            ThermalEfficiencyPercent: 85m
        );

        CalculationResult<HeatingTimeData> result = this.calculator.EstimateHeatingTime(request);

        Assert.Equal(CalculationStatus.InvalidInput, result.Status);
        Assert.Null(result.Data);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.ConflictingInputs);
    }

    [Fact]
    public void CalculateForwardVolumes_WithEquipmentAndHeatingInputs_IntegratesViolationsAndHeatingEstimate()
    {
        EquipmentProfile tightKettle = new(
            MinimumWorkingMl: 10000m,
            RecommendedWorkingMl: 22000m,
            MaximumWorkingMl: 24000m,
            MaximumFermentationMl: 20000m
        );

        ForwardVolumeRequest request = new(
            MashWaterMl: 15000m,
            SpargeWaterMl: 14000m,
            GrainMassG: 5000m,
            MaltAbsorptionMlPerG: 0.8m,
            BoilDuration: TimeSpan.FromMinutes(60),
            BoilOffMlPerHour: 3000m,
            MashTunDeadspaceMl: 500m,
            HopAbsorptionMl: 200m,
            KettleTrubLossMl: 1000m,
            FermenterTrubLossMl: 1200m,
            ThermalShrinkagePercent: 4.0m,
            EquipmentProfile: tightKettle,
            HeatingPowerWatts: 2500m,
            HeatingStartTempC: 65m,
            HeatingTargetTempC: 100m,
            ThermalEfficiencyPercent: 85m
        );

        CalculationResult<BrewVolumeData> result = this.calculator.CalculateForwardVolumes(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Contains(
            result.Data.EquipmentViolations,
            v => v.Code == DiagnosticCodes.KettleCapacityExceeded
        );
        Assert.Contains(result.Warnings, w => w.Code == DiagnosticCodes.KettleCapacityExceeded);
        Assert.NotNull(result.Data.HeatingEstimate);
        Assert.Equal(
            MetricStatus.Calculated,
            result.Data.HeatingEstimate.EstimatedHeatingSeconds.Status
        );
        Assert.NotNull(result.Data.HeatingEstimate.EstimatedHeatingDuration);
    }

    // Reference: Wort specific heat c_p = 4.184 * (1 - 0.006 * P); at SG=1.050 (12.388 P), c_p = 3.8730 J/(g*C)
    [Fact]
    public void EstimateHeatingTime_WithWortSpecificGravity_AdjustsSpecificHeatCapacity()
    {
        HeatingTimeRequest request = new(
            VolumeMl: 20000m,
            StartTempC: 20.0m,
            TargetTempC: 100.0m,
            HeatingPowerWatts: 2000m,
            ThermalEfficiencyPercent: 85.0m,
            SpecificGravity: 1.050m
        );

        CalculationResult<HeatingTimeData> result = this.calculator.EstimateHeatingTime(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(6506.67m, result.Data.RequiredEnergyKilojoules.Value);
        Assert.Equal(3253.34m, result.Data.TheoreticalMinimumSeconds.Value);
        Assert.Equal(3827.46m, result.Data.EstimatedHeatingSeconds.Value);
        Assert.Contains(
            result.Assumptions,
            a => a.ParameterName == "SpecificHeatCapacity" && a.Source == AssumptionSource.Derived
        );
    }

    [Fact]
    public void EstimateHeatingTime_WithHistoricalHeatingRate_ComputesDurationAndMarksPowerLowerBoundUnavailable()
    {
        HeatingTimeRequest request = new(
            VolumeMl: 20000m,
            StartTempC: 20.0m,
            TargetTempC: 100.0m,
            HeatingPowerWatts: null,
            ThermalEfficiencyPercent: null,
            HistoricalHeatingRateCPerSecond: 0.025m
        );

        CalculationResult<HeatingTimeData> result = this.calculator.EstimateHeatingTime(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.Empty(result.MissingInputs);
        Assert.NotNull(result.Data);
        Assert.Equal(3200.00m, result.Data.EstimatedHeatingSeconds.Value);
        Assert.Equal(TimeSpan.FromSeconds(3200), result.Data.EstimatedHeatingDuration);
        Assert.Equal(MetricStatus.Unavailable, result.Data.TheoreticalMinimumSeconds.Status);
        Assert.Null(result.Data.TheoreticalMinimumDuration);
        Assert.Equal(MetricStatus.Calculated, result.Data.RequiredEnergyKilojoules.Status);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "heating_time_historical_rate" && f.FormulaVersion == "1.0.0"
        );
    }

    [Fact]
    public void EstimateHeatingTime_BothPowerAndHistoricalRate_ReturnsConflictingInputs()
    {
        HeatingTimeRequest request = new(
            VolumeMl: 20000m,
            StartTempC: 20.0m,
            TargetTempC: 100.0m,
            HeatingPowerWatts: 2000m,
            ThermalEfficiencyPercent: 85m,
            HistoricalHeatingRateCPerSecond: 0.025m
        );

        CalculationResult<HeatingTimeData> result = this.calculator.EstimateHeatingTime(request);

        Assert.Equal(CalculationStatus.InvalidInput, result.Status);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.ConflictingInputs);
    }

    [Fact]
    public void EstimateEquipmentPerformance_AveragesLastNValidObservationsAndIgnoresInvalid()
    {
        EquipmentPerformanceEstimateRequest request = new(
            HeatingObservations:
            [
                new HeatingRateObservation("h1", HeatingRateCPerSecond: 0.020m),
                new HeatingRateObservation(
                    "h2-invalid",
                    HeatingRateCPerSecond: 0.099m,
                    IsValid: false
                ),
                new HeatingRateObservation("h3", HeatingRateCPerSecond: 0.022m),
                new HeatingRateObservation("h4", HeatingRateCPerSecond: 0.024m),
                new HeatingRateObservation(
                    "h5-raw",
                    StartTempC: 20m,
                    TargetTempC: 100m,
                    Duration: TimeSpan.FromSeconds(3200)
                ),
            ],
            BoilOffObservations:
            [
                new BoilOffObservation("b1", BoilOffMlPerHour: 2800m),
                new BoilOffObservation("b2-neg", BoilOffMlPerHour: -100m),
                new BoilOffObservation(
                    "b3-raw",
                    PreBoilMl: 25000m,
                    PostBoilHotMl: 22000m,
                    BoilDuration: TimeSpan.FromMinutes(60)
                ),
            ],
            SampleWindowSize: 3
        );

        CalculationResult<EquipmentPerformanceEstimateData> result =
            this.calculator.EstimateEquipmentPerformance(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(0.02367m, result.Data.SuggestedHeatingRateCPerSecond.Value);
        Assert.Equal(3, result.Data.UsedHeatingObservationCount);
        Assert.Equal(1, result.Data.IgnoredHeatingObservationCount);
        Assert.Equal(2900.00m, result.Data.SuggestedBoilOffMlPerHour.Value);
        Assert.Equal(2, result.Data.UsedBoilOffObservationCount);
        Assert.Equal(1, result.Data.IgnoredBoilOffObservationCount);
        Assert.Contains("h2-invalid", result.Data.IgnoredObservationIds);
        Assert.Contains("b2-neg", result.Data.IgnoredObservationIds);
        Assert.Contains(
            result.FormulasUsed,
            f =>
                f.FormulaKey == "equipment_performance_moving_average"
                && f.FormulaVersion == "1.0.0"
        );
    }
}
