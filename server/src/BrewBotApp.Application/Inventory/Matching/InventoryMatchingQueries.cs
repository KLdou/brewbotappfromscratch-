using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory.Freshness;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.BrewingCalculations.Recipes;

namespace BrewBotApp.Application.Inventory.Matching;

public sealed class InventoryMatchingQueries : IInventoryMatchingQueries
{
    private const decimal maxNumeric18Scale6 = 999999999999.999999m;
    private const decimal maxPercent = 100m;
    private const decimal minBoilGravitySg = 0.980m;
    private const decimal maxBoilGravitySg = 1.250m;
    private const int maxSubstitutesLimit = 50;

    private static readonly Dictionary<string, string> allowedUnits = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["g"] = "g",
        ["ml"] = "ml",
        ["each"] = "each",
    };

    private static readonly Dictionary<string, string> allowedExtractBases = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["AsIs"] = "AsIs",
        ["DryBasis"] = "DryBasis",
        ["Unknown"] = "Unknown",
    };

    private static readonly Dictionary<string, string> allowedConcentrationBases = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["MassFraction"] = "MassFraction",
        ["VolumeFraction"] = "VolumeFraction",
        ["Unknown"] = "Unknown",
    };

    private static readonly Dictionary<string, string> allowedGrainStates = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["Whole"] = "Whole",
        ["Milled"] = "Milled",
    };

    private readonly IInventoryMatchingRepository matchingRepository;
    private readonly ICanonicalHierarchyRepository hierarchyRepository;
    private readonly IBrewRecipeAndBatchCalculator recipeCalculator;
    private readonly IQueryAccessService accessService;
    private readonly TimeProvider timeProvider;

    public InventoryMatchingQueries(
        IInventoryMatchingRepository matchingRepository,
        ICanonicalHierarchyRepository hierarchyRepository,
        IBrewRecipeAndBatchCalculator recipeCalculator,
        IQueryAccessService accessService,
        TimeProvider timeProvider
    )
    {
        this.matchingRepository =
            matchingRepository ?? throw new ArgumentNullException(nameof(matchingRepository));
        this.hierarchyRepository =
            hierarchyRepository ?? throw new ArgumentNullException(nameof(hierarchyRepository));
        this.recipeCalculator =
            recipeCalculator ?? throw new ArgumentNullException(nameof(recipeCalculator));
        this.accessService =
            accessService ?? throw new ArgumentNullException(nameof(accessService));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<QueryResult<InventoryPackageMatchResult>> MatchPackagesAsync(
        InventoryPackageMatchQuery query,
        CancellationToken cancellationToken = default
    )
    {
        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<InventoryPackageMatchResult>.Failure(access.Error);
        }

        var (normalizedQuery, validationError) = ValidateAndNormalize(query);
        if (validationError is not null)
        {
            return QueryResult<InventoryPackageMatchResult>.Failure(validationError);
        }

        var target = await this.matchingRepository.GetCanonicalIngredientAsync(
            normalizedQuery!.CanonicalIngredientId,
            cancellationToken
        );
        if (target is null)
        {
            return QueryResult<InventoryPackageMatchResult>.Failure(
                new QueryError(
                    QueryFailureKind.NotFound,
                    nameof(InventoryPackageMatchQuery.CanonicalIngredientId)
                )
            );
        }

        DateOnly asOfDate;
        if (normalizedQuery.AsOfDate is DateOnly explicitAsOfDate)
        {
            asOfDate = explicitAsOfDate;
        }
        else
        {
            var timeZone = await this.matchingRepository.GetOwnerTimeZoneAsync(
                access.UserId,
                cancellationToken
            );
            asOfDate = InventoryOwnerDateResolver.ResolveLocalDate(
                this.timeProvider.GetUtcNow(),
                timeZone
            );
        }

        var samePackages = await this.matchingRepository.ListCanonicalPackagesAsync(
            access.UserId,
            target.Id,
            normalizedQuery.Unit,
            cancellationToken
        );

        IReadOnlyList<InventoryMatchingReservationRecord> sameReservations = [];
        if (samePackages.Count > 0)
        {
            var samePackageIds = samePackages.Select(x => x.Details.Package.Id).ToArray();
            sameReservations =
                await this.matchingRepository.ListActiveReservationsForCanonicalsAsync(
                    access.UserId,
                    [target.Id],
                    samePackageIds,
                    normalizedQuery.Unit,
                    cancellationToken
                );
        }

        var sameEval = InventoryPackageMatchEvaluator.EvaluateSameCanonical(
            target,
            samePackages,
            sameReservations,
            normalizedQuery.RequiredAmount,
            normalizedQuery.Unit,
            asOfDate,
            normalizedQuery.ReferenceProperties,
            this.recipeCalculator
        );

        var shouldEvaluateSubstitutes =
            normalizedQuery.MaxSubstitutes > 0
            && (
                normalizedQuery.IncludeSubstitutes == true
                || (
                    normalizedQuery.IncludeSubstitutes is null
                    && (
                        sameEval.FreeUsableAmount < normalizedQuery.RequiredAmount
                        || sameEval.SelectionOutcome
                            is InventoryMatchSelectionOutcome.NoUsableStock
                                or InventoryMatchSelectionOutcome.InsufficientPhysicalStock
                    )
                )
            );

        IReadOnlyList<InventorySubstituteMatchGroup> allSubstitutes = [];
        if (shouldEvaluateSubstitutes)
        {
            var otherPackages = await this.matchingRepository.ListOtherActiveCanonicalPackagesAsync(
                access.UserId,
                target.Kind,
                target.Id,
                normalizedQuery.Unit,
                asOfDate,
                cancellationToken
            );

            if (otherPackages.Count > 0)
            {
                var otherCanonicalIds = otherPackages
                    .Select(x => x.CanonicalIngredientId)
                    .Distinct()
                    .ToArray();
                var otherPackageIds = otherPackages.Select(x => x.Details.Package.Id).ToArray();
                var tagCanonicalIds = new Guid[otherCanonicalIds.Length + 1];
                tagCanonicalIds[0] = target.Id;
                Array.Copy(otherCanonicalIds, 0, tagCanonicalIds, 1, otherCanonicalIds.Length);

                var hierarchyNodes = await this.hierarchyRepository.ListNodesAsync(
                    [target.Kind],
                    cancellationToken
                );
                var tagLinks = await this.matchingRepository.ListCanonicalTagsAsync(
                    tagCanonicalIds,
                    cancellationToken
                );
                var otherReservations =
                    await this.matchingRepository.ListActiveReservationsForCanonicalsAsync(
                        access.UserId,
                        otherCanonicalIds,
                        otherPackageIds,
                        normalizedQuery.Unit,
                        cancellationToken
                    );

                allSubstitutes = InventoryPackageMatchEvaluator.EvaluateSubstitutes(
                    target,
                    otherPackages,
                    otherReservations,
                    hierarchyNodes,
                    tagLinks,
                    normalizedQuery.RequiredAmount,
                    normalizedQuery.Unit,
                    asOfDate,
                    normalizedQuery.ReferenceProperties,
                    this.recipeCalculator
                );
            }
        }

        var truncatedSubstitutes =
            allSubstitutes.Count > normalizedQuery.MaxSubstitutes
                ? allSubstitutes.Take(normalizedQuery.MaxSubstitutes).ToArray()
                : allSubstitutes;

        return QueryResult<InventoryPackageMatchResult>.Success(
            new InventoryPackageMatchResult(
                target.Id,
                target.Name,
                target.Kind,
                target.IsActive,
                normalizedQuery.RequiredAmount,
                normalizedQuery.Unit,
                asOfDate,
                sameEval.SelectionOutcome,
                sameEval.RecommendedPackageId,
                sameEval.RequiresReservationConfirmation,
                sameEval.HasDifferingSameCanonicalProperties,
                sameEval.UsablePhysicalAmount,
                sameEval.ReservedAmount,
                sameEval.FreeUsableAmount,
                sameEval.UsablePackages,
                sameEval.ExpiredPackages,
                shouldEvaluateSubstitutes,
                allSubstitutes.Count,
                truncatedSubstitutes,
                sameEval.Warnings
            )
        );
    }

    private static (InventoryPackageMatchQuery? Query, QueryError? Error) ValidateAndNormalize(
        InventoryPackageMatchQuery? query
    )
    {
        if (query is null)
        {
            return (null, new QueryError(QueryFailureKind.InvalidRequest, "query"));
        }

        if (query.CanonicalIngredientId == Guid.Empty)
        {
            return (
                null,
                new QueryError(
                    QueryFailureKind.InvalidRequest,
                    nameof(InventoryPackageMatchQuery.CanonicalIngredientId)
                )
            );
        }

        if (query.RequiredAmount <= 0m || query.RequiredAmount > maxNumeric18Scale6)
        {
            return (
                null,
                new QueryError(
                    QueryFailureKind.InvalidRequest,
                    nameof(InventoryPackageMatchQuery.RequiredAmount)
                )
            );
        }

        var roundedAmount = Math.Round(query.RequiredAmount, 6, MidpointRounding.AwayFromZero);
        if (roundedAmount <= 0m || roundedAmount > maxNumeric18Scale6)
        {
            return (
                null,
                new QueryError(
                    QueryFailureKind.InvalidRequest,
                    nameof(InventoryPackageMatchQuery.RequiredAmount)
                )
            );
        }

        if (
            string.IsNullOrWhiteSpace(query.Unit)
            || query.Unit.Contains('\0')
            || !allowedUnits.TryGetValue(query.Unit.Trim(), out var normalizedUnit)
        )
        {
            return (
                null,
                new QueryError(
                    QueryFailureKind.InvalidRequest,
                    nameof(InventoryPackageMatchQuery.Unit)
                )
            );
        }

        if (
            string.Equals(normalizedUnit, "each", StringComparison.Ordinal)
            && decimal.Truncate(roundedAmount) != roundedAmount
        )
        {
            return (
                null,
                new QueryError(
                    QueryFailureKind.InvalidRequest,
                    nameof(InventoryPackageMatchQuery.RequiredAmount)
                )
            );
        }

        if (query.MaxSubstitutes is < 0 or > maxSubstitutesLimit)
        {
            return (
                null,
                new QueryError(
                    QueryFailureKind.InvalidRequest,
                    nameof(InventoryPackageMatchQuery.MaxSubstitutes)
                )
            );
        }

        var (normalizedRef, refError) = NormalizeReferenceProperties(query.ReferenceProperties);
        if (refError is not null)
        {
            return (null, refError);
        }

        return (
            query with
            {
                RequiredAmount = roundedAmount,
                Unit = normalizedUnit,
                ReferenceProperties = normalizedRef,
            },
            null
        );
    }

    private static (
        InventoryMatchReferenceProperties? Normalized,
        QueryError? Error
    ) NormalizeReferenceProperties(InventoryMatchReferenceProperties? props)
    {
        if (props is null)
        {
            return (null, null);
        }

        const string prefix = nameof(InventoryPackageMatchQuery.ReferenceProperties) + ".";

        if (
            !TryNormalizeDecimal(
                props.AlphaAcidPercent,
                prefix + nameof(InventoryMatchReferenceProperties.AlphaAcidPercent),
                strictPositive: true,
                maxPercent,
                out var alphaAcid,
                out var error
            )
            || !TryNormalizeOptionalText(
                props.Form,
                prefix + nameof(InventoryMatchReferenceProperties.Form),
                out var form,
                out error
            )
            || !TryNormalizeDecimal(
                props.ExtractPercent,
                prefix + nameof(InventoryMatchReferenceProperties.ExtractPercent),
                strictPositive: true,
                maxPercent,
                out var extractPercent,
                out error
            )
            || !TryNormalizeEnum(
                props.ExtractBasis,
                prefix + nameof(InventoryMatchReferenceProperties.ExtractBasis),
                allowedExtractBases,
                out var extractBasis,
                out error
            )
            || !TryNormalizeDecimal(
                props.MoisturePercent,
                prefix + nameof(InventoryMatchReferenceProperties.MoisturePercent),
                strictPositive: false,
                maxPercent,
                out var moisturePercent,
                out error
            )
            || !TryNormalizeDecimal(
                props.ColorEbc,
                prefix + nameof(InventoryMatchReferenceProperties.ColorEbc),
                strictPositive: false,
                maxNumeric18Scale6,
                out var colorEbc,
                out error
            )
            || !TryNormalizeDecimal(
                props.ConcentrationPercent,
                prefix + nameof(InventoryMatchReferenceProperties.ConcentrationPercent),
                strictPositive: true,
                maxPercent,
                out var concentrationPercent,
                out error
            )
            || !TryNormalizeEnum(
                props.ConcentrationBasis,
                prefix + nameof(InventoryMatchReferenceProperties.ConcentrationBasis),
                allowedConcentrationBases,
                out var concentrationBasis,
                out error
            )
            || !TryNormalizeDecimal(
                props.DensityGPerMl,
                prefix + nameof(InventoryMatchReferenceProperties.DensityGPerMl),
                strictPositive: true,
                maxNumeric18Scale6,
                out var densityGPerMl,
                out error
            )
            || !TryNormalizeEnum(
                props.GrainState,
                prefix + nameof(InventoryMatchReferenceProperties.GrainState),
                allowedGrainStates,
                out var grainState,
                out error
            )
        )
        {
            return (null, error);
        }

        if (extractPercent is not null && extractBasis is null)
        {
            return (
                null,
                new QueryError(
                    QueryFailureKind.InvalidRequest,
                    prefix + nameof(InventoryMatchReferenceProperties.ExtractBasis)
                )
            );
        }

        if (concentrationPercent is not null && concentrationBasis is null)
        {
            return (
                null,
                new QueryError(
                    QueryFailureKind.InvalidRequest,
                    prefix + nameof(InventoryMatchReferenceProperties.ConcentrationBasis)
                )
            );
        }

        if (props.BoilTime is TimeSpan boilTime && boilTime < TimeSpan.Zero)
        {
            return (
                null,
                new QueryError(
                    QueryFailureKind.InvalidRequest,
                    prefix + nameof(InventoryMatchReferenceProperties.BoilTime)
                )
            );
        }

        if (props.BatchVolumeMl is decimal batchVolume && batchVolume <= 0m)
        {
            return (
                null,
                new QueryError(
                    QueryFailureKind.InvalidRequest,
                    prefix + nameof(InventoryMatchReferenceProperties.BatchVolumeMl)
                )
            );
        }

        if (
            props.BoilGravitySg is decimal boilSg
            && (boilSg < minBoilGravitySg || boilSg > maxBoilGravitySg)
        )
        {
            return (
                null,
                new QueryError(
                    QueryFailureKind.InvalidRequest,
                    prefix + nameof(InventoryMatchReferenceProperties.BoilGravitySg)
                )
            );
        }

        return (
            props with
            {
                AlphaAcidPercent = alphaAcid,
                Form = form,
                ExtractPercent = extractPercent,
                ExtractBasis = extractBasis,
                MoisturePercent = moisturePercent,
                ColorEbc = colorEbc,
                ConcentrationPercent = concentrationPercent,
                ConcentrationBasis = concentrationBasis,
                DensityGPerMl = densityGPerMl,
                GrainState = grainState,
            },
            null
        );
    }

    private static bool TryNormalizeOptionalText(
        string? raw,
        string fieldName,
        out string? normalized,
        out QueryError? error
    )
    {
        if (raw is null)
        {
            normalized = null;
            error = null;
            return true;
        }

        if (string.IsNullOrWhiteSpace(raw) || raw.Contains('\0'))
        {
            normalized = null;
            error = new QueryError(QueryFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = raw.Trim();
        error = null;
        return true;
    }

    private static bool TryNormalizeEnum(
        string? raw,
        string fieldName,
        Dictionary<string, string> allowed,
        out string? normalized,
        out QueryError? error
    )
    {
        if (raw is null)
        {
            normalized = null;
            error = null;
            return true;
        }

        if (
            string.IsNullOrWhiteSpace(raw)
            || raw.Contains('\0')
            || !allowed.TryGetValue(raw.Trim(), out var canonical)
        )
        {
            normalized = null;
            error = new QueryError(QueryFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = canonical;
        error = null;
        return true;
    }

    private static bool TryNormalizeDecimal(
        decimal? raw,
        string fieldName,
        bool strictPositive,
        decimal maxInclusive,
        out decimal? normalized,
        out QueryError? error
    )
    {
        if (raw is null)
        {
            normalized = null;
            error = null;
            return true;
        }

        if ((strictPositive ? raw.Value <= 0m : raw.Value < 0m) || raw.Value > maxInclusive)
        {
            normalized = null;
            error = new QueryError(QueryFailureKind.InvalidRequest, fieldName);
            return false;
        }

        var rounded = Math.Round(raw.Value, 6, MidpointRounding.AwayFromZero);
        if ((strictPositive ? rounded <= 0m : rounded < 0m) || rounded > maxInclusive)
        {
            normalized = null;
            error = new QueryError(QueryFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = rounded;
        error = null;
        return true;
    }
}
