using System;
using System.Collections.Generic;
using System.Globalization;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Internal;

namespace BrewBotApp.BrewingCalculations.Water;

public sealed class WaterChemistryCalculator : IWaterChemistryCalculator
{
    private const decimal hco3MgPerMeq = 61.017m;
    private const decimal caCo3MgPerMeq = 50.043m;
    private const decimal hco3ToCaCo3AlkalinityFactor = caCo3MgPerMeq / hco3MgPerMeq;
    private const decimal kolbachCalciumDivisor = 1.4m;
    private const decimal kolbachMagnesiumDivisor = 1.7m;
    private const decimal calciumHardnessFactor = 2.497m;
    private const decimal magnesiumHardnessFactor = 4.118m;

    private const decimal maxIonPpmAllowed = 50000m;
    private const decimal minPhAllowed = 0m;
    private const decimal maxPhAllowed = 14m;

    private const decimal lacticMolarMass = 90.08m;
    private const decimal lacticEquivalentsAtMashPh = 0.972m;

    private const decimal phosphoricMolarMass = 98.00m;
    private const decimal phosphoricEquivalentsAtMashPh = 1.015m;

    private const decimal sulfuricMolarMass = 98.079m;
    private const decimal sulfuricEquivalents = 2.0m;
    private const decimal sulfateMolarMass = 96.0626m;

    private const decimal hydrochloricMolarMass = 36.461m;
    private const decimal hydrochloricEquivalents = 1.0m;
    private const decimal chlorideMolarMass = 35.453m;

    private const decimal citricMolarMass = 192.124m;
    private const decimal citricEquivalentsAtMashPh = 1.901m;
    private const decimal minRecommendedMashPhRoomTemp = 5.20m;
    private const decimal maxRecommendedMashPhRoomTemp = 5.60m;
    private const decimal maxBufferingCapacityAllowed = 200m;
    private const decimal maxTotalGrainBufferingAllowed = 100000m;
    private const decimal phNoAdjustmentThreshold = 0.005m;

    private const int solverMaxIterations = 300;
    private const decimal solverConvergenceEpsilonG = 0.00001m;
    private const decimal solverOutOfRangeWeight = 10000m;
    private const decimal solverPreferenceWeight = 15m;
    private const decimal solverPreferenceScaleSq = 400m;
    private const decimal solverMidpointWeight = 1m;
    private const decimal solverL2Regularization = 0.000001m;
    private const decimal solverMinScalePpm = 5m;

    private const decimal maltPreferenceMaxRatio = 0.75m;
    private const decimal hopPreferenceMinRatio = 1.35m;
    private const decimal maltPreferenceTargetRatio = 0.50m;
    private const decimal balancedPreferenceTargetRatio = 1.00m;
    private const decimal hopPreferenceTargetRatio = 2.00m;

    private static readonly string[] allowedSaltTypeNames =
    [
        "Gypsum",
        "CalciumChlorideDihydrate",
        "CalciumChlorideAnhydrous",
        "EpsomSalt",
        "BakingSoda",
        "TableSalt",
        "Chalk",
        "SlakedLime",
    ];

    private static readonly string[] allowedAlkalineSaltTypeNames =
    [
        "BakingSoda",
        "SlakedLime",
        "Chalk",
    ];

    private static readonly string[] allowedAcidTypeNames =
    [
        "Lactic",
        "Phosphoric",
        "Sulfuric",
        "Hydrochloric",
        "Citric",
    ];

    private static readonly string[] allowedConcentrationBasisNames =
    [
        "MassFraction",
        "VolumeFraction",
        "Unknown",
    ];

    private static readonly string[] allowedPreferenceNames = ["Balanced", "Malt", "Hop"];

    private static readonly string[] ionDisplayNames = ["Ca", "Mg", "Na", "Cl", "SO4", "HCO3"];

    private static readonly string[] ionFieldNames =
    [
        nameof(WaterProfile.CaPpm),
        nameof(WaterProfile.MgPpm),
        nameof(WaterProfile.NaPpm),
        nameof(WaterProfile.ClPpm),
        nameof(WaterProfile.So4Ppm),
        nameof(WaterProfile.Hco3Ppm),
    ];

    private static readonly decimal[] gypsumPpmPerGPerL = [232.78m, 0m, 0m, 0m, 557.94m, 0m];
    private static readonly decimal[] caCl2DihydratePpmPerGPerL =
    [
        272.62m,
        0m,
        0m,
        482.32m,
        0m,
        0m,
    ];
    private static readonly decimal[] caCl2AnhydrousPpmPerGPerL =
    [
        361.13m,
        0m,
        0m,
        638.91m,
        0m,
        0m,
    ];
    private static readonly decimal[] epsomSaltPpmPerGPerL = [0m, 98.61m, 0m, 0m, 389.74m, 0m];
    private static readonly decimal[] bakingSodaPpmPerGPerL = [0m, 0m, 273.67m, 0m, 0m, 726.33m];
    private static readonly decimal[] tableSaltPpmPerGPerL = [0m, 0m, 393.37m, 606.63m, 0m, 0m];
    private static readonly decimal[] chalkPpmPerGPerL = [400.43m, 0m, 0m, 0m, 0m, 1219.28m];
    private static readonly decimal[] slakedLimePpmPerGPerL = [540.91m, 0m, 0m, 0m, 0m, 1647.04m];

    private static readonly FormulaMetadata saltStoichiometryFormula = new(
        "water_salt_stoichiometry",
        "1.0.0",
        "IUPAC molar mass stoichiometry (ppm = mg/L per g salt per L water)",
        "Brewing mineral salt ion contributions"
    );

    private static readonly FormulaMetadata acidAlkalinityFormula = new(
        "water_acid_alkalinity",
        "2.0.0",
        "Henderson-Hasselbalch equivalents at mash pH 5.4 with explicit mass-fraction (% w/w) and supplied solution density (g/ml)",
        "Acid alkalinity neutralization and sulfate/chloride ion contributions without implicit density estimation"
    );

    private static readonly FormulaMetadata kolbachRaFormula = new(
        "kolbach_residual_alkalinity",
        "1.0.0",
        "Paul Kolbach (1953), Residual Alkalinity RA = Alk(CaCO3) - Ca/1.4 - Mg/1.7",
        "Water alkalinity, residual alkalinity, total hardness, and SO4:Cl ratio"
    );

    private static readonly FormulaMetadata saltSolverFormula = new(
        "water_salt_nnls_solver",
        "1.1.0",
        "Deterministic box-constrained normalized piecewise-quadratic coordinate descent with optional Cl/SO4 style preference",
        "Salt dosage optimization into target ion [MinPpm, MaxPpm] ranges under inventory limits"
    );

    private static readonly FormulaMetadata waterStyleEvaluationFormula = new(
        "water_profile_style_evaluation",
        "1.0.0",
        "Ion range comparison and SO4:Cl style balance bands (Malt <= 0.75, Balanced 0.75-1.35, Hop >= 1.35)",
        "Evaluation of water profile ions and SO4:Cl balance against style targets"
    );

    private static readonly FormulaMetadata troesterMashPhFormula = new(
        "troester_mph_mash_ph",
        "1.0.0",
        "Kai Troester (Braukaiser 2012) / MpH Water Calculator: pH_20C = pH_DI + (RA_mEq/L * V_L) / C_grain",
        "Room-temperature (20 °C) mash pH prediction from grain DI pH, buffering capacity, and mash water residual alkalinity"
    );

    private static readonly FormulaMetadata mashPhCorrectionFormula = new(
        "troester_mph_mash_ph_correction",
        "2.0.0",
        "Inverse Kai Troester (Braukaiser 2012) / MpH charge balance: delta_mEq = |Target_pH - Measured_pH| * C_grain; requires confirmed mass-fraction (% w/w) and supplied solution density for volume",
        "Acid or alkaline salt dosage to correct measured room-temperature mash pH to target pH"
    );

    public CalculationResult<WaterAdjustmentData> CalculateWaterAdjustment(
        WaterAdjustmentRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [];
        List<CalculationAssumption> assumptions = [];

        if (request.SourceProfile is not null)
        {
            ValidateWaterProfile(request.SourceProfile, nameof(request.SourceProfile), errors);
        }

        if (request.MashSourceProfile is not null)
        {
            ValidateWaterProfile(
                request.MashSourceProfile,
                nameof(request.MashSourceProfile),
                errors
            );
        }

        if (request.SpargeSourceProfile is not null)
        {
            ValidateWaterProfile(
                request.SpargeSourceProfile,
                nameof(request.SpargeSourceProfile),
                errors
            );
        }

        if (request.MashVolumeMl.HasValue && request.MashVolumeMl.Value <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.MashVolumeMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"MashVolumeMl ({request.MashVolumeMl.Value:0.##} ml) must be greater than 0 ml."
                    )
                )
            );
        }

        if (request.SpargeVolumeMl.HasValue && request.SpargeVolumeMl.Value <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.SpargeVolumeMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"SpargeVolumeMl ({request.SpargeVolumeMl.Value:0.##} ml) must be greater than 0 ml."
                    )
                )
            );
        }

        IReadOnlyList<SaltAdditionInput> mashSalts = request.MashSalts ?? [];
        IReadOnlyList<AcidAdditionInput> mashAcids = request.MashAcids ?? [];
        IReadOnlyList<SaltAdditionInput> spargeSalts = request.SpargeSalts ?? [];
        IReadOnlyList<AcidAdditionInput> spargeAcids = request.SpargeAcids ?? [];

        ValidateSalts(mashSalts, nameof(request.MashSalts), errors);
        ValidateAcids(mashAcids, nameof(request.MashAcids), errors, missingInputs);
        ValidateSalts(spargeSalts, nameof(request.SpargeSalts), errors);
        ValidateAcids(spargeAcids, nameof(request.SpargeAcids), errors, missingInputs);

        if (!request.MashVolumeMl.HasValue && (mashSalts.Count > 0 || mashAcids.Count > 0))
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingWaterVolume,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.MashVolumeMl),
                    "MashVolumeMl is required when mash salt or acid additions are specified.",
                    ClarificationHint: "Provide the mash water volume in ml.",
                    RecommendedQuestion: "What is your mash water volume in ml?"
                )
            );
        }

        if (!request.SpargeVolumeMl.HasValue && (spargeSalts.Count > 0 || spargeAcids.Count > 0))
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingWaterVolume,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.SpargeVolumeMl),
                    "SpargeVolumeMl is required when sparge salt or acid additions are specified.",
                    ClarificationHint: "Provide the sparge water volume in ml.",
                    RecommendedQuestion: "What is your sparge water volume in ml?"
                )
            );
        }

        if (!request.MashVolumeMl.HasValue && !request.SpargeVolumeMl.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingWaterVolume,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.MashVolumeMl),
                    "At least one water volume (MashVolumeMl and/or SpargeVolumeMl) is required to calculate water chemistry.",
                    ClarificationHint: "Provide mash water volume and/or sparge water volume in ml.",
                    RecommendedQuestion: "What are your mash and sparge water volumes in ml?"
                )
            );
        }

        if (errors.Count > 0)
        {
            return BuildResult<WaterAdjustmentData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        bool hasStageSpecificProfiles =
            request.MashSourceProfile is not null || request.SpargeSourceProfile is not null;

        if (!hasStageSpecificProfiles)
        {
            WaterSourceStatus singleStatus = EvaluateWaterSourceStatus(
                request.SourceProfile,
                nameof(request.SourceProfile),
                missingInputs
            );
            if (singleStatus == WaterSourceStatus.UnknownSource)
            {
                assumptions.Add(
                    new CalculationAssumption(
                        nameof(request.SourceProfile),
                        "Unknown source water profile; no default or synthetic profile assumed.",
                        AssumptionSource.Unknown
                    )
                );

                WaterAdjustmentData unknownSourceData = new(
                    WaterSourceStatus.UnknownSource,
                    null,
                    null,
                    null
                );
                return BuildResult(
                    CalculationStatus.Unavailable,
                    unknownSourceData,
                    formulas,
                    assumptions,
                    errors,
                    missingInputs,
                    warnings
                );
            }

            if (!request.MashVolumeMl.HasValue && !request.SpargeVolumeMl.HasValue)
            {
                WaterAdjustmentData noVolumeData = new(singleStatus, null, null, null);
                return BuildResult(
                    CalculationStatus.Unavailable,
                    noVolumeData,
                    formulas,
                    assumptions,
                    errors,
                    missingInputs,
                    warnings
                );
            }

            decimal?[] sourceIons = ExtractIonArray(request.SourceProfile!);
            StageEvaluation? mashEvalSingle = request.MashVolumeMl.HasValue
                ? EvaluateStage(
                    WaterStage.Mash,
                    request.MashVolumeMl.Value,
                    sourceIons,
                    mashSalts,
                    mashAcids,
                    formulas,
                    assumptions,
                    warnings
                )
                : null;
            StageEvaluation? spargeEvalSingle = request.SpargeVolumeMl.HasValue
                ? EvaluateStage(
                    WaterStage.Sparge,
                    request.SpargeVolumeMl.Value,
                    sourceIons,
                    spargeSalts,
                    spargeAcids,
                    formulas,
                    assumptions,
                    warnings
                )
                : null;
            WaterStageResult? combinedSingle =
                mashEvalSingle.HasValue && spargeEvalSingle.HasValue
                    ? CombineStages(
                        mashEvalSingle.Value,
                        spargeEvalSingle.Value,
                        formulas,
                        warnings
                    )
                    : null;

            bool hasPartialSingle =
                (mashEvalSingle.HasValue && mashEvalSingle.Value.HasUnavailableMetrics)
                || (spargeEvalSingle.HasValue && spargeEvalSingle.Value.HasUnavailableMetrics);

            CalculationStatus statusSingle =
                (
                    missingInputs.Count > 0
                    || singleStatus == WaterSourceStatus.PartialSource
                    || hasPartialSingle
                )
                    ? CalculationStatus.Partial
                    : CalculationStatus.Success;

            return BuildResult(
                statusSingle,
                new WaterAdjustmentData(
                    singleStatus,
                    mashEvalSingle?.Result,
                    spargeEvalSingle?.Result,
                    combinedSingle
                ),
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        // Independent stage-specific profiles mode: MashSourceProfile / SpargeSourceProfile override SourceProfile per stage
        WaterProfile? effectiveMashProfile = request.MashSourceProfile ?? request.SourceProfile;
        WaterProfile? effectiveSpargeProfile = request.SpargeSourceProfile ?? request.SourceProfile;

        if (
            request.SourceProfile is not null
            && request.MashSourceProfile is not null
            && !AreProfilesEqual(request.SourceProfile, request.MashSourceProfile)
        )
        {
            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.MashSourceProfile),
                    "Explicit MashSourceProfile took precedence over shared SourceProfile for the Mash stage.",
                    AssumptionSource.ExplicitInput
                )
            );

            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.StageSourceProfileOverridesDefaultWarning,
                    DiagnosticSeverity.Warning,
                    nameof(request.MashSourceProfile),
                    "Both SourceProfile and a differing MashSourceProfile were provided; MashSourceProfile was used for the Mash stage."
                )
            );
        }

        if (
            request.SourceProfile is not null
            && request.SpargeSourceProfile is not null
            && !AreProfilesEqual(request.SourceProfile, request.SpargeSourceProfile)
        )
        {
            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.SpargeSourceProfile),
                    "Explicit SpargeSourceProfile took precedence over shared SourceProfile for the Sparge stage.",
                    AssumptionSource.ExplicitInput
                )
            );

            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.StageSourceProfileOverridesDefaultWarning,
                    DiagnosticSeverity.Warning,
                    nameof(request.SpargeSourceProfile),
                    "Both SourceProfile and a differing SpargeSourceProfile were provided; SpargeSourceProfile was used for the Sparge stage."
                )
            );
        }

        WaterSourceStatus? mashSourceStatus = null;
        StageEvaluation? mashEval = null;
        if (request.MashVolumeMl.HasValue)
        {
            string mashFieldName = request.MashSourceProfile is not null
                ? nameof(request.MashSourceProfile)
                : nameof(request.SourceProfile);
            mashSourceStatus = EvaluateWaterSourceStatus(
                effectiveMashProfile,
                mashFieldName,
                missingInputs
            );
            if (mashSourceStatus != WaterSourceStatus.UnknownSource)
            {
                mashEval = EvaluateStage(
                    WaterStage.Mash,
                    request.MashVolumeMl.Value,
                    ExtractIonArray(effectiveMashProfile!),
                    mashSalts,
                    mashAcids,
                    formulas,
                    assumptions,
                    warnings
                );
            }
        }

        WaterSourceStatus? spargeSourceStatus = null;
        StageEvaluation? spargeEval = null;
        if (request.SpargeVolumeMl.HasValue)
        {
            string spargeFieldName = request.SpargeSourceProfile is not null
                ? nameof(request.SpargeSourceProfile)
                : nameof(request.SourceProfile);
            spargeSourceStatus = EvaluateWaterSourceStatus(
                effectiveSpargeProfile,
                spargeFieldName,
                missingInputs
            );
            if (spargeSourceStatus != WaterSourceStatus.UnknownSource)
            {
                spargeEval = EvaluateStage(
                    WaterStage.Sparge,
                    request.SpargeVolumeMl.Value,
                    ExtractIonArray(effectiveSpargeProfile!),
                    spargeSalts,
                    spargeAcids,
                    formulas,
                    assumptions,
                    warnings
                );
            }
        }

        WaterSourceStatus combinedSourceStatus = CombineWaterSourceStatuses(
            mashSourceStatus,
            spargeSourceStatus
        );

        if (!mashEval.HasValue && !spargeEval.HasValue)
        {
            return BuildResult(
                CalculationStatus.Unavailable,
                new WaterAdjustmentData(combinedSourceStatus, null, null, null),
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        WaterStageResult? combinedResult = null;
        if (mashEval.HasValue && spargeEval.HasValue)
        {
            combinedResult = CombineStages(mashEval.Value, spargeEval.Value, formulas, warnings);
        }

        bool hasPartialStage =
            (mashEval.HasValue && mashEval.Value.HasUnavailableMetrics)
            || (spargeEval.HasValue && spargeEval.Value.HasUnavailableMetrics)
            || (request.MashVolumeMl.HasValue && !mashEval.HasValue)
            || (request.SpargeVolumeMl.HasValue && !spargeEval.HasValue);

        CalculationStatus status =
            (
                missingInputs.Count > 0
                || combinedSourceStatus != WaterSourceStatus.Known
                || hasPartialStage
            )
                ? CalculationStatus.Partial
                : CalculationStatus.Success;

        return BuildResult(
            status,
            new WaterAdjustmentData(
                combinedSourceStatus,
                mashEval?.Result,
                spargeEval?.Result,
                combinedResult
            ),
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );
    }

    public CalculationResult<SaltDosageSolverData> SolveSaltAdditionsForTargetRange(
        SaltDosageSolverRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.TargetRanges);
        ArgumentNullException.ThrowIfNull(request.AllowedSalts);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [];
        List<CalculationAssumption> assumptions = [];

        if (request.WaterVolumeMl <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.WaterVolumeMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"WaterVolumeMl ({request.WaterVolumeMl:0.##} ml) must be greater than 0 ml."
                    ),
                    RecommendedQuestion: "What volume of water (in ml) are you treating with salts?"
                )
            );
        }

        if (!Enum.IsDefined(request.Stage))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.Stage),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported WaterStage '{request.Stage}'."
                    )
                )
            );
        }

        if (request.SourceProfile is not null)
        {
            ValidateWaterProfile(request.SourceProfile, nameof(request.SourceProfile), errors);
        }

        IonRange?[] targetRanges = ExtractTargetRanges(request.TargetRanges);
        bool hasAnyTarget = ValidateTargetRanges(
            targetRanges,
            request.TargetRanges.ChlorideSulfatePreference,
            nameof(request.TargetRanges),
            errors
        );

        if (!hasAnyTarget)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingTargetIonRanges,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.TargetRanges),
                    "At least one target ion range (Ca, Mg, Na, Cl, SO4, or HCO3) must be specified for salt dosage solving.",
                    ClarificationHint: "Specify target [MinPpm, MaxPpm] ranges for the ions you want to adjust.",
                    RecommendedQuestion: "What target ion ranges (in ppm) are you aiming for?"
                )
            );
        }

        if (request.AllowedSalts.Count == 0)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.EmptyCollection,
                    DiagnosticSeverity.Error,
                    nameof(request.AllowedSalts),
                    "At least one allowed brewing salt must be specified for the solver.",
                    AllowedValues: allowedSaltTypeNames,
                    RecommendedQuestion: "Which brewing salts do you have available (e.g., Gypsum, CalciumChlorideDihydrate, EpsomSalt)?"
                )
            );
        }

        List<SaltType> uniqueSalts = [];
        for (int i = 0; i < request.AllowedSalts.Count; i++)
        {
            SaltType salt = request.AllowedSalts[i];
            if (!Enum.IsDefined(salt))
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.IncompatibleUnit,
                        DiagnosticSeverity.Error,
                        string.Create(CultureInfo.InvariantCulture, $"AllowedSalts[{i}]"),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Unsupported SaltType '{salt}'."
                        ),
                        AllowedValues: allowedSaltTypeNames
                    )
                );
            }
            else if (!uniqueSalts.Contains(salt))
            {
                uniqueSalts.Add(salt);
            }
        }

        if (request.MaxSaltMassesG is not null)
        {
            foreach (KeyValuePair<SaltType, decimal> entry in request.MaxSaltMassesG)
            {
                if (!Enum.IsDefined(entry.Key))
                {
                    errors.Add(
                        new CalculationDiagnostic(
                            DiagnosticCodes.IncompatibleUnit,
                            DiagnosticSeverity.Error,
                            nameof(request.MaxSaltMassesG),
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"Unsupported SaltType '{entry.Key}' in MaxSaltMassesG."
                            ),
                            AllowedValues: allowedSaltTypeNames
                        )
                    );
                }
                else if (entry.Value < 0m)
                {
                    errors.Add(
                        new CalculationDiagnostic(
                            DiagnosticCodes.NegativeMass,
                            DiagnosticSeverity.Error,
                            $"{nameof(request.MaxSaltMassesG)}[{entry.Key}]",
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"Inventory limit for salt '{entry.Key}' ({entry.Value:0.##} g) cannot be negative."
                            )
                        )
                    );
                }
            }
        }

        if (errors.Count > 0)
        {
            return BuildResult<SaltDosageSolverData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        WaterSourceStatus sourceStatus = EvaluateWaterSourceStatus(
            request.SourceProfile,
            nameof(request.SourceProfile),
            missingInputs
        );
        if (sourceStatus == WaterSourceStatus.UnknownSource)
        {
            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.SourceProfile),
                    "Unknown source water profile; salt dosages cannot be solved without a starting water report.",
                    AssumptionSource.Unknown
                )
            );

            SaltDosageSolverData unknownData = new(
                WaterSourceStatus.UnknownSource,
                [],
                null,
                false,
                []
            );
            return BuildResult(
                CalculationStatus.Unavailable,
                unknownData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        if (!hasAnyTarget)
        {
            SaltDosageSolverData noTargetsData = new(sourceStatus, [], null, false, []);
            return BuildResult(
                CalculationStatus.Unavailable,
                noTargetsData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal?[] sourceIons = ExtractIonArray(request.SourceProfile!);

        bool missingTargetedSourceIon = false;
        for (int i = 0; i < 6; i++)
        {
            if (targetRanges[i] is not null && !sourceIons[i].HasValue)
            {
                missingTargetedSourceIon = true;
            }
        }

        if (missingTargetedSourceIon)
        {
            SaltDosageSolverData missingIonData = new(sourceStatus, [], null, false, []);
            return BuildResult(
                CalculationStatus.Unavailable,
                missingIonData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        for (int i = 0; i < 6; i++)
        {
            IonRange? range = targetRanges[i];
            if (range is not null && sourceIons[i]!.Value > range.MaxPpm)
            {
                warnings.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.TargetIonRangeBelowSource,
                        DiagnosticSeverity.Warning,
                        $"{nameof(request.TargetRanges)}.{ionFieldNames[i]}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Source {ionDisplayNames[i]} ({sourceIons[i]!.Value:0.##} ppm) already exceeds target MaxPpm ({range.MaxPpm:0.##} ppm); mineral salts can only increase ion concentrations."
                        ),
                        ClarificationHint: "Dilute the source water with RO or distilled water (or use acid for HCO3) to reduce this ion below the source level."
                    )
                );
            }
        }

        decimal?[] upperBounds = new decimal?[uniqueSalts.Count];
        for (int j = 0; j < uniqueSalts.Count; j++)
        {
            if (
                request.MaxSaltMassesG is not null
                && request.MaxSaltMassesG.TryGetValue(uniqueSalts[j], out decimal limitG)
            )
            {
                upperBounds[j] = limitG;
                assumptions.Add(
                    new CalculationAssumption(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"InventoryLimit[{uniqueSalts[j]}]"
                        ),
                        string.Create(CultureInfo.InvariantCulture, $"<= {limitG:0.##} g"),
                        AssumptionSource.ExplicitInput
                    )
                );
            }
        }

        ChlorideSulfatePreference? preference = request.TargetRanges.ChlorideSulfatePreference;
        if (preference.HasValue)
        {
            decimal targetRatio = GetPreferenceTargetRatio(preference.Value);
            assumptions.Add(
                new CalculationAssumption(
                    nameof(TargetWaterProfileRanges.ChlorideSulfatePreference),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{preference.Value} (soft SO4:Cl target ~ {targetRatio:0.##})"
                    ),
                    AssumptionSource.ExplicitInput
                )
            );
        }

        AddFormulaIfMissing(formulas, saltSolverFormula);
        decimal[] solvedMasses = RunNormalizedCoordinateDescent(
            request.WaterVolumeMl,
            sourceIons,
            targetRanges,
            uniqueSalts,
            upperBounds,
            preference
        );

        List<RecommendedSaltDose> doses = [];
        List<SaltAdditionInput> saltInputs = [];
        List<SaltType> saltsAtLimit = [];

        for (int j = 0; j < uniqueSalts.Count; j++)
        {
            decimal rawMass = solvedMasses[j];
            decimal roundedMassG = DecimalMath.Round(rawMass, 2);

            if (upperBounds[j].HasValue)
            {
                decimal cap = upperBounds[j]!.Value;
                if (roundedMassG > cap)
                {
                    roundedMassG = Math.Floor(cap * 100m) / 100m;
                }

                if (cap == 0m || rawMass >= cap - 0.005m)
                {
                    saltsAtLimit.Add(uniqueSalts[j]);
                }
            }

            doses.Add(new RecommendedSaltDose(uniqueSalts[j], roundedMassG));
            if (roundedMassG > 0m)
            {
                saltInputs.Add(new SaltAdditionInput(uniqueSalts[j], roundedMassG));
            }
        }

        StageEvaluation resultingEval = EvaluateStage(
            request.Stage,
            request.WaterVolumeMl,
            sourceIons,
            saltInputs,
            [],
            formulas,
            assumptions,
            warnings
        );

        decimal?[] displayedIons =
        [
            resultingEval.Result.CaPpm.Value,
            resultingEval.Result.MgPpm.Value,
            resultingEval.Result.NaPpm.Value,
            resultingEval.Result.ClPpm.Value,
            resultingEval.Result.So4Ppm.Value,
            resultingEval.Result.Hco3Ppm.Value,
        ];

        List<string> unsatisfiedSummary = [];
        for (int i = 0; i < 6; i++)
        {
            IonRange? range = targetRanges[i];
            if (range is null)
            {
                continue;
            }

            decimal? actual = displayedIons[i];
            if (!actual.HasValue || actual.Value < range.MinPpm || actual.Value > range.MaxPpm)
            {
                string actualDesc = actual.HasValue
                    ? string.Create(CultureInfo.InvariantCulture, $"{actual.Value:0.00}")
                    : "unknown";
                unsatisfiedSummary.Add(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{ionDisplayNames[i]}={actualDesc} ppm (target [{range.MinPpm:0.##}, {range.MaxPpm:0.##}])"
                    )
                );
            }
        }

        bool allSatisfied = unsatisfiedSummary.Count == 0;
        if (saltsAtLimit.Count > 0)
        {
            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.SaltInventoryLimitReached,
                    DiagnosticSeverity.Warning,
                    nameof(request.MaxSaltMassesG),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Inventory limit reached or unavailable (0 g) for salt(s): {string.Join(", ", saltsAtLimit)}."
                    ),
                    ClarificationHint: "Restock the limited salt(s) or allow alternative salts to cover the target ions."
                )
            );
        }

        if (!allSatisfied)
        {
            string limitContext =
                saltsAtLimit.Count > 0
                    ? string.Create(
                        CultureInfo.InvariantCulture,
                        $" Limited by inventory cap on: {string.Join(", ", saltsAtLimit)}."
                    )
                    : string.Empty;

            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.TargetIonRangesInfeasible,
                    DiagnosticSeverity.Warning,
                    nameof(request.TargetRanges),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Not all target ion ranges could be simultaneously satisfied with the allowed salts: {string.Join("; ", unsatisfiedSummary)}.{limitContext}"
                    ),
                    ClarificationHint: "Add complementary salts (e.g., CaCl2 or TableSalt for Cl, EpsomSalt for Mg), restock limited salts, widen ranges, or dilute source water with RO water."
                )
            );
        }

        SaltDosageSolverData data = new(
            sourceStatus,
            doses,
            resultingEval.Result,
            allSatisfied,
            saltsAtLimit
        );

        CalculationStatus status =
            (
                !allSatisfied
                || missingInputs.Count > 0
                || sourceStatus == WaterSourceStatus.PartialSource
            )
                ? CalculationStatus.Partial
                : CalculationStatus.Success;

        return BuildResult(status, data, formulas, assumptions, errors, missingInputs, warnings);
    }

    public CalculationResult<WaterStyleEvaluationData> EvaluateWaterProfileAgainstTarget(
        WaterStyleEvaluationRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.TargetRanges);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [waterStyleEvaluationFormula];
        List<CalculationAssumption> assumptions = [];

        if (request.Profile is not null && request.StageResult is not null)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.ConflictingInputs,
                    DiagnosticSeverity.Error,
                    nameof(request.Profile),
                    "Provide either Profile or StageResult to evaluate against style targets, not both."
                )
            );
        }

        if (request.Profile is not null)
        {
            ValidateWaterProfile(request.Profile, nameof(request.Profile), errors);
        }

        IonRange?[] targetRanges = ExtractTargetRanges(request.TargetRanges);
        bool hasAnyTarget = ValidateTargetRanges(
            targetRanges,
            request.TargetRanges.ChlorideSulfatePreference,
            nameof(request.TargetRanges),
            errors
        );

        if (!hasAnyTarget && !request.TargetRanges.ChlorideSulfatePreference.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingTargetIonRanges,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.TargetRanges),
                    "Specify at least one target ion range or ChlorideSulfatePreference to evaluate the water profile.",
                    RecommendedQuestion: "Which style ion ranges (in ppm) or Cl/SO4 balance preference should we check against?"
                )
            );
        }

        if (errors.Count > 0)
        {
            return BuildResult<WaterStyleEvaluationData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        WaterProfile? effectiveProfile = request.Profile;
        if (effectiveProfile is null && request.StageResult is not null)
        {
            effectiveProfile = new WaterProfile(
                request.StageResult.CaPpm.Value,
                request.StageResult.MgPpm.Value,
                request.StageResult.NaPpm.Value,
                request.StageResult.ClPpm.Value,
                request.StageResult.So4Ppm.Value,
                request.StageResult.Hco3Ppm.Value
            );
        }

        WaterSourceStatus sourceStatus = EvaluateWaterSourceStatus(
            effectiveProfile,
            nameof(request.Profile),
            missingInputs
        );
        if (sourceStatus == WaterSourceStatus.UnknownSource)
        {
            WaterStyleEvaluationData unknownData = new(
                WaterSourceStatus.UnknownSource,
                [],
                CalculatedMetricFactory.Unavailable<decimal>(
                    "ratio",
                    "Water profile is unknown.",
                    waterStyleEvaluationFormula
                ),
                request.TargetRanges.ChlorideSulfatePreference,
                ChlorideSulfateBalanceStatus.Unknown,
                false
            );

            return BuildResult(
                CalculationStatus.Unavailable,
                unknownData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        if (!hasAnyTarget && !request.TargetRanges.ChlorideSulfatePreference.HasValue)
        {
            WaterStyleEvaluationData noTargetsData = new(
                sourceStatus,
                [],
                CalculatedMetricFactory.Unavailable<decimal>(
                    "ratio",
                    "No targets provided.",
                    waterStyleEvaluationFormula
                ),
                null,
                ChlorideSulfateBalanceStatus.NoPreference,
                false
            );

            return BuildResult(
                CalculationStatus.Unavailable,
                noTargetsData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal?[] ions = ExtractIonArray(effectiveProfile!);
        List<IonEvaluationItem> ionItems = [];
        bool allTargetedInRange = true;
        bool hasUnknownTargetedIon = false;

        for (int i = 0; i < 6; i++)
        {
            decimal? actual = ions[i].HasValue ? DecimalMath.Round(ions[i]!.Value, 2) : null;
            IonRange? range = targetRanges[i];
            IonRangeStatus itemStatus;
            decimal? delta = null;

            if (!actual.HasValue)
            {
                itemStatus = IonRangeStatus.Unknown;
                if (range is not null)
                {
                    allTargetedInRange = false;
                    hasUnknownTargetedIon = true;
                }
            }
            else if (range is null)
            {
                itemStatus = IonRangeStatus.NoTarget;
            }
            else if (actual.Value < range.MinPpm)
            {
                itemStatus = IonRangeStatus.BelowMin;
                delta = DecimalMath.Round(actual.Value - range.MinPpm, 2);
                allTargetedInRange = false;
            }
            else if (actual.Value > range.MaxPpm)
            {
                itemStatus = IonRangeStatus.AboveMax;
                delta = DecimalMath.Round(actual.Value - range.MaxPpm, 2);
                allTargetedInRange = false;
            }
            else
            {
                itemStatus = IonRangeStatus.InRange;
                delta = 0m;
            }

            ionItems.Add(
                new IonEvaluationItem(ionDisplayNames[i], actual, range, itemStatus, delta)
            );
        }

        CalculatedMetric<decimal> ratioMetric;
        ChlorideSulfateBalanceStatus balanceStatus;
        ChlorideSulfatePreference? pref = request.TargetRanges.ChlorideSulfatePreference;

        if (ions[3].HasValue && ions[4].HasValue)
        {
            if (ions[3]!.Value == 0m)
            {
                ratioMetric = CalculatedMetricFactory.Unavailable<decimal>(
                    "ratio",
                    "Chloride is 0 ppm; SO4:Cl ratio is undefined.",
                    waterStyleEvaluationFormula
                );
                warnings.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.ZeroChlorideForRatioWarning,
                        DiagnosticSeverity.Warning,
                        nameof(WaterStyleEvaluationData.SulfateToChlorideRatio),
                        "Chloride is 0 ppm; SO4:Cl ratio is undefined."
                    )
                );
                balanceStatus = pref.HasValue
                    ? ChlorideSulfateBalanceStatus.UndefinedZeroChloride
                    : ChlorideSulfateBalanceStatus.NoPreference;
            }
            else
            {
                decimal ratio = DecimalMath.Round(ions[4]!.Value / ions[3]!.Value, 2);
                ratioMetric = CalculatedMetricFactory.Calculated(
                    ratio,
                    "ratio",
                    waterStyleEvaluationFormula
                );
                balanceStatus = EvaluateBalanceStatus(ratio, pref);
            }
        }
        else
        {
            ratioMetric = CalculatedMetricFactory.Unavailable<decimal>(
                "ratio",
                "Requires both SO4 and Cl concentrations.",
                waterStyleEvaluationFormula
            );
            balanceStatus = pref.HasValue
                ? ChlorideSulfateBalanceStatus.Unknown
                : ChlorideSulfateBalanceStatus.NoPreference;
        }

        if (pref.HasValue)
        {
            assumptions.Add(
                new CalculationAssumption(
                    "ChlorideSulfateBalanceBands",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Malt: SO4:Cl <= {maltPreferenceMaxRatio:0.##}; Balanced: ({maltPreferenceMaxRatio:0.##}, {hopPreferenceMinRatio:0.##}); Hop: >= {hopPreferenceMinRatio:0.##}"
                    ),
                    AssumptionSource.PolicyDefault
                )
            );
        }

        WaterStyleEvaluationData data = new(
            sourceStatus,
            ionItems,
            ratioMetric,
            pref,
            balanceStatus,
            allTargetedInRange
        );

        bool partial =
            hasUnknownTargetedIon
            || (pref.HasValue && balanceStatus == ChlorideSulfateBalanceStatus.Unknown)
            || sourceStatus == WaterSourceStatus.PartialSource;

        return BuildResult(
            partial ? CalculationStatus.Partial : CalculationStatus.Success,
            data,
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );
    }

    public CalculationResult<MashPhPredictionData> PredictMashPh(MashPhPredictionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Grains);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [];
        List<CalculationAssumption> assumptions = [];

        if (request.MashVolumeMl <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.MashVolumeMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"MashVolumeMl ({request.MashVolumeMl:0.##} ml) must be greater than 0 ml."
                    ),
                    RecommendedQuestion: "What is your mash water volume in ml?"
                )
            );
        }

        if (request.SourceProfile is not null)
        {
            ValidateWaterProfile(request.SourceProfile, nameof(request.SourceProfile), errors);
        }

        IReadOnlyList<SaltAdditionInput> mashSalts = request.MashSalts ?? [];
        IReadOnlyList<AcidAdditionInput> mashAcids = request.MashAcids ?? [];
        ValidateSalts(mashSalts, nameof(request.MashSalts), errors);
        ValidateAcids(mashAcids, nameof(request.MashAcids), errors, missingInputs);

        if (
            request.DefaultBufferingCapacityMeqPerKgPerPh.HasValue
            && (
                request.DefaultBufferingCapacityMeqPerKgPerPh.Value <= 0m
                || request.DefaultBufferingCapacityMeqPerKgPerPh.Value > maxBufferingCapacityAllowed
            )
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeConcentration,
                    DiagnosticSeverity.Error,
                    nameof(request.DefaultBufferingCapacityMeqPerKgPerPh),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"DefaultBufferingCapacityMeqPerKgPerPh ({request.DefaultBufferingCapacityMeqPerKgPerPh.Value:0.##}) must be > 0 and <= {maxBufferingCapacityAllowed:0} mEq/(kg*pH)."
                    )
                )
            );
        }

        if (request.Grains.Count == 0)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.EmptyCollection,
                    DiagnosticSeverity.Error,
                    nameof(request.Grains),
                    "At least one grain is required to predict mash pH.",
                    RecommendedQuestion: "Which malts (with masses in grams and distilled-water mash pH) are in the mash?"
                )
            );
        }

        ValidateMashGrains(request.Grains, nameof(request.Grains), errors);

        if (errors.Count > 0)
        {
            return BuildResult<MashPhPredictionData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        WaterSourceStatus sourceStatus = EvaluateWaterSourceStatus(
            request.SourceProfile,
            nameof(request.SourceProfile),
            missingInputs
        );
        if (sourceStatus == WaterSourceStatus.UnknownSource)
        {
            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.SourceProfile),
                    "Unknown source water profile; mash pH cannot be predicted without water alkalinity and calcium/magnesium.",
                    AssumptionSource.Unknown
                )
            );

            MashPhPredictionData unknownData = new(
                WaterSourceStatus.UnknownSource,
                null,
                CalculatedMetricFactory.Unavailable<decimal>(
                    "pH",
                    "Source water profile is unknown.",
                    troesterMashPhFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "pH",
                    "Source water profile is unknown.",
                    troesterMashPhFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "pH",
                    "Source water profile is unknown.",
                    troesterMashPhFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "mEq/pH",
                    "Source water profile is unknown.",
                    troesterMashPhFormula
                ),
                []
            );

            return BuildResult(
                CalculationStatus.Unavailable,
                unknownData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal?[] sourceIons = ExtractIonArray(request.SourceProfile!);
        StageEvaluation mashEval = EvaluateStage(
            WaterStage.Mash,
            request.MashVolumeMl,
            sourceIons,
            mashSalts,
            mashAcids,
            formulas,
            assumptions,
            warnings,
            suppressExcessiveAcidWarning: true
        );

        decimal weightedPhSum = 0m;
        decimal totalBufferingMeqPerPh = 0m;
        int includedGrains = 0;
        List<string> excludedGrainIds = [];

        if (request.DefaultBufferingCapacityMeqPerKgPerPh.HasValue)
        {
            assumptions.Add(
                new CalculationAssumption(
                    nameof(request.DefaultBufferingCapacityMeqPerKgPerPh),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{request.DefaultBufferingCapacityMeqPerKgPerPh.Value:0.##} mEq/(kg*pH) fallback policy"
                    ),
                    AssumptionSource.PolicyDefault
                )
            );
        }

        for (int i = 0; i < request.Grains.Count; i++)
        {
            MashGrainPhInput grain = request.Grains[i];
            string targetId = string.IsNullOrWhiteSpace(grain.Id)
                ? string.Create(CultureInfo.InvariantCulture, $"Grains[{i}]")
                : grain.Id;
            string prefix = string.Create(CultureInfo.InvariantCulture, $"Grains[{i}]");

            if (grain.MassG == 0m)
            {
                continue;
            }

            bool missingForGrain = false;
            if (!grain.DistilledWaterPh.HasValue)
            {
                missingForGrain = true;
                missingInputs.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingGrainDistilledWaterPh,
                        DiagnosticSeverity.MissingInput,
                        $"{prefix}.{nameof(MashGrainPhInput.DistilledWaterPh)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"DistilledWaterPh is missing for grain '{grain.Name}' ({targetId}) and is never assumed silently."
                        ),
                        TargetId: targetId,
                        ClarificationHint: "Provide the malt's distilled-water mash pH (e.g., Pilsner ~5.75, Pale ~5.68, Crystal 60 ~4.8, Roasted ~4.6).",
                        RecommendedQuestion: string.Create(
                            CultureInfo.InvariantCulture,
                            $"What is the distilled-water mash pH (DI pH) for '{grain.Name}'?"
                        )
                    )
                );
            }

            decimal? buffering =
                grain.BufferingCapacityMeqPerKgPerPh
                ?? request.DefaultBufferingCapacityMeqPerKgPerPh;
            if (!buffering.HasValue)
            {
                missingForGrain = true;
                missingInputs.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingGrainBufferingCapacity,
                        DiagnosticSeverity.MissingInput,
                        $"{prefix}.{nameof(MashGrainPhInput.BufferingCapacityMeqPerKgPerPh)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"BufferingCapacityMeqPerKgPerPh is missing for grain '{grain.Name}' ({targetId}) and no DefaultBufferingCapacityMeqPerKgPerPh policy was supplied."
                        ),
                        TargetId: targetId,
                        ClarificationHint: "Specify grain buffering capacity in mEq/(kg*pH) (Troester/MpH typical base malt ~40–45 mEq/(kg*pH)).",
                        RecommendedQuestion: "What malt buffering capacity in mEq/(kg*pH) should be used (for example, 45 mEq/(kg*pH) per Kai Troester)?"
                    )
                );
            }

            if (missingForGrain)
            {
                excludedGrainIds.Add(targetId);
                continue;
            }

            decimal massKg = grain.MassG / 1000m;
            decimal grainBuffering = massKg * buffering!.Value;
            totalBufferingMeqPerPh += grainBuffering;
            weightedPhSum += grainBuffering * grain.DistilledWaterPh!.Value;
            includedGrains++;
        }

        if (includedGrains == 0 || totalBufferingMeqPerPh <= 0m)
        {
            MashPhPredictionData unavailableGrainData = new(
                sourceStatus,
                mashEval.Result,
                CalculatedMetricFactory.Unavailable<decimal>(
                    "pH",
                    "Missing grain DI pH and/or buffering capacity.",
                    troesterMashPhFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "pH",
                    "Missing grain DI pH and/or buffering capacity.",
                    troesterMashPhFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "pH",
                    "Missing grain DI pH and/or buffering capacity.",
                    troesterMashPhFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "mEq/pH",
                    "Missing grain buffering capacity.",
                    troesterMashPhFormula
                ),
                excludedGrainIds
            );

            return BuildResult(
                CalculationStatus.Unavailable,
                unavailableGrainData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        AddFormulaIfMissing(formulas, troesterMashPhFormula);

        decimal diMashPh = weightedPhSum / totalBufferingMeqPerPh;
        bool grainPartial = excludedGrainIds.Count > 0;
        string? grainPartialNote = grainPartial
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"Partial mash pH: excluded grain(s) {string.Join(", ", excludedGrainIds)}."
            )
            : null;

        CalculatedMetric<decimal> diPhMetric = grainPartial
            ? CalculatedMetricFactory.Partial(
                DecimalMath.Round(diMashPh, 2),
                "pH",
                grainPartialNote!,
                troesterMashPhFormula
            )
            : CalculatedMetricFactory.Calculated(
                DecimalMath.Round(diMashPh, 2),
                "pH",
                troesterMashPhFormula
            );

        CalculatedMetric<decimal> bufferingMetric = grainPartial
            ? CalculatedMetricFactory.Partial(
                DecimalMath.Round(totalBufferingMeqPerPh, 2),
                "mEq/pH",
                grainPartialNote!,
                troesterMashPhFormula
            )
            : CalculatedMetricFactory.Calculated(
                DecimalMath.Round(totalBufferingMeqPerPh, 2),
                "mEq/pH",
                troesterMashPhFormula
            );

        if (!mashEval.Result.ResidualAlkalinityPpmAsCaCo3.Value.HasValue)
        {
            MashPhPredictionData partialWaterData = new(
                sourceStatus,
                mashEval.Result,
                diPhMetric,
                CalculatedMetricFactory.Unavailable<decimal>(
                    "pH",
                    "Mash water Residual Alkalinity is unavailable (requires Ca, Mg, HCO3, and complete acid inputs).",
                    troesterMashPhFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "pH",
                    "Mash water Residual Alkalinity is unavailable.",
                    troesterMashPhFormula
                ),
                bufferingMetric,
                excludedGrainIds
            );

            return BuildResult(
                CalculationStatus.Partial,
                partialWaterData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal alkRaw = mashEval.NetHco3Equivalent!.Value * hco3ToCaCo3AlkalinityFactor;
        decimal raPpmAsCaCo3 =
            alkRaw
            - (mashEval.FinalIons[0]!.Value / kolbachCalciumDivisor)
            - (mashEval.FinalIons[1]!.Value / kolbachMagnesiumDivisor);
        decimal raMeqPerLiter = raPpmAsCaCo3 / caCo3MgPerMeq;
        decimal mashLiters = request.MashVolumeMl / 1000m;
        decimal raTotalMeq = raMeqPerLiter * mashLiters;

        decimal phShift = raTotalMeq / totalBufferingMeqPerPh;
        decimal predictedPh = diMashPh + phShift;

        if (predictedPh < minPhAllowed)
        {
            predictedPh = minPhAllowed;
        }
        else if (predictedPh > maxPhAllowed)
        {
            predictedPh = maxPhAllowed;
        }

        decimal roundedPh = DecimalMath.Round(predictedPh, 2);
        if (roundedPh < minRecommendedMashPhRoomTemp || roundedPh > maxRecommendedMashPhRoomTemp)
        {
            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeMashPhWarning,
                    DiagnosticSeverity.Warning,
                    nameof(MashPhPredictionData.PredictedMashPhRoomTemp),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Predicted room-temperature (20 °C) mash pH ({roundedPh:0.00}) is outside the typical brewing target range ({minRecommendedMashPhRoomTemp:0.00}–{maxRecommendedMashPhRoomTemp:0.00})."
                    ),
                    ClarificationHint: roundedPh > maxRecommendedMashPhRoomTemp
                        ? "Consider adding lactic/phosphoric acid or calcium salts to lower mash pH."
                        : "Consider adding baking soda (NaHCO3) or slaked lime (Ca(OH)2) to raise mash pH."
                )
            );
        }

        if (mashEval.NetHco3Equivalent.HasValue && mashEval.NetHco3Equivalent.Value < 0m)
        {
            if (roundedPh < minRecommendedMashPhRoomTemp)
            {
                warnings.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.ExcessiveAcidNeutralizationWarning,
                        DiagnosticSeverity.Warning,
                        nameof(MashPhPredictionData.PredictedMashPhRoomTemp),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Negative water alkalinity ({mashEval.NetHco3Equivalent.Value * hco3ToCaCo3AlkalinityFactor:0.##} ppm as CaCO3) is normal when lowering mash pH below grain DI pH, but the current acid dose drives predicted mash pH ({roundedPh:0.00}) below the recommended {minRecommendedMashPhRoomTemp:0.00}–{maxRecommendedMashPhRoomTemp:0.00} range."
                        )
                    )
                );
            }
            else
            {
                assumptions.Add(
                    new CalculationAssumption(
                        "NegativeWaterAlkalinityInMash",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Net water alkalinity is negative ({mashEval.NetHco3Equivalent.Value * hco3ToCaCo3AlkalinityFactor:0.##} ppm as CaCO3), which is expected when acidifying soft/RO water to bring mash pH below grain DI pH."
                        ),
                        AssumptionSource.Derived
                    )
                );
            }
        }

        CalculatedMetric<decimal> shiftMetric = grainPartial
            ? CalculatedMetricFactory.Partial(
                DecimalMath.Round(phShift, 3),
                "pH",
                grainPartialNote!,
                troesterMashPhFormula
            )
            : CalculatedMetricFactory.Calculated(
                DecimalMath.Round(phShift, 3),
                "pH",
                troesterMashPhFormula
            );

        CalculatedMetric<decimal> predictedPhMetric = grainPartial
            ? CalculatedMetricFactory.Partial(
                roundedPh,
                "pH",
                grainPartialNote!,
                troesterMashPhFormula
            )
            : CalculatedMetricFactory.Calculated(roundedPh, "pH", troesterMashPhFormula);

        MashPhPredictionData data = new(
            sourceStatus,
            mashEval.Result,
            diPhMetric,
            shiftMetric,
            predictedPhMetric,
            bufferingMetric,
            excludedGrainIds
        );

        CalculationStatus status =
            (
                grainPartial
                || missingInputs.Count > 0
                || sourceStatus == WaterSourceStatus.PartialSource
            )
                ? CalculationStatus.Partial
                : CalculationStatus.Success;

        return BuildResult(status, data, formulas, assumptions, errors, missingInputs, warnings);
    }

    public CalculationResult<MashPhCorrectionData> CalculateMashPhCorrection(
        MashPhCorrectionRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<CalculationDiagnostic> missingInputs = [];
        List<CalculationDiagnostic> warnings = [];
        List<FormulaMetadata> formulas = [mashPhCorrectionFormula];
        List<CalculationAssumption> assumptions = [];

        if (request.MashVolumeMl <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.MashVolumeMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"MashVolumeMl ({request.MashVolumeMl:0.##} ml) must be greater than 0 ml."
                    )
                )
            );
        }

        if (!request.MeasuredMashPhRoomTemp.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingMeasuredMashPh,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.MeasuredMashPhRoomTemp),
                    "MeasuredMashPhRoomTemp (at ~20 °C) is required to calculate a mash pH correction.",
                    RecommendedQuestion: "What room-temperature (20 °C) mash pH did you measure?"
                )
            );
        }
        else if (
            request.MeasuredMashPhRoomTemp.Value < minPhAllowed
            || request.MeasuredMashPhRoomTemp.Value > maxPhAllowed
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePh,
                    DiagnosticSeverity.Error,
                    nameof(request.MeasuredMashPhRoomTemp),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"MeasuredMashPhRoomTemp ({request.MeasuredMashPhRoomTemp.Value:0.##}) must be between 0 and 14."
                    )
                )
            );
        }

        if (!request.TargetMashPhRoomTemp.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingTargetMashPh,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.TargetMashPhRoomTemp),
                    "TargetMashPhRoomTemp (at ~20 °C) is required and is never defaulted silently.",
                    ClarificationHint: "Ask for the brewer's target room-temperature mash pH (commonly 5.20–5.50).",
                    RecommendedQuestion: "What target room-temperature mash pH (for example, 5.40) are you aiming for?"
                )
            );
        }
        else if (
            request.TargetMashPhRoomTemp.Value < minPhAllowed
            || request.TargetMashPhRoomTemp.Value > maxPhAllowed
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePh,
                    DiagnosticSeverity.Error,
                    nameof(request.TargetMashPhRoomTemp),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"TargetMashPhRoomTemp ({request.TargetMashPhRoomTemp.Value:0.##}) must be between 0 and 14."
                    )
                )
            );
        }

        if (
            request.TotalGrainBufferingMeqPerPh.HasValue
            && request.Grains is not null
            && request.Grains.Count > 0
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.ConflictingInputs,
                    DiagnosticSeverity.Error,
                    nameof(request.TotalGrainBufferingMeqPerPh),
                    "Provide either TotalGrainBufferingMeqPerPh or Grains, not both."
                )
            );
        }

        if (
            request.TotalGrainBufferingMeqPerPh.HasValue
            && (
                request.TotalGrainBufferingMeqPerPh.Value <= 0m
                || request.TotalGrainBufferingMeqPerPh.Value > maxTotalGrainBufferingAllowed
            )
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeConcentration,
                    DiagnosticSeverity.Error,
                    nameof(request.TotalGrainBufferingMeqPerPh),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"TotalGrainBufferingMeqPerPh ({request.TotalGrainBufferingMeqPerPh.Value:0.##}) must be > 0 and <= {maxTotalGrainBufferingAllowed:0} mEq/pH."
                    )
                )
            );
        }

        if (
            request.DefaultBufferingCapacityMeqPerKgPerPh.HasValue
            && (
                request.DefaultBufferingCapacityMeqPerKgPerPh.Value <= 0m
                || request.DefaultBufferingCapacityMeqPerKgPerPh.Value > maxBufferingCapacityAllowed
            )
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeConcentration,
                    DiagnosticSeverity.Error,
                    nameof(request.DefaultBufferingCapacityMeqPerKgPerPh),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"DefaultBufferingCapacityMeqPerKgPerPh ({request.DefaultBufferingCapacityMeqPerKgPerPh.Value:0.##}) must be > 0 and <= {maxBufferingCapacityAllowed:0} mEq/(kg*pH)."
                    )
                )
            );
        }

        if (request.Grains is not null)
        {
            ValidateMashGrains(request.Grains, nameof(request.Grains), errors);
        }

        if (request.AcidType.HasValue && request.AlkalineSaltType.HasValue)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.ConflictingInputs,
                    DiagnosticSeverity.Error,
                    nameof(request.AcidType),
                    "Provide either AcidType (to lower pH) or AlkalineSaltType (to raise pH), not both."
                )
            );
        }

        if (request.AcidType.HasValue && !Enum.IsDefined(request.AcidType.Value))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.AcidType),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported AcidType '{request.AcidType.Value}'."
                    ),
                    AllowedValues: allowedAcidTypeNames
                )
            );
        }

        if (
            request.AcidConcentrationPercent.HasValue
            && (
                request.AcidConcentrationPercent.Value <= 0m
                || request.AcidConcentrationPercent.Value > 100m
            )
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePercentage,
                    DiagnosticSeverity.Error,
                    nameof(request.AcidConcentrationPercent),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"AcidConcentrationPercent ({request.AcidConcentrationPercent.Value:0.##}%) must be > 0% and <= 100%."
                    )
                )
            );
        }

        if (
            request.AcidConcentrationBasis.HasValue
            && !Enum.IsDefined(request.AcidConcentrationBasis.Value)
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.AcidConcentrationBasis),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported AcidConcentrationBasis '{request.AcidConcentrationBasis.Value}'."
                    ),
                    AllowedValues: allowedConcentrationBasisNames
                )
            );
        }

        if (request.AcidDensityGPerMl.HasValue && request.AcidDensityGPerMl.Value <= 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NonPositiveDensity,
                    DiagnosticSeverity.Error,
                    nameof(request.AcidDensityGPerMl),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"AcidDensityGPerMl ({request.AcidDensityGPerMl.Value:0.####} g/ml) must be greater than 0 g/ml."
                    )
                )
            );
        }

        if (request.AlkalineSaltType.HasValue)
        {
            if (!Enum.IsDefined(request.AlkalineSaltType.Value))
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.IncompatibleUnit,
                        DiagnosticSeverity.Error,
                        nameof(request.AlkalineSaltType),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Unsupported SaltType '{request.AlkalineSaltType.Value}'."
                        ),
                        AllowedValues: allowedAlkalineSaltTypeNames
                    )
                );
            }
            else if (
                request.AlkalineSaltType.Value
                is not (SaltType.BakingSoda or SaltType.SlakedLime or SaltType.Chalk)
            )
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.InvalidAlkalineSaltForPhCorrection,
                        DiagnosticSeverity.Error,
                        nameof(request.AlkalineSaltType),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Salt '{request.AlkalineSaltType.Value}' does not increase alkalinity and cannot be used to raise mash pH."
                        ),
                        AllowedValues: allowedAlkalineSaltTypeNames,
                        RecommendedQuestion: "Which alkaline salt would you like to use to raise mash pH (BakingSoda, SlakedLime, or Chalk)?"
                    )
                );
            }
        }

        decimal? totalBufferingMeqPerPh = null;
        if (errors.Count == 0)
        {
            if (request.TotalGrainBufferingMeqPerPh.HasValue)
            {
                totalBufferingMeqPerPh = request.TotalGrainBufferingMeqPerPh.Value;
                assumptions.Add(
                    new CalculationAssumption(
                        nameof(request.TotalGrainBufferingMeqPerPh),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"{totalBufferingMeqPerPh.Value:0.##} mEq/pH (explicit)"
                        ),
                        AssumptionSource.ExplicitInput
                    )
                );
            }
            else if (request.Grains is not null && request.Grains.Count > 0)
            {
                decimal sumBuffering = 0m;
                bool missingGrainBuffering = false;
                for (int i = 0; i < request.Grains.Count; i++)
                {
                    MashGrainPhInput grain = request.Grains[i];
                    if (grain.MassG == 0m)
                    {
                        continue;
                    }

                    decimal? b =
                        grain.BufferingCapacityMeqPerKgPerPh
                        ?? request.DefaultBufferingCapacityMeqPerKgPerPh;
                    if (!b.HasValue)
                    {
                        missingGrainBuffering = true;
                        string targetId = string.IsNullOrWhiteSpace(grain.Id)
                            ? string.Create(CultureInfo.InvariantCulture, $"Grains[{i}]")
                            : grain.Id;
                        missingInputs.Add(
                            new CalculationDiagnostic(
                                DiagnosticCodes.MissingGrainBufferingCapacity,
                                DiagnosticSeverity.MissingInput,
                                string.Create(
                                    CultureInfo.InvariantCulture,
                                    $"Grains[{i}].{nameof(MashGrainPhInput.BufferingCapacityMeqPerKgPerPh)}"
                                ),
                                string.Create(
                                    CultureInfo.InvariantCulture,
                                    $"BufferingCapacityMeqPerKgPerPh is missing for grain '{grain.Name}' and no DefaultBufferingCapacityMeqPerKgPerPh policy was supplied."
                                ),
                                TargetId: targetId,
                                RecommendedQuestion: "What malt buffering capacity in mEq/(kg*pH) should be used (for example, 45 mEq/(kg*pH))?"
                            )
                        );
                    }
                    else
                    {
                        sumBuffering += (grain.MassG / 1000m) * b.Value;
                    }
                }

                if (!missingGrainBuffering && sumBuffering > 0m)
                {
                    totalBufferingMeqPerPh = sumBuffering;
                    if (request.DefaultBufferingCapacityMeqPerKgPerPh.HasValue)
                    {
                        assumptions.Add(
                            new CalculationAssumption(
                                nameof(request.DefaultBufferingCapacityMeqPerKgPerPh),
                                string.Create(
                                    CultureInfo.InvariantCulture,
                                    $"{request.DefaultBufferingCapacityMeqPerKgPerPh.Value:0.##} mEq/(kg*pH) policy"
                                ),
                                AssumptionSource.PolicyDefault
                            )
                        );
                    }
                }
                else if (!missingGrainBuffering)
                {
                    errors.Add(
                        new CalculationDiagnostic(
                            DiagnosticCodes.EmptyCollection,
                            DiagnosticSeverity.Error,
                            nameof(request.Grains),
                            "Grains must contain at least one grain with MassG > 0 g to calculate total grain buffering capacity.",
                            ClarificationHint: "Provide positive grain masses in grams or pass TotalGrainBufferingMeqPerPh directly.",
                            RecommendedQuestion: "What are the non-zero grain masses (in grams) in your mash?"
                        )
                    );
                }
            }
            else
            {
                missingInputs.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingGrainBufferingCapacity,
                        DiagnosticSeverity.MissingInput,
                        nameof(request.TotalGrainBufferingMeqPerPh),
                        "TotalGrainBufferingMeqPerPh or Grains (with buffering capacity) is required to convert pH shift into milliequivalents.",
                        RecommendedQuestion: "What is your grain bill mass (in grams) and buffering capacity (e.g., 45 mEq/(kg*pH)), or total grain buffering in mEq/pH?"
                    )
                );
            }
        }

        if (errors.Count > 0)
        {
            return BuildResult<MashPhCorrectionData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        if (
            !request.MeasuredMashPhRoomTemp.HasValue
            || !request.TargetMashPhRoomTemp.HasValue
            || !totalBufferingMeqPerPh.HasValue
        )
        {
            return BuildResult<MashPhCorrectionData>(
                CalculationStatus.Unavailable,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal deltaPh = request.TargetMashPhRoomTemp.Value - request.MeasuredMashPhRoomTemp.Value;
        decimal absDeltaPh = Math.Abs(deltaPh);

        if (absDeltaPh < phNoAdjustmentThreshold)
        {
            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NoAdjustmentNeeded,
                    DiagnosticSeverity.Warning,
                    nameof(request.MeasuredMashPhRoomTemp),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Measured mash pH ({request.MeasuredMashPhRoomTemp.Value:0.00}) already matches target ({request.TargetMashPhRoomTemp.Value:0.00}); no acid or salt addition is required."
                    )
                )
            );

            MashPhCorrectionData noOpData = new(
                MashPhCorrectionDirection.None,
                CalculatedMetricFactory.Calculated(0m, "pH", mashPhCorrectionFormula),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(totalBufferingMeqPerPh.Value, 2),
                    "mEq/pH",
                    mashPhCorrectionFormula
                ),
                CalculatedMetricFactory.Calculated(0m, "mEq", mashPhCorrectionFormula),
                CalculatedMetricFactory.Calculated(0m, "ml", mashPhCorrectionFormula),
                CalculatedMetricFactory.Calculated(0m, "g", mashPhCorrectionFormula),
                CalculatedMetricFactory.Calculated(0m, "g", mashPhCorrectionFormula),
                CalculatedMetricFactory.Calculated(0m, "ppm", mashPhCorrectionFormula),
                CalculatedMetricFactory.Calculated(0m, "ppm", mashPhCorrectionFormula),
                CalculatedMetricFactory.Calculated(0m, "ppm", mashPhCorrectionFormula),
                CalculatedMetricFactory.Calculated(0m, "ppm", mashPhCorrectionFormula)
            );

            return BuildResult(
                CalculationStatus.Success,
                noOpData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        decimal requiredMeq = absDeltaPh * totalBufferingMeqPerPh.Value;
        decimal mashLiters = request.MashVolumeMl / 1000m;

        if (deltaPh < 0m)
        {
            // Need to LOWER pH -> Acidify
            if (request.AlkalineSaltType.HasValue)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.CorrectionAgentDirectionMismatch,
                        DiagnosticSeverity.Error,
                        nameof(request.AlkalineSaltType),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Measured mash pH ({request.MeasuredMashPhRoomTemp.Value:0.00}) is above target ({request.TargetMashPhRoomTemp.Value:0.00}); an acid is required to lower pH, not alkaline salt '{request.AlkalineSaltType.Value}'."
                        ),
                        AllowedValues: allowedAcidTypeNames,
                        RecommendedQuestion: "Which acid (Lactic, Phosphoric, Citric, Sulfuric, or Hydrochloric) and concentration (%) do you want to use to lower mash pH?"
                    )
                );

                return BuildResult<MashPhCorrectionData>(
                    CalculationStatus.InvalidInput,
                    null,
                    formulas,
                    assumptions,
                    errors,
                    missingInputs,
                    warnings
                );
            }

            if (!request.AcidType.HasValue)
            {
                missingInputs.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingPhCorrectionAgent,
                        DiagnosticSeverity.MissingInput,
                        nameof(request.AcidType),
                        "AcidType is required to lower mash pH from the measured value to the target.",
                        AllowedValues: allowedAcidTypeNames,
                        RecommendedQuestion: "Which acid (Lactic, Phosphoric, Citric, Sulfuric, or Hydrochloric) are you using to lower mash pH?"
                    )
                );
            }

            if (!request.AcidConcentrationPercent.HasValue)
            {
                missingInputs.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingAcidConcentration,
                        DiagnosticSeverity.MissingInput,
                        nameof(request.AcidConcentrationPercent),
                        "AcidConcentrationPercent (% w/w) is required and is never defaulted silently.",
                        ClarificationHint: "Common strengths: Lactic 80% or 88%, Phosphoric 10%/75%/85%, Citric 100%.",
                        RecommendedQuestion: "What concentration (% by weight) is your acid?"
                    )
                );
            }

            if (
                !request.AcidConcentrationBasis.HasValue
                || request.AcidConcentrationBasis.Value == AcidConcentrationBasis.Unknown
            )
            {
                missingInputs.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingAcidConcentrationBasis,
                        DiagnosticSeverity.MissingInput,
                        nameof(request.AcidConcentrationBasis),
                        "AcidConcentrationBasis (MassFraction) is required to convert acid equivalents into solution mass and is never assumed.",
                        AllowedValues: allowedConcentrationBasisNames,
                        RecommendedQuestion: "Is your acid concentration reported as a mass fraction (% w/w) or volume fraction (% v/v)?"
                    )
                );
            }
            else if (request.AcidConcentrationBasis.Value == AcidConcentrationBasis.VolumeFraction)
            {
                string concLabel = request.AcidConcentrationPercent.HasValue
                    ? string.Create(
                        CultureInfo.InvariantCulture,
                        $"{request.AcidConcentrationPercent.Value:0.##}% v/v"
                    )
                    : "volume fraction (% v/v)";
                missingInputs.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.VolumeFractionRequiresMassEquivalent,
                        DiagnosticSeverity.MissingInput,
                        nameof(request.AcidConcentrationBasis),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"AcidConcentrationBasis is VolumeFraction ({concLabel}); provide a verified mass-fraction (% w/w) equivalent instead of feeding volume fraction into the mass formula."
                        ),
                        ClarificationHint: "Provide the verified % w/w concentration equivalent from the acid datasheet or bottle label.",
                        RecommendedQuestion: string.Create(
                            CultureInfo.InvariantCulture,
                            $"What is the verified mass-fraction (% w/w) equivalent for your {concLabel} acid?"
                        )
                    )
                );
            }

            if (!request.AcidDensityGPerMl.HasValue)
            {
                missingInputs.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingAcidDensity,
                        DiagnosticSeverity.MissingInput,
                        nameof(request.AcidDensityGPerMl),
                        "AcidDensityGPerMl (g/ml) is required to convert required acid mass (g) into volume (ml) and is never estimated silently.",
                        ClarificationHint: "Provide the solution density in g/ml from the product specification.",
                        RecommendedQuestion: "What is the density (in g/ml) of your acid solution?"
                    )
                );
            }

            bool canComputeAcidMass =
                request.AcidType.HasValue
                && request.AcidConcentrationPercent.HasValue
                && request.AcidConcentrationBasis == AcidConcentrationBasis.MassFraction;

            if (!canComputeAcidMass)
            {
                MashPhCorrectionData partialAcidData = new(
                    MashPhCorrectionDirection.Acidify,
                    CalculatedMetricFactory.Calculated(
                        DecimalMath.Round(deltaPh, 3),
                        "pH",
                        mashPhCorrectionFormula
                    ),
                    CalculatedMetricFactory.Calculated(
                        DecimalMath.Round(totalBufferingMeqPerPh.Value, 2),
                        "mEq/pH",
                        mashPhCorrectionFormula
                    ),
                    CalculatedMetricFactory.Calculated(
                        DecimalMath.Round(requiredMeq, 2),
                        "mEq",
                        mashPhCorrectionFormula
                    ),
                    CalculatedMetricFactory.Unavailable<decimal>(
                        "ml",
                        "Confirmed AcidType, % w/w AcidConcentrationPercent, MassFraction basis, and AcidDensityGPerMl are required.",
                        mashPhCorrectionFormula
                    ),
                    CalculatedMetricFactory.Unavailable<decimal>(
                        "g",
                        "Confirmed AcidType, % w/w AcidConcentrationPercent, and MassFraction basis are required.",
                        mashPhCorrectionFormula
                    ),
                    CalculatedMetricFactory.Unavailable<decimal>(
                        "g",
                        "Not applicable when acidifying."
                    ),
                    CalculatedMetricFactory.Unavailable<decimal>(
                        "ppm",
                        "Not applicable when acidifying."
                    ),
                    CalculatedMetricFactory.Unavailable<decimal>(
                        "ppm",
                        "Not applicable when acidifying."
                    ),
                    CalculatedMetricFactory.Unavailable<decimal>(
                        "ppm",
                        "Acid inputs are incomplete."
                    ),
                    CalculatedMetricFactory.Unavailable<decimal>(
                        "ppm",
                        "Acid inputs are incomplete."
                    )
                );

                return BuildResult(
                    CalculationStatus.Partial,
                    partialAcidData,
                    formulas,
                    assumptions,
                    errors,
                    missingInputs,
                    warnings
                );
            }

            AddFormulaIfMissing(formulas, acidAlkalinityFormula);
            AcidType acidType = request.AcidType!.Value;
            decimal concPct = request.AcidConcentrationPercent!.Value;
            (decimal molarMass, decimal eqPerMol) = GetAcidChemistryParameters(acidType);

            decimal mmolAcid = requiredMeq / eqPerMol;
            decimal pureAcidG = (mmolAcid * molarMass) / 1000m;
            decimal solutionMassG = pureAcidG / (concPct / 100m);

            decimal addedSo4Ppm =
                acidType == AcidType.Sulfuric ? (mmolAcid * sulfateMolarMass) / mashLiters : 0m;
            decimal addedClPpm =
                acidType == AcidType.Hydrochloric
                    ? (mmolAcid * chlorideMolarMass) / mashLiters
                    : 0m;

            if (!request.AcidDensityGPerMl.HasValue)
            {
                MashPhCorrectionData massOnlyAcidData = new(
                    MashPhCorrectionDirection.Acidify,
                    CalculatedMetricFactory.Calculated(
                        DecimalMath.Round(deltaPh, 3),
                        "pH",
                        mashPhCorrectionFormula
                    ),
                    CalculatedMetricFactory.Calculated(
                        DecimalMath.Round(totalBufferingMeqPerPh.Value, 2),
                        "mEq/pH",
                        mashPhCorrectionFormula
                    ),
                    CalculatedMetricFactory.Calculated(
                        DecimalMath.Round(requiredMeq, 2),
                        "mEq",
                        mashPhCorrectionFormula
                    ),
                    CalculatedMetricFactory.Unavailable<decimal>(
                        "ml",
                        "AcidDensityGPerMl was not provided.",
                        acidAlkalinityFormula
                    ),
                    CalculatedMetricFactory.Calculated(
                        DecimalMath.Round(solutionMassG, 2),
                        "g",
                        acidAlkalinityFormula
                    ),
                    CalculatedMetricFactory.Calculated(0m, "g", mashPhCorrectionFormula),
                    CalculatedMetricFactory.Calculated(0m, "ppm", mashPhCorrectionFormula),
                    CalculatedMetricFactory.Calculated(0m, "ppm", mashPhCorrectionFormula),
                    CalculatedMetricFactory.Calculated(
                        DecimalMath.Round(addedClPpm, 2),
                        "ppm",
                        acidAlkalinityFormula
                    ),
                    CalculatedMetricFactory.Calculated(
                        DecimalMath.Round(addedSo4Ppm, 2),
                        "ppm",
                        acidAlkalinityFormula
                    )
                );

                return BuildResult(
                    CalculationStatus.Partial,
                    massOnlyAcidData,
                    formulas,
                    assumptions,
                    errors,
                    missingInputs,
                    warnings
                );
            }

            decimal solutionVolMl = solutionMassG / request.AcidDensityGPerMl.Value;

            MashPhCorrectionData acidData = new(
                MashPhCorrectionDirection.Acidify,
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(deltaPh, 3),
                    "pH",
                    mashPhCorrectionFormula
                ),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(totalBufferingMeqPerPh.Value, 2),
                    "mEq/pH",
                    mashPhCorrectionFormula
                ),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(requiredMeq, 2),
                    "mEq",
                    mashPhCorrectionFormula
                ),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(solutionVolMl, 2),
                    "ml",
                    acidAlkalinityFormula
                ),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(solutionMassG, 2),
                    "g",
                    acidAlkalinityFormula
                ),
                CalculatedMetricFactory.Calculated(0m, "g", mashPhCorrectionFormula),
                CalculatedMetricFactory.Calculated(0m, "ppm", mashPhCorrectionFormula),
                CalculatedMetricFactory.Calculated(0m, "ppm", mashPhCorrectionFormula),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(addedClPpm, 2),
                    "ppm",
                    acidAlkalinityFormula
                ),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(addedSo4Ppm, 2),
                    "ppm",
                    acidAlkalinityFormula
                )
            );

            return BuildResult(
                CalculationStatus.Success,
                acidData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        // Need to RAISE pH -> Alkalize
        if (request.AcidType.HasValue)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.CorrectionAgentDirectionMismatch,
                    DiagnosticSeverity.Error,
                    nameof(request.AcidType),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Measured mash pH ({request.MeasuredMashPhRoomTemp.Value:0.00}) is below target ({request.TargetMashPhRoomTemp.Value:0.00}); an alkaline salt (BakingSoda, SlakedLime, or Chalk) is required to raise pH, not acid '{request.AcidType.Value}'."
                    ),
                    AllowedValues: allowedAlkalineSaltTypeNames,
                    RecommendedQuestion: "Which alkaline salt (BakingSoda, SlakedLime, or Chalk) do you want to use to raise mash pH?"
                )
            );

            return BuildResult<MashPhCorrectionData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        if (!request.AlkalineSaltType.HasValue)
        {
            missingInputs.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.MissingPhCorrectionAgent,
                    DiagnosticSeverity.MissingInput,
                    nameof(request.AlkalineSaltType),
                    "AlkalineSaltType (BakingSoda, SlakedLime, or Chalk) is required to raise mash pH.",
                    AllowedValues: allowedAlkalineSaltTypeNames,
                    RecommendedQuestion: "Which alkaline salt (BakingSoda, SlakedLime, or Chalk) will you use to raise mash pH?"
                )
            );

            MashPhCorrectionData partialSaltData = new(
                MashPhCorrectionDirection.Alkalize,
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(deltaPh, 3),
                    "pH",
                    mashPhCorrectionFormula
                ),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(totalBufferingMeqPerPh.Value, 2),
                    "mEq/pH",
                    mashPhCorrectionFormula
                ),
                CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(requiredMeq, 2),
                    "mEq",
                    mashPhCorrectionFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "ml",
                    "Not applicable when alkalizing."
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "g",
                    "Not applicable when alkalizing."
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "g",
                    "AlkalineSaltType was not provided.",
                    mashPhCorrectionFormula
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "ppm",
                    "AlkalineSaltType was not provided."
                ),
                CalculatedMetricFactory.Unavailable<decimal>(
                    "ppm",
                    "AlkalineSaltType was not provided."
                ),
                CalculatedMetricFactory.Calculated(0m, "ppm", mashPhCorrectionFormula),
                CalculatedMetricFactory.Calculated(0m, "ppm", mashPhCorrectionFormula)
            );

            return BuildResult(
                CalculationStatus.Partial,
                partialSaltData,
                formulas,
                assumptions,
                errors,
                missingInputs,
                warnings
            );
        }

        AddFormulaIfMissing(formulas, saltStoichiometryFormula);
        SaltType saltType = request.AlkalineSaltType.Value;
        decimal[] saltCoeff = GetSaltPpmPerGramPerLiter(saltType);
        decimal meqPerGramSalt = saltCoeff[5] / hco3MgPerMeq;
        decimal requiredSaltMassG = requiredMeq / meqPerGramSalt;

        if (saltType == SaltType.Chalk)
        {
            warnings.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.ChalkLowSolubilityWarning,
                    DiagnosticSeverity.Warning,
                    nameof(request.AlkalineSaltType),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Chalk (CaCO3, {requiredSaltMassG:0.##} g) dissolves poorly without CO2 acidification and often achieves only ~50% of its theoretical pH increase; BakingSoda or SlakedLime is more predictable."
                    )
                )
            );
        }

        decimal addedCaPpm = (requiredSaltMassG * saltCoeff[0]) / mashLiters;
        decimal addedNaPpm = (requiredSaltMassG * saltCoeff[2]) / mashLiters;

        MashPhCorrectionData saltData = new(
            MashPhCorrectionDirection.Alkalize,
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(deltaPh, 3),
                "pH",
                mashPhCorrectionFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(totalBufferingMeqPerPh.Value, 2),
                "mEq/pH",
                mashPhCorrectionFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(requiredMeq, 2),
                "mEq",
                mashPhCorrectionFormula
            ),
            CalculatedMetricFactory.Calculated(0m, "ml", mashPhCorrectionFormula),
            CalculatedMetricFactory.Calculated(0m, "g", mashPhCorrectionFormula),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(requiredSaltMassG, 2),
                "g",
                saltStoichiometryFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(addedCaPpm, 2),
                "ppm",
                saltStoichiometryFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(addedNaPpm, 2),
                "ppm",
                saltStoichiometryFormula
            ),
            CalculatedMetricFactory.Calculated(0m, "ppm", saltStoichiometryFormula),
            CalculatedMetricFactory.Calculated(0m, "ppm", saltStoichiometryFormula)
        );

        return BuildResult(
            CalculationStatus.Success,
            saltData,
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );
    }

    private static decimal[] RunNormalizedCoordinateDescent(
        decimal volumeMl,
        decimal?[] sourceIons,
        IonRange?[] targetRanges,
        List<SaltType> allowedSalts,
        decimal?[] upperBounds,
        ChlorideSulfatePreference? preference
    )
    {
        decimal volumeLiters = volumeMl / 1000m;
        int saltCount = allowedSalts.Count;

        decimal[][] matrix = new decimal[saltCount][];
        for (int j = 0; j < saltCount; j++)
        {
            decimal[] coeff = GetSaltPpmPerGramPerLiter(allowedSalts[j]);
            decimal[] row = new decimal[6];
            for (int i = 0; i < 6; i++)
            {
                row[i] = coeff[i] / volumeLiters;
            }

            matrix[j] = row;
        }

        decimal[] invScaleSq = new decimal[6];
        for (int i = 0; i < 6; i++)
        {
            IonRange? range = targetRanges[i];
            if (range is not null && sourceIons[i].HasValue)
            {
                decimal halfWidth = (range.MaxPpm - range.MinPpm) / 2m;
                decimal scale = halfWidth >= solverMinScalePpm ? halfWidth : solverMinScalePpm;
                invScaleSq[i] = 1m / (scale * scale);
            }
        }

        bool usePreference =
            preference.HasValue && sourceIons[3].HasValue && sourceIons[4].HasValue;
        decimal prefTargetRatio = preference.HasValue
            ? GetPreferenceTargetRatio(preference.Value)
            : 1.0m;

        decimal[] masses = new decimal[saltCount];
        decimal[] current = new decimal[6];
        for (int i = 0; i < 6; i++)
        {
            current[i] = sourceIons[i] ?? 0m;
        }

        List<decimal> breakpoints = new(16);

        for (int iter = 0; iter < solverMaxIterations; iter++)
        {
            decimal maxChange = 0m;

            for (int j = 0; j < saltCount; j++)
            {
                decimal? cap = upperBounds[j];
                decimal newMass;

                if (cap.HasValue && cap.Value <= 0m)
                {
                    newMass = 0m;
                }
                else
                {
                    decimal gAtZero = ComputeCoordinateGradient(
                        j,
                        -masses[j],
                        masses,
                        current,
                        matrix,
                        sourceIons,
                        targetRanges,
                        invScaleSq,
                        usePreference,
                        prefTargetRatio
                    );

                    if (gAtZero >= 0m)
                    {
                        newMass = 0m;
                    }
                    else
                    {
                        breakpoints.Clear();
                        breakpoints.Add(0m);

                        for (int i = 0; i < 6; i++)
                        {
                            IonRange? range = targetRanges[i];
                            if (range is null || !sourceIons[i].HasValue)
                            {
                                continue;
                            }

                            decimal a = matrix[j][i];
                            if (a <= 0m)
                            {
                                continue;
                            }

                            decimal baseConcentration = current[i] - (a * masses[j]);
                            decimal mLo = (range.MinPpm - baseConcentration) / a;
                            decimal mHi = (range.MaxPpm - baseConcentration) / a;
                            if (mLo > 0m)
                            {
                                breakpoints.Add(mLo);
                            }

                            if (mHi > 0m)
                            {
                                breakpoints.Add(mHi);
                            }
                        }

                        breakpoints.Sort();

                        decimal? foundMass = null;
                        for (int t = 0; t < breakpoints.Count - 1; t++)
                        {
                            decimal mLeft = breakpoints[t];
                            decimal mRight = breakpoints[t + 1];
                            if (mRight - mLeft < 0.000000000001m)
                            {
                                continue;
                            }

                            decimal gLeft = ComputeCoordinateGradient(
                                j,
                                mLeft - masses[j],
                                masses,
                                current,
                                matrix,
                                sourceIons,
                                targetRanges,
                                invScaleSq,
                                usePreference,
                                prefTargetRatio
                            );

                            decimal gRight = ComputeCoordinateGradient(
                                j,
                                mRight - masses[j],
                                masses,
                                current,
                                matrix,
                                sourceIons,
                                targetRanges,
                                invScaleSq,
                                usePreference,
                                prefTargetRatio
                            );

                            if (gLeft <= 0m && gRight >= 0m)
                            {
                                decimal denom = gRight - gLeft;
                                foundMass =
                                    denom == 0m
                                        ? mLeft
                                        : mLeft + ((-gLeft) * (mRight - mLeft) / denom);
                                break;
                            }
                        }

                        if (foundMass.HasValue)
                        {
                            newMass = foundMass.Value;
                        }
                        else
                        {
                            decimal mLast = breakpoints[^1];
                            decimal gLast = ComputeCoordinateGradient(
                                j,
                                mLast - masses[j],
                                masses,
                                current,
                                matrix,
                                sourceIons,
                                targetRanges,
                                invScaleSq,
                                usePreference,
                                prefTargetRatio
                            );

                            decimal slope = solverL2Regularization;
                            for (int i = 0; i < 6; i++)
                            {
                                if (targetRanges[i] is null || !sourceIons[i].HasValue)
                                {
                                    continue;
                                }

                                decimal a = matrix[j][i];
                                if (a > 0m)
                                {
                                    slope +=
                                        a
                                        * a
                                        * invScaleSq[i]
                                        * (solverOutOfRangeWeight + solverMidpointWeight);
                                }
                            }

                            if (usePreference)
                            {
                                decimal alpha = matrix[j][4] - (prefTargetRatio * matrix[j][3]);
                                slope +=
                                    (solverPreferenceWeight / solverPreferenceScaleSq)
                                    * alpha
                                    * alpha;
                            }

                            newMass = slope > 0m ? mLast + ((-gLast) / slope) : mLast;
                        }
                    }

                    if (newMass < 0m)
                    {
                        newMass = 0m;
                    }

                    if (cap.HasValue && newMass > cap.Value)
                    {
                        newMass = cap.Value;
                    }
                }

                decimal delta = newMass - masses[j];
                decimal absDelta = Math.Abs(delta);
                if (absDelta > maxChange)
                {
                    maxChange = absDelta;
                }

                masses[j] = newMass;
                for (int i = 0; i < 6; i++)
                {
                    current[i] += matrix[j][i] * delta;
                }
            }

            if (maxChange < solverConvergenceEpsilonG)
            {
                break;
            }
        }

        return masses;
    }

    private static decimal ComputeCoordinateGradient(
        int saltIndex,
        decimal deltaMass,
        decimal[] masses,
        decimal[] current,
        decimal[][] matrix,
        decimal?[] sourceIons,
        IonRange?[] targetRanges,
        decimal[] invScaleSq,
        bool usePreference,
        decimal prefTargetRatio
    )
    {
        decimal grad = solverL2Regularization * (masses[saltIndex] + deltaMass);

        for (int i = 0; i < 6; i++)
        {
            IonRange? range = targetRanges[i];
            if (range is null || !sourceIons[i].HasValue)
            {
                continue;
            }

            decimal a = matrix[saltIndex][i];
            if (a == 0m)
            {
                continue;
            }

            decimal lo = range.MinPpm;
            decimal hi = range.MaxPpm;
            decimal mid = (lo + hi) / 2m;
            decimal c = current[i] + (a * deltaMass);
            decimal scaleWeight = invScaleSq[i];

            if (c < lo)
            {
                grad +=
                    a
                    * scaleWeight
                    * ((solverOutOfRangeWeight * (c - lo)) + (solverMidpointWeight * (c - mid)));
            }
            else if (c > hi)
            {
                grad +=
                    a
                    * scaleWeight
                    * ((solverOutOfRangeWeight * (c - hi)) + (solverMidpointWeight * (c - mid)));
            }
            else
            {
                grad += a * scaleWeight * (solverMidpointWeight * (c - mid));
            }
        }

        if (usePreference)
        {
            decimal alpha = matrix[saltIndex][4] - (prefTargetRatio * matrix[saltIndex][3]);
            if (alpha != 0m)
            {
                decimal cl = current[3] + (matrix[saltIndex][3] * deltaMass);
                decimal so4 = current[4] + (matrix[saltIndex][4] * deltaMass);
                decimal residual = so4 - (prefTargetRatio * cl);
                grad += (solverPreferenceWeight / solverPreferenceScaleSq) * alpha * residual;
            }
        }

        return grad;
    }

    private static decimal GetPreferenceTargetRatio(ChlorideSulfatePreference preference)
    {
        return preference switch
        {
            ChlorideSulfatePreference.Malt => maltPreferenceTargetRatio,
            ChlorideSulfatePreference.Hop => hopPreferenceTargetRatio,
            _ => balancedPreferenceTargetRatio,
        };
    }

    private static ChlorideSulfateBalanceStatus EvaluateBalanceStatus(
        decimal ratio,
        ChlorideSulfatePreference? preference
    )
    {
        if (!preference.HasValue)
        {
            return ChlorideSulfateBalanceStatus.NoPreference;
        }

        return preference.Value switch
        {
            ChlorideSulfatePreference.Malt => ratio <= maltPreferenceMaxRatio
                ? ChlorideSulfateBalanceStatus.MatchesPreference
                : ChlorideSulfateBalanceStatus.TooHoppy,
            ChlorideSulfatePreference.Hop => ratio >= hopPreferenceMinRatio
                ? ChlorideSulfateBalanceStatus.MatchesPreference
                : ChlorideSulfateBalanceStatus.TooMalty,
            _ => ratio < maltPreferenceMaxRatio ? ChlorideSulfateBalanceStatus.TooMalty
            : ratio > hopPreferenceMinRatio ? ChlorideSulfateBalanceStatus.TooHoppy
            : ChlorideSulfateBalanceStatus.MatchesPreference,
        };
    }

    private static StageEvaluation EvaluateStage(
        WaterStage stage,
        decimal volumeMl,
        decimal?[] sourceIons,
        IReadOnlyList<SaltAdditionInput> salts,
        IReadOnlyList<AcidAdditionInput> acids,
        List<FormulaMetadata> formulas,
        List<CalculationAssumption> assumptions,
        List<CalculationDiagnostic> warnings,
        bool suppressExcessiveAcidWarning = false
    )
    {
        decimal volumeLiters = volumeMl / 1000m;
        decimal[] deltaIons = new decimal[6];
        bool hasAnySalt = false;

        for (int i = 0; i < salts.Count; i++)
        {
            SaltAdditionInput salt = salts[i];
            if (salt.MassG == 0m)
            {
                continue;
            }

            hasAnySalt = true;
            decimal[] coeff = GetSaltPpmPerGramPerLiter(salt.SaltType);
            for (int ionIdx = 0; ionIdx < 6; ionIdx++)
            {
                deltaIons[ionIdx] += (salt.MassG * coeff[ionIdx]) / volumeLiters;
            }

            if (salt.SaltType == SaltType.Chalk)
            {
                warnings.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.ChalkLowSolubilityWarning,
                        DiagnosticSeverity.Warning,
                        string.Create(CultureInfo.InvariantCulture, $"{stage}.Salts[{i}]"),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Chalk (CaCO3, {salt.MassG:0.##} g) dissolves poorly in water without CO2 acidification; actual Ca and HCO3 increases may be roughly half the stoichiometric maximum unless dissolved in carbonated water or acid."
                        ),
                        ClarificationHint: "Consider using BakingSoda (NaHCO3) or SlakedLime (Ca(OH)2) for predictable alkalinity increases."
                    )
                );
            }
        }

        if (hasAnySalt)
        {
            AddFormulaIfMissing(formulas, saltStoichiometryFormula);
        }

        bool hasCompleteAcid = false;
        bool hasIncompleteAcidAffectingHco3 = false;
        bool hasIncompleteAcidAffectingSo4 = false;
        bool hasIncompleteAcidAffectingCl = false;

        for (int i = 0; i < acids.Count; i++)
        {
            AcidAdditionInput acid = acids[i];
            bool zeroAmount =
                (acid.VolumeMl.HasValue && acid.VolumeMl.Value == 0m)
                || (acid.MassG.HasValue && acid.MassG.Value == 0m);
            if (zeroAmount)
            {
                continue;
            }

            bool hasAmount = acid.VolumeMl.HasValue || acid.MassG.HasValue;
            bool hasMassFraction = acid.ConcentrationBasis == AcidConcentrationBasis.MassFraction;
            bool hasRequiredDensity = acid.MassG.HasValue || acid.DensityGPerMl.HasValue;

            if (
                !hasAmount
                || !acid.ConcentrationPercent.HasValue
                || !hasMassFraction
                || !hasRequiredDensity
            )
            {
                hasIncompleteAcidAffectingHco3 = true;
                if (acid.AcidType == AcidType.Sulfuric)
                {
                    hasIncompleteAcidAffectingSo4 = true;
                }
                else if (acid.AcidType == AcidType.Hydrochloric)
                {
                    hasIncompleteAcidAffectingCl = true;
                }

                continue;
            }

            hasCompleteAcid = true;
            decimal pureAcidGrams = ComputePureAcidGrams(acid);
            AcidEffect effect = ComputeAcidEffect(acid.AcidType, pureAcidGrams, volumeLiters);

            deltaIons[5] -= effect.NeutralizedHco3Ppm;
            deltaIons[4] += effect.AddedSo4Ppm;
            deltaIons[3] += effect.AddedClPpm;

            assumptions.Add(
                new CalculationAssumption(
                    string.Create(CultureInfo.InvariantCulture, $"{stage}.Acid[{i}]"),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{acid.AcidType} {acid.ConcentrationPercent.Value:0.##}%: neutralized {effect.NeutralizedHco3Ppm:0.##} ppm HCO3 ({effect.AcidMeqPerLiter:0.###} mEq/L)"
                    ),
                    AssumptionSource.ExplicitInput
                )
            );
        }

        if (hasCompleteAcid)
        {
            AddFormulaIfMissing(formulas, acidAlkalinityFormula);
        }

        AddFormulaIfMissing(formulas, kolbachRaFormula);

        decimal?[] finalIons = new decimal?[6];
        for (int i = 0; i < 5; i++)
        {
            if (sourceIons[i].HasValue)
            {
                if (
                    (i == 3 && hasIncompleteAcidAffectingCl)
                    || (i == 4 && hasIncompleteAcidAffectingSo4)
                )
                {
                    finalIons[i] = null;
                }
                else
                {
                    finalIons[i] = sourceIons[i]!.Value + deltaIons[i];
                }
            }
        }

        decimal? netHco3Equivalent = null;
        if (sourceIons[5].HasValue && !hasIncompleteAcidAffectingHco3)
        {
            netHco3Equivalent = sourceIons[5]!.Value + deltaIons[5];
            if (netHco3Equivalent.Value < 0m)
            {
                finalIons[5] = 0m;
                if (!suppressExcessiveAcidWarning)
                {
                    warnings.Add(
                        new CalculationDiagnostic(
                            DiagnosticCodes.ExcessiveAcidNeutralizationWarning,
                            DiagnosticSeverity.Warning,
                            string.Create(CultureInfo.InvariantCulture, $"{stage}.Hco3Ppm"),
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"Acid additions in {stage} water exceed available bicarbonate by {Math.Abs(netHco3Equivalent.Value):0.##} ppm HCO3 equivalent; effective HCO3 is clamped to 0 ppm while net alkalinity is negative ({netHco3Equivalent.Value * hco3ToCaCo3AlkalinityFactor:0.##} ppm as CaCO3)."
                            )
                        )
                    );
                }
            }
            else
            {
                finalIons[5] = netHco3Equivalent.Value;
            }
        }

        WaterStageResult result = BuildStageResult(
            stage,
            volumeMl,
            finalIons,
            netHco3Equivalent,
            warnings,
            out bool hasUnavailable
        );

        return new StageEvaluation(volumeMl, finalIons, netHco3Equivalent, result, hasUnavailable);
    }

    private static WaterStageResult CombineStages(
        StageEvaluation mash,
        StageEvaluation sparge,
        List<FormulaMetadata> formulas,
        List<CalculationDiagnostic> warnings
    )
    {
        AddFormulaIfMissing(formulas, kolbachRaFormula);

        decimal totalVolumeMl = mash.VolumeMl + sparge.VolumeMl;
        decimal?[] combinedIons = new decimal?[6];

        for (int i = 0; i < 5; i++)
        {
            if (mash.FinalIons[i].HasValue && sparge.FinalIons[i].HasValue)
            {
                combinedIons[i] =
                    (
                        (mash.FinalIons[i]!.Value * mash.VolumeMl)
                        + (sparge.FinalIons[i]!.Value * sparge.VolumeMl)
                    ) / totalVolumeMl;
            }
        }

        decimal? combinedNetHco3 = null;
        if (mash.NetHco3Equivalent.HasValue && sparge.NetHco3Equivalent.HasValue)
        {
            combinedNetHco3 =
                (
                    (mash.NetHco3Equivalent.Value * mash.VolumeMl)
                    + (sparge.NetHco3Equivalent.Value * sparge.VolumeMl)
                ) / totalVolumeMl;
            combinedIons[5] = combinedNetHco3.Value < 0m ? 0m : combinedNetHco3.Value;
        }

        return BuildStageResult(
            WaterStage.Combined,
            totalVolumeMl,
            combinedIons,
            combinedNetHco3,
            warnings,
            out _
        );
    }

    private static WaterStageResult BuildStageResult(
        WaterStage stage,
        decimal volumeMl,
        decimal?[] finalIons,
        decimal? netHco3Equivalent,
        List<CalculationDiagnostic> warnings,
        out bool hasUnavailable
    )
    {
        hasUnavailable = false;

        CalculatedMetric<decimal> caMetric = CreateIonMetric(
            finalIons[0],
            "Ca",
            ref hasUnavailable
        );
        CalculatedMetric<decimal> mgMetric = CreateIonMetric(
            finalIons[1],
            "Mg",
            ref hasUnavailable
        );
        CalculatedMetric<decimal> naMetric = CreateIonMetric(
            finalIons[2],
            "Na",
            ref hasUnavailable
        );
        CalculatedMetric<decimal> clMetric = CreateIonMetric(
            finalIons[3],
            "Cl",
            ref hasUnavailable
        );
        CalculatedMetric<decimal> so4Metric = CreateIonMetric(
            finalIons[4],
            "SO4",
            ref hasUnavailable
        );
        CalculatedMetric<decimal> hco3Metric = CreateIonMetric(
            finalIons[5],
            "HCO3",
            ref hasUnavailable
        );

        CalculatedMetric<decimal> alkMetric;
        decimal? alkRaw = null;
        if (netHco3Equivalent.HasValue)
        {
            alkRaw = netHco3Equivalent.Value * hco3ToCaCo3AlkalinityFactor;
            alkMetric = CalculatedMetricFactory.Calculated(
                DecimalMath.Round(alkRaw.Value, 2),
                "ppm as CaCO3",
                kolbachRaFormula
            );
        }
        else
        {
            hasUnavailable = true;
            alkMetric = CalculatedMetricFactory.Unavailable<decimal>(
                "ppm as CaCO3",
                "HCO3 or acid parameters are incomplete.",
                kolbachRaFormula
            );
        }

        CalculatedMetric<decimal> raMetric;
        if (alkRaw.HasValue && finalIons[0].HasValue && finalIons[1].HasValue)
        {
            decimal raRaw =
                alkRaw.Value
                - (finalIons[0]!.Value / kolbachCalciumDivisor)
                - (finalIons[1]!.Value / kolbachMagnesiumDivisor);
            raMetric = CalculatedMetricFactory.Calculated(
                DecimalMath.Round(raRaw, 2),
                "ppm as CaCO3",
                kolbachRaFormula
            );
        }
        else
        {
            hasUnavailable = true;
            raMetric = CalculatedMetricFactory.Unavailable<decimal>(
                "ppm as CaCO3",
                "Requires Ca, Mg, and HCO3/alkalinity.",
                kolbachRaFormula
            );
        }

        CalculatedMetric<decimal> hardnessMetric;
        if (finalIons[0].HasValue && finalIons[1].HasValue)
        {
            decimal hardnessRaw =
                (finalIons[0]!.Value * calciumHardnessFactor)
                + (finalIons[1]!.Value * magnesiumHardnessFactor);
            hardnessMetric = CalculatedMetricFactory.Calculated(
                DecimalMath.Round(hardnessRaw, 2),
                "ppm as CaCO3",
                kolbachRaFormula
            );
        }
        else
        {
            hasUnavailable = true;
            hardnessMetric = CalculatedMetricFactory.Unavailable<decimal>(
                "ppm as CaCO3",
                "Requires Ca and Mg.",
                kolbachRaFormula
            );
        }

        CalculatedMetric<decimal> ratioMetric;
        if (finalIons[4].HasValue && finalIons[3].HasValue)
        {
            if (finalIons[3]!.Value == 0m)
            {
                ratioMetric = CalculatedMetricFactory.Unavailable<decimal>(
                    "ratio",
                    "Chloride concentration is 0 ppm; SO4:Cl ratio is undefined.",
                    kolbachRaFormula
                );
                warnings.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.ZeroChlorideForRatioWarning,
                        DiagnosticSeverity.Warning,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"{stage}.SulfateToChlorideRatio"
                        ),
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Chloride is 0 ppm in {stage} water; SO4:Cl ratio cannot be divided by zero and is returned as null."
                        )
                    )
                );
            }
            else
            {
                decimal ratioRaw = finalIons[4]!.Value / finalIons[3]!.Value;
                ratioMetric = CalculatedMetricFactory.Calculated(
                    DecimalMath.Round(ratioRaw, 2),
                    "ratio",
                    kolbachRaFormula
                );
            }
        }
        else
        {
            hasUnavailable = true;
            ratioMetric = CalculatedMetricFactory.Unavailable<decimal>(
                "ratio",
                "Requires both SO4 and Cl.",
                kolbachRaFormula
            );
        }

        return new WaterStageResult(
            stage,
            DecimalMath.Round(volumeMl, 2),
            caMetric,
            mgMetric,
            naMetric,
            clMetric,
            so4Metric,
            hco3Metric,
            alkMetric,
            raMetric,
            hardnessMetric,
            ratioMetric
        );
    }

    private static CalculatedMetric<decimal> CreateIonMetric(
        decimal? value,
        string ionName,
        ref bool hasUnavailable
    )
    {
        if (value.HasValue)
        {
            return CalculatedMetricFactory.Calculated(
                DecimalMath.Round(value.Value, 2),
                "ppm",
                saltStoichiometryFormula
            );
        }

        hasUnavailable = true;
        return CalculatedMetricFactory.Unavailable<decimal>(
            "ppm",
            string.Create(
                CultureInfo.InvariantCulture,
                $"Source {ionName} concentration or acid parameter is missing."
            ),
            saltStoichiometryFormula
        );
    }

    private static (decimal MolarMass, decimal EquivalentsPerMol) GetAcidChemistryParameters(
        AcidType acidType
    )
    {
        return acidType switch
        {
            AcidType.Lactic => (lacticMolarMass, lacticEquivalentsAtMashPh),
            AcidType.Phosphoric => (phosphoricMolarMass, phosphoricEquivalentsAtMashPh),
            AcidType.Sulfuric => (sulfuricMolarMass, sulfuricEquivalents),
            AcidType.Hydrochloric => (hydrochloricMolarMass, hydrochloricEquivalents),
            _ => (citricMolarMass, citricEquivalentsAtMashPh),
        };
    }

    private static decimal ComputePureAcidGrams(AcidAdditionInput acid)
    {
        decimal fraction = acid.ConcentrationPercent!.Value / 100m;

        if (acid.MassG.HasValue)
        {
            return acid.MassG.Value * fraction;
        }

        return acid.VolumeMl!.Value * acid.DensityGPerMl!.Value * fraction;
    }

    private static AcidEffect ComputeAcidEffect(
        AcidType acidType,
        decimal pureAcidGrams,
        decimal volumeLiters
    )
    {
        decimal pureAcidMg = pureAcidGrams * 1000m;
        (decimal molarMass, decimal eqPerMol) = GetAcidChemistryParameters(acidType);
        decimal mmol = pureAcidMg / molarMass;
        decimal addedSo4Ppm =
            acidType == AcidType.Sulfuric ? (mmol * sulfateMolarMass) / volumeLiters : 0m;
        decimal addedClPpm =
            acidType == AcidType.Hydrochloric ? (mmol * chlorideMolarMass) / volumeLiters : 0m;

        decimal meqPerLiter = (mmol * eqPerMol) / volumeLiters;
        decimal neutralizedHco3Ppm = meqPerLiter * hco3MgPerMeq;
        return new AcidEffect(meqPerLiter, neutralizedHco3Ppm, addedSo4Ppm, addedClPpm);
    }

    private static decimal[] GetSaltPpmPerGramPerLiter(SaltType saltType)
    {
        // Order: [Ca, Mg, Na, Cl, SO4, HCO3]
        return saltType switch
        {
            SaltType.Gypsum => gypsumPpmPerGPerL,
            SaltType.CalciumChlorideDihydrate => caCl2DihydratePpmPerGPerL,
            SaltType.CalciumChlorideAnhydrous => caCl2AnhydrousPpmPerGPerL,
            SaltType.EpsomSalt => epsomSaltPpmPerGPerL,
            SaltType.BakingSoda => bakingSodaPpmPerGPerL,
            SaltType.TableSalt => tableSaltPpmPerGPerL,
            SaltType.Chalk => chalkPpmPerGPerL,
            _ => slakedLimePpmPerGPerL,
        };
    }

    private static WaterSourceStatus EvaluateWaterSourceStatus(
        WaterProfile? sourceProfile,
        string fieldPrefix,
        List<CalculationDiagnostic> missingInputs
    )
    {
        if (sourceProfile is null)
        {
            missingInputs.Add(CreateUnknownWaterSourceDiagnostic(fieldPrefix));
            return WaterSourceStatus.UnknownSource;
        }

        decimal?[] ions = ExtractIonArray(sourceProfile);
        int knownCount = 0;
        for (int i = 0; i < 6; i++)
        {
            if (ions[i].HasValue)
            {
                knownCount++;
            }
        }

        if (knownCount == 0)
        {
            missingInputs.Add(CreateUnknownWaterSourceDiagnostic(fieldPrefix));
            return WaterSourceStatus.UnknownSource;
        }

        if (knownCount == 6)
        {
            return WaterSourceStatus.Known;
        }

        for (int i = 0; i < 6; i++)
        {
            if (!ions[i].HasValue)
            {
                missingInputs.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingWaterIon,
                        DiagnosticSeverity.MissingInput,
                        $"{fieldPrefix}.{ionFieldNames[i]}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Source water ion {ionDisplayNames[i]} ({ionFieldNames[i]}) is missing and is never defaulted to 0 ppm."
                        ),
                        ClarificationHint: string.Create(
                            CultureInfo.InvariantCulture,
                            $"Ask for the {ionDisplayNames[i]} concentration in ppm (or 0 if using RO/distilled water)."
                        ),
                        RecommendedQuestion: string.Create(
                            CultureInfo.InvariantCulture,
                            $"What is the {ionDisplayNames[i]} concentration (in ppm) in your source water?"
                        )
                    )
                );
            }
        }

        return WaterSourceStatus.PartialSource;
    }

    private static WaterSourceStatus CombineWaterSourceStatuses(
        WaterSourceStatus? mashStatus,
        WaterSourceStatus? spargeStatus
    )
    {
        if (mashStatus.HasValue && spargeStatus.HasValue)
        {
            if (
                mashStatus.Value == WaterSourceStatus.Known
                && spargeStatus.Value == WaterSourceStatus.Known
            )
            {
                return WaterSourceStatus.Known;
            }

            if (
                mashStatus.Value == WaterSourceStatus.UnknownSource
                && spargeStatus.Value == WaterSourceStatus.UnknownSource
            )
            {
                return WaterSourceStatus.UnknownSource;
            }

            return WaterSourceStatus.PartialSource;
        }

        return mashStatus ?? spargeStatus ?? WaterSourceStatus.UnknownSource;
    }

    private static bool AreProfilesEqual(WaterProfile a, WaterProfile b)
    {
        return a.CaPpm == b.CaPpm
            && a.MgPpm == b.MgPpm
            && a.NaPpm == b.NaPpm
            && a.ClPpm == b.ClPpm
            && a.So4Ppm == b.So4Ppm
            && a.Hco3Ppm == b.Hco3Ppm
            && a.Ph == b.Ph;
    }

    private static CalculationDiagnostic CreateUnknownWaterSourceDiagnostic(string fieldName)
    {
        return new CalculationDiagnostic(
            DiagnosticCodes.UnknownWaterSource,
            DiagnosticSeverity.MissingInput,
            fieldName,
            "Source water ion profile (Ca, Mg, Na, Cl, SO4, HCO3 in ppm) is unknown; water chemistry cannot be calculated without a known source profile.",
            ClarificationHint: "Ask the user for their municipal/well water report in ppm, or ask whether they are starting from RO/distilled water (all 0 ppm).",
            RecommendedQuestion: "What is your source water ion profile (Ca, Mg, Na, Cl, SO4, HCO3 in ppm), or are you starting with RO/distilled water?"
        );
    }

    private static bool ValidateTargetRanges(
        IonRange?[] targetRanges,
        ChlorideSulfatePreference? preference,
        string fieldPrefix,
        List<CalculationDiagnostic> errors
    )
    {
        bool hasAnyTarget = false;
        for (int i = 0; i < 6; i++)
        {
            IonRange? range = targetRanges[i];
            if (range is null)
            {
                continue;
            }

            hasAnyTarget = true;
            if (
                range.MinPpm < 0m
                || range.MaxPpm < 0m
                || range.MaxPpm < range.MinPpm
                || range.MaxPpm > maxIonPpmAllowed
            )
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.InvalidIonRange,
                        DiagnosticSeverity.Error,
                        $"{fieldPrefix}.{ionFieldNames[i]}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Invalid target range for {ionDisplayNames[i]}: [{range.MinPpm:0.##}, {range.MaxPpm:0.##}] ppm (must satisfy 0 <= MinPpm <= MaxPpm <= {maxIonPpmAllowed:0})."
                        )
                    )
                );
            }
        }

        if (preference.HasValue && !Enum.IsDefined(preference.Value))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    $"{fieldPrefix}.{nameof(TargetWaterProfileRanges.ChlorideSulfatePreference)}",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported ChlorideSulfatePreference '{preference.Value}'."
                    ),
                    AllowedValues: allowedPreferenceNames
                )
            );
        }

        return hasAnyTarget;
    }

    private static void ValidateMashGrains(
        IReadOnlyList<MashGrainPhInput> grains,
        string fieldPrefix,
        List<CalculationDiagnostic> errors
    )
    {
        for (int i = 0; i < grains.Count; i++)
        {
            MashGrainPhInput grain = grains[i];
            if (grain is null)
            {
                throw new ArgumentNullException(fieldPrefix, $"{fieldPrefix}[{i}] cannot be null.");
            }

            string targetId = string.IsNullOrWhiteSpace(grain.Id)
                ? string.Create(CultureInfo.InvariantCulture, $"{fieldPrefix}[{i}]")
                : grain.Id;
            string prefix = string.Create(CultureInfo.InvariantCulture, $"{fieldPrefix}[{i}]");

            if (grain.MassG < 0m)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.NegativeMass,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(MashGrainPhInput.MassG)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Grain '{grain.Name}' has negative mass ({grain.MassG:0.##} g)."
                        ),
                        TargetId: targetId
                    )
                );
            }

            if (
                grain.DistilledWaterPh.HasValue
                && (
                    grain.DistilledWaterPh.Value < minPhAllowed
                    || grain.DistilledWaterPh.Value > maxPhAllowed
                )
            )
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.OutOfRangePh,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(MashGrainPhInput.DistilledWaterPh)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Grain '{grain.Name}' DistilledWaterPh ({grain.DistilledWaterPh.Value:0.##}) must be between 0 and 14."
                        ),
                        TargetId: targetId
                    )
                );
            }

            if (
                grain.BufferingCapacityMeqPerKgPerPh.HasValue
                && (
                    grain.BufferingCapacityMeqPerKgPerPh.Value <= 0m
                    || grain.BufferingCapacityMeqPerKgPerPh.Value > maxBufferingCapacityAllowed
                )
            )
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.OutOfRangeConcentration,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(MashGrainPhInput.BufferingCapacityMeqPerKgPerPh)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Grain '{grain.Name}' BufferingCapacityMeqPerKgPerPh ({grain.BufferingCapacityMeqPerKgPerPh.Value:0.##}) must be > 0 and <= {maxBufferingCapacityAllowed:0}."
                        ),
                        TargetId: targetId
                    )
                );
            }
        }
    }

    private static void ValidateWaterProfile(
        WaterProfile profile,
        string fieldPrefix,
        List<CalculationDiagnostic> errors
    )
    {
        decimal?[] ions = ExtractIonArray(profile);
        for (int i = 0; i < 6; i++)
        {
            if (ions[i].HasValue && (ions[i]!.Value < 0m || ions[i]!.Value > maxIonPpmAllowed))
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.OutOfRangeConcentration,
                        DiagnosticSeverity.Error,
                        $"{fieldPrefix}.{ionFieldNames[i]}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Source {ionDisplayNames[i]} ({ions[i]!.Value:0.##} ppm) must be between 0 and {maxIonPpmAllowed:0} ppm."
                        )
                    )
                );
            }
        }

        if (
            profile.Ph.HasValue
            && (profile.Ph.Value < minPhAllowed || profile.Ph.Value > maxPhAllowed)
        )
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePh,
                    DiagnosticSeverity.Error,
                    $"{fieldPrefix}.{nameof(WaterProfile.Ph)}",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Source water pH ({profile.Ph.Value:0.##}) must be between {minPhAllowed:0} and {maxPhAllowed:0}."
                    )
                )
            );
        }
    }

    private static void ValidateSalts(
        IReadOnlyList<SaltAdditionInput> salts,
        string fieldPrefix,
        List<CalculationDiagnostic> errors
    )
    {
        for (int i = 0; i < salts.Count; i++)
        {
            SaltAdditionInput salt = salts[i];
            if (salt is null)
            {
                throw new ArgumentNullException(fieldPrefix, $"{fieldPrefix}[{i}] cannot be null.");
            }

            string prefix = string.Create(CultureInfo.InvariantCulture, $"{fieldPrefix}[{i}]");

            if (!Enum.IsDefined(salt.SaltType))
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.IncompatibleUnit,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(SaltAdditionInput.SaltType)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Unsupported SaltType '{salt.SaltType}'."
                        ),
                        AllowedValues: allowedSaltTypeNames
                    )
                );
            }

            if (salt.MassG < 0m)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.NegativeMass,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(SaltAdditionInput.MassG)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Salt addition '{salt.SaltType}' has negative mass ({salt.MassG:0.##} g)."
                        )
                    )
                );
            }
        }
    }

    private static void ValidateAcids(
        IReadOnlyList<AcidAdditionInput> acids,
        string fieldPrefix,
        List<CalculationDiagnostic> errors,
        List<CalculationDiagnostic> missingInputs
    )
    {
        for (int i = 0; i < acids.Count; i++)
        {
            AcidAdditionInput acid = acids[i];
            if (acid is null)
            {
                throw new ArgumentNullException(fieldPrefix, $"{fieldPrefix}[{i}] cannot be null.");
            }

            string prefix = string.Create(CultureInfo.InvariantCulture, $"{fieldPrefix}[{i}]");

            if (!Enum.IsDefined(acid.AcidType))
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.IncompatibleUnit,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(AcidAdditionInput.AcidType)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Unsupported AcidType '{acid.AcidType}'."
                        ),
                        AllowedValues: allowedAcidTypeNames
                    )
                );
            }

            if (acid.VolumeMl.HasValue && acid.MassG.HasValue)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.ConflictingInputs,
                        DiagnosticSeverity.Error,
                        prefix,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Acid addition '{acid.AcidType}' specifies both VolumeMl and MassG; provide only one."
                        )
                    )
                );
            }

            if (acid.VolumeMl.HasValue && acid.VolumeMl.Value < 0m)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.NegativeVolume,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(AcidAdditionInput.VolumeMl)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Acid addition '{acid.AcidType}' has negative VolumeMl ({acid.VolumeMl.Value:0.##} ml)."
                        )
                    )
                );
            }

            if (acid.MassG.HasValue && acid.MassG.Value < 0m)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.NegativeMass,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(AcidAdditionInput.MassG)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Acid addition '{acid.AcidType}' has negative MassG ({acid.MassG.Value:0.##} g)."
                        )
                    )
                );
            }

            if (!acid.VolumeMl.HasValue && !acid.MassG.HasValue)
            {
                missingInputs.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingAcidAmount,
                        DiagnosticSeverity.MissingInput,
                        prefix,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Acid addition '{acid.AcidType}' requires either VolumeMl (ml) or MassG (g)."
                        ),
                        RecommendedQuestion: string.Create(
                            CultureInfo.InvariantCulture,
                            $"How much {acid.AcidType} acid (in ml or g) are you adding?"
                        )
                    )
                );
            }

            if (acid.ConcentrationBasis.HasValue && !Enum.IsDefined(acid.ConcentrationBasis.Value))
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.IncompatibleUnit,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(AcidAdditionInput.ConcentrationBasis)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Acid '{acid.AcidType}' has unsupported ConcentrationBasis '{acid.ConcentrationBasis.Value}'."
                        ),
                        AllowedValues: allowedConcentrationBasisNames
                    )
                );
            }

            if (acid.DensityGPerMl.HasValue && acid.DensityGPerMl.Value <= 0m)
            {
                errors.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.NonPositiveDensity,
                        DiagnosticSeverity.Error,
                        $"{prefix}.{nameof(AcidAdditionInput.DensityGPerMl)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Acid '{acid.AcidType}' DensityGPerMl ({acid.DensityGPerMl.Value:0.####} g/ml) must be greater than 0 g/ml."
                        )
                    )
                );
            }

            bool isZero =
                (acid.VolumeMl.HasValue && acid.VolumeMl.Value == 0m)
                || (acid.MassG.HasValue && acid.MassG.Value == 0m);

            if (acid.ConcentrationPercent.HasValue)
            {
                if (acid.ConcentrationPercent.Value <= 0m || acid.ConcentrationPercent.Value > 100m)
                {
                    errors.Add(
                        new CalculationDiagnostic(
                            DiagnosticCodes.OutOfRangePercentage,
                            DiagnosticSeverity.Error,
                            $"{prefix}.{nameof(AcidAdditionInput.ConcentrationPercent)}",
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"Acid '{acid.AcidType}' ConcentrationPercent ({acid.ConcentrationPercent.Value:0.##}%) must be > 0% and <= 100%."
                            )
                        )
                    );
                }
            }
            else if (!isZero)
            {
                missingInputs.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingAcidConcentration,
                        DiagnosticSeverity.MissingInput,
                        $"{prefix}.{nameof(AcidAdditionInput.ConcentrationPercent)}",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"ConcentrationPercent (% w/w) is required for '{acid.AcidType}' acid and is never defaulted silently."
                        ),
                        ClarificationHint: "Common strengths: Lactic 80% or 88%, Phosphoric 10%, 75%, or 85%, Citric 100% (anhydrous crystals).",
                        RecommendedQuestion: string.Create(
                            CultureInfo.InvariantCulture,
                            $"What concentration (% by weight) is your {acid.AcidType} acid?"
                        )
                    )
                );
            }

            if (!isZero)
            {
                if (
                    !acid.ConcentrationBasis.HasValue
                    || acid.ConcentrationBasis.Value == AcidConcentrationBasis.Unknown
                )
                {
                    missingInputs.Add(
                        new CalculationDiagnostic(
                            DiagnosticCodes.MissingAcidConcentrationBasis,
                            DiagnosticSeverity.MissingInput,
                            $"{prefix}.{nameof(AcidAdditionInput.ConcentrationBasis)}",
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"ConcentrationBasis (MassFraction) is required for '{acid.AcidType}' acid and is never assumed silently."
                            ),
                            AllowedValues: allowedConcentrationBasisNames,
                            RecommendedQuestion: string.Create(
                                CultureInfo.InvariantCulture,
                                $"Is your {acid.AcidType} acid concentration specified as mass fraction (% w/w) or volume fraction (% v/v)?"
                            )
                        )
                    );
                }
                else if (acid.ConcentrationBasis.Value == AcidConcentrationBasis.VolumeFraction)
                {
                    string concLabel = acid.ConcentrationPercent.HasValue
                        ? string.Create(
                            CultureInfo.InvariantCulture,
                            $"{acid.ConcentrationPercent.Value:0.##}% v/v"
                        )
                        : "volume fraction (% v/v)";
                    missingInputs.Add(
                        new CalculationDiagnostic(
                            DiagnosticCodes.VolumeFractionRequiresMassEquivalent,
                            DiagnosticSeverity.MissingInput,
                            $"{prefix}.{nameof(AcidAdditionInput.ConcentrationBasis)}",
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"Acid '{acid.AcidType}' concentration ({concLabel}) is reported as volume fraction; provide a verified mass-fraction (% w/w) equivalent because volume fraction cannot be fed into the mass formula."
                            ),
                            ClarificationHint: "Provide the verified % w/w mass-fraction equivalent from the product specification.",
                            RecommendedQuestion: string.Create(
                                CultureInfo.InvariantCulture,
                                $"What is the verified mass-fraction (% w/w) equivalent of your {concLabel} {acid.AcidType} acid?"
                            )
                        )
                    );
                }

                if (
                    acid.VolumeMl.HasValue
                    && acid.VolumeMl.Value > 0m
                    && !acid.DensityGPerMl.HasValue
                )
                {
                    missingInputs.Add(
                        new CalculationDiagnostic(
                            DiagnosticCodes.MissingAcidDensity,
                            DiagnosticSeverity.MissingInput,
                            $"{prefix}.{nameof(AcidAdditionInput.DensityGPerMl)}",
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"DensityGPerMl (g/ml) is required for volume addition of '{acid.AcidType}' acid and is never estimated silently."
                            ),
                            ClarificationHint: "Provide the solution density in g/ml or supply the dose by mass (g).",
                            RecommendedQuestion: string.Create(
                                CultureInfo.InvariantCulture,
                                $"What is the density (in g/ml) of your {acid.AcidType} acid solution?"
                            )
                        )
                    );
                }
            }
        }
    }

    private static decimal?[] ExtractIonArray(WaterProfile profile)
    {
        return
        [
            profile.CaPpm,
            profile.MgPpm,
            profile.NaPpm,
            profile.ClPpm,
            profile.So4Ppm,
            profile.Hco3Ppm,
        ];
    }

    private static IonRange?[] ExtractTargetRanges(TargetWaterProfileRanges ranges)
    {
        return
        [
            ranges.CaPpm,
            ranges.MgPpm,
            ranges.NaPpm,
            ranges.ClPpm,
            ranges.So4Ppm,
            ranges.Hco3Ppm,
        ];
    }

    private static void AddFormulaIfMissing(List<FormulaMetadata> formulas, FormulaMetadata formula)
    {
        if (!formulas.Contains(formula))
        {
            formulas.Add(formula);
        }
    }

    private static CalculationResult<TData> BuildResult<TData>(
        CalculationStatus status,
        TData? data,
        List<FormulaMetadata> formulas,
        List<CalculationAssumption> assumptions,
        List<CalculationDiagnostic> errors,
        List<CalculationDiagnostic> missingInputs,
        List<CalculationDiagnostic> warnings
    )
    {
        return new CalculationResult<TData>(
            status,
            data,
            formulas,
            assumptions,
            errors,
            missingInputs,
            warnings
        );
    }

    private readonly record struct AcidEffect(
        decimal AcidMeqPerLiter,
        decimal NeutralizedHco3Ppm,
        decimal AddedSo4Ppm,
        decimal AddedClPpm
    );

    private readonly record struct StageEvaluation(
        decimal VolumeMl,
        decimal?[] FinalIons,
        decimal? NetHco3Equivalent,
        WaterStageResult Result,
        bool HasUnavailableMetrics
    );
}
