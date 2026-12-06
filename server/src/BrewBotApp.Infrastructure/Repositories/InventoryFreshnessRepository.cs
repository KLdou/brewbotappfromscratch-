using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Validation;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class InventoryFreshnessRepository : IInventoryFreshnessRepository
{
    private readonly IUnitOfWork unitOfWork;

    public InventoryFreshnessRepository(IUnitOfWork unitOfWork)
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

    public Task<int> CountFreshnessAlertsAsync(
        Guid ownerId,
        InventoryFreshnessFilter filter,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateInputs(ownerId, filter);

        return this.BuildFilteredQuery(ownerId, filter).CountAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<InventoryFreshnessAlertItem>> ListFreshnessAlertsAsync(
        Guid ownerId,
        InventoryFreshnessFilter filter,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateInputs(ownerId, filter);

        var asOf = filter.AsOfDate;
        var cutoff = filter.ExpiringCutoffDate;

        var rows = await this.BuildFilteredQuery(ownerId, filter)
            .OrderBy(x =>
                x.BestBefore != null && x.BestBefore < asOf
                    ? 0
                    : (
                        x.BestBefore != null && x.BestBefore <= cutoff
                            ? 1
                            : (x.PackageState == "Open" ? 2 : 3)
                    )
            )
            .ThenBy(x => x.BestBefore == null ? 1 : 0)
            .ThenBy(x => x.BestBefore)
            .ThenBy(x => x.OpenedOn == null ? 1 : 0)
            .ThenBy(x => x.OpenedOn)
            .ThenBy(x => x.MilledOn == null ? 1 : 0)
            .ThenBy(x => x.MilledOn)
            .ThenBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Skip(filter.Offset)
            .Take(filter.Limit)
            .Select(x => new FreshnessProjection(
                x.Id,
                x.IngredientKind,
                x.CanonicalIngredientId,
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
                x.ConcurrencyVersion,
                x.GrainState,
                x.MilledOn,
                x.StorageLocation
            ))
            .ToListAsync(cancellationToken);

        return rows.Select(row =>
            {
                var isExpired = row.BestBefore is not null && row.BestBefore.Value < asOf;
                var isExpiringSoon =
                    row.BestBefore is not null
                    && row.BestBefore.Value >= asOf
                    && row.BestBefore.Value <= cutoff;
                var isOpen = string.Equals(row.PackageState, "Open", StringComparison.Ordinal);
                var isMilled = string.Equals(row.GrainState, "Milled", StringComparison.Ordinal);

                int? daysUntilBestBefore = row.BestBefore is null
                    ? null
                    : row.BestBefore.Value.DayNumber - asOf.DayNumber;
                int? daysSinceOpened = row.OpenedOn is null
                    ? null
                    : asOf.DayNumber - row.OpenedOn.Value.DayNumber;
                int? daysSinceMilled = row.MilledOn is null
                    ? null
                    : asOf.DayNumber - row.MilledOn.Value.DayNumber;

                return new InventoryFreshnessAlertItem(
                    new InventoryPackageSummary(
                        row.Id,
                        new IngredientIdentity(row.IngredientKind, row.CanonicalIngredientId),
                        row.CanonicalName,
                        row.OriginalName,
                        row.CurrentAmount,
                        row.InitialUnit,
                        row.PackageState,
                        row.AlphaAcidPercent,
                        row.OpenedOn,
                        row.BestBefore,
                        row.CreatedAt,
                        row.ArchivedAt,
                        row.ConcurrencyVersion
                    ),
                    row.GrainState,
                    row.MilledOn,
                    row.StorageLocation,
                    isExpired,
                    isExpiringSoon,
                    isOpen,
                    isMilled,
                    daysUntilBestBefore,
                    daysSinceOpened,
                    daysSinceMilled
                );
            })
            .ToArray();
    }

    private IQueryable<InventoryItemRow> BuildFilteredQuery(
        Guid ownerId,
        InventoryFreshnessFilter filter
    )
    {
        var basePredicate = InventoryPredicateBuilder.BuildFreshnessBasePredicate(ownerId, filter);
        var asOf = filter.AsOfDate;
        var cutoff = filter.ExpiringCutoffDate;
        var includeExpired = filter.IncludeExpired;
        var includeExpiringSoon = filter.IncludeExpiringSoon;
        var includeOpen = filter.IncludeOpen;
        var includeMilled = filter.IncludeMilled;

        return this
            .unitOfWork.GetTable<InventoryItemRow>()
            .AsNoTracking()
            .Where(basePredicate)
            .Where(x =>
                (includeExpired && x.BestBefore != null && x.BestBefore < asOf)
                || (
                    includeExpiringSoon
                    && x.BestBefore != null
                    && x.BestBefore >= asOf
                    && x.BestBefore <= cutoff
                )
                || (includeOpen && x.PackageState == "Open")
                || (includeMilled && x.GrainState == "Milled")
            );
    }

    private static void ValidateInputs(Guid ownerId, InventoryFreshnessFilter filter)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(filter);

        if (filter.Ingredients is not null)
        {
            var error = IngredientSelectionValidation.Validate(filter.Ingredients);
            if (error is not null)
            {
                throw new ArgumentException(
                    $"Invalid ingredients filter: {error.Field}",
                    nameof(filter)
                );
            }
        }
    }

    private sealed record FreshnessProjection(
        Guid Id,
        string? IngredientKind,
        Guid? CanonicalIngredientId,
        string? CanonicalName,
        string OriginalName,
        decimal CurrentAmount,
        string InitialUnit,
        string PackageState,
        decimal? AlphaAcidPercent,
        DateOnly? OpenedOn,
        DateOnly? BestBefore,
        DateTimeOffset CreatedAt,
        DateTimeOffset? ArchivedAt,
        long ConcurrencyVersion,
        string? GrainState,
        DateOnly? MilledOn,
        string? StorageLocation
    );
}
