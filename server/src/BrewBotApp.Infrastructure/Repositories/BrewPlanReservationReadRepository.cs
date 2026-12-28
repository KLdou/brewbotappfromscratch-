using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class BrewPlanReservationReadRepository : IBrewPlanReservationReadRepository
{
    private const string reservationStatusActive = "Active";
    private const string reservationStatusFulfilled = "Fulfilled";
    private const string stockModeAssumedAvailable = "AssumedAvailable";

    private readonly IUnitOfWork unitOfWork;

    public BrewPlanReservationReadRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<QueryResult<BrewPlanCoverage>> GetPlanCoverageAsync(
        Guid ownerId,
        BrewPlanCoverageQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(query);
        if (query.BrewPlanId == Guid.Empty)
        {
            throw new ArgumentException("BrewPlanId must not be empty.", nameof(query));
        }

        if (query.RevisionId == Guid.Empty)
        {
            throw new ArgumentException("RevisionId must not be empty.", nameof(query));
        }

        var root = await BuildPlanRootQueryable(
                this.unitOfWork.GetTable<BrewPlanRow>(),
                this.unitOfWork.GetTable<BrewPlanRevisionRow>(),
                ownerId,
                query.BrewPlanId,
                query.IncludeArchived
            )
            .FirstOrDefaultAsync(cancellationToken);

        if (root is null)
        {
            return QueryResult<BrewPlanCoverage>.Failure(new QueryError(QueryFailureKind.NotFound));
        }

        var rootError = BrewPlanReadGuard.ValidateRoot(
            ownerId,
            root.PlanId,
            root.CurrentRevisionId,
            root.FrozenRevisionId,
            root.FrozenAt,
            root.CurrentRevision?.Id,
            root.CurrentRevision?.OwnerId,
            root.CurrentRevision?.PlanId,
            root.CurrentRevision?.RevisionNumber
        );
        if (rootError is not null)
        {
            return QueryResult<BrewPlanCoverage>.Failure(rootError);
        }

        RevisionContextProjection selectedRevision;
        if (query.RevisionId is null || query.RevisionId.Value == root.CurrentRevisionId)
        {
            selectedRevision = root.CurrentRevision!;
        }
        else
        {
            var explicitRevisionId = query.RevisionId.Value;
            var fetched = await BuildRevisionContextQueryable(
                    this.unitOfWork.GetTable<BrewPlanRevisionRow>(),
                    ownerId,
                    root.PlanId,
                    explicitRevisionId
                )
                .FirstOrDefaultAsync(cancellationToken);

            if (fetched is null)
            {
                return QueryResult<BrewPlanCoverage>.Failure(
                    new QueryError(QueryFailureKind.NotFound)
                );
            }

            if (
                fetched.Id != explicitRevisionId
                || fetched.OwnerId != ownerId
                || fetched.PlanId != root.PlanId
                || fetched.RevisionNumber < 1
            )
            {
                return QueryResult<BrewPlanCoverage>.Failure(
                    new QueryError(QueryFailureKind.InvalidData, "RevisionId")
                );
            }

            selectedRevision = fetched;
        }

        var ingredients = await BuildRevisionIngredientsQueryable(
                this.unitOfWork.GetTable<BrewPlanIngredientRow>(),
                ownerId,
                root.PlanId,
                selectedRevision.Id
            )
            .ToListAsync(cancellationToken);

        if (ingredients.Count == 0)
        {
            return QueryResult<BrewPlanCoverage>.Success(
                new BrewPlanCoverage(
                    root.PlanId,
                    root.Status,
                    selectedRevision.Id,
                    selectedRevision.RevisionNumber,
                    selectedRevision.Id == root.CurrentRevisionId,
                    root.FrozenRevisionId == selectedRevision.Id,
                    [],
                    0,
                    0,
                    0,
                    0
                )
            );
        }

        var planReservations = await BuildPlanRevisionReservationsQueryable(
                this.unitOfWork.GetTable<InventoryReservationRow>(),
                ownerId,
                root.PlanId,
                selectedRevision.Id
            )
            .ToListAsync(cancellationToken);
        var planReservationByIngredient = planReservations.ToDictionary(r => r.PlanIngredientId);

        var trackedIngredients = ingredients
            .Where(i =>
                !string.Equals(i.StockMode, stockModeAssumedAvailable, StringComparison.Ordinal)
            )
            .ToList();

        var canonicalIds = trackedIngredients
            .Where(i => i.CanonicalIngredientId.HasValue)
            .Select(i => i.CanonicalIngredientId!.Value)
            .Distinct()
            .ToArray();

        var explicitPackageIds = trackedIngredients
            .Where(i => !i.CanonicalIngredientId.HasValue && i.UnmappedPackageId.HasValue)
            .Select(i => i.UnmappedPackageId!.Value)
            .Concat(
                planReservations
                    .Where(r =>
                        string.Equals(r.Status, reservationStatusActive, StringComparison.Ordinal)
                        && r.ReservedAmount > 0m
                        && r.InventoryItemId.HasValue
                    )
                    .Select(r => r.InventoryItemId!.Value)
            )
            .Distinct()
            .ToArray();

        var poolPackages =
            canonicalIds.Length == 0 && explicitPackageIds.Length == 0
                ? []
                : await BuildPoolPackagesQueryable(
                        this.unitOfWork.GetTable<InventoryItemRow>(),
                        ownerId,
                        canonicalIds,
                        explicitPackageIds
                    )
                    .ToListAsync(cancellationToken);

        // Also load canonical pools for any unmapped packages that were later mapped via INV-13.
        var extraCanonicalIds = poolPackages
            .Where(p => p.CanonicalIngredientId.HasValue)
            .Select(p => p.CanonicalIngredientId!.Value)
            .Except(canonicalIds)
            .ToArray();

        if (extraCanonicalIds.Length > 0)
        {
            var extraPackages = await BuildPoolPackagesQueryable(
                    this.unitOfWork.GetTable<InventoryItemRow>(),
                    ownerId,
                    extraCanonicalIds,
                    []
                )
                .ToListAsync(cancellationToken);

            var existingPkgSet = poolPackages.Select(p => p.PackageId).ToHashSet();
            foreach (var ep in extraPackages)
            {
                if (existingPkgSet.Add(ep.PackageId))
                {
                    poolPackages.Add(ep);
                }
            }

            canonicalIds = [.. canonicalIds, .. extraCanonicalIds];
        }

        var allRelevantPackageIds = poolPackages.Select(p => p.PackageId).Distinct().ToArray();

        var poolActiveReservations =
            canonicalIds.Length == 0 && allRelevantPackageIds.Length == 0
                ? []
                : await BuildPoolActiveReservationsQueryable(
                        this.unitOfWork.GetTable<InventoryReservationRow>(),
                        ownerId,
                        canonicalIds,
                        allRelevantPackageIds
                    )
                    .ToListAsync(cancellationToken);

        var canonicalPhysicalTotals = poolPackages
            .Where(p => p.CanonicalIngredientId.HasValue)
            .GroupBy(p => (CanonicalId: p.CanonicalIngredientId!.Value, p.Unit))
            .ToDictionary(g => g.Key, g => g.Sum(x => x.CurrentAmount));

        var packageById = poolPackages.ToDictionary(p => p.PackageId);

        // Compute active reservations per canonical pool and package in one pass.
        // Pinned reservations are attributed strictly to their actual non-archived package
        // (matching unit and current canonical), while unbound reservations apply by canonical.
        var otherReservedByCanonical = new Dictionary<(Guid CanonicalId, string Unit), decimal>();
        var otherReservedByPackage = new Dictionary<(Guid PackageId, string Unit), decimal>();
        var thisPlanReservedByCanonical =
            new Dictionary<(Guid CanonicalId, string Unit), decimal>();
        var thisPlanReservedByPackage = new Dictionary<(Guid PackageId, string Unit), decimal>();

        foreach (var res in poolActiveReservations)
        {
            var isThisPlan = res.BrewPlanId == root.PlanId;

            if (res.InventoryItemId.HasValue)
            {
                if (!packageById.TryGetValue(res.InventoryItemId.Value, out var pkg))
                {
                    continue;
                }

                if (!string.Equals(pkg.Unit, res.RequiredUnit, StringComparison.Ordinal))
                {
                    continue;
                }

                var pkgKey = (res.InventoryItemId.Value, res.RequiredUnit);
                if (isThisPlan)
                {
                    thisPlanReservedByPackage[pkgKey] =
                        thisPlanReservedByPackage.GetValueOrDefault(pkgKey) + res.ReservedAmount;
                }
                else
                {
                    otherReservedByPackage[pkgKey] =
                        otherReservedByPackage.GetValueOrDefault(pkgKey) + res.ReservedAmount;
                }

                if (pkg.CanonicalIngredientId.HasValue)
                {
                    var canKey = (pkg.CanonicalIngredientId.Value, res.RequiredUnit);
                    if (isThisPlan)
                    {
                        thisPlanReservedByCanonical[canKey] =
                            thisPlanReservedByCanonical.GetValueOrDefault(canKey)
                            + res.ReservedAmount;
                    }
                    else
                    {
                        otherReservedByCanonical[canKey] =
                            otherReservedByCanonical.GetValueOrDefault(canKey) + res.ReservedAmount;
                    }
                }
            }
            else if (res.CanonicalIngredientId.HasValue)
            {
                var canKey = (res.CanonicalIngredientId.Value, res.RequiredUnit);
                if (isThisPlan)
                {
                    thisPlanReservedByCanonical[canKey] =
                        thisPlanReservedByCanonical.GetValueOrDefault(canKey) + res.ReservedAmount;
                }
                else
                {
                    otherReservedByCanonical[canKey] =
                        otherReservedByCanonical.GetValueOrDefault(canKey) + res.ReservedAmount;
                }
            }
        }

        // Remaining unallocated free stock for lines WITHOUT an existing active reservation
        // (e.g., Draft plans or unconfirmed revisions), tracked sequentially by Position so duplicate
        // ingredients in the same plan do not double-count the same shelf stock.
        // Also track remaining physical backing cumulatively across this plan's active lines.
        var remainingDraftCanonicalFree =
            new Dictionary<(Guid CanonicalId, string Unit), decimal>();
        var remainingCanonicalBacking = new Dictionary<(Guid CanonicalId, string Unit), decimal>();
        foreach (var key in canonicalPhysicalTotals.Keys)
        {
            var phys = canonicalPhysicalTotals[key];
            var other = otherReservedByCanonical.GetValueOrDefault(key);
            var thisPlanOnPool = thisPlanReservedByCanonical.GetValueOrDefault(key);
            remainingDraftCanonicalFree[key] = Math.Max(0m, phys - other - thisPlanOnPool);
            remainingCanonicalBacking[key] = Math.Max(0m, phys - other);
        }

        var remainingDraftPackageFree = new Dictionary<(Guid PackageId, string Unit), decimal>();
        var remainingPackageBacking = new Dictionary<(Guid PackageId, string Unit), decimal>();
        foreach (var pkg in poolPackages)
        {
            var pkgKey = (pkg.PackageId, pkg.Unit);
            var otherPkg = otherReservedByPackage.GetValueOrDefault(pkgKey);
            var thisPkg = thisPlanReservedByPackage.GetValueOrDefault(pkgKey);
            remainingDraftPackageFree[pkgKey] = Math.Max(
                0m,
                pkg.CurrentAmount - otherPkg - thisPkg
            );
            remainingPackageBacking[pkgKey] = Math.Max(0m, pkg.CurrentAmount - otherPkg);
        }

        var lines = new List<BrewPlanIngredientCoverageLine>(ingredients.Count);
        var sufficientCount = 0;
        var shortfallCount = 0;
        var assumedCount = 0;
        var unmappedCount = 0;

        foreach (var ing in ingredients)
        {
            var identity = new IngredientIdentity(
                ing.CanonicalKind ?? ing.DeclaredIngredientKind,
                ing.CanonicalIngredientId
            );
            planReservationByIngredient.TryGetValue(ing.IngredientId, out var planRes);

            var isAssumed = string.Equals(
                ing.StockMode,
                stockModeAssumedAvailable,
                StringComparison.Ordinal
            );
            if (isAssumed)
            {
                assumedCount++;
                lines.Add(
                    new BrewPlanIngredientCoverageLine(
                        ing.IngredientId,
                        ing.Position,
                        ing.OriginalName,
                        identity,
                        ing.CanonicalName,
                        ing.UnmappedPackageId,
                        ing.Stage,
                        ing.StockMode,
                        ing.Amount,
                        ing.Unit,
                        0m,
                        0m,
                        0m,
                        0m,
                        0m,
                        0m,
                        0m,
                        planRes?.ReservationId,
                        planRes?.Status,
                        planRes?.InventoryItemId,
                        "AssumedAvailable"
                    )
                );
                continue;
            }

            if (!ing.CanonicalIngredientId.HasValue)
            {
                unmappedCount++;
            }

            var thisPlanReserved =
                planRes is not null
                && string.Equals(planRes.Status, reservationStatusActive, StringComparison.Ordinal)
                    ? planRes.ReservedAmount
                    : 0m;
            var thisPlanFulfilled = planRes?.FulfilledAmount ?? 0m;
            var hasActiveReservation =
                planRes is not null
                && string.Equals(planRes.Status, reservationStatusActive, StringComparison.Ordinal);
            var isFulfilled =
                thisPlanFulfilled >= ing.Amount
                || string.Equals(
                    planRes?.Status,
                    reservationStatusFulfilled,
                    StringComparison.Ordinal
                );

            decimal totalPhysical;
            decimal otherPlansReserved;
            decimal freeStock;
            decimal shortfall;
            decimal backingShortfall = 0m;
            var packageMissingOrArchived = false;

            if (ing.CanonicalIngredientId.HasValue)
            {
                var poolKey = (ing.CanonicalIngredientId.Value, ing.Unit);
                totalPhysical = canonicalPhysicalTotals.GetValueOrDefault(poolKey);
                otherPlansReserved = otherReservedByCanonical.GetValueOrDefault(poolKey);
                var thisPlanTotalOnPool = thisPlanReservedByCanonical.GetValueOrDefault(poolKey);
                freeStock = Math.Max(0m, totalPhysical - otherPlansReserved - thisPlanTotalOnPool);

                if (isFulfilled)
                {
                    shortfall = 0m;
                    backingShortfall = 0m;
                }
                else if (hasActiveReservation)
                {
                    shortfall = Math.Max(0m, ing.Amount - thisPlanFulfilled - thisPlanReserved);
                    if (planRes!.InventoryItemId is Guid pinnedPkgId)
                    {
                        var resUnit = planRes.RequiredUnit;
                        if (
                            packageById.TryGetValue(pinnedPkgId, out var pinnedPkg)
                            && string.Equals(pinnedPkg.Unit, resUnit, StringComparison.Ordinal)
                        )
                        {
                            var pinnedPkgKey = (pinnedPkgId, resUnit);
                            var availPkgBacking = remainingPackageBacking.GetValueOrDefault(
                                pinnedPkgKey
                            );
                            if (pinnedPkg.CanonicalIngredientId.HasValue)
                            {
                                var actualCanKey = (pinnedPkg.CanonicalIngredientId.Value, resUnit);
                                var availCanBacking = remainingCanonicalBacking.GetValueOrDefault(
                                    actualCanKey
                                );
                                var availBacking = Math.Min(availPkgBacking, availCanBacking);
                                var backed = Math.Min(thisPlanReserved, availBacking);
                                remainingPackageBacking[pinnedPkgKey] = availPkgBacking - backed;
                                remainingCanonicalBacking[actualCanKey] = Math.Max(
                                    0m,
                                    availCanBacking - backed
                                );
                                backingShortfall = thisPlanReserved - backed;
                            }
                            else
                            {
                                var backed = Math.Min(thisPlanReserved, availPkgBacking);
                                remainingPackageBacking[pinnedPkgKey] = availPkgBacking - backed;
                                backingShortfall = thisPlanReserved - backed;
                            }
                        }
                        else
                        {
                            backingShortfall = thisPlanReserved;
                        }
                    }
                    else
                    {
                        var availBacking = remainingCanonicalBacking.GetValueOrDefault(poolKey);
                        var backed = Math.Min(thisPlanReserved, availBacking);
                        remainingCanonicalBacking[poolKey] = availBacking - backed;
                        backingShortfall = thisPlanReserved - backed;
                    }
                }
                else
                {
                    var remainingNeed = Math.Max(0m, ing.Amount - thisPlanFulfilled);
                    var poolRemainingFree = remainingDraftCanonicalFree.GetValueOrDefault(poolKey);
                    var coverable = Math.Min(remainingNeed, poolRemainingFree);
                    if (string.Equals(ing.Unit, "each", StringComparison.Ordinal))
                    {
                        coverable = Math.Truncate(coverable);
                    }

                    remainingDraftCanonicalFree[poolKey] = poolRemainingFree - coverable;
                    shortfall = Math.Max(0m, remainingNeed - coverable);
                }
            }
            else if (ing.UnmappedPackageId.HasValue)
            {
                var pkgId = ing.UnmappedPackageId.Value;
                if (
                    packageById.TryGetValue(pkgId, out var pkg)
                    && string.Equals(pkg.Unit, ing.Unit, StringComparison.Ordinal)
                )
                {
                    totalPhysical = pkg.CurrentAmount;
                }
                else
                {
                    pkg = null;
                    totalPhysical = 0m;
                    packageMissingOrArchived = true;
                }

                var pkgKey = (pkgId, ing.Unit);
                var otherPkg = otherReservedByPackage.GetValueOrDefault(pkgKey);
                var thisPkgReservedTotal = thisPlanReservedByPackage.GetValueOrDefault(pkgKey);

                if (
                    !packageMissingOrArchived
                    && pkg is not null
                    && pkg.CanonicalIngredientId.HasValue
                )
                {
                    var mappedCanKey = (pkg.CanonicalIngredientId.Value, ing.Unit);
                    var totalCanPhysical = canonicalPhysicalTotals.GetValueOrDefault(mappedCanKey);
                    var otherCan = otherReservedByCanonical.GetValueOrDefault(mappedCanKey);
                    var thisCan = thisPlanReservedByCanonical.GetValueOrDefault(mappedCanKey);

                    otherPlansReserved =
                        otherPkg
                        + Math.Max(
                            0m,
                            Math.Max(0m, pkg.CurrentAmount - otherPkg)
                                - Math.Max(0m, totalCanPhysical - otherCan)
                        );
                    var pkgFree = Math.Max(0m, totalPhysical - otherPkg - thisPkgReservedTotal);
                    var canFree = Math.Max(0m, totalCanPhysical - otherCan - thisCan);
                    freeStock = Math.Min(pkgFree, canFree);
                }
                else
                {
                    otherPlansReserved = otherPkg;
                    freeStock = Math.Max(0m, totalPhysical - otherPkg - thisPkgReservedTotal);
                }

                if (isFulfilled)
                {
                    shortfall = 0m;
                    backingShortfall = 0m;
                }
                else if (hasActiveReservation)
                {
                    shortfall = Math.Max(0m, ing.Amount - thisPlanFulfilled - thisPlanReserved);
                    var availPkgBacking = remainingPackageBacking.GetValueOrDefault(pkgKey);
                    if (
                        !packageMissingOrArchived
                        && pkg is not null
                        && pkg.CanonicalIngredientId.HasValue
                    )
                    {
                        var mappedCanKey = (pkg.CanonicalIngredientId.Value, ing.Unit);
                        var availCanBacking = remainingCanonicalBacking.GetValueOrDefault(
                            mappedCanKey
                        );
                        var availBacking = Math.Min(availPkgBacking, availCanBacking);
                        var backed = Math.Min(thisPlanReserved, availBacking);
                        remainingPackageBacking[pkgKey] = availPkgBacking - backed;
                        remainingCanonicalBacking[mappedCanKey] = Math.Max(
                            0m,
                            availCanBacking - backed
                        );
                        backingShortfall = thisPlanReserved - backed;
                    }
                    else
                    {
                        var backed = Math.Min(thisPlanReserved, availPkgBacking);
                        remainingPackageBacking[pkgKey] = availPkgBacking - backed;
                        backingShortfall = thisPlanReserved - backed;
                    }
                }
                else
                {
                    var remainingNeed = Math.Max(0m, ing.Amount - thisPlanFulfilled);
                    var pkgRemainingFree = remainingDraftPackageFree.GetValueOrDefault(pkgKey);
                    decimal coverable;
                    if (
                        !packageMissingOrArchived
                        && pkg is not null
                        && pkg.CanonicalIngredientId.HasValue
                    )
                    {
                        var mappedCanKey = (pkg.CanonicalIngredientId.Value, ing.Unit);
                        var canRemainingFree = remainingDraftCanonicalFree.GetValueOrDefault(
                            mappedCanKey
                        );
                        coverable = Math.Min(
                            remainingNeed,
                            Math.Min(pkgRemainingFree, canRemainingFree)
                        );
                        if (string.Equals(ing.Unit, "each", StringComparison.Ordinal))
                        {
                            coverable = Math.Truncate(coverable);
                        }

                        remainingDraftPackageFree[pkgKey] = pkgRemainingFree - coverable;
                        remainingDraftCanonicalFree[mappedCanKey] = Math.Max(
                            0m,
                            canRemainingFree - coverable
                        );
                    }
                    else
                    {
                        coverable = Math.Min(remainingNeed, pkgRemainingFree);
                        if (string.Equals(ing.Unit, "each", StringComparison.Ordinal))
                        {
                            coverable = Math.Truncate(coverable);
                        }

                        remainingDraftPackageFree[pkgKey] = pkgRemainingFree - coverable;
                    }

                    shortfall = Math.Max(0m, remainingNeed - coverable);
                }
            }
            else
            {
                totalPhysical = 0m;
                otherPlansReserved = 0m;
                freeStock = 0m;
                shortfall = isFulfilled ? 0m : Math.Max(0m, ing.Amount - thisPlanFulfilled);
                packageMissingOrArchived = true;
            }

            string coverageStatus;
            if (isFulfilled)
            {
                coverageStatus = "Fulfilled";
                sufficientCount++;
            }
            else if (shortfall <= 0m)
            {
                coverageStatus = "Sufficient";
                sufficientCount++;
            }
            else if (packageMissingOrArchived && thisPlanReserved == 0m && thisPlanFulfilled == 0m)
            {
                coverageStatus = "PackageMissingOrArchived";
                shortfallCount++;
            }
            else if (
                hasActiveReservation
                    ? (thisPlanReserved + thisPlanFulfilled > 0m)
                    : (ing.Amount - shortfall > 0m)
            )
            {
                coverageStatus = "PartialShortfall";
                shortfallCount++;
            }
            else
            {
                coverageStatus = "OutOfStock";
                shortfallCount++;
            }

            lines.Add(
                new BrewPlanIngredientCoverageLine(
                    ing.IngredientId,
                    ing.Position,
                    ing.OriginalName,
                    identity,
                    ing.CanonicalName,
                    ing.UnmappedPackageId,
                    ing.Stage,
                    ing.StockMode,
                    ing.Amount,
                    ing.Unit,
                    totalPhysical,
                    thisPlanReserved,
                    thisPlanFulfilled,
                    otherPlansReserved,
                    freeStock,
                    shortfall,
                    backingShortfall,
                    planRes?.ReservationId,
                    planRes?.Status,
                    planRes?.InventoryItemId,
                    coverageStatus
                )
            );
        }

        return QueryResult<BrewPlanCoverage>.Success(
            new BrewPlanCoverage(
                root.PlanId,
                root.Status,
                selectedRevision.Id,
                selectedRevision.RevisionNumber,
                selectedRevision.Id == root.CurrentRevisionId,
                root.FrozenRevisionId == selectedRevision.Id,
                lines,
                sufficientCount,
                shortfallCount,
                assumedCount,
                unmappedCount
            )
        );
    }

    public async Task<QueryResult<BrewPlanReservationsDetails>> GetPlanReservationsAsync(
        Guid ownerId,
        BrewPlanReservationsQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(query);
        if (query.BrewPlanId == Guid.Empty)
        {
            throw new ArgumentException("BrewPlanId must not be empty.", nameof(query));
        }

        var root = await BuildPlanRootQueryable(
                this.unitOfWork.GetTable<BrewPlanRow>(),
                this.unitOfWork.GetTable<BrewPlanRevisionRow>(),
                ownerId,
                query.BrewPlanId,
                query.IncludeArchivedPlan
            )
            .FirstOrDefaultAsync(cancellationToken);

        if (root is null)
        {
            return QueryResult<BrewPlanReservationsDetails>.Failure(
                new QueryError(QueryFailureKind.NotFound)
            );
        }

        var rootError = BrewPlanReadGuard.ValidateRoot(
            ownerId,
            root.PlanId,
            root.CurrentRevisionId,
            root.FrozenRevisionId,
            root.FrozenAt,
            root.CurrentRevision?.Id,
            root.CurrentRevision?.OwnerId,
            root.CurrentRevision?.PlanId,
            root.CurrentRevision?.RevisionNumber
        );
        if (rootError is not null)
        {
            return QueryResult<BrewPlanReservationsDetails>.Failure(rootError);
        }

        var rows = await BuildPlanReservationsDetailsQueryable(
                this.unitOfWork.GetTable<InventoryReservationRow>(),
                ownerId,
                root.PlanId,
                query.IncludeInactive
            )
            .ToListAsync(cancellationToken);

        Dictionary<Guid, List<BrewPlanReservationEventItem>> eventsByReservation = new();
        if (query.IncludeEvents && rows.Count > 0)
        {
            var resIds = rows.Select(r => r.ReservationId).ToArray();
            var eventRows = await BuildReservationEventsQueryable(
                    this.unitOfWork.GetTable<ReservationEventRow>(),
                    ownerId,
                    resIds
                )
                .ToListAsync(cancellationToken);

            foreach (var ev in eventRows)
            {
                if (!eventsByReservation.TryGetValue(ev.ReservationId, out var list))
                {
                    list = [];
                    eventsByReservation[ev.ReservationId] = list;
                }

                list.Add(
                    new BrewPlanReservationEventItem(
                        ev.EventId,
                        ev.OperationId,
                        ev.ReservedDelta,
                        ev.FulfilledDelta,
                        ev.Reason,
                        ev.CreatedAt
                    )
                );
            }
        }

        var items = rows.Select(r =>
            {
                eventsByReservation.TryGetValue(r.ReservationId, out var events);
                var effectiveKind = r.CanonicalKind ?? r.DeclaredIngredientKind;
                var deficit = Math.Max(0m, r.RequiredAmount - r.FulfilledAmount - r.ReservedAmount);
                return new BrewPlanReservationItem(
                    r.ReservationId,
                    r.PlanRevisionId,
                    r.PlanIngredientId,
                    r.IngredientName,
                    new IngredientIdentity(effectiveKind, r.CanonicalIngredientId),
                    r.CanonicalName,
                    r.InventoryItemId,
                    r.PackageOriginalName,
                    r.RequiredAmount,
                    r.FulfilledAmount,
                    r.ReservedAmount,
                    deficit,
                    r.RequiredUnit,
                    r.Status,
                    r.ExpiresAt,
                    r.CreatedAt,
                    r.UpdatedAt,
                    r.ConcurrencyVersion,
                    events ?? []
                );
            })
            .ToList();

        return QueryResult<BrewPlanReservationsDetails>.Success(
            new BrewPlanReservationsDetails(
                root.PlanId,
                root.Name,
                root.Status,
                root.CurrentRevisionId,
                items
            )
        );
    }

    internal static IQueryable<PlanRootProjection> BuildPlanRootQueryable(
        IQueryable<BrewPlanRow> plans,
        IQueryable<BrewPlanRevisionRow> revisions,
        Guid ownerId,
        Guid brewPlanId,
        bool includeArchived
    ) =>
        plans
            .AsNoTracking()
            .Where(row => row.UserId == ownerId && row.Id == brewPlanId)
            .Where(row => includeArchived || row.ArchivedAt == null)
            .Select(row => new PlanRootProjection
            {
                PlanId = row.Id,
                OwnerId = row.UserId,
                Name = row.Name,
                Status = row.Status,
                CurrentRevisionId = row.CurrentRevisionId,
                FrozenRevisionId = row.FrozenRevisionId,
                FrozenAt = row.FrozenAt,
                CurrentRevision = revisions
                    .Where(rev =>
                        rev.UserId == ownerId
                        && rev.BrewPlanId == row.Id
                        && rev.Id == row.CurrentRevisionId
                    )
                    .Select(rev => new RevisionContextProjection
                    {
                        Id = rev.Id,
                        OwnerId = rev.UserId,
                        PlanId = rev.BrewPlanId,
                        RevisionNumber = rev.RevisionNumber,
                    })
                    .FirstOrDefault(),
            });

    internal static IQueryable<RevisionContextProjection> BuildRevisionContextQueryable(
        IQueryable<BrewPlanRevisionRow> revisions,
        Guid ownerId,
        Guid brewPlanId,
        Guid revisionId
    ) =>
        revisions
            .AsNoTracking()
            .Where(row =>
                row.UserId == ownerId && row.BrewPlanId == brewPlanId && row.Id == revisionId
            )
            .Select(row => new RevisionContextProjection
            {
                Id = row.Id,
                OwnerId = row.UserId,
                PlanId = row.BrewPlanId,
                RevisionNumber = row.RevisionNumber,
            });

    internal static IQueryable<RevisionIngredientProjection> BuildRevisionIngredientsQueryable(
        IQueryable<BrewPlanIngredientRow> source,
        Guid ownerId,
        Guid brewPlanId,
        Guid revisionId
    ) =>
        source
            .AsNoTracking()
            .Where(i =>
                i.UserId == ownerId && i.BrewPlanId == brewPlanId && i.PlanRevisionId == revisionId
            )
            .OrderBy(i => i.Position)
            .ThenBy(i => i.Id)
            .Select(i => new RevisionIngredientProjection
            {
                IngredientId = i.Id,
                Position = i.Position,
                OriginalName = i.OriginalName,
                CanonicalIngredientId = i.CanonicalIngredientId,
                CanonicalKind = i.CanonicalIngredient != null ? i.CanonicalIngredient.Kind : null,
                CanonicalName = i.CanonicalIngredient != null ? i.CanonicalIngredient.Name : null,
                DeclaredIngredientKind = i.IngredientKind,
                UnmappedPackageId = i.UnmappedPackageId,
                Stage = i.Stage,
                StockMode = i.StockMode,
                Amount = i.Amount,
                Unit = i.Unit,
            });

    internal static IQueryable<PlanRevisionReservationProjection> BuildPlanRevisionReservationsQueryable(
        IQueryable<InventoryReservationRow> source,
        Guid ownerId,
        Guid brewPlanId,
        Guid revisionId
    ) =>
        source
            .AsNoTracking()
            .Where(r =>
                r.UserId == ownerId && r.BrewPlanId == brewPlanId && r.PlanRevisionId == revisionId
            )
            .Select(r => new PlanRevisionReservationProjection
            {
                ReservationId = r.Id,
                PlanIngredientId = r.PlanIngredientId,
                InventoryItemId = r.InventoryItemId,
                RequiredAmount = r.RequiredAmount,
                FulfilledAmount = r.FulfilledAmount,
                ReservedAmount = r.ReservedAmount,
                RequiredUnit = r.RequiredUnit,
                Status = r.Status,
            });

    internal static IQueryable<PoolPackageProjection> BuildPoolPackagesQueryable(
        IQueryable<InventoryItemRow> source,
        Guid ownerId,
        Guid[] canonicalIds,
        Guid[] unmappedPackageIds
    ) =>
        source
            .AsNoTracking()
            .Where(item =>
                item.UserId == ownerId
                && item.ArchivedAt == null
                && (
                    (
                        item.CanonicalIngredientId != null
                        && canonicalIds.Contains(item.CanonicalIngredientId.Value)
                    ) || unmappedPackageIds.Contains(item.Id)
                )
            )
            .Select(item => new PoolPackageProjection
            {
                PackageId = item.Id,
                CanonicalIngredientId = item.CanonicalIngredientId,
                Unit = item.InitialUnit,
                CurrentAmount = item.CurrentAmount,
            });

    internal static IQueryable<PoolActiveReservationProjection> BuildPoolActiveReservationsQueryable(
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
            .Select(r => new PoolActiveReservationProjection
            {
                BrewPlanId = r.BrewPlanId,
                CanonicalIngredientId = r.CanonicalIngredientId,
                InventoryItemId = r.InventoryItemId,
                RequiredUnit = r.RequiredUnit,
                ReservedAmount = r.ReservedAmount,
            });

    internal static IQueryable<PlanReservationDetailProjection> BuildPlanReservationsDetailsQueryable(
        IQueryable<InventoryReservationRow> source,
        Guid ownerId,
        Guid brewPlanId,
        bool includeInactive
    ) =>
        source
            .AsNoTracking()
            .Where(r => r.UserId == ownerId && r.BrewPlanId == brewPlanId)
            .Where(r => includeInactive || r.Status == reservationStatusActive)
            .OrderBy(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .Select(r => new PlanReservationDetailProjection
            {
                ReservationId = r.Id,
                PlanRevisionId = r.PlanRevisionId,
                PlanIngredientId = r.PlanIngredientId,
                IngredientName = r.BrewPlanIngredient.OriginalName,
                DeclaredIngredientKind = r.BrewPlanIngredient.IngredientKind,
                CanonicalIngredientId = r.CanonicalIngredientId,
                CanonicalKind = r.CanonicalIngredient != null ? r.CanonicalIngredient.Kind : null,
                CanonicalName = r.CanonicalIngredient != null ? r.CanonicalIngredient.Name : null,
                InventoryItemId = r.InventoryItemId,
                PackageOriginalName = r.InventoryItem != null ? r.InventoryItem.OriginalName : null,
                RequiredAmount = r.RequiredAmount,
                FulfilledAmount = r.FulfilledAmount,
                ReservedAmount = r.ReservedAmount,
                RequiredUnit = r.RequiredUnit,
                Status = r.Status,
                ExpiresAt = r.ExpiresAt,
                CreatedAt = r.CreatedAt,
                UpdatedAt = r.UpdatedAt,
                ConcurrencyVersion = r.ConcurrencyVersion,
            });

    internal static IQueryable<ReservationEventProjection> BuildReservationEventsQueryable(
        IQueryable<ReservationEventRow> source,
        Guid ownerId,
        Guid[] reservationIds
    ) =>
        source
            .AsNoTracking()
            .Where(e => e.UserId == ownerId && reservationIds.Contains(e.ReservationId))
            .OrderBy(e => e.CreatedAt)
            .ThenBy(e => e.Id)
            .Select(e => new ReservationEventProjection
            {
                EventId = e.Id,
                ReservationId = e.ReservationId,
                OperationId = e.OperationId,
                ReservedDelta = e.ReservedDelta,
                FulfilledDelta = e.FulfilledDelta,
                Reason = e.Reason,
                CreatedAt = e.CreatedAt,
            });

    private static void ValidateOwner(Guid ownerId)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }
    }

    internal sealed class PlanRootProjection
    {
        public Guid PlanId { get; init; }
        public Guid OwnerId { get; init; }
        public string Name { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public Guid CurrentRevisionId { get; init; }
        public Guid? FrozenRevisionId { get; init; }
        public DateTimeOffset? FrozenAt { get; init; }
        public RevisionContextProjection? CurrentRevision { get; init; }
    }

    internal sealed class RevisionContextProjection
    {
        public Guid Id { get; init; }
        public Guid OwnerId { get; init; }
        public Guid PlanId { get; init; }
        public int RevisionNumber { get; init; }
    }

    internal sealed class RevisionIngredientProjection
    {
        public Guid IngredientId { get; init; }
        public int Position { get; init; }
        public string OriginalName { get; init; } = string.Empty;
        public Guid? CanonicalIngredientId { get; init; }
        public string? CanonicalKind { get; init; }
        public string? CanonicalName { get; init; }
        public string? DeclaredIngredientKind { get; init; }
        public Guid? UnmappedPackageId { get; init; }
        public string Stage { get; init; } = string.Empty;
        public string StockMode { get; init; } = string.Empty;
        public decimal Amount { get; init; }
        public string Unit { get; init; } = string.Empty;
    }

    internal sealed class PlanRevisionReservationProjection
    {
        public Guid ReservationId { get; init; }
        public Guid PlanIngredientId { get; init; }
        public Guid? InventoryItemId { get; init; }
        public decimal RequiredAmount { get; init; }
        public decimal FulfilledAmount { get; init; }
        public decimal ReservedAmount { get; init; }
        public string RequiredUnit { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
    }

    internal sealed class PoolPackageProjection
    {
        public Guid PackageId { get; init; }
        public Guid? CanonicalIngredientId { get; init; }
        public string Unit { get; init; } = string.Empty;
        public decimal CurrentAmount { get; init; }
    }

    internal sealed class PoolActiveReservationProjection
    {
        public Guid BrewPlanId { get; init; }
        public Guid? CanonicalIngredientId { get; init; }
        public Guid? InventoryItemId { get; init; }
        public string RequiredUnit { get; init; } = string.Empty;
        public decimal ReservedAmount { get; init; }
    }

    internal sealed class PlanReservationDetailProjection
    {
        public Guid ReservationId { get; init; }
        public Guid PlanRevisionId { get; init; }
        public Guid PlanIngredientId { get; init; }
        public string IngredientName { get; init; } = string.Empty;
        public string? DeclaredIngredientKind { get; init; }
        public Guid? CanonicalIngredientId { get; init; }
        public string? CanonicalKind { get; init; }
        public string? CanonicalName { get; init; }
        public Guid? InventoryItemId { get; init; }
        public string? PackageOriginalName { get; init; }
        public decimal RequiredAmount { get; init; }
        public decimal FulfilledAmount { get; init; }
        public decimal ReservedAmount { get; init; }
        public string RequiredUnit { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public DateTimeOffset? ExpiresAt { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public DateTimeOffset UpdatedAt { get; init; }
        public long ConcurrencyVersion { get; init; }
    }

    internal sealed class ReservationEventProjection
    {
        public Guid EventId { get; init; }
        public Guid ReservationId { get; init; }
        public Guid OperationId { get; init; }
        public decimal ReservedDelta { get; init; }
        public decimal FulfilledDelta { get; init; }
        public string Reason { get; init; } = string.Empty;
        public DateTimeOffset CreatedAt { get; init; }
    }
}
