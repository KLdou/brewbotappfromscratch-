namespace BrewBotApp.BrewingCalculations.Common;

public static class DiagnosticCodes
{
    // Общие ошибки входных данных
    public const string NegativeMass = "NegativeMass";
    public const string NonPositiveVolume = "NonPositiveVolume";
    public const string NegativeVolume = "NegativeVolume";
    public const string NegativeTime = "NegativeTime";
    public const string NonPositivePower = "NonPositivePower";
    public const string NonPositiveHeatingRate = "NonPositiveHeatingRate";
    public const string OutOfRangePercentage = "OutOfRangePercentage";
    public const string OutOfRangeGravity = "OutOfRangeGravity";
    public const string OutOfRangeTemperature = "OutOfRangeTemperature";
    public const string OutOfRangeColor = "OutOfRangeColor";
    public const string IncompatibleUnit = "IncompatibleUnit";
    public const string ConflictingInputs = "ConflictingInputs";
    public const string EmptyCollection = "EmptyCollection";
    public const string FormulaRangeExceeded = "FormulaRangeExceeded";
    public const string NumericOverflow = "NumericOverflow";

    // Блок 1: Измерения
    public const string MissingWortCorrectionFactor = "MissingWortCorrectionFactor";
    public const string MissingOriginalExtractForAlcoholRefractometer =
        "MissingOriginalExtractForAlcoholRefractometer";
    public const string MissingCalibrationTemperature = "MissingCalibrationTemperature";
    public const string MissingSampleTemperature = "MissingSampleTemperature";
    public const string MissingOffsetUnit = "MissingOffsetUnit";
    public const string RefractometerEarlyFermentationAccuracyWarning =
        "RefractometerEarlyFermentationAccuracyWarning";
    public const string HighSampleTemperatureWarning = "HighSampleTemperatureWarning";

    // Блок 2: Объёмы и оборудование
    public const string MissingMaltAbsorptionRate = "MissingMaltAbsorptionRate";
    public const string MissingBoilDuration = "MissingBoilDuration";
    public const string MissingBoilOffRate = "MissingBoilOffRate";
    public const string MissingMashTunDeadspace = "MissingMashTunDeadspace";
    public const string MissingKettleTrubLoss = "MissingKettleTrubLoss";
    public const string MissingHopAbsorptionLoss = "MissingHopAbsorptionLoss";
    public const string MissingFermenterTrubLoss = "MissingFermenterTrubLoss";
    public const string MissingThermalShrinkage = "MissingThermalShrinkage";
    public const string MissingWaterToGrainRatio = "MissingWaterToGrainRatio";
    public const string MissingHeatingPower = "MissingHeatingPower";
    public const string MissingHeatingTemperature = "MissingHeatingTemperature";
    public const string MissingThermalEfficiency = "MissingThermalEfficiency";
    public const string HeatingTimeLowerBoundOnly = "HeatingTimeLowerBoundOnly";
    public const string MissingEquipmentLimits = "MissingEquipmentLimits";
    public const string MissingVolumeCheckpoints = "MissingVolumeCheckpoints";
    public const string MissingPerformanceObservations = "MissingPerformanceObservations";
    public const string InvalidSampleWindowSize = "InvalidSampleWindowSize";
    public const string KettleCapacityExceeded = "KettleCapacityExceeded";
    public const string KettleRecommendedVolumeExceeded = "KettleRecommendedVolumeExceeded";
    public const string KettleBelowMinimumWorkingVolume = "KettleBelowMinimumWorkingVolume";
    public const string MashTunCapacityExceeded = "MashTunCapacityExceeded";
    public const string FermenterCapacityExceeded = "FermenterCapacityExceeded";
    public const string NegativeCalculatedVolume = "NegativeCalculatedVolume";

    // Блок 3: Рецепты и варка
    public const string MissingEfficiency = "MissingEfficiency";
    public const string MissingFermentableExtract = "MissingFermentableExtract";
    public const string MissingFermentableExtractBasis = "MissingFermentableExtractBasis";
    public const string MissingFermentableMoisture = "MissingFermentableMoisture";
    public const string MissingFermentableColor = "MissingFermentableColor";
    public const string MissingHopAlphaAcid = "MissingHopAlphaAcid";
    public const string MissingHopForm = "MissingHopForm";
    public const string MissingBoilTime = "MissingBoilTime";
    public const string MissingBoilGravity = "MissingBoilGravity";
    public const string MissingWhirlpoolTemperature = "MissingWhirlpoolTemperature";
    public const string MissingHopStorageIndex = "MissingHopStorageIndex";
    public const string MissingHopAge = "MissingHopAge";
    public const string MissingHopStorageTemperature = "MissingHopStorageTemperature";
    public const string MissingHopPackaging = "MissingHopPackaging";
    public const string MissingOriginalGravity = "MissingOriginalGravity";
    public const string MissingFinalGravity = "MissingFinalGravity";
    public const string MissingYeastAttenuation = "MissingYeastAttenuation";
    public const string FinalGravityExceedsOriginalGravity = "FinalGravityExceedsOriginalGravity";
    public const string ZeroUtilizationHopSubstitution = "ZeroUtilizationHopSubstitution";
    public const string FlameoutHopNotModeledWarning = "FlameoutHopNotModeledWarning";
    public const string LowWhirlpoolTemperatureWarning = "LowWhirlpoolTemperatureWarning";
    public const string MoreyUpperRangeWarning = "MoreyUpperRangeWarning";
    public const string HopScalingLinearFallbackWarning = "HopScalingLinearFallbackWarning";

    // Блок 4: Химия воды и pH затора
    public const string UnknownWaterSource = "UnknownWaterSource";
    public const string MissingWaterVolume = "MissingWaterVolume";
    public const string MissingWaterIon = "MissingWaterIon";
    public const string MissingAcidAmount = "MissingAcidAmount";
    public const string MissingAcidConcentration = "MissingAcidConcentration";
    public const string MissingAcidConcentrationBasis = "MissingAcidConcentrationBasis";
    public const string MissingAcidDensity = "MissingAcidDensity";
    public const string VolumeFractionRequiresMassEquivalent =
        "VolumeFractionRequiresMassEquivalent";
    public const string NonPositiveDensity = "NonPositiveDensity";
    public const string MissingTargetIonRanges = "MissingTargetIonRanges";
    public const string MissingGrainDistilledWaterPh = "MissingGrainDistilledWaterPh";
    public const string MissingGrainBufferingCapacity = "MissingGrainBufferingCapacity";
    public const string MissingMeasuredMashPh = "MissingMeasuredMashPh";
    public const string MissingTargetMashPh = "MissingTargetMashPh";
    public const string MissingPhCorrectionAgent = "MissingPhCorrectionAgent";
    public const string CorrectionAgentDirectionMismatch = "CorrectionAgentDirectionMismatch";
    public const string InvalidAlkalineSaltForPhCorrection = "InvalidAlkalineSaltForPhCorrection";
    public const string OutOfRangeConcentration = "OutOfRangeConcentration";
    public const string OutOfRangePh = "OutOfRangePh";
    public const string OutOfRangeMashPhWarning = "OutOfRangeMashPhWarning";
    public const string InvalidIonRange = "InvalidIonRange";
    public const string TargetIonRangeBelowSource = "TargetIonRangeBelowSource";
    public const string TargetIonRangesInfeasible = "TargetIonRangesInfeasible";
    public const string SaltInventoryLimitReached = "SaltInventoryLimitReached";
    public const string StageSourceProfileOverridesDefaultWarning =
        "StageSourceProfileOverridesDefaultWarning";
    public const string ChalkLowSolubilityWarning = "ChalkLowSolubilityWarning";
    public const string ZeroChlorideForRatioWarning = "ZeroChlorideForRatioWarning";
    public const string ExcessiveAcidNeutralizationWarning = "ExcessiveAcidNeutralizationWarning";

    // Блок 5: Карбонизация
    public const string MissingResidualCo2OrFermentationTemp =
        "MissingResidualCo2OrFermentationTemp";
    public const string MissingBeerTemperature = "MissingBeerTemperature";
    public const string MissingCustomCo2Yield = "MissingCustomCo2Yield";
    public const string MissingKraeusenCurrentGravity = "MissingKraeusenCurrentGravity";
    public const string OutOfRangeCarbonationVolumes = "OutOfRangeCarbonationVolumes";
    public const string OutOfRangePressure = "OutOfRangePressure";
    public const string TargetCo2BelowResidualWarning = "TargetCo2BelowResidualWarning";
    public const string HighCarbonationPressureWarning = "HighCarbonationPressureWarning";
    public const string InsufficientFermentableExtractForSpeise =
        "InsufficientFermentableExtractForSpeise";
    public const string NegativeCalculatedPressure = "NegativeCalculatedPressure";

    // Блок 6: Инфузионное затирание и корректировка сусла
    public const string InfusionTempNotAboveTarget = "InfusionTempNotAboveTarget";
    public const string TargetTempBelowCurrentMash = "TargetTempBelowCurrentMash";
    public const string StrikeWaterAboveBoilingWarning = "StrikeWaterAboveBoilingWarning";
    public const string MissingAdjustmentGoal = "MissingAdjustmentGoal";
    public const string NoAdjustmentNeeded = "NoAdjustmentNeeded";

    // Блок 7: Задача дрожжей и стартер
    public const string MissingPitchRate = "MissingPitchRate";
    public const string MissingDryYeastCellDensity = "MissingDryYeastCellDensity";
    public const string MissingLiquidYeastPackSize = "MissingLiquidYeastPackSize";
    public const string MissingYeastAge = "MissingYeastAge";
    public const string MissingStarterGravity = "MissingStarterGravity";
    public const string MissingStarterAerationMethod = "MissingStarterAerationMethod";
    public const string NonPositiveCellCount = "NonPositiveCellCount";
    public const string HighInoculationZeroGrowthWarning = "HighInoculationZeroGrowthWarning";
    public const string VeryLowYeastViabilityWarning = "VeryLowYeastViabilityWarning";
    public const string StarterDoesNotMeetTargetWarning = "StarterDoesNotMeetTargetWarning";
}
