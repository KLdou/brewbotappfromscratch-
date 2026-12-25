using System.Globalization;
using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.WaterChemistry.Models.Queries;
using BrewBotApp.Application.WaterChemistry.Models.Results;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Volumes;
using BrewBotApp.BrewingCalculations.Water;

namespace BrewBotApp.Application.WaterChemistry.Queries;

public sealed class WaterCalculationQueries : IWaterCalculationQueries
{
    private static readonly SaltType[] defaultBrewingSalts =
    [
        SaltType.Gypsum,
        SaltType.CalciumChlorideDihydrate,
        SaltType.EpsomSalt,
        SaltType.BakingSoda,
        SaltType.TableSalt,
    ];

    private readonly IWaterCalculationReadRepository calculationRepository;
    private readonly IWaterProfileReadRepository profileReadRepository;
    private readonly IBeerStyleReadRepository styleReadRepository;
    private readonly IBrewVolumeAndEquipmentCalculator volumeCalculator;
    private readonly IWaterChemistryCalculator waterChemistryCalculator;
    private readonly IQueryAccessService accessService;
    private readonly TimeProvider timeProvider;

    public WaterCalculationQueries(
        IWaterCalculationReadRepository calculationRepository,
        IWaterProfileReadRepository profileReadRepository,
        IBeerStyleReadRepository styleReadRepository,
        IBrewVolumeAndEquipmentCalculator volumeCalculator,
        IWaterChemistryCalculator waterChemistryCalculator,
        IQueryAccessService accessService,
        TimeProvider timeProvider
    )
    {
        this.calculationRepository =
            calculationRepository ?? throw new ArgumentNullException(nameof(calculationRepository));
        this.profileReadRepository =
            profileReadRepository ?? throw new ArgumentNullException(nameof(profileReadRepository));
        this.styleReadRepository =
            styleReadRepository ?? throw new ArgumentNullException(nameof(styleReadRepository));
        this.volumeCalculator =
            volumeCalculator ?? throw new ArgumentNullException(nameof(volumeCalculator));
        this.waterChemistryCalculator =
            waterChemistryCalculator
            ?? throw new ArgumentNullException(nameof(waterChemistryCalculator));
        this.accessService =
            accessService ?? throw new ArgumentNullException(nameof(accessService));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<QueryResult<WaterVolumeCalculationResult>> CalculateWaterVolumesAsync(
        WaterVolumeCalculationQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<WaterVolumeCalculationResult>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<WaterVolumeCalculationResult>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        if (query.BrewPlanId.HasValue && query.BrewPlanId.Value == Guid.Empty)
        {
            return QueryResult<WaterVolumeCalculationResult>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "BrewPlanId")
            );
        }

        if (query.EquipmentId.HasValue && query.EquipmentId.Value == Guid.Empty)
        {
            return QueryResult<WaterVolumeCalculationResult>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "EquipmentId")
            );
        }

        if (query.TargetCheckpoint.HasValue && !Enum.IsDefined(query.TargetCheckpoint.Value))
        {
            return QueryResult<WaterVolumeCalculationResult>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "TargetCheckpoint")
            );
        }

        WaterPlanVolumeContext? planContext = null;
        if (query.BrewPlanId.HasValue)
        {
            planContext = await this.calculationRepository.GetPlanWaterVolumeContextAsync(
                access.UserId,
                query.BrewPlanId.Value,
                cancellationToken
            );
            if (planContext is null)
            {
                return QueryResult<WaterVolumeCalculationResult>.Failure(
                    new QueryError(QueryFailureKind.NotFound, "BrewPlan")
                );
            }
        }

        WaterEquipmentVolumeContext? equipmentContext = null;
        if (query.EquipmentId.HasValue)
        {
            equipmentContext = await this.calculationRepository.GetEquipmentVolumeContextAsync(
                access.UserId,
                query.EquipmentId.Value,
                cancellationToken
            );
            if (equipmentContext is null)
            {
                return QueryResult<WaterVolumeCalculationResult>.Failure(
                    new QueryError(QueryFailureKind.NotFound, "Equipment")
                );
            }
        }

        var resolvedCheckpoint =
            query.TargetCheckpoint
            ?? ParseVolumeCheckpoint(planContext?.TargetVolumeBasis)
            ?? VolumeCheckpoint.IntoFermenter;

        var resolvedTargetVolumeMl = query.TargetVolumeMl ?? planContext?.TargetVolumeMl;

        decimal? resolvedGrainMassG;
        List<string> skippedNonMassGrains = [];
        if (query.GrainMassG.HasValue)
        {
            resolvedGrainMassG = query.GrainMassG.Value;
        }
        else if (planContext is not null)
        {
            decimal sumG = 0m;
            foreach (var row in planContext.Grains)
            {
                var isGrainLike =
                    string.Equals(row.IngredientKind, "Malt", StringComparison.Ordinal)
                    || (
                        string.Equals(row.IngredientKind, "Adjunct", StringComparison.Ordinal)
                        && string.Equals(row.Stage, "Mash", StringComparison.Ordinal)
                    );
                if (!isGrainLike)
                {
                    continue;
                }

                if (string.Equals(row.Unit, "g", StringComparison.Ordinal))
                {
                    sumG += row.Amount;
                }
                else if (!skippedNonMassGrains.Contains(row.OriginalName, StringComparer.Ordinal))
                {
                    skippedNonMassGrains.Add(row.OriginalName);
                }
            }

            resolvedGrainMassG = sumG;
        }
        else
        {
            resolvedGrainMassG = null;
        }

        var kettleSnapshot = SelectKettleSnapshot(planContext?.EquipmentSnapshots);
        var mashSnapshot = SelectMashSnapshot(planContext?.EquipmentSnapshots);
        var fermenterSnapshot = SelectFermenterSnapshot(planContext?.EquipmentSnapshots);
        var resolvedEquipmentId = equipmentContext?.EquipmentId ?? kettleSnapshot?.EquipmentId;

        if (!resolvedTargetVolumeMl.HasValue || !resolvedGrainMassG.HasValue)
        {
            var missing = new List<CalculationDiagnostic>();
            if (!resolvedTargetVolumeMl.HasValue)
            {
                missing.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingVolumeCheckpoints,
                        DiagnosticSeverity.MissingInput,
                        nameof(WaterVolumeCalculationQuery.TargetVolumeMl),
                        "Target batch volume in ml is required (either directly or via BrewPlan.TargetVolumeMl).",
                        RecommendedQuestion: "What is your target batch volume in ml?"
                    )
                );
            }

            if (!resolvedGrainMassG.HasValue)
            {
                missing.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingWaterToGrainRatio,
                        DiagnosticSeverity.MissingInput,
                        nameof(WaterVolumeCalculationQuery.GrainMassG),
                        "Total grain mass in grams is required when no BrewPlan is provided.",
                        RecommendedQuestion: "What is the total mass of malt/grain in grams?"
                    )
                );
            }

            var unavailableResult = new CalculationResult<BrewVolumeData>(
                CalculationStatus.Unavailable,
                Data: null,
                FormulasUsed: [],
                Assumptions: [],
                Errors: [],
                MissingInputs: missing,
                Warnings: []
            );

            return QueryResult<WaterVolumeCalculationResult>.Success(
                new WaterVolumeCalculationResult(
                    planContext?.BrewPlanId,
                    planContext?.PlanRevisionId,
                    resolvedEquipmentId,
                    resolvedCheckpoint,
                    resolvedTargetVolumeMl,
                    resolvedGrainMassG,
                    skippedNonMassGrains,
                    unavailableResult
                )
            );
        }

        var equipmentProfile = BuildSanitizedEquipmentProfile(
            equipmentContext,
            kettleSnapshot,
            mashSnapshot,
            fermenterSnapshot
        );

        var isExplicitFermenter =
            equipmentContext is not null
            && string.Equals(equipmentContext.Kind, "Fermenter", StringComparison.Ordinal);
        var resolvedBoilOff =
            query.BoilOffMlPerHour
            ?? (!isExplicitFermenter ? equipmentContext?.BoilOffMlPerHour : null)
            ?? kettleSnapshot?.BoilOffMlPerHour;
        var resolvedBoilDuration = query.BoilDuration ?? planContext?.BoilDuration;

        var request = new ReverseWaterRequest(
            TargetCheckpoint: resolvedCheckpoint,
            TargetVolumeMl: resolvedTargetVolumeMl.Value,
            GrainMassG: resolvedGrainMassG.Value,
            WaterToGrainRatioMlPerG: query.WaterToGrainRatioMlPerG,
            ExplicitMashWaterMl: query.ExplicitMashWaterMl,
            MaltAbsorptionMlPerG: query.MaltAbsorptionMlPerG,
            BoilDuration: resolvedBoilDuration,
            BoilOffMlPerHour: resolvedBoilOff,
            MashTunDeadspaceMl: query.MashTunDeadspaceMl,
            HopAbsorptionMl: query.HopAbsorptionMl,
            KettleTrubLossMl: query.KettleTrubLossMl,
            FermenterTrubLossMl: query.FermenterTrubLossMl,
            ThermalShrinkagePercent: query.ThermalShrinkagePercent,
            EquipmentProfile: equipmentProfile,
            HeatingPowerWatts: query.HeatingPowerWatts,
            HeatingStartTempC: query.HeatingStartTempC,
            HeatingTargetTempC: query.HeatingTargetTempC,
            ThermalEfficiencyPercent: query.ThermalEfficiencyPercent
        );

        var calculation = this.volumeCalculator.CalculateReverseWaterRequirements(request);
        return QueryResult<WaterVolumeCalculationResult>.Success(
            new WaterVolumeCalculationResult(
                planContext?.BrewPlanId,
                planContext?.PlanRevisionId,
                resolvedEquipmentId,
                resolvedCheckpoint,
                resolvedTargetVolumeMl,
                resolvedGrainMassG,
                skippedNonMassGrains,
                calculation
            )
        );
    }

    public async Task<QueryResult<WaterStyleComparisonResult>> CompareWaterWithStyleAsync(
        WaterStyleComparisonQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<WaterStyleComparisonResult>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<WaterStyleComparisonResult>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        var sourceValidationError = ValidateProfileAndTargetSelection(
            query.WaterProfileId,
            query.SourceProfile,
            query.BeerStyleId,
            query.TargetRanges,
            requireTarget: true
        );
        if (sourceValidationError is not null)
        {
            return QueryResult<WaterStyleComparisonResult>.Failure(sourceValidationError);
        }

        var (profileDetails, profileError) = await this.ResolveWaterProfileAsync(
            access.UserId,
            query.WaterProfileId,
            query.IncludeArchivedProfile,
            cancellationToken
        );
        if (profileError is not null)
        {
            return QueryResult<WaterStyleComparisonResult>.Failure(profileError);
        }

        var (styleDetails, styleError) = await this.ResolveBeerStyleAsync(
            query.BeerStyleId,
            query.IncludeInactiveStyle,
            cancellationToken
        );
        if (styleError is not null)
        {
            return QueryResult<WaterStyleComparisonResult>.Failure(styleError);
        }

        var resolvedSourceProfile = profileDetails is not null
            ? WaterProfileChemistryEvaluator.ToCalculatorProfile(
                profileDetails.CaPpm,
                profileDetails.MgPpm,
                profileDetails.NaPpm,
                profileDetails.ClPpm,
                profileDetails.So4Ppm,
                profileDetails.Hco3Ppm,
                profileDetails.Ph
            )
            : query.SourceProfile;

        var resolvedTargetRanges = styleDetails is not null
            ? MapStyleWaterTargets(styleDetails.WaterTargets)
            : query.TargetRanges!;

        var hasAdditions =
            (query.SaltAdditions is { Count: > 0 }) || (query.AcidAdditions is { Count: > 0 });

        CalculationResult<WaterAdjustmentData>? treatmentPreview = null;
        CalculationResult<WaterStyleEvaluationData> evaluation;

        if (hasAdditions)
        {
            treatmentPreview = this.waterChemistryCalculator.CalculateWaterAdjustment(
                new WaterAdjustmentRequest(
                    SourceProfile: resolvedSourceProfile,
                    MashVolumeMl: query.WaterVolumeMl,
                    MashSalts: query.SaltAdditions,
                    MashAcids: query.AcidAdditions
                )
            );

            if (
                treatmentPreview.Status == CalculationStatus.InvalidInput
                || treatmentPreview.Data?.Mash is null
            )
            {
                evaluation = new CalculationResult<WaterStyleEvaluationData>(
                    treatmentPreview.Status == CalculationStatus.InvalidInput
                        ? CalculationStatus.InvalidInput
                        : CalculationStatus.Unavailable,
                    Data: null,
                    FormulasUsed: treatmentPreview.FormulasUsed,
                    Assumptions: treatmentPreview.Assumptions,
                    Errors: treatmentPreview.Errors,
                    MissingInputs: treatmentPreview.MissingInputs,
                    Warnings: treatmentPreview.Warnings
                );
            }
            else
            {
                evaluation = this.waterChemistryCalculator.EvaluateWaterProfileAgainstTarget(
                    new WaterStyleEvaluationRequest(
                        resolvedTargetRanges,
                        StageResult: treatmentPreview.Data.Mash
                    )
                );
            }
        }
        else
        {
            evaluation = this.waterChemistryCalculator.EvaluateWaterProfileAgainstTarget(
                new WaterStyleEvaluationRequest(
                    resolvedTargetRanges,
                    Profile: resolvedSourceProfile
                )
            );
        }

        return QueryResult<WaterStyleComparisonResult>.Success(
            new WaterStyleComparisonResult(
                profileDetails?.WaterProfileId,
                profileDetails?.Name,
                styleDetails?.BeerStyleId,
                styleDetails?.Code,
                styleDetails?.Name,
                resolvedSourceProfile,
                resolvedTargetRanges,
                treatmentPreview,
                evaluation
            )
        );
    }

    public async Task<QueryResult<WaterSaltCalculationResult>> CalculateSaltAdditionsAsync(
        WaterSaltCalculationQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<WaterSaltCalculationResult>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<WaterSaltCalculationResult>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        if (query.ExcludeBrewPlanId.HasValue && query.ExcludeBrewPlanId.Value == Guid.Empty)
        {
            return QueryResult<WaterSaltCalculationResult>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "ExcludeBrewPlanId")
            );
        }

        var sourceValidationError = ValidateProfileAndTargetSelection(
            query.WaterProfileId,
            query.SourceProfile,
            query.BeerStyleId,
            query.TargetRanges,
            requireTarget: true
        );
        if (sourceValidationError is not null)
        {
            return QueryResult<WaterSaltCalculationResult>.Failure(sourceValidationError);
        }

        var bindingError = ValidateInventorySaltBindings(query.InventorySaltBindings);
        if (bindingError is not null)
        {
            return QueryResult<WaterSaltCalculationResult>.Failure(bindingError);
        }

        var (profileDetails, profileError) = await this.ResolveWaterProfileAsync(
            access.UserId,
            query.WaterProfileId,
            query.IncludeArchivedProfile,
            cancellationToken
        );
        if (profileError is not null)
        {
            return QueryResult<WaterSaltCalculationResult>.Failure(profileError);
        }

        var (styleDetails, styleError) = await this.ResolveBeerStyleAsync(
            query.BeerStyleId,
            query.IncludeInactiveStyle,
            cancellationToken
        );
        if (styleError is not null)
        {
            return QueryResult<WaterSaltCalculationResult>.Failure(styleError);
        }

        var resolvedSourceProfile = profileDetails is not null
            ? WaterProfileChemistryEvaluator.ToCalculatorProfile(
                profileDetails.CaPpm,
                profileDetails.MgPpm,
                profileDetails.NaPpm,
                profileDetails.ClPpm,
                profileDetails.So4Ppm,
                profileDetails.Hco3Ppm,
                profileDetails.Ph
            )
            : query.SourceProfile;

        var resolvedTargetRanges = styleDetails is not null
            ? MapStyleWaterTargets(styleDetails.WaterTargets)
            : query.TargetRanges!;

        IReadOnlyList<WaterSaltInventoryAvailability> availability = [];
        IReadOnlyList<WaterSaltInventoryIssue> issues = [];

        if (query.UseInventoryStock || query.InventorySaltBindings is { Count: > 0 })
        {
            var explicitPackageIds = query
                .InventorySaltBindings?.Where(b => b.InventoryItemId.HasValue)
                .Select(b => b.InventoryItemId!.Value)
                .Distinct()
                .ToArray();
            var explicitCanonicalIds = query
                .InventorySaltBindings?.Where(b => b.CanonicalIngredientId.HasValue)
                .Select(b => b.CanonicalIngredientId!.Value)
                .Distinct()
                .ToArray();

            var packages = await this.calculationRepository.ListWaterSaltInventoryPackagesAsync(
                access.UserId,
                explicitPackageIds,
                explicitCanonicalIds,
                cancellationToken
            );

            var canonicalIdsForReservations = packages
                .Where(p => p.CanonicalIngredientId.HasValue)
                .Select(p => p.CanonicalIngredientId!.Value)
                .Distinct()
                .ToArray();
            var packageIdsForReservations = packages
                .Select(p => p.InventoryItemId)
                .Distinct()
                .ToArray();

            var reservations =
                packages.Count == 0
                    ? []
                    : await this.calculationRepository.ListActiveSaltReservationsAsync(
                        access.UserId,
                        canonicalIdsForReservations,
                        packageIdsForReservations,
                        query.ExcludeBrewPlanId,
                        cancellationToken
                    );

            var todayUtc = DateOnly.FromDateTime(this.timeProvider.GetUtcNow().UtcDateTime);
            (availability, issues) = WaterSaltInventoryClassifier.ClassifyAndComputeAvailability(
                packages,
                reservations,
                query.InventorySaltBindings,
                query.IncludeExpiredStock,
                todayUtc
            );
        }

        IReadOnlyList<SaltType> resolvedAllowedSalts;
        Dictionary<SaltType, decimal>? resolvedMaxMasses = null;

        if (query.UseInventoryStock)
        {
            var freeBySalt = availability.ToDictionary(a => a.SaltType, a => a.FreeAvailableG);

            if (query.AllowedSalts is not null)
            {
                resolvedAllowedSalts = query.AllowedSalts;
            }
            else
            {
                resolvedAllowedSalts = availability
                    .Where(a => a.FreeAvailableG > 0m)
                    .Select(a => a.SaltType)
                    .ToList();
            }

            if (
                resolvedAllowedSalts.Count == 0
                && query.AllowedSalts is null
                && query.WaterVolumeMl > 0m
                && Enum.IsDefined(query.Stage)
                && IsValidSourceProfileBounds(resolvedSourceProfile)
                && !HasNegativeExplicitMass(query.ExplicitMaxSaltMassesG)
            )
            {
                var missing = new List<CalculationDiagnostic>();
                if (IsUnknownSourceProfile(resolvedSourceProfile))
                {
                    missing.Add(
                        new CalculationDiagnostic(
                            DiagnosticCodes.UnknownWaterSource,
                            DiagnosticSeverity.MissingInput,
                            nameof(WaterSaltCalculationQuery.SourceProfile),
                            "Source water chemical ion composition is unknown."
                        )
                    );
                }

                missing.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.SaltInventoryLimitReached,
                        DiagnosticSeverity.MissingInput,
                        nameof(WaterSaltCalculationQuery.UseInventoryStock),
                        "No usable classified brewing salts with free stock were found in inventory.",
                        RecommendedQuestion: "Do you want to run the salt solver without inventory limits or bind specific salt packages?"
                    )
                );

                var sourceStatus = EvaluateWaterSourceStatus(resolvedSourceProfile);
                var unavailable = new CalculationResult<SaltDosageSolverData>(
                    CalculationStatus.Unavailable,
                    Data: new SaltDosageSolverData(sourceStatus, [], null, false, []),
                    FormulasUsed: [],
                    Assumptions: [],
                    Errors: [],
                    MissingInputs: missing,
                    Warnings: []
                );

                return QueryResult<WaterSaltCalculationResult>.Success(
                    new WaterSaltCalculationResult(
                        profileDetails?.WaterProfileId,
                        profileDetails?.Name,
                        styleDetails?.BeerStyleId,
                        styleDetails?.Code,
                        styleDetails?.Name,
                        query.Stage,
                        query.WaterVolumeMl,
                        InventoryStockApplied: true,
                        availability,
                        issues,
                        unavailable
                    )
                );
            }

            if (resolvedAllowedSalts.Count == 0 && query.AllowedSalts is null)
            {
                resolvedAllowedSalts = [SaltType.Gypsum];
            }

            resolvedMaxMasses = new Dictionary<SaltType, decimal>();
            foreach (var salt in resolvedAllowedSalts)
            {
                var inventoryCap = freeBySalt.GetValueOrDefault(salt, 0m);
                if (
                    query.ExplicitMaxSaltMassesG is not null
                    && query.ExplicitMaxSaltMassesG.TryGetValue(salt, out var explicitCap)
                )
                {
                    resolvedMaxMasses[salt] =
                        explicitCap < 0m ? explicitCap : Math.Min(inventoryCap, explicitCap);
                }
                else
                {
                    resolvedMaxMasses[salt] = inventoryCap;
                }
            }

            if (query.ExplicitMaxSaltMassesG is not null)
            {
                foreach (var entry in query.ExplicitMaxSaltMassesG)
                {
                    if (!resolvedMaxMasses.ContainsKey(entry.Key))
                    {
                        resolvedMaxMasses[entry.Key] = entry.Value;
                    }
                }
            }
        }
        else
        {
            resolvedAllowedSalts = query.AllowedSalts ?? defaultBrewingSalts;
            if (query.ExplicitMaxSaltMassesG is not null)
            {
                resolvedMaxMasses = new Dictionary<SaltType, decimal>(query.ExplicitMaxSaltMassesG);
            }
        }

        var solverRequest = new SaltDosageSolverRequest(
            WaterVolumeMl: query.WaterVolumeMl,
            SourceProfile: resolvedSourceProfile,
            TargetRanges: resolvedTargetRanges,
            AllowedSalts: resolvedAllowedSalts,
            Stage: query.Stage,
            MaxSaltMassesG: resolvedMaxMasses
        );

        var calculation = this.waterChemistryCalculator.SolveSaltAdditionsForTargetRange(
            solverRequest
        );
        return QueryResult<WaterSaltCalculationResult>.Success(
            new WaterSaltCalculationResult(
                profileDetails?.WaterProfileId,
                profileDetails?.Name,
                styleDetails?.BeerStyleId,
                styleDetails?.Code,
                styleDetails?.Name,
                query.Stage,
                query.WaterVolumeMl,
                query.UseInventoryStock,
                availability,
                issues,
                calculation
            )
        );
    }

    public async Task<QueryResult<MashPhPredictionResult>> PredictMashPhAsync(
        MashPhPredictionQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<MashPhPredictionResult>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<MashPhPredictionResult>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        if (query.BrewPlanId.HasValue && query.BrewPlanId.Value == Guid.Empty)
        {
            return QueryResult<MashPhPredictionResult>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "BrewPlanId")
            );
        }

        if (query.WaterProfileId.HasValue && query.WaterProfileId.Value == Guid.Empty)
        {
            return QueryResult<MashPhPredictionResult>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "WaterProfileId")
            );
        }

        if (query.WaterProfileId.HasValue && query.SourceProfile is not null)
        {
            return QueryResult<MashPhPredictionResult>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "SourceProfile")
            );
        }

        var (profileDetails, profileError) = await this.ResolveWaterProfileAsync(
            access.UserId,
            query.WaterProfileId,
            query.IncludeArchivedProfile,
            cancellationToken
        );
        if (profileError is not null)
        {
            return QueryResult<MashPhPredictionResult>.Failure(profileError);
        }

        WaterPlanMashPhContext? planContext = null;
        if (query.BrewPlanId.HasValue)
        {
            planContext = await this.calculationRepository.GetPlanMashPhContextAsync(
                access.UserId,
                query.BrewPlanId.Value,
                cancellationToken
            );
            if (planContext is null)
            {
                return QueryResult<MashPhPredictionResult>.Failure(
                    new QueryError(QueryFailureKind.NotFound, "BrewPlan")
                );
            }
        }

        WaterProfile? resolvedSourceProfile;
        string? resolvedWaterProfileName = profileDetails?.Name;

        if (profileDetails is not null)
        {
            resolvedSourceProfile = WaterProfileChemistryEvaluator.ToCalculatorProfile(
                profileDetails.CaPpm,
                profileDetails.MgPpm,
                profileDetails.NaPpm,
                profileDetails.ClPpm,
                profileDetails.So4Ppm,
                profileDetails.Hco3Ppm,
                profileDetails.Ph
            );
        }
        else if (query.SourceProfile is not null)
        {
            resolvedSourceProfile = query.SourceProfile;
        }
        else if (planContext is not null)
        {
            resolvedWaterProfileName = planContext.MashSourceName;
            resolvedSourceProfile = WaterProfileChemistryEvaluator.ToCalculatorProfile(
                planContext.MashSourceCaPpm,
                planContext.MashSourceMgPpm,
                planContext.MashSourceNaPpm,
                planContext.MashSourceClPpm,
                planContext.MashSourceSo4Ppm,
                planContext.MashSourceHco3Ppm,
                planContext.MashSourcePh
            );
        }
        else
        {
            resolvedSourceProfile = null;
        }

        var resolvedMashVolumeMl = query.MashVolumeMl ?? planContext?.MashVolumeMl;

        IReadOnlyList<MashGrainPhInput>? resolvedGrains;
        List<string> skippedNonMassMalts = [];
        if (query.Grains is not null)
        {
            resolvedGrains = query.Grains;
        }
        else if (planContext is not null)
        {
            var mappedMalts = new List<MashGrainPhInput>();
            foreach (var malt in planContext.Malts)
            {
                if (string.Equals(malt.Unit, "g", StringComparison.Ordinal))
                {
                    mappedMalts.Add(
                        new MashGrainPhInput(
                            malt.IngredientId.ToString("D"),
                            malt.OriginalName,
                            malt.Amount,
                            DistilledWaterPh: null,
                            BufferingCapacityMeqPerKgPerPh: null
                        )
                    );
                }
                else if (!skippedNonMassMalts.Contains(malt.OriginalName, StringComparer.Ordinal))
                {
                    skippedNonMassMalts.Add(malt.OriginalName);
                }
            }

            resolvedGrains = mappedMalts;
        }
        else
        {
            resolvedGrains = null;
        }

        if (
            (!resolvedMashVolumeMl.HasValue || resolvedGrains is null || resolvedGrains.Count == 0)
            && (!resolvedMashVolumeMl.HasValue || resolvedMashVolumeMl.Value > 0m)
            && IsValidSourceProfileBounds(resolvedSourceProfile)
            && IsValidDefaultBuffering(query.DefaultBufferingCapacityMeqPerKgPerPh)
        )
        {
            var missing = new List<CalculationDiagnostic>();
            if (IsUnknownSourceProfile(resolvedSourceProfile))
            {
                missing.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.UnknownWaterSource,
                        DiagnosticSeverity.MissingInput,
                        nameof(MashPhPredictionQuery.SourceProfile),
                        "Source water chemical ion composition is unknown; mash pH cannot be predicted."
                    )
                );
            }

            if (!resolvedMashVolumeMl.HasValue)
            {
                missing.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingWaterVolume,
                        DiagnosticSeverity.MissingInput,
                        nameof(MashPhPredictionQuery.MashVolumeMl),
                        "Mash water volume in ml is required to predict mash pH.",
                        RecommendedQuestion: "What is your mash water volume in ml?"
                    )
                );
            }

            if (resolvedGrains is null || resolvedGrains.Count == 0)
            {
                var skippedSuffix =
                    skippedNonMassMalts.Count > 0
                        ? $" Non-gram plan malts were excluded: {string.Join(", ", skippedNonMassMalts)}."
                        : string.Empty;
                missing.Add(
                    new CalculationDiagnostic(
                        DiagnosticCodes.MissingGrainDistilledWaterPh,
                        DiagnosticSeverity.MissingInput,
                        nameof(MashPhPredictionQuery.Grains),
                        $"At least one gram-measured malt with distilled-water mash pH is required to predict mash pH.{skippedSuffix}",
                        RecommendedQuestion: "Which malts (with masses in grams and distilled-water pH) are in the mash?"
                    )
                );
            }
            else
            {
                for (var i = 0; i < resolvedGrains.Count; i++)
                {
                    var grain = resolvedGrains[i];
                    if (grain.MassG <= 0m)
                    {
                        continue;
                    }

                    var targetId = string.IsNullOrWhiteSpace(grain.Id)
                        ? string.Create(CultureInfo.InvariantCulture, $"Grains[{i}]")
                        : grain.Id;
                    if (!grain.DistilledWaterPh.HasValue)
                    {
                        missing.Add(
                            new CalculationDiagnostic(
                                DiagnosticCodes.MissingGrainDistilledWaterPh,
                                DiagnosticSeverity.MissingInput,
                                $"Grains[{i}].{nameof(MashGrainPhInput.DistilledWaterPh)}",
                                string.Create(
                                    CultureInfo.InvariantCulture,
                                    $"DistilledWaterPh is missing for grain '{grain.Name}' ({targetId}) and is never assumed silently."
                                ),
                                TargetId: targetId
                            )
                        );
                    }

                    if (
                        !grain.BufferingCapacityMeqPerKgPerPh.HasValue
                        && !query.DefaultBufferingCapacityMeqPerKgPerPh.HasValue
                    )
                    {
                        missing.Add(
                            new CalculationDiagnostic(
                                DiagnosticCodes.MissingGrainBufferingCapacity,
                                DiagnosticSeverity.MissingInput,
                                $"Grains[{i}].{nameof(MashGrainPhInput.BufferingCapacityMeqPerKgPerPh)}",
                                string.Create(
                                    CultureInfo.InvariantCulture,
                                    $"BufferingCapacityMeqPerKgPerPh is missing for grain '{grain.Name}' ({targetId}) and no DefaultBufferingCapacityMeqPerKgPerPh policy was supplied."
                                ),
                                TargetId: targetId
                            )
                        );
                    }
                }
            }

            var unavailable = new CalculationResult<MashPhPredictionData>(
                CalculationStatus.Unavailable,
                Data: null,
                FormulasUsed: [],
                Assumptions: [],
                Errors: [],
                MissingInputs: missing,
                Warnings: []
            );

            return QueryResult<MashPhPredictionResult>.Success(
                new MashPhPredictionResult(
                    planContext?.BrewPlanId,
                    planContext?.PlanRevisionId,
                    profileDetails?.WaterProfileId,
                    resolvedWaterProfileName,
                    resolvedMashVolumeMl,
                    unavailable
                )
            );
        }

        var predictionRequest = new MashPhPredictionRequest(
            SourceProfile: resolvedSourceProfile,
            MashVolumeMl: resolvedMashVolumeMl ?? 0m,
            Grains: resolvedGrains ?? [],
            MashSalts: query.MashSalts,
            MashAcids: query.MashAcids,
            DefaultBufferingCapacityMeqPerKgPerPh: query.DefaultBufferingCapacityMeqPerKgPerPh
        );

        var calculation = this.waterChemistryCalculator.PredictMashPh(predictionRequest);
        return QueryResult<MashPhPredictionResult>.Success(
            new MashPhPredictionResult(
                planContext?.BrewPlanId,
                planContext?.PlanRevisionId,
                profileDetails?.WaterProfileId,
                resolvedWaterProfileName,
                resolvedMashVolumeMl,
                calculation
            )
        );
    }

    private async Task<(WaterProfileDetails? Details, QueryError? Error)> ResolveWaterProfileAsync(
        Guid ownerId,
        Guid? waterProfileId,
        bool includeArchived,
        CancellationToken cancellationToken
    )
    {
        if (!waterProfileId.HasValue)
        {
            return (null, null);
        }

        var details = await this.profileReadRepository.GetProfileDetailsAsync(
            ownerId,
            waterProfileId.Value,
            includeArchived,
            cancellationToken
        );

        return details is null
            ? (null, new QueryError(QueryFailureKind.NotFound, "WaterProfile"))
            : (details, null);
    }

    private async Task<(BeerStyleDetails? Details, QueryError? Error)> ResolveBeerStyleAsync(
        Guid? beerStyleId,
        bool includeInactive,
        CancellationToken cancellationToken
    )
    {
        if (!beerStyleId.HasValue)
        {
            return (null, null);
        }

        var details = await this.styleReadRepository.GetStyleDetailsAsync(
            beerStyleId.Value,
            includeInactive,
            cancellationToken
        );

        return details is null
            ? (null, new QueryError(QueryFailureKind.NotFound, "BeerStyle"))
            : (details, null);
    }

    private static QueryError? ValidateProfileAndTargetSelection(
        Guid? waterProfileId,
        WaterProfile? sourceProfile,
        Guid? beerStyleId,
        TargetWaterProfileRanges? targetRanges,
        bool requireTarget
    )
    {
        if (waterProfileId.HasValue && waterProfileId.Value == Guid.Empty)
        {
            return new QueryError(QueryFailureKind.InvalidRequest, "WaterProfileId");
        }

        if (waterProfileId.HasValue && sourceProfile is not null)
        {
            return new QueryError(QueryFailureKind.InvalidRequest, "SourceProfile");
        }

        if (beerStyleId.HasValue && beerStyleId.Value == Guid.Empty)
        {
            return new QueryError(QueryFailureKind.InvalidRequest, "BeerStyleId");
        }

        if (beerStyleId.HasValue && targetRanges is not null)
        {
            return new QueryError(QueryFailureKind.InvalidRequest, "TargetRanges");
        }

        if (requireTarget && !beerStyleId.HasValue && targetRanges is null)
        {
            return new QueryError(QueryFailureKind.InvalidRequest, "BeerStyleId");
        }

        return null;
    }

    private static QueryError? ValidateInventorySaltBindings(
        IReadOnlyList<WaterSaltInventoryBinding>? bindings
    )
    {
        if (bindings is null || bindings.Count == 0)
        {
            return null;
        }

        var seenItems = new HashSet<Guid>();
        var seenCanonicals = new HashSet<Guid>();

        foreach (var binding in bindings)
        {
            if (binding is null || !Enum.IsDefined(binding.SaltType))
            {
                return new QueryError(QueryFailureKind.InvalidRequest, "InventorySaltBindings");
            }

            if (
                (binding.InventoryItemId.HasValue && binding.InventoryItemId.Value == Guid.Empty)
                || (
                    binding.CanonicalIngredientId.HasValue
                    && binding.CanonicalIngredientId.Value == Guid.Empty
                )
                || (binding.InventoryItemId.HasValue && binding.CanonicalIngredientId.HasValue)
                || (!binding.InventoryItemId.HasValue && !binding.CanonicalIngredientId.HasValue)
            )
            {
                return new QueryError(QueryFailureKind.InvalidRequest, "InventorySaltBindings");
            }

            if (binding.InventoryItemId.HasValue && !seenItems.Add(binding.InventoryItemId.Value))
            {
                return new QueryError(QueryFailureKind.InvalidRequest, "InventorySaltBindings");
            }

            if (
                !binding.InventoryItemId.HasValue
                && binding.CanonicalIngredientId.HasValue
                && !seenCanonicals.Add(binding.CanonicalIngredientId.Value)
            )
            {
                return new QueryError(QueryFailureKind.InvalidRequest, "InventorySaltBindings");
            }
        }

        return null;
    }

    private static TargetWaterProfileRanges MapStyleWaterTargets(BeerStyleWaterTargets targets) =>
        new(
            CaPpm: MapIonRange(targets.CalciumPpm),
            MgPpm: MapIonRange(targets.MagnesiumPpm),
            NaPpm: MapIonRange(targets.SodiumPpm),
            ClPpm: MapIonRange(targets.ChloridePpm),
            So4Ppm: MapIonRange(targets.SulfatePpm),
            Hco3Ppm: MapIonRange(targets.BicarbonatePpm),
            ChlorideSulfatePreference: ParsePreference(targets.ChlorideSulfatePreference)
        );

    private static IonRange? MapIonRange(BeerStyleRange range)
    {
        if (!range.Min.HasValue && !range.Max.HasValue)
        {
            return null;
        }

        return new IonRange(range.Min ?? 0m, range.Max ?? WaterProfileValidation.MaxIonPpm);
    }

    private static ChlorideSulfatePreference? ParsePreference(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        return
            Enum.TryParse<ChlorideSulfatePreference>(raw, ignoreCase: true, out var parsed)
            && Enum.IsDefined(parsed)
            ? parsed
            : null;
    }

    private static VolumeCheckpoint? ParseVolumeCheckpoint(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        return
            Enum.TryParse<VolumeCheckpoint>(raw, ignoreCase: true, out var parsed)
            && Enum.IsDefined(parsed)
            ? parsed
            : null;
    }

    private static bool IsUnknownSourceProfile(WaterProfile? profile) =>
        EvaluateWaterSourceStatus(profile) == WaterSourceStatus.UnknownSource;

    private static WaterSourceStatus EvaluateWaterSourceStatus(WaterProfile? profile) =>
        profile is null
            ? WaterSourceStatus.UnknownSource
            : WaterProfileChemistryEvaluator
                .Evaluate(
                    profile.CaPpm,
                    profile.MgPpm,
                    profile.NaPpm,
                    profile.ClPpm,
                    profile.So4Ppm,
                    profile.Hco3Ppm,
                    profile.Ph
                )
                .ChemistryStatus;

    private static bool IsValidSourceProfileBounds(WaterProfile? profile)
    {
        if (profile is null)
        {
            return true;
        }

        return (
                !profile.CaPpm.HasValue
                || (
                    profile.CaPpm.Value >= 0m
                    && profile.CaPpm.Value <= WaterProfileValidation.MaxIonPpm
                )
            )
            && (
                !profile.MgPpm.HasValue
                || (
                    profile.MgPpm.Value >= 0m
                    && profile.MgPpm.Value <= WaterProfileValidation.MaxIonPpm
                )
            )
            && (
                !profile.NaPpm.HasValue
                || (
                    profile.NaPpm.Value >= 0m
                    && profile.NaPpm.Value <= WaterProfileValidation.MaxIonPpm
                )
            )
            && (
                !profile.ClPpm.HasValue
                || (
                    profile.ClPpm.Value >= 0m
                    && profile.ClPpm.Value <= WaterProfileValidation.MaxIonPpm
                )
            )
            && (
                !profile.So4Ppm.HasValue
                || (
                    profile.So4Ppm.Value >= 0m
                    && profile.So4Ppm.Value <= WaterProfileValidation.MaxIonPpm
                )
            )
            && (
                !profile.Hco3Ppm.HasValue
                || (
                    profile.Hco3Ppm.Value >= 0m
                    && profile.Hco3Ppm.Value <= WaterProfileValidation.MaxIonPpm
                )
            )
            && (
                !profile.Ph.HasValue
                || (profile.Ph.Value >= 0m && profile.Ph.Value <= WaterProfileValidation.MaxPh)
            );
    }

    private static bool HasNegativeExplicitMass(
        IReadOnlyDictionary<SaltType, decimal>? explicitMaxSaltMassesG
    )
    {
        if (explicitMaxSaltMassesG is null)
        {
            return false;
        }

        foreach (var entry in explicitMaxSaltMassesG)
        {
            if (entry.Value < 0m)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsValidDefaultBuffering(decimal? value) =>
        !value.HasValue || (value.Value > 0m && value.Value <= 200m);

    private static WaterPlanEquipmentVolumeSnapshot? SelectKettleSnapshot(
        IReadOnlyList<WaterPlanEquipmentVolumeSnapshot>? snapshots
    )
    {
        if (snapshots is null || snapshots.Count == 0)
        {
            return null;
        }

        return snapshots.FirstOrDefault(s =>
                IsKettleRole(s.Role)
                && (s.WorkingMaxMl.HasValue || s.CapacityMl.HasValue || s.BoilOffMlPerHour.HasValue)
            )
            ?? snapshots.FirstOrDefault(s => IsKettleRole(s.Role))
            ?? snapshots.FirstOrDefault(s =>
                IsMashRole(s.Role) && (s.WorkingMaxMl.HasValue || s.CapacityMl.HasValue)
            )
            ?? snapshots.FirstOrDefault(s => IsMashRole(s.Role));
    }

    private static WaterPlanEquipmentVolumeSnapshot? SelectMashSnapshot(
        IReadOnlyList<WaterPlanEquipmentVolumeSnapshot>? snapshots
    )
    {
        if (snapshots is null || snapshots.Count == 0)
        {
            return null;
        }

        return snapshots.FirstOrDefault(s =>
                IsMashRole(s.Role) && (s.WorkingMaxMl.HasValue || s.CapacityMl.HasValue)
            ) ?? snapshots.FirstOrDefault(s => IsMashRole(s.Role));
    }

    private static WaterPlanEquipmentVolumeSnapshot? SelectFermenterSnapshot(
        IReadOnlyList<WaterPlanEquipmentVolumeSnapshot>? snapshots
    )
    {
        if (snapshots is null || snapshots.Count == 0)
        {
            return null;
        }

        return snapshots.FirstOrDefault(s =>
                IsFermenterRole(s.Role)
                && (
                    s.FermentationMaxMl.HasValue || s.WorkingMaxMl.HasValue || s.CapacityMl.HasValue
                )
            ) ?? snapshots.FirstOrDefault(s => IsFermenterRole(s.Role));
    }

    private static bool IsKettleRole(string role) =>
        string.Equals(role, "Boil", StringComparison.OrdinalIgnoreCase)
        || string.Equals(role, "Kettle", StringComparison.OrdinalIgnoreCase);

    private static bool IsMashRole(string role) =>
        string.Equals(role, "Mash", StringComparison.OrdinalIgnoreCase)
        || string.Equals(role, "MashTun", StringComparison.OrdinalIgnoreCase);

    private static bool IsFermenterRole(string role) =>
        string.Equals(role, "Ferment", StringComparison.OrdinalIgnoreCase)
        || string.Equals(role, "Fermenter", StringComparison.OrdinalIgnoreCase);

    private static EquipmentProfile? BuildSanitizedEquipmentProfile(
        WaterEquipmentVolumeContext? explicitEquipment,
        WaterPlanEquipmentVolumeSnapshot? kettleSnapshot,
        WaterPlanEquipmentVolumeSnapshot? mashSnapshot,
        WaterPlanEquipmentVolumeSnapshot? fermenterSnapshot
    )
    {
        var isExplicitFermenter =
            explicitEquipment is not null
            && string.Equals(explicitEquipment.Kind, "Fermenter", StringComparison.Ordinal);
        var kettleSource = !isExplicitFermenter ? explicitEquipment : null;

        decimal? rawMin = kettleSource is not null
            ? kettleSource.WorkingMinMl
            : kettleSnapshot?.WorkingMinMl;
        decimal? rawRec = kettleSource?.WorkingRecommendedMl;
        decimal? rawMax = kettleSource is not null
            ? (kettleSource.WorkingMaxMl ?? kettleSource.CapacityMl)
            : (kettleSnapshot?.WorkingMaxMl ?? kettleSnapshot?.CapacityMl);
        decimal? rawMashMax = kettleSource is not null
            ? (kettleSource.WorkingMaxMl ?? kettleSource.CapacityMl)
            : (
                mashSnapshot?.WorkingMaxMl
                ?? mashSnapshot?.CapacityMl
                ?? kettleSnapshot?.WorkingMaxMl
                ?? kettleSnapshot?.CapacityMl
            );
        decimal? rawFermMax = explicitEquipment is not null
            ? (
                isExplicitFermenter
                    ? (
                        explicitEquipment.FermentationMaxMl
                        ?? explicitEquipment.WorkingMaxMl
                        ?? explicitEquipment.CapacityMl
                    )
                    : (
                        explicitEquipment.FermentationMaxMl
                        ?? fermenterSnapshot?.FermentationMaxMl
                        ?? fermenterSnapshot?.WorkingMaxMl
                        ?? fermenterSnapshot?.CapacityMl
                    )
            )
            : (
                fermenterSnapshot?.FermentationMaxMl
                ?? fermenterSnapshot?.WorkingMaxMl
                ?? fermenterSnapshot?.CapacityMl
                ?? kettleSnapshot?.FermentationMaxMl
            );

        var minWorking = rawMin is > 0m ? rawMin : null;
        var maxWorking = rawMax is > 0m ? rawMax : null;
        var maxMashTun = rawMashMax is > 0m ? rawMashMax : null;
        var maxFermenter = rawFermMax is > 0m ? rawFermMax : null;

        if (minWorking.HasValue && maxWorking.HasValue && minWorking.Value > maxWorking.Value)
        {
            minWorking = null;
        }

        var recommendedWorking = rawRec is > 0m ? rawRec : null;
        if (
            recommendedWorking.HasValue
            && (
                (minWorking.HasValue && recommendedWorking.Value < minWorking.Value)
                || (maxWorking.HasValue && recommendedWorking.Value > maxWorking.Value)
            )
        )
        {
            recommendedWorking = null;
        }

        if (
            !minWorking.HasValue
            && !recommendedWorking.HasValue
            && !maxWorking.HasValue
            && !maxMashTun.HasValue
            && !maxFermenter.HasValue
        )
        {
            return null;
        }

        return new EquipmentProfile(
            MinimumWorkingMl: minWorking,
            RecommendedWorkingMl: recommendedWorking,
            MaximumWorkingMl: maxWorking,
            MaximumMashTunMl: maxMashTun,
            MaximumFermentationMl: maxFermenter
        );
    }
}
