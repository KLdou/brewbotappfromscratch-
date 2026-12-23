using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class BrewPlanAdaptationReadRepository : IBrewPlanAdaptationReadRepository
{
    private const string reservationStatusActive = "Active";

    private readonly IUnitOfWork unitOfWork;

    public BrewPlanAdaptationReadRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<QueryResult<BrewPlanSourceRecipeVersionRead>> GetSourceRecipeVersionAsync(
        Guid ownerId,
        Guid recipeVersionId,
        bool includeArchivedRecipe,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        if (recipeVersionId == Guid.Empty)
        {
            throw new ArgumentException(
                "Recipe version id must not be empty.",
                nameof(recipeVersionId)
            );
        }

        var version = await BuildSourceVersionQueryable(
                this.unitOfWork.GetTable<RecipeVersionRow>(),
                ownerId,
                recipeVersionId,
                includeArchivedRecipe
            )
            .FirstOrDefaultAsync(cancellationToken);

        if (version is null)
        {
            return QueryResult<BrewPlanSourceRecipeVersionRead>.Failure(
                new QueryError(QueryFailureKind.NotFound, "RecipeVersionId")
            );
        }

        var ingredients = await BuildSourceIngredientsQueryable(
                this.unitOfWork.GetTable<RecipeIngredientRow>(),
                ownerId,
                recipeVersionId
            )
            .ToListAsync(cancellationToken);

        var steps = await BuildSourceStepsQueryable(
                this.unitOfWork.GetTable<RecipeStepRow>(),
                ownerId,
                recipeVersionId
            )
            .ToListAsync(cancellationToken);

        return QueryResult<BrewPlanSourceRecipeVersionRead>.Success(
            new BrewPlanSourceRecipeVersionRead(
                version.RecipeId,
                version.RecipeVersionId,
                version.RevisionNumber,
                version.RecipeName,
                version.VersionNameSnapshot,
                version.IsRecipeArchived,
                version.AcceptedAt,
                version.BeerStyleId,
                version.CalculationPolicyId,
                version.TargetVolumeMl,
                version.TargetVolumeBasis,
                version.TargetOgBrix,
                version.TargetFgBrix,
                version.TargetAbvPercent,
                version.TargetIbu,
                version.TargetColorEbc,
                version.EfficiencyPercent,
                version.EfficiencyBasis,
                ingredients
                    .Select(i => new BrewPlanSourceRecipeIngredientRead(
                        i.IngredientId,
                        i.CanonicalIngredientId,
                        i.CanonicalKind,
                        i.CanonicalName,
                        i.DeclaredIngredientKind,
                        i.OriginalName,
                        i.Amount,
                        i.Unit,
                        i.Position,
                        i.Stage,
                        i.ManufacturerName,
                        i.CountryOfOrigin,
                        i.Form,
                        i.CropYear,
                        i.AlphaAcidPercent,
                        i.ColorEbc,
                        i.ExtractPercent,
                        i.ExtractBasis,
                        i.MoisturePercent,
                        i.ConcentrationPercent,
                        i.ConcentrationBasis,
                        i.DensityGPerMl,
                        i.GrainState
                    ))
                    .ToList(),
                steps
            )
        );
    }

    public Task<BrewPlanCalculationPolicyRead?> GetCalculationPolicyAsync(
        Guid calculationPolicyId,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (calculationPolicyId == Guid.Empty)
        {
            throw new ArgumentException(
                "Calculation policy id must not be empty.",
                nameof(calculationPolicyId)
            );
        }

        return BuildCalculationPolicyQueryable(
                this.unitOfWork.GetTable<CalculationPolicyRow>(),
                calculationPolicyId
            )
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<
        IReadOnlyDictionary<Guid, BrewPlanEquipmentCandidateRead>
    > GetEquipmentCandidatesAsync(
        Guid ownerId,
        IReadOnlyCollection<Guid> equipmentIds,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(equipmentIds);

        var distinctIds = equipmentIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        if (distinctIds.Length == 0)
        {
            return new Dictionary<Guid, BrewPlanEquipmentCandidateRead>();
        }

        var equipmentRows = await BuildEquipmentCandidatesQueryable(
                this.unitOfWork.GetTable<EquipmentRow>(),
                ownerId,
                distinctIds
            )
            .ToListAsync(cancellationToken);

        if (equipmentRows.Count == 0)
        {
            return new Dictionary<Guid, BrewPlanEquipmentCandidateRead>();
        }

        var openUses = await BuildOpenEquipmentOccupanciesQueryable(
                this.unitOfWork.GetTable<BrewEquipmentUseRow>(),
                this.unitOfWork.GetTable<BrewSessionRow>(),
                ownerId,
                distinctIds
            )
            .ToListAsync(cancellationToken);

        var occupanciesByEquip = openUses
            .GroupBy(u => u.EquipmentId)
            .ToDictionary(
                g => g.Key,
                g =>
                    (IReadOnlyList<BrewPlanEquipmentOccupancyRead>)
                        g.Select(u => new BrewPlanEquipmentOccupancyRead(
                                u.BrewSessionId,
                                u.BrewSessionName,
                                u.BrewPlanId
                            ))
                            .ToList()
            );

        var result = new Dictionary<Guid, BrewPlanEquipmentCandidateRead>(equipmentRows.Count);
        foreach (var eq in equipmentRows)
        {
            occupanciesByEquip.TryGetValue(eq.EquipmentId, out var occs);
            result[eq.EquipmentId] = new BrewPlanEquipmentCandidateRead(
                eq.EquipmentId,
                eq.Kind,
                eq.Name,
                eq.OperationalStatus,
                eq.StatusNote,
                eq.CapacityMl,
                eq.WorkingMinMl,
                eq.WorkingRecommendedMl,
                eq.WorkingMaxMl,
                eq.FermentationMaxMl,
                eq.BoilOffMlPerHour,
                eq.IsArchived,
                eq.Powers,
                occs ?? []
            );
        }

        return result;
    }

    public async Task<
        IReadOnlyDictionary<Guid, BrewPlanWaterProfileSummaryRead>
    > GetWaterProfilesAsync(
        Guid ownerId,
        IReadOnlyCollection<Guid> waterProfileIds,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(waterProfileIds);

        var distinctIds = waterProfileIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        if (distinctIds.Length == 0)
        {
            return new Dictionary<Guid, BrewPlanWaterProfileSummaryRead>();
        }

        var items = await BuildWaterProfilesQueryable(
                this.unitOfWork.GetTable<WaterProfileRow>(),
                ownerId,
                distinctIds
            )
            .ToListAsync(cancellationToken);

        return items.ToDictionary(w => w.WaterProfileId);
    }

    public async Task<
        IReadOnlyList<BrewPlanCanonicalStockPoolRead>
    > GetStockAvailabilityForCanonicalsAsync(
        Guid ownerId,
        IReadOnlyCollection<Guid> canonicalIds,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(canonicalIds);

        var distinctIds = canonicalIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        if (distinctIds.Length == 0)
        {
            return [];
        }

        var packages = await BuildCanonicalPackagesQueryable(
                this.unitOfWork.GetTable<InventoryItemRow>(),
                ownerId,
                distinctIds
            )
            .ToListAsync(cancellationToken);

        var packageById = packages.ToDictionary(p => p.PackageId);
        var packageIds = packages.Select(p => p.PackageId).ToArray();

        var reservations = await BuildActiveReservationsForCanonicalsQueryable(
                this.unitOfWork.GetTable<InventoryReservationRow>(),
                ownerId,
                distinctIds,
                packageIds
            )
            .ToListAsync(cancellationToken);

        var totals = new Dictionary<(Guid CanonicalId, string Unit), decimal>();
        foreach (var pkg in packages)
        {
            var key = (pkg.CanonicalIngredientId, pkg.Unit);
            totals.TryGetValue(key, out var existing);
            totals[key] = existing + pkg.CurrentAmount;
        }

        var reservedTotals = new Dictionary<(Guid CanonicalId, string Unit), decimal>();
        foreach (var res in reservations)
        {
            Guid? resolvedCanonicalId;
            if (res.InventoryItemId.HasValue)
            {
                if (
                    !packageById.TryGetValue(res.InventoryItemId.Value, out var pkg)
                    || !string.Equals(pkg.Unit, res.RequiredUnit, StringComparison.Ordinal)
                )
                {
                    continue;
                }

                resolvedCanonicalId = pkg.CanonicalIngredientId;
            }
            else
            {
                resolvedCanonicalId = res.CanonicalIngredientId;
            }

            if (!resolvedCanonicalId.HasValue)
            {
                continue;
            }

            var key = (resolvedCanonicalId.Value, res.RequiredUnit);
            reservedTotals.TryGetValue(key, out var existing);
            reservedTotals[key] = existing + res.ReservedAmount;
        }

        var allKeys = totals.Keys.Union(reservedTotals.Keys).ToList();
        return allKeys
            .Select(key =>
            {
                totals.TryGetValue(key, out var total);
                reservedTotals.TryGetValue(key, out var reserved);
                return new BrewPlanCanonicalStockPoolRead(
                    key.CanonicalId,
                    key.Unit,
                    total,
                    reserved
                );
            })
            .ToList();
    }

    public async Task<
        QueryResult<BrewPlanSubstitutionTargetRead>
    > GetPlanIngredientForSubstitutionAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid planIngredientId,
        Guid? revisionId,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        if (brewPlanId == Guid.Empty)
        {
            throw new ArgumentException("Brew plan id must not be empty.", nameof(brewPlanId));
        }

        if (planIngredientId == Guid.Empty)
        {
            throw new ArgumentException(
                "Plan ingredient id must not be empty.",
                nameof(planIngredientId)
            );
        }

        var planHeader = await BuildPlanHeaderQueryable(
                this.unitOfWork.GetTable<BrewPlanRow>(),
                ownerId,
                brewPlanId
            )
            .FirstOrDefaultAsync(cancellationToken);

        if (planHeader is null)
        {
            return QueryResult<BrewPlanSubstitutionTargetRead>.Failure(
                new QueryError(QueryFailureKind.NotFound, "BrewPlanId")
            );
        }

        var targetRevisionId = revisionId ?? planHeader.CurrentRevisionId;
        var row = await BuildPlanIngredientTargetQueryable(
                this.unitOfWork.GetTable<BrewPlanIngredientRow>(),
                this.unitOfWork.GetTable<BrewPlanRevisionRow>(),
                ownerId,
                brewPlanId,
                targetRevisionId,
                planIngredientId
            )
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return QueryResult<BrewPlanSubstitutionTargetRead>.Failure(
                new QueryError(QueryFailureKind.NotFound, "PlanIngredientId")
            );
        }

        var linkedSteps = await BuildPlanStepBoilTimingQueryable(
                this.unitOfWork.GetTable<BrewPlanStepRow>(),
                ownerId,
                brewPlanId,
                targetRevisionId,
                planIngredientId
            )
            .ToListAsync(cancellationToken);

        int? boilSeconds = null;
        foreach (var step in linkedSteps)
        {
            if (step.DurationSeconds.HasValue && step.DurationSeconds.Value > 0)
            {
                boilSeconds = step.DurationSeconds.Value;
                break;
            }

            if (step.ParentDurationSeconds.HasValue && step.RelativeOffsetSeconds.HasValue)
            {
                boilSeconds = Math.Max(
                    0,
                    step.ParentDurationSeconds.Value - step.RelativeOffsetSeconds.Value
                );
                break;
            }
        }

        var mapped = new BrewPlanIngredient(
            row.IngredientId,
            new IngredientIdentity(
                row.CanonicalKind ?? row.DeclaredIngredientKind,
                row.CanonicalIngredientId
            ),
            row.DeclaredIngredientKind,
            row.CanonicalName,
            row.SourceRecipeVersionId,
            row.SourceIngredientId,
            row.UnmappedPackageId,
            row.IngredientReferenceId,
            row.OriginalName,
            row.Amount,
            row.Unit,
            row.Position,
            row.Stage,
            row.PropertyBasis,
            row.StockMode,
            row.ManufacturerName,
            row.CountryOfOrigin,
            row.Form,
            row.CropYear,
            row.AlphaAcidPercent,
            row.ColorEbc,
            row.ExtractPercent,
            row.ExtractBasis,
            row.MoisturePercent,
            row.ConcentrationPercent,
            row.ConcentrationBasis,
            row.DensityGPerMl,
            row.GrainState
        );

        return QueryResult<BrewPlanSubstitutionTargetRead>.Success(
            new BrewPlanSubstitutionTargetRead(
                planHeader.PlanId,
                targetRevisionId,
                planHeader.Status,
                row.TargetVolumeMl,
                row.TargetVolumeBasis,
                row.TargetOgBrix,
                row.EfficiencyPercent,
                mapped,
                boilSeconds
            )
        );
    }

    public async Task<BrewPlanReplacementPackageRead?> GetReplacementPackageAsync(
        Guid ownerId,
        Guid packageId,
        Guid? excludingBrewPlanId = null,
        Guid? excludingPlanIngredientId = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        if (packageId == Guid.Empty)
        {
            throw new ArgumentException("Package id must not be empty.", nameof(packageId));
        }

        if (excludingBrewPlanId == Guid.Empty)
        {
            throw new ArgumentException(
                "Excluding brew plan id must not be empty.",
                nameof(excludingBrewPlanId)
            );
        }

        if (excludingPlanIngredientId == Guid.Empty)
        {
            throw new ArgumentException(
                "Excluding plan ingredient id must not be empty.",
                nameof(excludingPlanIngredientId)
            );
        }

        var pkg = await BuildReplacementPackageQueryable(
                this.unitOfWork.GetTable<InventoryItemRow>(),
                ownerId,
                packageId
            )
            .FirstOrDefaultAsync(cancellationToken);

        if (pkg is null)
        {
            return null;
        }

        decimal reservedByOtherPlans;
        decimal freeAmount;
        if (pkg.CanonicalIngredientId.HasValue)
        {
            var canonicalId = pkg.CanonicalIngredientId.Value;
            var canonicalPackages = await BuildCanonicalPackagesQueryable(
                    this.unitOfWork.GetTable<InventoryItemRow>(),
                    ownerId,
                    [canonicalId]
                )
                .Where(p => p.Unit == pkg.InitialUnit)
                .ToListAsync(cancellationToken);

            var canonicalPackageIds = canonicalPackages.Select(p => p.PackageId).ToArray();
            var canonicalPackageIdSet = canonicalPackageIds.ToHashSet();
            var activeReservations = await BuildActiveReservationsForCanonicalsQueryable(
                    this.unitOfWork.GetTable<InventoryReservationRow>(),
                    ownerId,
                    [canonicalId],
                    canonicalPackageIds
                )
                .Where(r => r.RequiredUnit == pkg.InitialUnit)
                .ToListAsync(cancellationToken);

            decimal otherTotalPoolReserved = 0m;
            decimal otherPkgPinned = 0m;
            decimal competingTotalPoolReserved = 0m;
            decimal competingPkgPinned = 0m;

            foreach (var res in activeReservations)
            {
                var isTargetLine =
                    excludingBrewPlanId.HasValue
                    && excludingPlanIngredientId.HasValue
                    && res.BrewPlanId == excludingBrewPlanId.Value
                    && res.PlanIngredientId == excludingPlanIngredientId.Value;
                var isOtherPlan =
                    !excludingBrewPlanId.HasValue || res.BrewPlanId != excludingBrewPlanId.Value;
                var isCompeting = !isTargetLine;

                if (res.InventoryItemId.HasValue)
                {
                    var pid = res.InventoryItemId.Value;
                    if (!canonicalPackageIdSet.Contains(pid))
                    {
                        continue;
                    }

                    if (isOtherPlan)
                    {
                        otherTotalPoolReserved += res.ReservedAmount;
                        if (pid == packageId)
                        {
                            otherPkgPinned += res.ReservedAmount;
                        }
                    }

                    if (isCompeting)
                    {
                        competingTotalPoolReserved += res.ReservedAmount;
                        if (pid == packageId)
                        {
                            competingPkgPinned += res.ReservedAmount;
                        }
                    }
                }
                else if (res.CanonicalIngredientId == canonicalId)
                {
                    if (isOtherPlan)
                    {
                        otherTotalPoolReserved += res.ReservedAmount;
                    }

                    if (isCompeting)
                    {
                        competingTotalPoolReserved += res.ReservedAmount;
                    }
                }
            }

            var totalPoolPhysical = canonicalPackages.Sum(p => p.CurrentAmount);
            var otherPkgUnpinned = Math.Max(0m, pkg.CurrentAmount - otherPkgPinned);
            var otherPoolFree = Math.Max(0m, totalPoolPhysical - otherTotalPoolReserved);
            reservedByOtherPlans = otherPkgPinned + Math.Max(0m, otherPkgUnpinned - otherPoolFree);

            var competingPkgFree = Math.Max(0m, pkg.CurrentAmount - competingPkgPinned);
            var competingPoolFree = Math.Max(0m, totalPoolPhysical - competingTotalPoolReserved);
            freeAmount = Math.Min(competingPkgFree, competingPoolFree);
        }
        else
        {
            var directReservations = await BuildPackageDirectReservationsQueryable(
                    this.unitOfWork.GetTable<InventoryReservationRow>(),
                    ownerId,
                    packageId,
                    pkg.InitialUnit
                )
                .ToListAsync(cancellationToken);

            decimal otherDirect = 0m;
            decimal competingDirect = 0m;
            foreach (var res in directReservations)
            {
                var isTargetLine =
                    excludingBrewPlanId.HasValue
                    && excludingPlanIngredientId.HasValue
                    && res.BrewPlanId == excludingBrewPlanId.Value
                    && res.PlanIngredientId == excludingPlanIngredientId.Value;
                var isOtherPlan =
                    !excludingBrewPlanId.HasValue || res.BrewPlanId != excludingBrewPlanId.Value;

                if (isOtherPlan)
                {
                    otherDirect += res.ReservedAmount;
                }

                if (!isTargetLine)
                {
                    competingDirect += res.ReservedAmount;
                }
            }

            reservedByOtherPlans = otherDirect;
            freeAmount = Math.Max(0m, pkg.CurrentAmount - competingDirect);
        }

        return new BrewPlanReplacementPackageRead(
            pkg.PackageId,
            pkg.CanonicalIngredientId,
            pkg.CanonicalKind,
            pkg.CanonicalName,
            pkg.OriginalName,
            pkg.CurrentAmount,
            reservedByOtherPlans,
            freeAmount,
            pkg.InitialUnit,
            string.Equals(pkg.PackageState, "Open", StringComparison.Ordinal),
            pkg.BestBeforeDate,
            pkg.ManufacturerName,
            pkg.CountryOfOrigin,
            pkg.Form,
            pkg.CropYear,
            pkg.AlphaAcidPercent,
            pkg.ColorEbc,
            pkg.ExtractPercent,
            pkg.ExtractBasis,
            pkg.MoisturePercent,
            pkg.ConcentrationPercent,
            pkg.ConcentrationBasis,
            pkg.DensityGPerMl,
            pkg.GrainState
        );
    }

    public async Task<BrewPlanCanonicalReferenceRead?> GetCanonicalWithLatestReferenceAsync(
        Guid canonicalIngredientId,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (canonicalIngredientId == Guid.Empty)
        {
            throw new ArgumentException(
                "Canonical ingredient id must not be empty.",
                nameof(canonicalIngredientId)
            );
        }

        var canonical = await BuildCanonicalQueryable(
                this.unitOfWork.GetTable<CanonicalIngredientRow>(),
                canonicalIngredientId
            )
            .FirstOrDefaultAsync(cancellationToken);

        if (canonical is null)
        {
            return null;
        }

        var reference = await BuildLatestReferenceQueryable(
                this.unitOfWork.GetTable<IngredientReferenceRow>(),
                canonicalIngredientId
            )
            .FirstOrDefaultAsync(cancellationToken);

        return new BrewPlanCanonicalReferenceRead(
            canonical.Id,
            canonical.Kind,
            canonical.Name,
            canonical.IsActive,
            reference?.Id,
            reference?.IngredientKind,
            reference?.Form,
            reference?.AlphaAcidPercent,
            reference?.ColorEbc,
            reference?.ExtractPercent,
            reference?.ExtractBasis,
            reference?.MoisturePercent
        );
    }

    internal static IQueryable<SourceVersionProjection> BuildSourceVersionQueryable(
        IQueryable<RecipeVersionRow> source,
        Guid ownerId,
        Guid recipeVersionId,
        bool includeArchivedRecipe
    ) =>
        source
            .AsNoTracking()
            .Where(v =>
                v.UserId == ownerId
                && v.Id == recipeVersionId
                && v.AcceptedAt != null
                && (includeArchivedRecipe || v.Recipe.ArchivedAt == null)
            )
            .Select(v => new SourceVersionProjection
            {
                RecipeId = v.RecipeId,
                RecipeVersionId = v.Id,
                RevisionNumber = v.RevisionNumber,
                RecipeName = v.Recipe.Name,
                VersionNameSnapshot = v.NameSnapshot,
                IsRecipeArchived = v.Recipe.ArchivedAt != null,
                AcceptedAt = v.AcceptedAt,
                BeerStyleId = v.BeerStyleId,
                CalculationPolicyId = v.CalculationPolicyId,
                TargetVolumeMl = v.TargetVolumeMl,
                TargetVolumeBasis = v.TargetVolumeBasis,
                TargetOgBrix = v.TargetOgBrix,
                TargetFgBrix = v.TargetFgBrix,
                TargetAbvPercent = v.TargetAbvPercent,
                TargetIbu = v.TargetIbu,
                TargetColorEbc = v.TargetColorEbc,
                EfficiencyPercent = v.EfficiencyPercent,
                EfficiencyBasis = v.EfficiencyBasis,
            });

    internal static IQueryable<SourceIngredientProjection> BuildSourceIngredientsQueryable(
        IQueryable<RecipeIngredientRow> source,
        Guid ownerId,
        Guid recipeVersionId
    ) =>
        source
            .AsNoTracking()
            .Where(i => i.UserId == ownerId && i.RecipeVersionId == recipeVersionId)
            .OrderBy(i => i.Position)
            .ThenBy(i => i.Id)
            .Select(i => new SourceIngredientProjection
            {
                IngredientId = i.Id,
                CanonicalIngredientId = i.CanonicalIngredientId,
                CanonicalKind = i.CanonicalIngredient != null ? i.CanonicalIngredient.Kind : null,
                CanonicalName = i.CanonicalIngredient != null ? i.CanonicalIngredient.Name : null,
                DeclaredIngredientKind = i.IngredientKind,
                OriginalName = i.OriginalName,
                Amount = i.Amount,
                Unit = i.Unit,
                Position = i.Position,
                Stage = i.Stage,
                ManufacturerName = i.ManufacturerName,
                CountryOfOrigin = i.CountryOfOrigin,
                Form = i.Form,
                CropYear = i.CropYear,
                AlphaAcidPercent = i.AlphaAcidPercent,
                ColorEbc = i.ColorEbc,
                ExtractPercent = i.ExtractPercent,
                ExtractBasis = i.ExtractBasis,
                MoisturePercent = i.MoisturePercent,
                ConcentrationPercent = i.ConcentrationPercent,
                ConcentrationBasis = i.ConcentrationBasis,
                DensityGPerMl = i.DensityGPerMl,
                GrainState = i.GrainState,
            });

    internal static IQueryable<BrewPlanSourceRecipeStepRead> BuildSourceStepsQueryable(
        IQueryable<RecipeStepRow> source,
        Guid ownerId,
        Guid recipeVersionId
    ) =>
        source
            .AsNoTracking()
            .Where(s => s.UserId == ownerId && s.RecipeVersionId == recipeVersionId)
            .OrderBy(s => s.Position)
            .ThenBy(s => s.Id)
            .Select(s => new BrewPlanSourceRecipeStepRead(
                s.Id,
                s.ParentStepId,
                s.IngredientId,
                s.Kind,
                s.Position,
                s.Name,
                s.Description,
                s.DurationSeconds,
                s.RelativeOffsetSeconds,
                s.TemperatureMinC,
                s.TemperatureMaxC,
                s.PhMin,
                s.PhMax,
                s.ExpectedMeasurement
            ));

    internal static IQueryable<BrewPlanCalculationPolicyRead> BuildCalculationPolicyQueryable(
        IQueryable<CalculationPolicyRow> source,
        Guid calculationPolicyId
    ) =>
        source
            .AsNoTracking()
            .Where(p => p.Id == calculationPolicyId)
            .Select(p => new BrewPlanCalculationPolicyRead(
                p.Id,
                p.Key,
                p.RevisionNumber,
                p.InitialEfficiencyPercent,
                p.EfficiencyBasis,
                null
            ));

    internal static IQueryable<EquipmentCandidateProjection> BuildEquipmentCandidatesQueryable(
        IQueryable<EquipmentRow> source,
        Guid ownerId,
        Guid[] equipmentIds
    ) =>
        source
            .AsNoTracking()
            .Where(e => e.UserId == ownerId && equipmentIds.Contains(e.Id))
            .Select(e => new EquipmentCandidateProjection
            {
                EquipmentId = e.Id,
                Kind = e.Kind,
                Name = e.Name,
                OperationalStatus = e.OperationalStatus,
                StatusNote = e.StatusNote,
                CapacityMl = e.CapacityMl,
                WorkingMinMl = e.WorkingMinMl,
                WorkingRecommendedMl = e.WorkingRecommendedMl,
                WorkingMaxMl = e.WorkingMaxMl,
                FermentationMaxMl = e.FermentationMaxMl,
                BoilOffMlPerHour = e.BoilOffMlPerHour,
                IsArchived = e.ArchivedAt != null,
                Powers = e
                    .EquipmentPowerItems.Where(p => p.UserId == ownerId && p.ArchivedAt == null)
                    .OrderBy(p => p.Watts)
                    .ThenBy(p => p.Id)
                    .Select(p => new BrewPlanEquipmentPowerRead(p.Id, p.Watts, null))
                    .ToList(),
            });

    internal static IQueryable<OpenEquipmentOccupancyProjection> BuildOpenEquipmentOccupanciesQueryable(
        IQueryable<BrewEquipmentUseRow> uses,
        IQueryable<BrewSessionRow> sessions,
        Guid ownerId,
        Guid[] equipmentIds
    ) =>
        from use in uses.AsNoTracking()
        join session in sessions.AsNoTracking() on use.BrewSessionId equals session.Id
        where
            use.UserId == ownerId
            && session.UserId == ownerId
            && use.EndedAt == null
            && equipmentIds.Contains(use.EquipmentId)
        orderby use.StartedAt, use.Id
        select new OpenEquipmentOccupancyProjection
        {
            EquipmentId = use.EquipmentId,
            BrewSessionId = use.BrewSessionId,
            BrewSessionName = session.Name,
            BrewPlanId = use.BrewPlanId,
        };

    internal static IQueryable<BrewPlanWaterProfileSummaryRead> BuildWaterProfilesQueryable(
        IQueryable<WaterProfileRow> source,
        Guid ownerId,
        Guid[] waterProfileIds
    ) =>
        source
            .AsNoTracking()
            .Where(w => w.UserId == ownerId && waterProfileIds.Contains(w.Id))
            .Select(w => new BrewPlanWaterProfileSummaryRead(
                w.Id,
                w.Name,
                w.ArchivedAt != null,
                w.CaPpm,
                w.MgPpm,
                w.NaPpm,
                w.ClPpm,
                w.So4Ppm,
                w.Hco3Ppm,
                w.Ph
            ));

    internal static IQueryable<CanonicalPackageProjection> BuildCanonicalPackagesQueryable(
        IQueryable<InventoryItemRow> source,
        Guid ownerId,
        Guid[] canonicalIds
    ) =>
        source
            .AsNoTracking()
            .Where(item =>
                item.UserId == ownerId
                && item.ArchivedAt == null
                && item.CanonicalIngredientId != null
                && canonicalIds.Contains(item.CanonicalIngredientId.Value)
            )
            .Select(item => new CanonicalPackageProjection
            {
                PackageId = item.Id,
                CanonicalIngredientId = item.CanonicalIngredientId!.Value,
                Unit = item.InitialUnit,
                CurrentAmount = item.CurrentAmount,
            });

    internal static IQueryable<ActiveReservationProjection> BuildActiveReservationsForCanonicalsQueryable(
        IQueryable<InventoryReservationRow> source,
        Guid ownerId,
        Guid[] canonicalIds,
        Guid[] packageIds
    ) =>
        source
            .AsNoTracking()
            .Where(r =>
                r.UserId == ownerId
                && r.Status == reservationStatusActive
                && r.ReservedAmount > 0m
                && (
                    (
                        r.InventoryItemId == null
                        && r.CanonicalIngredientId != null
                        && canonicalIds.Contains(r.CanonicalIngredientId.Value)
                    ) || (r.InventoryItemId != null && packageIds.Contains(r.InventoryItemId.Value))
                )
            )
            .Select(r => new ActiveReservationProjection
            {
                BrewPlanId = r.BrewPlanId,
                PlanIngredientId = r.PlanIngredientId,
                CanonicalIngredientId = r.CanonicalIngredientId,
                InventoryItemId = r.InventoryItemId,
                RequiredUnit = r.RequiredUnit,
                ReservedAmount = r.ReservedAmount,
            });

    internal static IQueryable<PlanHeaderProjection> BuildPlanHeaderQueryable(
        IQueryable<BrewPlanRow> source,
        Guid ownerId,
        Guid brewPlanId
    ) =>
        source
            .AsNoTracking()
            .Where(p => p.UserId == ownerId && p.Id == brewPlanId && p.ArchivedAt == null)
            .Select(p => new PlanHeaderProjection
            {
                PlanId = p.Id,
                Status = p.Status,
                CurrentRevisionId = p.CurrentRevisionId,
            });

    internal static IQueryable<PlanIngredientTargetProjection> BuildPlanIngredientTargetQueryable(
        IQueryable<BrewPlanIngredientRow> ingredients,
        IQueryable<BrewPlanRevisionRow> revisions,
        Guid ownerId,
        Guid brewPlanId,
        Guid revisionId,
        Guid planIngredientId
    ) =>
        from ing in ingredients.AsNoTracking()
        join rev in revisions.AsNoTracking()
            on new
            {
                ing.UserId,
                ing.BrewPlanId,
                ing.PlanRevisionId,
            } equals new
            {
                rev.UserId,
                rev.BrewPlanId,
                PlanRevisionId = rev.Id,
            }
        where
            ing.UserId == ownerId
            && ing.BrewPlanId == brewPlanId
            && ing.PlanRevisionId == revisionId
            && ing.Id == planIngredientId
        select new PlanIngredientTargetProjection
        {
            IngredientId = ing.Id,
            CanonicalIngredientId = ing.CanonicalIngredientId,
            CanonicalKind = ing.CanonicalIngredient != null ? ing.CanonicalIngredient.Kind : null,
            CanonicalName = ing.CanonicalIngredient != null ? ing.CanonicalIngredient.Name : null,
            DeclaredIngredientKind = ing.IngredientKind,
            SourceRecipeVersionId = ing.SourceRecipeVersionId,
            SourceIngredientId = ing.SourceIngredientId,
            UnmappedPackageId = ing.UnmappedPackageId,
            IngredientReferenceId = ing.IngredientReferenceId,
            OriginalName = ing.OriginalName,
            Amount = ing.Amount,
            Unit = ing.Unit,
            Position = ing.Position,
            Stage = ing.Stage,
            PropertyBasis = ing.PropertyBasis,
            StockMode = ing.StockMode,
            ManufacturerName = ing.ManufacturerName,
            CountryOfOrigin = ing.CountryOfOrigin,
            Form = ing.Form,
            CropYear = ing.CropYear,
            AlphaAcidPercent = ing.AlphaAcidPercent,
            ColorEbc = ing.ColorEbc,
            ExtractPercent = ing.ExtractPercent,
            ExtractBasis = ing.ExtractBasis,
            MoisturePercent = ing.MoisturePercent,
            ConcentrationPercent = ing.ConcentrationPercent,
            ConcentrationBasis = ing.ConcentrationBasis,
            DensityGPerMl = ing.DensityGPerMl,
            GrainState = ing.GrainState,
            TargetVolumeMl = rev.TargetVolumeMl,
            TargetVolumeBasis = rev.TargetVolumeBasis,
            TargetOgBrix = rev.TargetOgBrix,
            EfficiencyPercent = rev.EfficiencyPercent,
        };

    internal static IQueryable<PlanStepBoilTimingProjection> BuildPlanStepBoilTimingQueryable(
        IQueryable<BrewPlanStepRow> steps,
        Guid ownerId,
        Guid brewPlanId,
        Guid revisionId,
        Guid planIngredientId
    ) =>
        steps
            .AsNoTracking()
            .Where(s =>
                s.UserId == ownerId
                && s.BrewPlanId == brewPlanId
                && s.PlanRevisionId == revisionId
                && s.IngredientId == planIngredientId
            )
            .OrderBy(s => s.Position)
            .ThenBy(s => s.Id)
            .Select(s => new PlanStepBoilTimingProjection
            {
                DurationSeconds = s.DurationSeconds,
                RelativeOffsetSeconds = s.RelativeOffsetSeconds,
                ParentDurationSeconds =
                    s.BrewPlanStep != null ? s.BrewPlanStep.DurationSeconds : null,
            });

    internal static IQueryable<ReplacementPackageProjection> BuildReplacementPackageQueryable(
        IQueryable<InventoryItemRow> source,
        Guid ownerId,
        Guid packageId
    ) =>
        source
            .AsNoTracking()
            .Where(item =>
                item.UserId == ownerId && item.Id == packageId && item.ArchivedAt == null
            )
            .Select(item => new ReplacementPackageProjection
            {
                PackageId = item.Id,
                CanonicalIngredientId = item.CanonicalIngredientId,
                CanonicalKind =
                    item.CanonicalIngredient != null ? item.CanonicalIngredient.Kind : null,
                CanonicalName =
                    item.CanonicalIngredient != null ? item.CanonicalIngredient.Name : null,
                OriginalName = item.OriginalName,
                CurrentAmount = item.CurrentAmount,
                InitialUnit = item.InitialUnit,
                PackageState = item.PackageState,
                BestBeforeDate = item.BestBefore,
                ManufacturerName = item.ManufacturerName,
                CountryOfOrigin = item.CountryOfOrigin,
                Form = item.Form,
                CropYear = item.CropYear,
                AlphaAcidPercent = item.AlphaAcidPercent,
                ColorEbc = item.ColorEbc,
                ExtractPercent = item.ExtractPercent,
                ExtractBasis = item.ExtractBasis,
                MoisturePercent = item.MoisturePercent,
                ConcentrationPercent = item.ConcentrationPercent,
                ConcentrationBasis = item.ConcentrationBasis,
                DensityGPerMl = item.DensityGPerMl,
                GrainState = item.GrainState,
            });

    internal static IQueryable<DirectPackageReservationProjection> BuildPackageDirectReservationsQueryable(
        IQueryable<InventoryReservationRow> source,
        Guid ownerId,
        Guid packageId,
        string unit
    ) =>
        source
            .AsNoTracking()
            .Where(r =>
                r.UserId == ownerId
                && r.Status == reservationStatusActive
                && r.InventoryItemId == packageId
                && r.RequiredUnit == unit
                && r.ReservedAmount > 0m
            )
            .Select(r => new DirectPackageReservationProjection
            {
                BrewPlanId = r.BrewPlanId,
                PlanIngredientId = r.PlanIngredientId,
                ReservedAmount = r.ReservedAmount,
            });

    internal static IQueryable<CanonicalBasicProjection> BuildCanonicalQueryable(
        IQueryable<CanonicalIngredientRow> source,
        Guid canonicalIngredientId
    ) =>
        source
            .AsNoTracking()
            .Where(c => c.Id == canonicalIngredientId && c.IsActive)
            .Select(c => new CanonicalBasicProjection
            {
                Id = c.Id,
                Kind = c.Kind,
                Name = c.Name,
                IsActive = c.IsActive,
            });

    internal static IQueryable<ReferenceBasicProjection> BuildLatestReferenceQueryable(
        IQueryable<IngredientReferenceRow> source,
        Guid canonicalIngredientId
    ) =>
        source
            .AsNoTracking()
            .Where(r => r.CanonicalIngredientId == canonicalIngredientId)
            .OrderByDescending(r => r.RevisionNumber)
            .ThenByDescending(r => r.EffectiveFrom)
            .ThenBy(r => r.Id)
            .Select(r => new ReferenceBasicProjection
            {
                Id = r.Id,
                IngredientKind = r.IngredientKind,
                Form = r.Form,
                AlphaAcidPercent = r.AlphaAcidPercent,
                ColorEbc = r.ColorEbc,
                ExtractPercent = r.ExtractPercent,
                ExtractBasis = r.ExtractBasis,
                MoisturePercent = r.MoisturePercent,
            });

    private static void ValidateOwner(Guid ownerId)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }
    }

    internal sealed class SourceVersionProjection
    {
        public Guid RecipeId { get; init; }
        public Guid RecipeVersionId { get; init; }
        public int RevisionNumber { get; init; }
        public string RecipeName { get; init; } = null!;
        public string VersionNameSnapshot { get; init; } = null!;
        public bool IsRecipeArchived { get; init; }
        public DateTimeOffset? AcceptedAt { get; init; }
        public Guid? BeerStyleId { get; init; }
        public Guid? CalculationPolicyId { get; init; }
        public decimal? TargetVolumeMl { get; init; }
        public string? TargetVolumeBasis { get; init; }
        public decimal? TargetOgBrix { get; init; }
        public decimal? TargetFgBrix { get; init; }
        public decimal? TargetAbvPercent { get; init; }
        public decimal? TargetIbu { get; init; }
        public decimal? TargetColorEbc { get; init; }
        public decimal? EfficiencyPercent { get; init; }
        public string? EfficiencyBasis { get; init; }
    }

    internal sealed class SourceIngredientProjection
    {
        public Guid IngredientId { get; init; }
        public Guid? CanonicalIngredientId { get; init; }
        public string? CanonicalKind { get; init; }
        public string? CanonicalName { get; init; }
        public string? DeclaredIngredientKind { get; init; }
        public string OriginalName { get; init; } = null!;
        public decimal Amount { get; init; }
        public string Unit { get; init; } = null!;
        public int Position { get; init; }
        public string Stage { get; init; } = null!;
        public string? ManufacturerName { get; init; }
        public string? CountryOfOrigin { get; init; }
        public string? Form { get; init; }
        public int? CropYear { get; init; }
        public decimal? AlphaAcidPercent { get; init; }
        public decimal? ColorEbc { get; init; }
        public decimal? ExtractPercent { get; init; }
        public string? ExtractBasis { get; init; }
        public decimal? MoisturePercent { get; init; }
        public decimal? ConcentrationPercent { get; init; }
        public string? ConcentrationBasis { get; init; }
        public decimal? DensityGPerMl { get; init; }
        public string? GrainState { get; init; }
    }

    internal sealed class EquipmentCandidateProjection
    {
        public Guid EquipmentId { get; init; }
        public string Kind { get; init; } = null!;
        public string Name { get; init; } = null!;
        public string OperationalStatus { get; init; } = null!;
        public string? StatusNote { get; init; }
        public decimal? CapacityMl { get; init; }
        public decimal? WorkingMinMl { get; init; }
        public decimal? WorkingRecommendedMl { get; init; }
        public decimal? WorkingMaxMl { get; init; }
        public decimal? FermentationMaxMl { get; init; }
        public decimal? BoilOffMlPerHour { get; init; }
        public bool IsArchived { get; init; }
        public List<BrewPlanEquipmentPowerRead> Powers { get; init; } = [];
    }

    internal sealed class OpenEquipmentOccupancyProjection
    {
        public Guid EquipmentId { get; init; }
        public Guid BrewSessionId { get; init; }
        public string? BrewSessionName { get; init; }
        public Guid BrewPlanId { get; init; }
    }

    internal sealed class CanonicalPackageProjection
    {
        public Guid PackageId { get; init; }
        public Guid CanonicalIngredientId { get; init; }
        public string Unit { get; init; } = null!;
        public decimal CurrentAmount { get; init; }
    }

    internal sealed class ActiveReservationProjection
    {
        public Guid BrewPlanId { get; init; }
        public Guid PlanIngredientId { get; init; }
        public Guid? CanonicalIngredientId { get; init; }
        public Guid? InventoryItemId { get; init; }
        public string RequiredUnit { get; init; } = null!;
        public decimal ReservedAmount { get; init; }
    }

    internal sealed class DirectPackageReservationProjection
    {
        public Guid BrewPlanId { get; init; }
        public Guid PlanIngredientId { get; init; }
        public decimal ReservedAmount { get; init; }
    }

    internal sealed class PlanHeaderProjection
    {
        public Guid PlanId { get; init; }
        public string Status { get; init; } = null!;
        public Guid CurrentRevisionId { get; init; }
    }

    internal sealed class PlanIngredientTargetProjection
    {
        public Guid IngredientId { get; init; }
        public Guid? CanonicalIngredientId { get; init; }
        public string? CanonicalKind { get; init; }
        public string? CanonicalName { get; init; }
        public string? DeclaredIngredientKind { get; init; }
        public Guid SourceRecipeVersionId { get; init; }
        public Guid? SourceIngredientId { get; init; }
        public Guid? UnmappedPackageId { get; init; }
        public Guid? IngredientReferenceId { get; init; }
        public string OriginalName { get; init; } = null!;
        public decimal Amount { get; init; }
        public string Unit { get; init; } = null!;
        public int Position { get; init; }
        public string Stage { get; init; } = null!;
        public string PropertyBasis { get; init; } = null!;
        public string StockMode { get; init; } = null!;
        public string? ManufacturerName { get; init; }
        public string? CountryOfOrigin { get; init; }
        public string? Form { get; init; }
        public int? CropYear { get; init; }
        public decimal? AlphaAcidPercent { get; init; }
        public decimal? ColorEbc { get; init; }
        public decimal? ExtractPercent { get; init; }
        public string? ExtractBasis { get; init; }
        public decimal? MoisturePercent { get; init; }
        public decimal? ConcentrationPercent { get; init; }
        public string? ConcentrationBasis { get; init; }
        public decimal? DensityGPerMl { get; init; }
        public string? GrainState { get; init; }
        public decimal? TargetVolumeMl { get; init; }
        public string? TargetVolumeBasis { get; init; }
        public decimal? TargetOgBrix { get; init; }
        public decimal? EfficiencyPercent { get; init; }
    }

    internal sealed class PlanStepBoilTimingProjection
    {
        public int? DurationSeconds { get; init; }
        public int? RelativeOffsetSeconds { get; init; }
        public int? ParentDurationSeconds { get; init; }
    }

    internal sealed class ReplacementPackageProjection
    {
        public Guid PackageId { get; init; }
        public Guid? CanonicalIngredientId { get; init; }
        public string? CanonicalKind { get; init; }
        public string? CanonicalName { get; init; }
        public string OriginalName { get; init; } = null!;
        public decimal CurrentAmount { get; init; }
        public string InitialUnit { get; init; } = null!;
        public string PackageState { get; init; } = null!;
        public DateOnly? BestBeforeDate { get; init; }
        public string? ManufacturerName { get; init; }
        public string? CountryOfOrigin { get; init; }
        public string? Form { get; init; }
        public int? CropYear { get; init; }
        public decimal? AlphaAcidPercent { get; init; }
        public decimal? ColorEbc { get; init; }
        public decimal? ExtractPercent { get; init; }
        public string? ExtractBasis { get; init; }
        public decimal? MoisturePercent { get; init; }
        public decimal? ConcentrationPercent { get; init; }
        public string? ConcentrationBasis { get; init; }
        public decimal? DensityGPerMl { get; init; }
        public string? GrainState { get; init; }
    }

    internal sealed class CanonicalBasicProjection
    {
        public Guid Id { get; init; }
        public string Kind { get; init; } = null!;
        public string Name { get; init; } = null!;
        public bool IsActive { get; init; }
    }

    internal sealed class ReferenceBasicProjection
    {
        public Guid Id { get; init; }
        public string? IngredientKind { get; init; }
        public string? Form { get; init; }
        public decimal? AlphaAcidPercent { get; init; }
        public decimal? ColorEbc { get; init; }
        public decimal? ExtractPercent { get; init; }
        public string? ExtractBasis { get; init; }
        public decimal? MoisturePercent { get; init; }
    }
}
