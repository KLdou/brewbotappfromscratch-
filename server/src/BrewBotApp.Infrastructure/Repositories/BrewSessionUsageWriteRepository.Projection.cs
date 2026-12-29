using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionUsageWriteRepository
{
    private static readonly HashSet<string> allowedProjectionUnits = new(StringComparer.Ordinal)
    {
        "g",
        "ml",
        "each",
    };

    private static readonly HashSet<string> knownSessionStatuses = new(StringComparer.Ordinal)
    {
        "Brewing",
        "Fermenting",
        "Packaging",
        "Completed",
        "Cancelled",
    };

    internal enum BrewUsageProjectionOperationKind
    {
        Record = 0,
        Associate = 1,
        Correct = 2,
        Void = 3,
        PackageSwap = 4,
    }

    internal sealed record BrewUsageProjectionRequest(
        Guid OwnerId,
        Guid BrewSessionId,
        Guid BrewPlanId,
        Guid PlanRevisionId,
        bool SessionIsActive,
        string Unit,
        BrewUsageProjectionOperationKind OperationKind,
        Guid? ExistingUsageId,
        Guid? ProposedPlanIngredientId,
        decimal ProposedAmount,
        IReadOnlyList<KeyValuePair<Guid, decimal>> PackageDeltas,
        IReadOnlyList<BrewSessionUsageProjection.ScopedPlanChoice>? ExplicitAffectedPlanChoices =
            null,
        IReadOnlyList<BrewSessionUsageProjection.ScopedSiblingLineChoice>? ExplicitSiblingLineChoices =
            null
    );

    internal sealed record BrewUsageProjectionPackageEvidence(
        Guid PackageId,
        Guid? CanonicalIngredientId,
        string Unit,
        decimal AmountBefore,
        decimal AmountAfter,
        long ConcurrencyVersion
    );

    internal sealed record BrewUsageProjectionReservationEvidence(
        Guid ReservationId,
        Guid BrewPlanId,
        Guid PlanRevisionId,
        Guid PlanIngredientId,
        Guid? CanonicalIngredientId,
        Guid? InventoryItemId,
        string Unit,
        decimal RequiredAmount,
        decimal FulfilledAmount,
        decimal ReservedAmount,
        string Status,
        long ConcurrencyVersion,
        DateTimeOffset? ScheduledAt,
        DateOnly? ScheduledOn,
        string? PlanName
    );

    internal sealed record BrewUsageProjectionLineEvidence(
        Guid PlanIngredientId,
        decimal EffectiveUsageBefore,
        decimal EffectiveUsageAfter
    );

    internal sealed record BrewUsageProjectionEvidence(
        Guid BrewSessionId,
        Guid BrewPlanId,
        Guid PlanRevisionId,
        bool SessionIsActive,
        string Unit,
        IReadOnlyList<BrewUsageProjectionPackageEvidence> Packages,
        IReadOnlyList<BrewUsageProjectionReservationEvidence> Reservations,
        IReadOnlyList<BrewUsageProjectionLineEvidence> AffectedLines,
        BrewSessionUsageProjection.UsageProjectionResult Result,
        IReadOnlyList<string> LegacyNotes
    );

    internal async Task<CommandResult<BrewUsageProjectionEvidence>> BuildUsageProjectionAsync(
        BrewUsageProjectionRequest request,
        CancellationToken cancellationToken = default,
        EffectiveTrackedUsageLoadResult? preloadedHistory = null
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.PackageDeltas);

        var (deltasByPkg, reqError) = ValidateProjectionRequestShape(request);
        if (reqError is not null)
        {
            return CommandResult<BrewUsageProjectionEvidence>.Failure(reqError);
        }

        // 1. Verify owned session identity, known status, frozen plan/revision and active/terminal state
        var sessionMeta = await this
            .unitOfWork.GetTable<BrewSessionRow>()
            .AsNoTracking()
            .Where(s => s.UserId == request.OwnerId && s.Id == request.BrewSessionId)
            .Select(s => new
            {
                s.BrewPlanId,
                s.PlanRevisionId,
                s.Status,
                s.ArchivedAt,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (sessionMeta is null)
        {
            return CommandResult<BrewUsageProjectionEvidence>.Failure(
                new CommandError(CommandFailureKind.NotFound, "BrewSessionId")
            );
        }

        if (
            sessionMeta.ArchivedAt.HasValue
            || !knownSessionStatuses.Contains(sessionMeta.Status)
            || sessionMeta.BrewPlanId != request.BrewPlanId
            || sessionMeta.PlanRevisionId != request.PlanRevisionId
            || IsTerminalSessionStatus(sessionMeta.Status) == request.SessionIsActive
        )
        {
            return CommandResult<BrewUsageProjectionEvidence>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "BrewSessionId")
            );
        }

        // 2. Load effective current non-void tracked usages (with unambiguous rev1 legacy recovery)
        var historyResult = preloadedHistory is not null
            ? CommandResult<EffectiveTrackedUsageLoadResult>.Success(preloadedHistory)
            : await this.LoadEffectiveOwnTrackedUsagesAsync(
                request.OwnerId,
                request.BrewSessionId,
                request.BrewPlanId,
                request.PlanRevisionId,
                request.Unit,
                cancellationToken
            );
        if (!historyResult.IsSuccess)
        {
            return CommandResult<BrewUsageProjectionEvidence>.Failure(historyResult.Error!);
        }

        var facts = historyResult.Value!.Facts;
        EffectiveTrackedUsageFact? existingFact = null;
        if (request.ExistingUsageId is Guid existingId)
        {
            existingFact = facts.SingleOrDefault(f => f.UsageId == existingId);
            if (existingFact is null)
            {
                return CommandResult<BrewUsageProjectionEvidence>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "UsageId")
                );
            }
        }

        var deltaContractError = ValidateOperationPackageDeltas(request, deltasByPkg, existingFact);
        if (deltaContractError is not null)
        {
            return CommandResult<BrewUsageProjectionEvidence>.Failure(deltaContractError);
        }

        var touchedLineIds = new HashSet<Guid>();
        if (existingFact?.PlanIngredientId is Guid oldLineId)
        {
            touchedLineIds.Add(oldLineId);
        }

        if (request.ProposedPlanIngredientId is Guid newLineId)
        {
            touchedLineIds.Add(newLineId);
        }

        var usageBeforeByLine = facts
            .Where(f => f.PlanIngredientId.HasValue)
            .GroupBy(f => f.PlanIngredientId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

        var affectedLines = new List<BrewUsageProjectionLineEvidence>(touchedLineIds.Count);
        foreach (var lineId in touchedLineIds.OrderBy(id => id))
        {
            var before = usageBeforeByLine.GetValueOrDefault(lineId);
            var after = before;
            if (existingFact?.PlanIngredientId == lineId)
            {
                after -= existingFact.Amount;
            }

            if (
                request.OperationKind != BrewUsageProjectionOperationKind.Void
                && request.ProposedPlanIngredientId == lineId
            )
            {
                after += request.ProposedAmount;
            }

            if (after < 0m)
            {
                return CommandResult<BrewUsageProjectionEvidence>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "PlanIngredientId")
                );
            }

            affectedLines.Add(new BrewUsageProjectionLineEvidence(lineId, before, after));
        }

        // 3. Load touched own reservations once to discover touched exact pins & touched UNPINNED canonicals.
        // Pinned rows depend ONLY on their exact package and its CURRENT canonical (never historical canonical).
        // On terminal sessions, immutable own Fulfilled rows (ReservedAmount == 0) do not require live packages
        // or supply capacity.
        var includeImmutableFulfilled = request.SessionIsActive;
        var ownTouchedReservations =
            touchedLineIds.Count == 0
                ? []
                : await this
                    .unitOfWork.GetTable<InventoryReservationRow>()
                    .AsNoTracking()
                    .Where(r =>
                        r.UserId == request.OwnerId
                        && r.BrewPlanId == request.BrewPlanId
                        && r.PlanRevisionId == request.PlanRevisionId
                        && r.RequiredUnit == request.Unit
                        && touchedLineIds.Contains(r.PlanIngredientId)
                        && (
                            r.Status == "Active"
                            || (
                                r.Status == "Fulfilled"
                                && (includeImmutableFulfilled || r.ReservedAmount != 0m)
                            )
                        )
                    )
                    .Select(r => new
                    {
                        r.Id,
                        r.CanonicalIngredientId,
                        r.InventoryItemId,
                    })
                    .ToListAsync(cancellationToken);

        Guid? associateSourcePackageId =
            request.OperationKind == BrewUsageProjectionOperationKind.Associate
                ? deltasByPkg.Keys.Single()
                : null;

        var requiredSeedPackageIds = new HashSet<Guid>(deltasByPkg.Keys);
        var requiredNonArchivedSeedPackageIds = associateSourcePackageId.HasValue
            ? new HashSet<Guid>()
            : new HashSet<Guid>(deltasByPkg.Keys);
        if (existingFact is not null)
        {
            // Ensure old package is always in evidence, even when PackageDeltas is empty on unchanged stock.
            requiredSeedPackageIds.Add(existingFact.InventoryItemId);
            requiredNonArchivedSeedPackageIds.Add(existingFact.InventoryItemId);
        }

        var relevantCanonicals = new HashSet<Guid>();
        foreach (var r in ownTouchedReservations)
        {
            if (r.InventoryItemId is Guid pid)
            {
                requiredSeedPackageIds.Add(pid);
                requiredNonArchivedSeedPackageIds.Add(pid);
            }
            else if (r.CanonicalIngredientId is Guid cid)
            {
                relevantCanonicals.Add(cid);
            }
        }

        var loadedPackages = new Dictionary<Guid, BrewUsageProjectionPackageEvidence>();
        var seedError = await this.LoadNonArchivedPackagesIntoAsync(
            request.OwnerId,
            request.Unit,
            requiredSeedPackageIds,
            deltasByPkg,
            loadedPackages,
            relevantCanonicals,
            requireAllIds: requiredNonArchivedSeedPackageIds,
            cancellationToken
        );
        if (seedError is not null)
        {
            return CommandResult<BrewUsageProjectionEvidence>.Failure(seedError);
        }

        if (associateSourcePackageId is Guid assocPkgId && !loadedPackages.ContainsKey(assocPkgId))
        {
            // Historical Associate on an archived source package: verify owner, unit, archived state,
            // and empty balance while keeping the archived package out of live supply pools.
            var archivedSource = await this
                .unitOfWork.GetTable<InventoryItemRow>()
                .AsNoTracking()
                .Where(p =>
                    p.UserId == request.OwnerId
                    && p.Id == assocPkgId
                    && p.ArchivedAt != null
                    && p.InitialUnit == request.Unit
                )
                .Select(p => new { p.Id, p.CurrentAmount })
                .SingleOrDefaultAsync(cancellationToken);

            if (archivedSource is null || archivedSource.CurrentAmount != 0m)
            {
                return CommandResult<BrewUsageProjectionEvidence>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "InventoryItemId")
                );
            }
        }

        // 4. Load all non-archived packages in relevant canonical+unit pools ONCE (no iterative loop)
        if (relevantCanonicals.Count > 0)
        {
            var canonArray = relevantCanonicals.ToArray();
            var poolPkgIds = await this
                .unitOfWork.GetTable<InventoryItemRow>()
                .AsNoTracking()
                .Where(p =>
                    p.UserId == request.OwnerId
                    && p.ArchivedAt == null
                    && p.InitialUnit == request.Unit
                    && p.CanonicalIngredientId != null
                    && canonArray.Contains(p.CanonicalIngredientId.Value)
                )
                .Select(p => p.Id)
                .ToListAsync(cancellationToken);

            var missingPoolPkgIds = poolPkgIds
                .Where(id => !loadedPackages.ContainsKey(id))
                .ToHashSet();
            if (missingPoolPkgIds.Count > 0)
            {
                var poolPkgError = await this.LoadNonArchivedPackagesIntoAsync(
                    request.OwnerId,
                    request.Unit,
                    missingPoolPkgIds,
                    deltasByPkg,
                    loadedPackages,
                    relevantCanonicals,
                    requireAllIds: [],
                    cancellationToken
                );
                if (poolPkgError is not null)
                {
                    return CommandResult<BrewUsageProjectionEvidence>.Failure(poolPkgError);
                }
            }
        }

        // 5. Load all matching own & other reservations ONCE without pre-filtering revision/archived plan,
        // so contradictory active positive demand fails closed with InvalidData rather than being dropped.
        var pkgIdArray = loadedPackages.Keys.ToArray();
        var allCanonArray = relevantCanonicals.ToArray();
        var touchedLineArray = touchedLineIds.ToArray();

        var ownResRows = await this
            .unitOfWork.GetTable<InventoryReservationRow>()
            .AsNoTracking()
            .Where(r =>
                r.UserId == request.OwnerId
                && r.BrewPlanId == request.BrewPlanId
                && r.RequiredUnit == request.Unit
                && (
                    touchedLineArray.Contains(r.PlanIngredientId)
                    || (r.InventoryItemId != null && pkgIdArray.Contains(r.InventoryItemId.Value))
                    || (
                        r.InventoryItemId == null
                        && r.CanonicalIngredientId != null
                        && allCanonArray.Contains(r.CanonicalIngredientId.Value)
                    )
                )
            )
            .Select(r => new
            {
                r.Id,
                r.BrewPlanId,
                r.PlanRevisionId,
                r.PlanIngredientId,
                r.CanonicalIngredientId,
                r.InventoryItemId,
                r.RequiredUnit,
                r.RequiredAmount,
                r.FulfilledAmount,
                r.ReservedAmount,
                r.Status,
                r.ConcurrencyVersion,
            })
            .ToListAsync(cancellationToken);

        var otherResRows =
            pkgIdArray.Length == 0 && allCanonArray.Length == 0
                ? []
                : await this
                    .unitOfWork.GetTable<InventoryReservationRow>()
                    .AsNoTracking()
                    .Where(r =>
                        r.UserId == request.OwnerId
                        && r.BrewPlanId != request.BrewPlanId
                        && r.RequiredUnit == request.Unit
                        && r.Status == "Active"
                        && r.ReservedAmount > 0m
                        && (
                            (
                                r.InventoryItemId != null
                                && pkgIdArray.Contains(r.InventoryItemId.Value)
                            )
                            || (
                                r.InventoryItemId == null
                                && r.CanonicalIngredientId != null
                                && allCanonArray.Contains(r.CanonicalIngredientId.Value)
                            )
                        )
                    )
                    .Select(r => new
                    {
                        r.Id,
                        r.BrewPlanId,
                        r.PlanRevisionId,
                        r.PlanIngredientId,
                        r.CanonicalIngredientId,
                        r.InventoryItemId,
                        r.RequiredUnit,
                        r.RequiredAmount,
                        r.FulfilledAmount,
                        r.ReservedAmount,
                        r.Status,
                        r.ConcurrencyVersion,
                    })
                    .ToListAsync(cancellationToken);

        var loadedReservations = new List<BrewUsageProjectionReservationEvidence>();

        foreach (var r in ownResRows)
        {
            var isActivePositive =
                string.Equals(r.Status, "Active", StringComparison.Ordinal)
                && r.ReservedAmount > 0m;

            if (r.PlanRevisionId != request.PlanRevisionId)
            {
                if (isActivePositive)
                {
                    return CommandResult<BrewUsageProjectionEvidence>.Failure(
                        new CommandError(CommandFailureKind.InvalidData, "PlanRevisionId")
                    );
                }

                continue;
            }

            if (
                !string.Equals(r.Status, "Active", StringComparison.Ordinal)
                && !string.Equals(r.Status, "Fulfilled", StringComparison.Ordinal)
            )
            {
                continue;
            }

            if (
                !request.SessionIsActive
                && string.Equals(r.Status, "Fulfilled", StringComparison.Ordinal)
                && r.ReservedAmount == 0m
            )
            {
                continue;
            }

            if (r.InventoryItemId is Guid pid && !loadedPackages.ContainsKey(pid))
            {
                return CommandResult<BrewUsageProjectionEvidence>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "InventoryItemId")
                );
            }

            loadedReservations.Add(
                new BrewUsageProjectionReservationEvidence(
                    r.Id,
                    r.BrewPlanId,
                    r.PlanRevisionId,
                    r.PlanIngredientId,
                    r.CanonicalIngredientId,
                    r.InventoryItemId,
                    r.RequiredUnit,
                    r.RequiredAmount,
                    r.FulfilledAmount,
                    r.ReservedAmount,
                    r.Status,
                    r.ConcurrencyVersion,
                    ScheduledAt: null,
                    ScheduledOn: null,
                    PlanName: null
                )
            );
        }

        if (otherResRows.Count > 0)
        {
            var otherPlanIds = otherResRows.Select(r => r.BrewPlanId).Distinct().ToArray();
            var plansById = await this
                .unitOfWork.GetTable<BrewPlanRow>()
                .AsNoTracking()
                .Where(p => p.UserId == request.OwnerId && otherPlanIds.Contains(p.Id))
                .Select(p => new
                {
                    p.Id,
                    p.CurrentRevisionId,
                    p.ScheduledAt,
                    p.ScheduledOn,
                    p.ArchivedAt,
                })
                .ToDictionaryAsync(p => p.Id, cancellationToken);

            var expectedRevIds = plansById
                .Values.Select(p => p.CurrentRevisionId)
                .Distinct()
                .ToArray();
            var revsById = await this
                .unitOfWork.GetTable<BrewPlanRevisionRow>()
                .AsNoTracking()
                .Where(rev => rev.UserId == request.OwnerId && expectedRevIds.Contains(rev.Id))
                .Select(rev => new
                {
                    rev.Id,
                    rev.BrewPlanId,
                    rev.NameSnapshot,
                })
                .ToDictionaryAsync(rev => rev.Id, cancellationToken);

            foreach (var r in otherResRows)
            {
                if (!plansById.TryGetValue(r.BrewPlanId, out var plan) || plan.ArchivedAt.HasValue)
                {
                    return CommandResult<BrewUsageProjectionEvidence>.Failure(
                        new CommandError(CommandFailureKind.InvalidData, "BrewPlanId")
                    );
                }

                if (r.PlanRevisionId != plan.CurrentRevisionId)
                {
                    return CommandResult<BrewUsageProjectionEvidence>.Failure(
                        new CommandError(CommandFailureKind.InvalidData, "PlanRevisionId")
                    );
                }

                if (
                    !revsById.TryGetValue(plan.CurrentRevisionId, out var rev)
                    || rev.BrewPlanId != plan.Id
                )
                {
                    return CommandResult<BrewUsageProjectionEvidence>.Failure(
                        new CommandError(CommandFailureKind.InvalidData, "BrewPlanRevision")
                    );
                }

                if (r.InventoryItemId is Guid pid && !loadedPackages.ContainsKey(pid))
                {
                    return CommandResult<BrewUsageProjectionEvidence>.Failure(
                        new CommandError(CommandFailureKind.InvalidData, "InventoryItemId")
                    );
                }

                loadedReservations.Add(
                    new BrewUsageProjectionReservationEvidence(
                        r.Id,
                        r.BrewPlanId,
                        r.PlanRevisionId,
                        r.PlanIngredientId,
                        r.CanonicalIngredientId,
                        r.InventoryItemId,
                        r.RequiredUnit,
                        r.RequiredAmount,
                        r.FulfilledAmount,
                        r.ReservedAmount,
                        r.Status,
                        r.ConcurrencyVersion,
                        plan.ScheduledAt,
                        plan.ScheduledOn,
                        rev.NameSnapshot
                    )
                );
            }
        }

        var orderedPackages = loadedPackages.Values.OrderBy(p => p.PackageId).ToArray();
        var orderedReservations = loadedReservations
            .OrderBy(r => r.BrewPlanId)
            .ThenBy(r => r.PlanIngredientId)
            .ThenBy(r => r.ReservationId)
            .ToArray();

        var projectionInput = new BrewSessionUsageProjection.ProjectionInput(
            request.BrewPlanId,
            request.SessionIsActive,
            orderedPackages
                .Select(p => new BrewSessionUsageProjection.PackageBalanceSnapshot(
                    p.PackageId,
                    p.CanonicalIngredientId,
                    p.Unit,
                    p.AmountBefore,
                    p.AmountAfter
                ))
                .ToArray(),
            orderedReservations
                .Select(r => new BrewSessionUsageProjection.ReservationSnapshot(
                    r.ReservationId,
                    r.BrewPlanId,
                    r.PlanIngredientId,
                    r.PlanName,
                    r.ScheduledAt,
                    r.ScheduledOn,
                    r.CanonicalIngredientId,
                    r.InventoryItemId,
                    r.Unit,
                    r.RequiredAmount,
                    r.FulfilledAmount,
                    r.ReservedAmount,
                    r.Status
                ))
                .ToArray(),
            affectedLines
                .Select(l => new BrewSessionUsageProjection.AffectedOwnLineInput(
                    l.PlanIngredientId,
                    l.EffectiveUsageBefore,
                    l.EffectiveUsageAfter
                ))
                .ToArray(),
            request.ExplicitAffectedPlanChoices,
            request.ExplicitSiblingLineChoices
        );

        var projected = BrewSessionUsageProjection.Project(projectionInput);
        return CommandResult<BrewUsageProjectionEvidence>.Success(
            new BrewUsageProjectionEvidence(
                request.BrewSessionId,
                request.BrewPlanId,
                request.PlanRevisionId,
                request.SessionIsActive,
                request.Unit,
                orderedPackages,
                orderedReservations,
                affectedLines,
                projected,
                historyResult.Value!.LegacyNotes
            )
        );
    }

    private async Task<CommandError?> LoadNonArchivedPackagesIntoAsync(
        Guid ownerId,
        string unit,
        HashSet<Guid> packageIds,
        Dictionary<Guid, decimal> deltasByPkg,
        Dictionary<Guid, BrewUsageProjectionPackageEvidence> loadedPackages,
        HashSet<Guid> relevantCanonicals,
        HashSet<Guid> requireAllIds,
        CancellationToken cancellationToken
    )
    {
        if (packageIds.Count == 0)
        {
            return null;
        }

        var idArray = packageIds.ToArray();
        var rows = await this
            .unitOfWork.GetTable<InventoryItemRow>()
            .AsNoTracking()
            .Where(p =>
                p.UserId == ownerId
                && p.ArchivedAt == null
                && p.InitialUnit == unit
                && idArray.Contains(p.Id)
            )
            .Select(p => new
            {
                p.Id,
                p.CanonicalIngredientId,
                p.InitialUnit,
                p.CurrentAmount,
                p.ConcurrencyVersion,
            })
            .ToListAsync(cancellationToken);

        foreach (var row in rows)
        {
            var delta = deltasByPkg.GetValueOrDefault(row.Id);
            decimal after;
            try
            {
                after = checked(row.CurrentAmount + delta);
            }
            catch (OverflowException)
            {
                return new CommandError(CommandFailureKind.InvalidData, "PackageDeltas");
            }

            if (after < 0m || row.CurrentAmount < 0m)
            {
                return new CommandError(CommandFailureKind.InvalidData, "PackageDeltas");
            }

            loadedPackages[row.Id] = new BrewUsageProjectionPackageEvidence(
                row.Id,
                row.CanonicalIngredientId,
                row.InitialUnit,
                row.CurrentAmount,
                after,
                row.ConcurrencyVersion
            );
            if (row.CanonicalIngredientId is Guid cid)
            {
                relevantCanonicals.Add(cid);
            }
        }

        foreach (var requiredId in requireAllIds)
        {
            if (!loadedPackages.ContainsKey(requiredId))
            {
                return new CommandError(CommandFailureKind.InvalidData, "InventoryItemId");
            }
        }

        return null;
    }

    private static (
        Dictionary<Guid, decimal> DeltasByPkg,
        CommandError? Error
    ) ValidateProjectionRequestShape(BrewUsageProjectionRequest request)
    {
        var deltas = new Dictionary<Guid, decimal>(request.PackageDeltas.Count);
        if (
            request.OwnerId == Guid.Empty
            || request.BrewSessionId == Guid.Empty
            || request.BrewPlanId == Guid.Empty
            || request.PlanRevisionId == Guid.Empty
        )
        {
            return (deltas, new CommandError(CommandFailureKind.InvalidData, "ProjectionRequest"));
        }

        if (!allowedProjectionUnits.Contains(request.Unit))
        {
            return (deltas, new CommandError(CommandFailureKind.InvalidData, "Unit"));
        }

        var isEach = string.Equals(request.Unit, "each", StringComparison.Ordinal);
        if (isEach && decimal.Truncate(request.ProposedAmount) != request.ProposedAmount)
        {
            return (deltas, new CommandError(CommandFailureKind.InvalidData, "ProposedAmount"));
        }

        switch (request.OperationKind)
        {
            case BrewUsageProjectionOperationKind.Record:
            case BrewUsageProjectionOperationKind.Associate:
                if (request.ExistingUsageId.HasValue || request.ProposedAmount <= 0m)
                {
                    return (
                        deltas,
                        new CommandError(CommandFailureKind.InvalidData, "ProjectionRequest")
                    );
                }

                break;
            case BrewUsageProjectionOperationKind.Correct:
            case BrewUsageProjectionOperationKind.PackageSwap:
                if (!request.ExistingUsageId.HasValue || request.ProposedAmount <= 0m)
                {
                    return (
                        deltas,
                        new CommandError(CommandFailureKind.InvalidData, "ProjectionRequest")
                    );
                }

                break;
            case BrewUsageProjectionOperationKind.Void:
                if (
                    !request.ExistingUsageId.HasValue
                    || request.ProposedAmount != 0m
                    || request.ProposedPlanIngredientId.HasValue
                )
                {
                    return (
                        deltas,
                        new CommandError(CommandFailureKind.InvalidData, "ProjectionRequest")
                    );
                }

                break;
            default:
                return (deltas, new CommandError(CommandFailureKind.InvalidData, "OperationKind"));
        }

        if (!IsRepresentableNumeric18Scale6(request.ProposedAmount))
        {
            return (deltas, new CommandError(CommandFailureKind.InvalidData, "ProposedAmount"));
        }

        foreach (var pair in request.PackageDeltas)
        {
            if (
                pair.Key == Guid.Empty
                || !IsRepresentableNumeric18Scale6(pair.Value)
                || !deltas.TryAdd(pair.Key, pair.Value)
            )
            {
                return (deltas, new CommandError(CommandFailureKind.InvalidData, "PackageDeltas"));
            }

            if (isEach && decimal.Truncate(pair.Value) != pair.Value)
            {
                return (deltas, new CommandError(CommandFailureKind.InvalidData, "PackageDeltas"));
            }
        }

        return (deltas, null);
    }

    private static bool IsRepresentableNumeric18Scale6(decimal value) =>
        value >= -InventoryAuditJson.MaxNumeric18Scale6
        && value <= InventoryAuditJson.MaxNumeric18Scale6
        && decimal.Round(value, 6, MidpointRounding.AwayFromZero) == value;

    private static CommandError? ValidateOperationPackageDeltas(
        BrewUsageProjectionRequest request,
        Dictionary<Guid, decimal> deltasByPkg,
        EffectiveTrackedUsageFact? existingFact
    )
    {
        switch (request.OperationKind)
        {
            case BrewUsageProjectionOperationKind.Record:
                if (
                    deltasByPkg.Count != 1
                    || deltasByPkg.Values.Single() != -request.ProposedAmount
                )
                {
                    return new CommandError(CommandFailureKind.InvalidData, "PackageDeltas");
                }

                break;

            case BrewUsageProjectionOperationKind.Associate:
                if (deltasByPkg.Count != 1 || deltasByPkg.Values.Single() != 0m)
                {
                    return new CommandError(CommandFailureKind.InvalidData, "PackageDeltas");
                }

                break;

            case BrewUsageProjectionOperationKind.PackageSwap:
                if (
                    existingFact is null
                    || deltasByPkg.Count != 2
                    || !deltasByPkg.TryGetValue(existingFact.InventoryItemId, out var oldReturn)
                    || oldReturn < 0m
                    || oldReturn > existingFact.Amount
                )
                {
                    return new CommandError(CommandFailureKind.InvalidData, "PackageDeltas");
                }

                var newEntry = deltasByPkg.Single(kv => kv.Key != existingFact.InventoryItemId);
                if (newEntry.Value != -request.ProposedAmount)
                {
                    return new CommandError(CommandFailureKind.InvalidData, "PackageDeltas");
                }

                break;

            case BrewUsageProjectionOperationKind.Correct:
                if (existingFact is null || deltasByPkg.Count > 1)
                {
                    return new CommandError(CommandFailureKind.InvalidData, "PackageDeltas");
                }

                if (
                    deltasByPkg.Count == 1
                    && !deltasByPkg.ContainsKey(existingFact.InventoryItemId)
                )
                {
                    return new CommandError(CommandFailureKind.InvalidData, "PackageDeltas");
                }

                break;

            case BrewUsageProjectionOperationKind.Void:
                if (existingFact is null || deltasByPkg.Count > 1)
                {
                    return new CommandError(CommandFailureKind.InvalidData, "PackageDeltas");
                }

                if (
                    deltasByPkg.Count == 1
                    && (
                        !deltasByPkg.TryGetValue(existingFact.InventoryItemId, out var voidReturn)
                        || voidReturn < 0m
                        || voidReturn > existingFact.Amount
                    )
                )
                {
                    return new CommandError(CommandFailureKind.InvalidData, "PackageDeltas");
                }

                break;
        }

        return null;
    }
}
