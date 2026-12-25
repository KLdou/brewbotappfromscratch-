using System.Linq.Expressions;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Matching;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class InventoryMatchingRepository : IInventoryMatchingRepository
{
    private const string reservationStatusActive = "Active";

    private readonly IUnitOfWork unitOfWork;

    public InventoryMatchingRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public Task<string?> GetOwnerTimeZoneAsync(
        Guid ownerId,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        return this
            .unitOfWork.GetTable<UserSettingsRow>()
            .AsNoTracking()
            .Where(s => s.UserId == ownerId)
            .Select(s => s.TimeZone)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public Task<InventoryMatchingCanonicalInfo?> GetCanonicalIngredientAsync(
        Guid canonicalIngredientId,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (canonicalIngredientId == Guid.Empty)
        {
            throw new ArgumentException(
                "Canonical ingredient ID cannot be empty.",
                nameof(canonicalIngredientId)
            );
        }

        return this
            .unitOfWork.GetTable<CanonicalIngredientRow>()
            .AsNoTracking()
            .Where(c => c.Id == canonicalIngredientId)
            .Select(c => new InventoryMatchingCanonicalInfo(
                c.Id,
                c.ParentId,
                c.Kind,
                c.Name,
                c.IsActive
            ))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<InventoryMatchingPackageRecord>> ListCanonicalPackagesAsync(
        Guid ownerId,
        Guid canonicalIngredientId,
        string unit,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        if (canonicalIngredientId == Guid.Empty)
        {
            throw new ArgumentException(
                "Canonical ingredient ID cannot be empty.",
                nameof(canonicalIngredientId)
            );
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(unit);

        return await this
            .unitOfWork.GetTable<InventoryItemRow>()
            .AsNoTracking()
            .Where(x =>
                x.UserId == ownerId
                && x.ArchivedAt == null
                && x.CurrentAmount > 0m
                && x.CanonicalIngredientId == canonicalIngredientId
                && x.InitialUnit == unit
            )
            .Select(ProjectMatchingPackage())
            .ToListAsync(cancellationToken);
    }

    public async Task<
        IReadOnlyList<InventoryMatchingPackageRecord>
    > ListOtherActiveCanonicalPackagesAsync(
        Guid ownerId,
        string ingredientKind,
        Guid excludedCanonicalId,
        string unit,
        DateOnly asOfDate,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(ingredientKind);
        if (excludedCanonicalId == Guid.Empty)
        {
            throw new ArgumentException(
                "Excluded canonical ID cannot be empty.",
                nameof(excludedCanonicalId)
            );
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(unit);

        return await this
            .unitOfWork.GetTable<InventoryItemRow>()
            .AsNoTracking()
            .Where(x =>
                x.UserId == ownerId
                && x.ArchivedAt == null
                && x.CurrentAmount > 0m
                && x.InitialUnit == unit
                && x.CanonicalIngredientId != null
                && x.CanonicalIngredientId != excludedCanonicalId
                && x.CanonicalIngredient != null
                && x.CanonicalIngredient.IsActive
                && x.CanonicalIngredient.Kind == ingredientKind
                && (x.BestBefore == null || x.BestBefore >= asOfDate)
            )
            .Select(ProjectMatchingPackage())
            .ToListAsync(cancellationToken);
    }

    public async Task<
        IReadOnlyList<InventoryMatchingReservationRecord>
    > ListActiveReservationsForCanonicalsAsync(
        Guid ownerId,
        IReadOnlyCollection<Guid> canonicalIds,
        IReadOnlyCollection<Guid> packageIds,
        string unit,
        DateOnly asOfDate,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(canonicalIds);
        ArgumentNullException.ThrowIfNull(packageIds);
        ArgumentException.ThrowIfNullOrWhiteSpace(unit);

        var canonicalIdArray = canonicalIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        var packageIdArray = packageIds.Where(id => id != Guid.Empty).Distinct().ToArray();

        if (canonicalIdArray.Length == 0 && packageIdArray.Length == 0)
        {
            return [];
        }

        var baseQuery = this
            .unitOfWork.GetTable<InventoryReservationRow>()
            .AsNoTracking()
            .Where(r =>
                r.UserId == ownerId
                && r.Status == reservationStatusActive
                && r.RequiredUnit == unit
                && r.ReservedAmount > 0m
            );

        var itemsTable = this.unitOfWork.GetTable<InventoryItemRow>().AsNoTracking();
        var hasCanonicals = canonicalIdArray.Length > 0;
        var hasPackages = packageIdArray.Length > 0;

        var query =
            from r in baseQuery
            join item in itemsTable
                on new { r.UserId, Id = r.InventoryItemId } equals new
                {
                    item.UserId,
                    Id = (Guid?)item.Id,
                }
                into itemJoin
            from item in itemJoin.DefaultIfEmpty()
            where
                (
                    hasPackages
                    && r.InventoryItemId != null
                    && item != null
                    && item.ArchivedAt == null
                    && item.InitialUnit == unit
                    && packageIdArray.Contains(r.InventoryItemId.Value)
                )
                || (
                    hasCanonicals
                    && r.InventoryItemId != null
                    && item != null
                    && item.ArchivedAt == null
                    && item.InitialUnit == unit
                    && (item.BestBefore == null || item.BestBefore >= asOfDate)
                    && item.CanonicalIngredientId != null
                    && canonicalIdArray.Contains(item.CanonicalIngredientId.Value)
                )
                || (
                    hasCanonicals
                    && r.InventoryItemId == null
                    && r.CanonicalIngredientId != null
                    && canonicalIdArray.Contains(r.CanonicalIngredientId.Value)
                )
            select new InventoryMatchingReservationRecord(
                r.BrewPlanId,
                r.InventoryItemId,
                r.InventoryItemId != null
                    ? (item != null ? item.CanonicalIngredientId : null)
                    : r.CanonicalIngredientId,
                r.ReservedAmount,
                r.RequiredUnit
            );

        return await query.ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<InventoryCanonicalTagLink>> ListCanonicalTagsAsync(
        IReadOnlyCollection<Guid> canonicalIds,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(canonicalIds);

        var idArray = canonicalIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        if (idArray.Length == 0)
        {
            return [];
        }

        return await this
            .unitOfWork.GetTable<CanonicalIngredientTagRow>()
            .AsNoTracking()
            .Where(link => idArray.Contains(link.CanonicalIngredientId))
            .Join(
                this.unitOfWork.GetTable<IngredientTagRow>().AsNoTracking(),
                link => link.TagId,
                tag => tag.Id,
                (link, tag) =>
                    new InventoryCanonicalTagLink(link.CanonicalIngredientId, tag.Key, tag.Name)
            )
            .ToListAsync(cancellationToken);
    }

    private static Expression<
        Func<InventoryItemRow, InventoryMatchingPackageRecord>
    > ProjectMatchingPackage() =>
        x => new InventoryMatchingPackageRecord(
            new InventoryPackageDetails(
                new InventoryPackageSummary(
                    x.Id,
                    new IngredientIdentity(x.IngredientKind, x.CanonicalIngredientId),
                    x.CanonicalIngredient != null ? x.CanonicalIngredient.Name : null,
                    x.OriginalName,
                    x.CurrentAmount,
                    x.InitialUnit,
                    x.PackageState,
                    x.AlphaAcidPercent,
                    x.OpenedOn,
                    x.BestBefore,
                    x.CreatedAt,
                    x.ArchivedAt,
                    x.ConcurrencyVersion
                ),
                x.InitialAmount,
                x.ManufacturerName,
                x.CountryOfOrigin,
                x.Form,
                x.CropYear,
                x.ColorEbc,
                x.ExtractPercent,
                x.ExtractBasis,
                x.MoisturePercent,
                x.ConcentrationPercent,
                x.ConcentrationBasis,
                x.DensityGPerMl,
                x.GrainState,
                x.PurchasedOn,
                x.MilledOn,
                x.StorageLocation,
                x.Notes,
                x.UpdatedAt
            ),
            x.CanonicalIngredientId!.Value,
            x.CanonicalIngredient != null ? x.CanonicalIngredient.Name : x.OriginalName,
            x.CanonicalIngredient != null ? x.CanonicalIngredient.Kind : (x.IngredientKind ?? "")
        );
}
