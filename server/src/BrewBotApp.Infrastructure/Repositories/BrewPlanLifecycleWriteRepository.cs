using System.Text.Json;
using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Models.Commands;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Persistence;
using BrewBotApp.BrewingCalculations.Volumes;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class BrewPlanLifecycleWriteRepository : IBrewPlanLifecycleWriteRepository
{
    private const string scheduleOperationKind = "ScheduleBrewPlan";
    private const string confirmOperationKind = "ConfirmBrewPlan";
    private const string cancelOperationKind = "CancelBrewPlan";
    private const string retryOperationKind = "RetryBrewPlan";
    private const string archiveOperationKind = "ArchiveBrewPlan";

    private const string auditEntityKind = "BrewPlan";
    private const string scheduleAuditAction = "BrewPlanScheduled";
    private const string confirmAuditAction = "BrewPlanConfirmed";
    private const string cancelAuditAction = "BrewPlanCancelled";
    private const string retryAuditAction = "BrewPlanRetried";
    private const string archiveAuditAction = "BrewPlanArchived";

    private const string statusDraft = "Draft";
    private const string statusPlanned = "Planned";
    private const string statusCancelled = "Cancelled";
    private const string statusCompleted = "Completed";
    private const string reservationStatusActive = "Active";
    private const string reservationStatusCancelled = "Cancelled";
    private const string stockModeAssumedAvailable = "AssumedAvailable";

    private const string idempotencyUniqueConstraint = "uq_domain_operation_idempotency";
    private const string revisionUniqueConstraint = "uq_brew_plan_revision_revision";

    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly IBrewVolumeAndEquipmentCalculator volumeCalculator;
    private readonly TimeProvider timeProvider;

    public BrewPlanLifecycleWriteRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        IBrewVolumeAndEquipmentCalculator volumeCalculator,
        TimeProvider timeProvider
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.volumeCalculator =
            volumeCalculator ?? throw new ArgumentNullException(nameof(volumeCalculator));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<CommandResult<ScheduleBrewPlanResult>> SchedulePlanAsync(
        Guid ownerId,
        PreparedScheduleBrewPlan command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(command);

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );
        if (existingOperation is not null)
        {
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                existingOperation,
                scheduleOperationKind,
                command.RequestHash,
                command.ExpectedConcurrencyVersion
            );
            if (replayError is not null)
            {
                return CommandResult<ScheduleBrewPlanResult>.Failure(replayError);
            }

            var (ok, payload) =
                await this.LoadAndParseSingleAuditAsync<BrewPlanAuditSnapshots.PlanDetailsAuditPayload>(
                    ownerId,
                    existingOperation.Id,
                    command.BrewPlanId,
                    scheduleAuditAction,
                    BrewPlanAuditSnapshots.TryParsePlanScheduledAudit,
                    cancellationToken
                );
            if (!ok || payload is null)
            {
                return CommandResult<ScheduleBrewPlanResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<ScheduleBrewPlanResult>.Success(
                new ScheduleBrewPlanResult(
                    existingOperation.Id,
                    payload.PlanDetails,
                    existingOperation.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        await BrewPlanWriteLocks.AcquireOwnerPlanLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var (planRow, planErr) = await this.LoadOwnedPlanForUpdateAsync(
            ownerId,
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion,
            allowDraft: true,
            allowPlanned: true,
            allowCancelled: false,
            allowCompleted: false,
            requireUnfrozen: true,
            cancellationToken
        );
        if (planErr is not null)
        {
            return CommandResult<ScheduleBrewPlanResult>.Failure(planErr);
        }

        var revision = await this.LoadRevisionAsNoTrackingAsync(
            ownerId,
            planRow!.Id,
            planRow.CurrentRevisionId,
            cancellationToken
        );
        if (revision is null)
        {
            return CommandResult<ScheduleBrewPlanResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "CurrentRevisionId")
            );
        }

        DateOnly? effectiveScheduledOn = null;
        DateTimeOffset? effectiveScheduledAt = null;
        string? effectiveTimeZone = null;

        if (!string.Equals(command.SchedulePrecision, "Unscheduled", StringComparison.Ordinal))
        {
            effectiveTimeZone =
                command.ScheduleTimeZone
                ?? await this.ResolveUserTimeZoneAsync(ownerId, cancellationToken);

            if (string.Equals(command.SchedulePrecision, "Date", StringComparison.Ordinal))
            {
                effectiveScheduledOn = command.ScheduledOn;
            }
            else
            {
                effectiveScheduledAt = InventoryAuditJson.TruncateToUtcMicroseconds(
                    command.ScheduledAt!.Value.ToUniversalTime()
                );
                effectiveScheduledOn =
                    command.ScheduledOn
                    ?? DeriveLocalDate(effectiveScheduledAt.Value, effectiveTimeZone);
            }
        }

        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        var operationId = Guid.NewGuid();

        planRow.SchedulePrecision = command.SchedulePrecision;
        planRow.ScheduledOn = effectiveScheduledOn;
        planRow.ScheduledAt = effectiveScheduledAt;
        planRow.ScheduleTimeZone = effectiveTimeZone;
        planRow.UpdatedAt = now;
        var nextVersion = this.AdvanceRowVersion(planRow, command.ExpectedConcurrencyVersion);

        var opRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            scheduleOperationKind,
            command.IdempotencyKey,
            command.RequestHash,
            now
        );
        opRow.TargetPlanId = planRow.Id;
        this.unitOfWork.Add(opRow);

        var details = await this.BuildCurrentPlanDetailsAsync(
            ownerId,
            planRow,
            revision,
            nextVersion,
            sessionReference: null,
            cancellationToken
        );

        using var auditDoc = BrewPlanAuditSnapshots.CreatePlanScheduledAudit(details);
        this.unitOfWork.Add(
            CreateAuditRow(ownerId, operationId, planRow.Id, scheduleAuditAction, auditDoc, now)
        );

        var saveErr = await this.CommitWithExceptionMappingAsync(transaction, cancellationToken);
        if (saveErr is not null)
        {
            return CommandResult<ScheduleBrewPlanResult>.Failure(saveErr);
        }

        return CommandResult<ScheduleBrewPlanResult>.Success(
            new ScheduleBrewPlanResult(operationId, details, now, WasReplayed: false)
        );
    }

    public async Task<CommandResult<ConfirmBrewPlanResult>> ConfirmPlanAsync(
        Guid ownerId,
        PreparedConfirmBrewPlan command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(command);

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );
        if (existingOperation is not null)
        {
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                existingOperation,
                confirmOperationKind,
                command.RequestHash,
                command.ExpectedConcurrencyVersion
            );
            if (replayError is not null)
            {
                return CommandResult<ConfirmBrewPlanResult>.Failure(replayError);
            }

            var (ok, payload) =
                await this.LoadAndParseSingleAuditAsync<BrewPlanAuditSnapshots.PlanConfirmedAuditPayload>(
                    ownerId,
                    existingOperation.Id,
                    command.BrewPlanId,
                    confirmAuditAction,
                    BrewPlanAuditSnapshots.TryParsePlanConfirmedAudit,
                    cancellationToken
                );
            if (!ok || payload is null)
            {
                return CommandResult<ConfirmBrewPlanResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<ConfirmBrewPlanResult>.Success(
                new ConfirmBrewPlanResult(
                    existingOperation.Id,
                    payload.PlanDetails,
                    payload.Coverage,
                    payload.Reservations,
                    existingOperation.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        // Canonical lock order: Idempotency -> OwnerStock -> OwnerPlan
        await InventoryWriteLocks.AcquireOwnerStockLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );
        await BrewPlanWriteLocks.AcquireOwnerPlanLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var (planRow, planErr) = await this.LoadOwnedPlanForUpdateAsync(
            ownerId,
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion,
            allowDraft: true,
            allowPlanned: false,
            allowCancelled: false,
            allowCompleted: false,
            requireUnfrozen: true,
            cancellationToken
        );
        if (planErr is not null)
        {
            return CommandResult<ConfirmBrewPlanResult>.Failure(planErr);
        }

        var revision = await this.LoadRevisionAsNoTrackingAsync(
            ownerId,
            planRow!.Id,
            planRow.CurrentRevisionId,
            cancellationToken
        );
        if (revision is null)
        {
            return CommandResult<ConfirmBrewPlanResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "CurrentRevisionId")
            );
        }

        var hasExistingReservations = await this
            .unitOfWork.GetTable<InventoryReservationRow>()
            .AsNoTracking()
            .Where(r => r.UserId == ownerId && r.BrewPlanId == planRow.Id)
            .AnyAsync(cancellationToken);
        if (hasExistingReservations)
        {
            return CommandResult<ConfirmBrewPlanResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "Status")
            );
        }

        var ingredients = await this.LoadIngredientsAsNoTrackingAsync(
            ownerId,
            planRow.Id,
            revision.Id,
            cancellationToken
        );
        var trackedIngredients = ingredients
            .Where(i =>
                !string.Equals(i.StockMode, stockModeAssumedAvailable, StringComparison.Ordinal)
            )
            .ToList();
        if (
            trackedIngredients.Any(i =>
                !i.CanonicalIngredientId.HasValue && !i.UnmappedPackageId.HasValue
            )
        )
        {
            return CommandResult<ConfirmBrewPlanResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "Ingredients")
            );
        }

        var steps = await this.LoadStepsAsNoTrackingAsync(
            ownerId,
            planRow.Id,
            revision.Id,
            cancellationToken
        );
        var style = await this.LoadStyleAsync(revision.BeerStyleId, cancellationToken);
        var canonicalMap = await this.LoadCanonicalInfoMapAsync(
            ingredients
                .Where(i => i.CanonicalIngredientId.HasValue)
                .Select(i => i.CanonicalIngredientId!.Value),
            cancellationToken
        );

        var canonicalIds = trackedIngredients
            .Where(i => i.CanonicalIngredientId.HasValue)
            .Select(i => i.CanonicalIngredientId!.Value)
            .Distinct()
            .ToArray();
        var unmappedPackageIds = trackedIngredients
            .Where(i => !i.CanonicalIngredientId.HasValue && i.UnmappedPackageId.HasValue)
            .Select(i => i.UnmappedPackageId!.Value)
            .Distinct()
            .ToArray();

        var poolPackages =
            canonicalIds.Length == 0 && unmappedPackageIds.Length == 0
                ? []
                : await this
                    .unitOfWork.GetTable<InventoryItemRow>()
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
                    .Select(item => new PackageStockInfo(
                        item.Id,
                        item.CanonicalIngredientId,
                        item.OriginalName,
                        item.InitialUnit,
                        item.CurrentAmount
                    ))
                    .ToListAsync(cancellationToken);

        var allRelevantPackageIds = poolPackages
            .Select(p => p.PackageId)
            .Concat(unmappedPackageIds)
            .Distinct()
            .ToArray();

        // Also load canonical IDs of any unmapped packages that were later mapped via INV-13
        var extraCanonicalIds = poolPackages
            .Where(p => p.CanonicalIngredientId.HasValue)
            .Select(p => p.CanonicalIngredientId!.Value)
            .Except(canonicalIds)
            .ToArray();

        if (extraCanonicalIds.Length > 0)
        {
            var extraPackages = await this
                .unitOfWork.GetTable<InventoryItemRow>()
                .AsNoTracking()
                .Where(item =>
                    item.UserId == ownerId
                    && item.ArchivedAt == null
                    && item.CanonicalIngredientId != null
                    && extraCanonicalIds.Contains(item.CanonicalIngredientId.Value)
                )
                .Select(item => new PackageStockInfo(
                    item.Id,
                    item.CanonicalIngredientId,
                    item.OriginalName,
                    item.InitialUnit,
                    item.CurrentAmount
                ))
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
            allRelevantPackageIds = poolPackages
                .Select(p => p.PackageId)
                .Concat(unmappedPackageIds)
                .Distinct()
                .ToArray();
        }

        var activeReservations =
            canonicalIds.Length == 0 && allRelevantPackageIds.Length == 0
                ? []
                : await this
                    .unitOfWork.GetTable<InventoryReservationRow>()
                    .AsNoTracking()
                    .Where(r =>
                        r.UserId == ownerId
                        && r.Status == reservationStatusActive
                        && r.ReservedAmount > 0m
                        && (
                            (
                                r.CanonicalIngredientId != null
                                && canonicalIds.Contains(r.CanonicalIngredientId.Value)
                            )
                            || (
                                r.InventoryItemId != null
                                && allRelevantPackageIds.Contains(r.InventoryItemId.Value)
                            )
                        )
                    )
                    .Select(r => new ActiveReservationInfo(
                        r.CanonicalIngredientId,
                        r.InventoryItemId,
                        r.RequiredUnit,
                        r.ReservedAmount
                    ))
                    .ToListAsync(cancellationToken);

        var packageById = poolPackages.ToDictionary(p => p.PackageId);
        var canonicalPackageLookup = poolPackages
            .Where(p => p.CanonicalIngredientId.HasValue)
            .ToDictionary(p => p.PackageId, p => p.CanonicalIngredientId!.Value);

        var canonicalPhysicalTotals = poolPackages
            .Where(p => p.CanonicalIngredientId.HasValue)
            .GroupBy(p => (p.CanonicalIngredientId!.Value, p.Unit))
            .ToDictionary(g => g.Key, g => g.Sum(x => x.CurrentAmount));

        var otherReservedByCanonical = new Dictionary<(Guid CanonicalId, string Unit), decimal>();
        var otherReservedByPackage = new Dictionary<(Guid PackageId, string Unit), decimal>();

        foreach (var res in activeReservations)
        {
            if (res.InventoryItemId.HasValue)
            {
                var pkgKey = (res.InventoryItemId.Value, res.RequiredUnit);
                otherReservedByPackage[pkgKey] =
                    otherReservedByPackage.GetValueOrDefault(pkgKey) + res.ReservedAmount;
            }

            Guid? poolCanonical = res.CanonicalIngredientId;
            if (
                !poolCanonical.HasValue
                && res.InventoryItemId.HasValue
                && canonicalPackageLookup.TryGetValue(res.InventoryItemId.Value, out var mappedId)
            )
            {
                poolCanonical = mappedId;
            }

            if (poolCanonical.HasValue)
            {
                var canKey = (poolCanonical.Value, res.RequiredUnit);
                otherReservedByCanonical[canKey] =
                    otherReservedByCanonical.GetValueOrDefault(canKey) + res.ReservedAmount;
            }
        }

        var remainingCanonicalFree = new Dictionary<(Guid CanonicalId, string Unit), decimal>();
        foreach (var kv in canonicalPhysicalTotals)
        {
            remainingCanonicalFree[kv.Key] = Math.Max(
                0m,
                kv.Value - otherReservedByCanonical.GetValueOrDefault(kv.Key)
            );
        }

        var remainingPackageFree = new Dictionary<(Guid PackageId, string Unit), decimal>();
        foreach (var pkg in poolPackages)
        {
            var pkgKey = (pkg.PackageId, pkg.Unit);
            remainingPackageFree[pkgKey] = Math.Max(
                0m,
                pkg.CurrentAmount - otherReservedByPackage.GetValueOrDefault(pkgKey)
            );
        }

        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        var operationId = Guid.NewGuid();

        var opRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            confirmOperationKind,
            command.IdempotencyKey,
            command.RequestHash,
            now
        );
        opRow.TargetPlanId = planRow.Id;
        this.unitOfWork.Add(opRow);

        planRow.Status = statusPlanned;
        planRow.UpdatedAt = now;
        var nextVersion = this.AdvanceRowVersion(planRow, command.ExpectedConcurrencyVersion);

        var reservationItems = new List<BrewPlanReservationItem>(trackedIngredients.Count);
        var coverageLines = new List<BrewPlanIngredientCoverageLine>(ingredients.Count);
        var coverageLineContexts = new List<(
            BrewPlanIngredientRow Ing,
            PackageStockInfo? Pkg,
            bool IsAssumed,
            bool PackageMissingOrArchived
        )>(ingredients.Count);
        var sufficientCount = 0;
        var shortfallCount = 0;
        var assumedCount = 0;
        var unmappedCount = 0;

        foreach (var ing in ingredients)
        {
            BrewPlanWriteRepository.CanonicalInfo? canInfo = null;
            if (ing.CanonicalIngredientId.HasValue)
            {
                canonicalMap.TryGetValue(ing.CanonicalIngredientId.Value, out canInfo);
            }

            var identity = new IngredientIdentity(
                canInfo?.Kind ?? ing.IngredientKind,
                ing.CanonicalIngredientId
            );

            if (string.Equals(ing.StockMode, stockModeAssumedAvailable, StringComparison.Ordinal))
            {
                assumedCount++;
                coverageLines.Add(
                    new BrewPlanIngredientCoverageLine(
                        ing.Id,
                        ing.Position,
                        ing.OriginalName,
                        identity,
                        canInfo?.Name,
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
                        null,
                        null,
                        null,
                        "AssumedAvailable"
                    )
                );
                coverageLineContexts.Add((ing, null, true, false));
                continue;
            }

            if (!ing.CanonicalIngredientId.HasValue)
            {
                unmappedCount++;
            }

            decimal totalPhysical;
            decimal otherPlansReserved;
            decimal allocated;
            decimal freeAfter;
            Guid? boundPackageId = null;
            string? boundPackageName = null;
            PackageStockInfo? boundPkgInfo = null;
            var packageMissingOrArchived = false;

            if (ing.CanonicalIngredientId.HasValue)
            {
                var poolKey = (ing.CanonicalIngredientId.Value, ing.Unit);
                totalPhysical = canonicalPhysicalTotals.GetValueOrDefault(poolKey);
                otherPlansReserved = otherReservedByCanonical.GetValueOrDefault(poolKey);
                var avail = remainingCanonicalFree.GetValueOrDefault(poolKey);
                allocated = Math.Min(ing.Amount, avail);
                if (string.Equals(ing.Unit, "each", StringComparison.Ordinal))
                {
                    allocated = Math.Truncate(allocated);
                }

                remainingCanonicalFree[poolKey] = avail - allocated;
                freeAfter = Math.Max(0m, remainingCanonicalFree[poolKey]);
            }
            else if (ing.UnmappedPackageId.HasValue)
            {
                boundPackageId = ing.UnmappedPackageId.Value;
                var pkgKey = (boundPackageId.Value, ing.Unit);
                if (
                    packageById.TryGetValue(boundPackageId.Value, out var pkg)
                    && string.Equals(pkg.Unit, ing.Unit, StringComparison.Ordinal)
                )
                {
                    boundPkgInfo = pkg;
                    totalPhysical = pkg.CurrentAmount;
                    boundPackageName = pkg.OriginalName;
                    var otherPkg = otherReservedByPackage.GetValueOrDefault(pkgKey);
                    var pkgAvail = remainingPackageFree.GetValueOrDefault(pkgKey);
                    decimal effectiveAvail;
                    if (pkg.CanonicalIngredientId.HasValue)
                    {
                        var mappedCanKey = (pkg.CanonicalIngredientId.Value, ing.Unit);
                        var totalCanPhysical = canonicalPhysicalTotals.GetValueOrDefault(
                            mappedCanKey
                        );
                        var otherCan = otherReservedByCanonical.GetValueOrDefault(mappedCanKey);
                        otherPlansReserved =
                            otherPkg
                            + Math.Max(
                                0m,
                                Math.Max(0m, pkg.CurrentAmount - otherPkg)
                                    - Math.Max(0m, totalCanPhysical - otherCan)
                            );
                        effectiveAvail = Math.Min(
                            pkgAvail,
                            remainingCanonicalFree.GetValueOrDefault(mappedCanKey)
                        );
                    }
                    else
                    {
                        otherPlansReserved = otherPkg;
                        effectiveAvail = pkgAvail;
                    }

                    allocated = Math.Min(ing.Amount, effectiveAvail);
                    if (string.Equals(ing.Unit, "each", StringComparison.Ordinal))
                    {
                        allocated = Math.Truncate(allocated);
                    }

                    remainingPackageFree[pkgKey] = pkgAvail - allocated;
                    if (pkg.CanonicalIngredientId.HasValue)
                    {
                        var mappedCanKey = (pkg.CanonicalIngredientId.Value, ing.Unit);
                        remainingCanonicalFree[mappedCanKey] = Math.Max(
                            0m,
                            remainingCanonicalFree.GetValueOrDefault(mappedCanKey) - allocated
                        );
                        freeAfter = Math.Min(
                            Math.Max(0m, remainingPackageFree[pkgKey]),
                            Math.Max(0m, remainingCanonicalFree[mappedCanKey])
                        );
                    }
                    else
                    {
                        freeAfter = Math.Max(0m, remainingPackageFree[pkgKey]);
                    }
                }
                else
                {
                    totalPhysical = 0m;
                    otherPlansReserved = otherReservedByPackage.GetValueOrDefault(pkgKey);
                    allocated = 0m;
                    freeAfter = 0m;
                    packageMissingOrArchived = true;
                }
            }
            else
            {
                return CommandResult<ConfirmBrewPlanResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "Ingredients")
                );
            }

            var resId = Guid.NewGuid();
            var eventId = Guid.NewGuid();
            var reason = allocated > 0m ? "PlanConfirmed" : "PlanConfirmedShortfall";

            var resRow = new InventoryReservationRow
            {
                Id = resId,
                UserId = ownerId,
                BrewPlanId = planRow.Id,
                PlanRevisionId = revision.Id,
                PlanIngredientId = ing.Id,
                CanonicalIngredientId = ing.CanonicalIngredientId,
                InventoryItemId = boundPackageId,
                RequiredAmount = ing.Amount,
                RequiredUnit = ing.Unit,
                FulfilledAmount = 0m,
                ReservedAmount = allocated,
                Status = reservationStatusActive,
                ExpiresAt = null,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            };
            this.unitOfWork.Add(resRow);

            var eventRow = new ReservationEventRow
            {
                Id = eventId,
                UserId = ownerId,
                ReservationId = resId,
                OperationId = operationId,
                ReservedDelta = allocated,
                FulfilledDelta = 0m,
                Reason = reason,
                CreatedAt = now,
            };
            this.unitOfWork.Add(eventRow);

            var shortfall = Math.Max(0m, ing.Amount - allocated);
            string coverageStatus;
            if (shortfall <= 0m)
            {
                coverageStatus = "Sufficient";
                sufficientCount++;
            }
            else if (packageMissingOrArchived)
            {
                coverageStatus = "PackageMissingOrArchived";
                shortfallCount++;
            }
            else if (allocated > 0m)
            {
                coverageStatus = "PartialShortfall";
                shortfallCount++;
            }
            else
            {
                coverageStatus = "OutOfStock";
                shortfallCount++;
            }

            coverageLines.Add(
                new BrewPlanIngredientCoverageLine(
                    ing.Id,
                    ing.Position,
                    ing.OriginalName,
                    identity,
                    canInfo?.Name,
                    ing.UnmappedPackageId,
                    ing.Stage,
                    ing.StockMode,
                    ing.Amount,
                    ing.Unit,
                    totalPhysical,
                    allocated,
                    0m,
                    otherPlansReserved,
                    freeAfter,
                    shortfall,
                    0m,
                    resId,
                    reservationStatusActive,
                    boundPackageId,
                    coverageStatus
                )
            );
            coverageLineContexts.Add((ing, boundPkgInfo, false, packageMissingOrArchived));

            reservationItems.Add(
                new BrewPlanReservationItem(
                    resId,
                    revision.Id,
                    ing.Id,
                    ing.OriginalName,
                    identity,
                    canInfo?.Name,
                    boundPackageId,
                    boundPackageName,
                    ing.Amount,
                    0m,
                    allocated,
                    shortfall,
                    ing.Unit,
                    reservationStatusActive,
                    null,
                    now,
                    now,
                    1L,
                    [
                        new BrewPlanReservationEventItem(
                            eventId,
                            operationId,
                            allocated,
                            0m,
                            reason,
                            now
                        ),
                    ]
                )
            );
        }

        // Finalize FreeStockAmount across all lines after the entire plan allocation finishes
        // so ConfirmBrewPlanResult.Coverage matches an immediate GetPlanCoverageAsync call.
        for (var idx = 0; idx < coverageLines.Count; idx++)
        {
            var ctx = coverageLineContexts[idx];
            if (ctx.IsAssumed || ctx.PackageMissingOrArchived)
            {
                continue;
            }

            decimal finalFree;
            if (ctx.Ing.CanonicalIngredientId.HasValue)
            {
                var poolKey = (ctx.Ing.CanonicalIngredientId.Value, ctx.Ing.Unit);
                finalFree = Math.Max(0m, remainingCanonicalFree.GetValueOrDefault(poolKey));
            }
            else if (ctx.Ing.UnmappedPackageId.HasValue && ctx.Pkg is not null)
            {
                var pkgKey = (ctx.Ing.UnmappedPackageId.Value, ctx.Ing.Unit);
                var pkgFree = Math.Max(0m, remainingPackageFree.GetValueOrDefault(pkgKey));
                if (ctx.Pkg.CanonicalIngredientId.HasValue)
                {
                    var mappedCanKey = (ctx.Pkg.CanonicalIngredientId.Value, ctx.Ing.Unit);
                    var canFree = Math.Max(
                        0m,
                        remainingCanonicalFree.GetValueOrDefault(mappedCanKey)
                    );
                    finalFree = Math.Min(pkgFree, canFree);
                }
                else
                {
                    finalFree = pkgFree;
                }
            }
            else
            {
                finalFree = 0m;
            }

            if (finalFree != coverageLines[idx].FreeStockAmount)
            {
                coverageLines[idx] = coverageLines[idx] with { FreeStockAmount = finalFree };
            }
        }

        var details = BrewPlanWriteRepository.BuildDetailsDto(
            planRow,
            nextVersion,
            revision,
            style,
            ingredients,
            canonicalMap,
            steps
        );
        var coverage = new BrewPlanCoverage(
            planRow.Id,
            planRow.Status,
            revision.Id,
            revision.RevisionNumber,
            IsCurrentRevision: true,
            IsFrozen: false,
            coverageLines,
            sufficientCount,
            shortfallCount,
            assumedCount,
            unmappedCount
        );

        using var auditDoc = BrewPlanAuditSnapshots.CreatePlanConfirmedAudit(
            details,
            coverage,
            reservationItems
        );
        this.unitOfWork.Add(
            CreateAuditRow(ownerId, operationId, planRow.Id, confirmAuditAction, auditDoc, now)
        );

        var saveErr = await this.CommitWithExceptionMappingAsync(transaction, cancellationToken);
        if (saveErr is not null)
        {
            return CommandResult<ConfirmBrewPlanResult>.Failure(saveErr);
        }

        return CommandResult<ConfirmBrewPlanResult>.Success(
            new ConfirmBrewPlanResult(
                operationId,
                details,
                coverage,
                reservationItems,
                now,
                WasReplayed: false
            )
        );
    }

    public async Task<CommandResult<CancelBrewPlanResult>> CancelPlanAsync(
        Guid ownerId,
        PreparedCancelBrewPlan command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(command);

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );
        if (existingOperation is not null)
        {
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                existingOperation,
                cancelOperationKind,
                command.RequestHash,
                command.ExpectedConcurrencyVersion
            );
            if (replayError is not null)
            {
                return CommandResult<CancelBrewPlanResult>.Failure(replayError);
            }

            var (ok, payload) =
                await this.LoadAndParseSingleAuditAsync<BrewPlanAuditSnapshots.PlanCancelledAuditPayload>(
                    ownerId,
                    existingOperation.Id,
                    command.BrewPlanId,
                    cancelAuditAction,
                    BrewPlanAuditSnapshots.TryParsePlanCancelledAudit,
                    cancellationToken
                );
            if (!ok || payload is null)
            {
                return CommandResult<CancelBrewPlanResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<CancelBrewPlanResult>.Success(
                new CancelBrewPlanResult(
                    existingOperation.Id,
                    payload.PlanDetails,
                    payload.ReleasedReservations,
                    existingOperation.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        // Canonical lock order: Idempotency -> OwnerStock -> OwnerPlan
        await InventoryWriteLocks.AcquireOwnerStockLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );
        await BrewPlanWriteLocks.AcquireOwnerPlanLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var (planRow, planErr) = await this.LoadOwnedPlanForUpdateAsync(
            ownerId,
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion,
            allowDraft: true,
            allowPlanned: true,
            allowCancelled: false,
            allowCompleted: false,
            requireUnfrozen: true,
            cancellationToken
        );
        if (planErr is not null)
        {
            return CommandResult<CancelBrewPlanResult>.Failure(planErr);
        }

        var activeReservations = await this
            .unitOfWork.GetTable<InventoryReservationRow>()
            .Where(r =>
                r.UserId == ownerId
                && r.BrewPlanId == planRow!.Id
                && r.Status == reservationStatusActive
            )
            .OrderBy(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .ToListAsync(cancellationToken);

        foreach (var r in activeReservations)
        {
            if (r.ConcurrencyVersion == long.MaxValue)
            {
                return CommandResult<CancelBrewPlanResult>.Failure(
                    new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion")
                );
            }
        }

        var revision = await this.LoadRevisionAsNoTrackingAsync(
            ownerId,
            planRow!.Id,
            planRow.CurrentRevisionId,
            cancellationToken
        );
        if (revision is null)
        {
            return CommandResult<CancelBrewPlanResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "CurrentRevisionId")
            );
        }

        var ingredients = await this.LoadIngredientsAsNoTrackingAsync(
            ownerId,
            planRow.Id,
            revision.Id,
            cancellationToken
        );
        var steps = await this.LoadStepsAsNoTrackingAsync(
            ownerId,
            planRow.Id,
            revision.Id,
            cancellationToken
        );
        var style = await this.LoadStyleAsync(revision.BeerStyleId, cancellationToken);
        var canonicalMap = await this.LoadCanonicalInfoMapAsync(
            ingredients
                .Where(i => i.CanonicalIngredientId.HasValue)
                .Select(i => i.CanonicalIngredientId!.Value)
                .Concat(
                    activeReservations
                        .Where(r => r.CanonicalIngredientId.HasValue)
                        .Select(r => r.CanonicalIngredientId!.Value)
                ),
            cancellationToken
        );

        var pkgIds = activeReservations
            .Where(r => r.InventoryItemId.HasValue)
            .Select(r => r.InventoryItemId!.Value)
            .Distinct()
            .ToArray();
        var pkgNames =
            pkgIds.Length == 0
                ? new Dictionary<Guid, string>()
                : await this
                    .unitOfWork.GetTable<InventoryItemRow>()
                    .AsNoTracking()
                    .Where(p => p.UserId == ownerId && pkgIds.Contains(p.Id))
                    .Select(p => new { p.Id, p.OriginalName })
                    .ToDictionaryAsync(p => p.Id, p => p.OriginalName, cancellationToken);
        var ingMap = ingredients.ToDictionary(i => i.Id);

        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        var operationId = Guid.NewGuid();
        var reasonText = command.Reason ?? "PlanCancelled";

        var opRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            cancelOperationKind,
            command.IdempotencyKey,
            command.RequestHash,
            now
        );
        opRow.TargetPlanId = planRow.Id;
        this.unitOfWork.Add(opRow);

        planRow.Status = statusCancelled;
        planRow.UpdatedAt = now;
        var nextVersion = this.AdvanceRowVersion(planRow, command.ExpectedConcurrencyVersion);

        var releasedItems = new List<BrewPlanReservationItem>(activeReservations.Count);
        foreach (var res in activeReservations)
        {
            var prevReserved = res.ReservedAmount;
            var resNextVersion = this.AdvanceReservationRowVersion(res);
            res.Status = reservationStatusCancelled;
            res.ReservedAmount = 0m;
            res.UpdatedAt = now;

            var eventId = Guid.NewGuid();
            var delta = prevReserved == 0m ? 0m : -prevReserved;
            this.unitOfWork.Add(
                new ReservationEventRow
                {
                    Id = eventId,
                    UserId = ownerId,
                    ReservationId = res.Id,
                    OperationId = operationId,
                    ReservedDelta = delta,
                    FulfilledDelta = 0m,
                    Reason = reasonText,
                    CreatedAt = now,
                }
            );

            ingMap.TryGetValue(res.PlanIngredientId, out var ing);
            BrewPlanWriteRepository.CanonicalInfo? canInfo = null;
            if (res.CanonicalIngredientId.HasValue)
            {
                canonicalMap.TryGetValue(res.CanonicalIngredientId.Value, out canInfo);
            }

            string? pkgName = null;
            if (res.InventoryItemId.HasValue)
            {
                pkgNames.TryGetValue(res.InventoryItemId.Value, out pkgName);
            }

            var deficit = Math.Max(0m, res.RequiredAmount - res.FulfilledAmount);
            releasedItems.Add(
                new BrewPlanReservationItem(
                    res.Id,
                    res.PlanRevisionId,
                    res.PlanIngredientId,
                    ing?.OriginalName ?? pkgName ?? canInfo?.Name ?? "Ingredient",
                    new IngredientIdentity(
                        canInfo?.Kind ?? ing?.IngredientKind,
                        res.CanonicalIngredientId
                    ),
                    canInfo?.Name,
                    res.InventoryItemId,
                    pkgName,
                    res.RequiredAmount,
                    res.FulfilledAmount,
                    0m,
                    deficit,
                    res.RequiredUnit,
                    reservationStatusCancelled,
                    res.ExpiresAt,
                    res.CreatedAt,
                    now,
                    resNextVersion,
                    [
                        new BrewPlanReservationEventItem(
                            eventId,
                            operationId,
                            delta,
                            0m,
                            reasonText,
                            now
                        ),
                    ]
                )
            );
        }

        var details = BrewPlanWriteRepository.BuildDetailsDto(
            planRow,
            nextVersion,
            revision,
            style,
            ingredients,
            canonicalMap,
            steps
        );

        using var auditDoc = BrewPlanAuditSnapshots.CreatePlanCancelledAudit(
            details,
            releasedItems
        );
        this.unitOfWork.Add(
            CreateAuditRow(ownerId, operationId, planRow.Id, cancelAuditAction, auditDoc, now)
        );

        var saveErr = await this.CommitWithExceptionMappingAsync(transaction, cancellationToken);
        if (saveErr is not null)
        {
            return CommandResult<CancelBrewPlanResult>.Failure(saveErr);
        }

        return CommandResult<CancelBrewPlanResult>.Success(
            new CancelBrewPlanResult(operationId, details, releasedItems, now, WasReplayed: false)
        );
    }

    public async Task<CommandResult<RetryBrewPlanResult>> RetryPlanAsync(
        Guid ownerId,
        PreparedRetryBrewPlan command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(command);

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );
        if (existingOperation is not null)
        {
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                existingOperation,
                retryOperationKind,
                command.RequestHash,
                1L
            );
            if (replayError is not null)
            {
                return CommandResult<RetryBrewPlanResult>.Failure(replayError);
            }

            var (ok, payload) =
                await this.LoadAndParseSingleAuditAsync<BrewPlanAuditSnapshots.PlanRetriedAuditPayload>(
                    ownerId,
                    existingOperation.Id,
                    entityId: null,
                    retryAuditAction,
                    BrewPlanAuditSnapshots.TryParsePlanRetriedAudit,
                    cancellationToken
                );
            if (!ok || payload is null)
            {
                return CommandResult<RetryBrewPlanResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<RetryBrewPlanResult>.Success(
                new RetryBrewPlanResult(
                    existingOperation.Id,
                    payload.SourceBrewPlanId,
                    payload.PlanDetails,
                    payload.Resources,
                    payload.EquipmentWarnings,
                    existingOperation.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        await BrewPlanWriteLocks.AcquireOwnerPlanLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var sourcePlan = await this
            .unitOfWork.GetTable<BrewPlanRow>()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                p => p.UserId == ownerId && p.Id == command.SourceBrewPlanId,
                cancellationToken
            );
        if (sourcePlan is null)
        {
            return CommandResult<RetryBrewPlanResult>.Failure(
                new CommandError(CommandFailureKind.NotFound, "SourceBrewPlanId")
            );
        }

        if (!command.AllowArchivedSource && sourcePlan.ArchivedAt.HasValue)
        {
            return CommandResult<RetryBrewPlanResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "ArchivedAt")
            );
        }

        if (!string.Equals(sourcePlan.Status, statusCancelled, StringComparison.Ordinal))
        {
            return CommandResult<RetryBrewPlanResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "Status")
            );
        }

        var sourceRevId = sourcePlan.FrozenRevisionId ?? sourcePlan.CurrentRevisionId;
        var sourceRevision = await this.LoadRevisionAsNoTrackingAsync(
            ownerId,
            sourcePlan.Id,
            sourceRevId,
            cancellationToken
        );
        if (sourceRevision is null)
        {
            return CommandResult<RetryBrewPlanResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "CurrentRevisionId")
            );
        }

        var oldIngredients = await this.LoadIngredientsAsNoTrackingAsync(
            ownerId,
            sourcePlan.Id,
            sourceRevision.Id,
            cancellationToken
        );
        var oldSteps = await this.LoadStepsAsNoTrackingAsync(
            ownerId,
            sourcePlan.Id,
            sourceRevision.Id,
            cancellationToken
        );
        var oldEquipment = await this.LoadEquipmentAsNoTrackingAsync(
            ownerId,
            sourcePlan.Id,
            sourceRevision.Id,
            cancellationToken
        );
        var oldWaterGroups = await this.LoadWaterGroupsAsNoTrackingAsync(
            ownerId,
            sourcePlan.Id,
            sourceRevision.Id,
            cancellationToken
        );
        var oldWaterAdditions = await this.LoadWaterAdditionsAsNoTrackingAsync(
            ownerId,
            sourcePlan.Id,
            sourceRevision.Id,
            cancellationToken
        );

        var style = await this.LoadStyleAsync(sourceRevision.BeerStyleId, cancellationToken);
        var canonicalMap = await this.LoadCanonicalInfoMapAsync(
            oldIngredients
                .Where(i => i.CanonicalIngredientId.HasValue)
                .Select(i => i.CanonicalIngredientId!.Value),
            cancellationToken
        );
        var equipmentWarnings = await this.EvaluateClonedEquipmentWarningsAsync(
            ownerId,
            oldEquipment,
            sourceRevision.TargetVolumeMl,
            sourceRevision.TargetVolumeBasis,
            cancellationToken
        );

        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        var operationId = Guid.NewGuid();
        var newPlanId = Guid.NewGuid();
        var newRevisionId = Guid.NewGuid();
        var newName = command.Name ?? BuildRetryPlanName(sourcePlan.Name);
        var newRevisionName = $"{newName} v1";
        if (newRevisionName.Length > 200)
        {
            newRevisionName = newName;
        }

        // Phase 1: DomainOperation (Prepared)
        var opRow = new DomainOperationRow
        {
            Id = operationId,
            UserId = ownerId,
            Kind = retryOperationKind,
            IdempotencyKey = command.IdempotencyKey,
            RequestHash = command.RequestHash,
            Status = "Prepared",
            TargetPlanId = null,
            CommittedAt = null,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };
        this.unitOfWork.Add(opRow);
        var saveErr = await this.SaveWithExceptionMappingAsync(cancellationToken);
        if (saveErr is not null)
        {
            return CommandResult<RetryBrewPlanResult>.Failure(saveErr);
        }

        // Phase 2: New BrewPlan (Draft, deferred FK -> CurrentRevisionId)
        var newPlanRow = new BrewPlanRow
        {
            Id = newPlanId,
            UserId = ownerId,
            SourceRecipeVersionId = sourcePlan.SourceRecipeVersionId,
            SourceRecipeName = sourcePlan.SourceRecipeName,
            Name = newName,
            Status = statusDraft,
            ScheduledOn = null,
            ScheduledAt = null,
            ScheduleTimeZone = null,
            SchedulePrecision = "Unscheduled",
            FrozenAt = null,
            CurrentCalculationId = null,
            Notes = command.Notes ?? sourcePlan.Notes,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
            ArchivedAt = null,
            CurrentRevisionId = newRevisionId,
            FrozenRevisionId = null,
        };
        this.unitOfWork.Add(newPlanRow);
        saveErr = await this.SaveWithExceptionMappingAsync(cancellationToken);
        if (saveErr is not null)
        {
            return CommandResult<RetryBrewPlanResult>.Failure(saveErr);
        }

        // Phase 3: New BrewPlanRevision + cloned ingredients, equipment, water
        var newRevisionRow = BrewPlanWriteRepository.CloneRevisionHeader(
            sourceRevision,
            newRevisionId,
            revisionNumber: 1,
            newRevisionName,
            operationId,
            now,
            overrideBrewPlanId: newPlanId
        );
        this.unitOfWork.Add(newRevisionRow);

        var oldToNewIngredientId = new Dictionary<Guid, Guid>(oldIngredients.Count);
        var (clonedIngredients, _) = BrewPlanWriteRepository.CloneIngredients(
            oldIngredients,
            newRevisionId,
            now,
            oldToNewIngredientId,
            overrideBrewPlanId: newPlanId
        );
        foreach (var ingRow in clonedIngredients)
        {
            this.unitOfWork.Add(ingRow);
        }

        var clonedEquipment = BrewPlanWriteRepository.CloneEquipment(
            oldEquipment,
            newRevisionId,
            now,
            overrideBrewPlanId: newPlanId
        );
        foreach (var eqRow in clonedEquipment)
        {
            this.unitOfWork.Add(eqRow);
        }

        var (clonedWater, clonedAdditions) = BrewPlanWriteRepository.CloneWater(
            oldWaterGroups,
            oldWaterAdditions,
            oldToNewIngredientId,
            newRevisionId,
            now,
            overrideBrewPlanId: newPlanId
        );
        foreach (var wRow in clonedWater)
        {
            this.unitOfWork.Add(wRow);
        }

        foreach (var aRow in clonedAdditions)
        {
            this.unitOfWork.Add(aRow);
        }

        saveErr = await this.SaveWithExceptionMappingAsync(cancellationToken);
        if (saveErr is not null)
        {
            return CommandResult<RetryBrewPlanResult>.Failure(saveErr);
        }

        // Phase 4: Cloned steps in topological depth waves
        var (clonedSteps, stepErr) = await BrewPlanWriteRepository.SaveClonedStepsInWavesCoreAsync(
            this.unitOfWork,
            this.SaveWithExceptionMappingAsync,
            oldSteps,
            newRevisionId,
            oldToNewIngredientId,
            now,
            cancellationToken,
            overrideBrewPlanId: newPlanId
        );
        if (stepErr is not null)
        {
            return CommandResult<RetryBrewPlanResult>.Failure(stepErr);
        }

        // Phase 5: Commit DomainOperation + DomainAudit under SuppressConcurrencyVersionAdvance
        var details = BrewPlanWriteRepository.BuildDetailsDto(
            newPlanRow,
            1L,
            newRevisionRow,
            style,
            clonedIngredients,
            canonicalMap,
            clonedSteps
        );
        var resources = new BrewPlanResources(
            new BrewPlanResourceContext(
                newPlanId,
                newRevisionId,
                1,
                newPlanRow.SourceRecipeVersionId,
                newRevisionRow.SourceRecipeVersionId,
                IsCurrent: true,
                IsFrozen: false
            ),
            clonedEquipment
                .OrderBy(e => e.Role)
                .ThenBy(e => e.Id)
                .Select(e => new BrewPlanEquipmentSnapshot(
                    e.Id,
                    e.EquipmentId,
                    e.PowerId,
                    e.Role,
                    e.NameSnapshot,
                    e.CapacityMl,
                    e.WorkingMinMl,
                    e.WorkingMaxMl,
                    e.FermentationMaxMl,
                    e.Watts,
                    e.HeatingCPerSecond,
                    e.BoilOffMlPerHour,
                    e.CreatedAt
                ))
                .ToList(),
            BrewPlanWriteRepository.BuildWaterGroupDtos(
                clonedWater,
                clonedAdditions,
                clonedIngredients,
                canonicalMap
            )
        );

        using var auditDoc = BrewPlanAuditSnapshots.CreatePlanRetriedAudit(
            sourcePlan.Id,
            details,
            resources,
            equipmentWarnings
        );
        using (this.dbContext.SuppressConcurrencyVersionAdvance())
        {
            opRow.TargetPlanId = newPlanId;
            opRow.Status = "Committed";
            opRow.CommittedAt = now;
            opRow.UpdatedAt = now;
            this.unitOfWork.Add(
                CreateAuditRow(ownerId, operationId, newPlanId, retryAuditAction, auditDoc, now)
            );
            saveErr = await this.CommitWithExceptionMappingAsync(transaction, cancellationToken);
            if (saveErr is not null)
            {
                return CommandResult<RetryBrewPlanResult>.Failure(saveErr);
            }
        }

        return CommandResult<RetryBrewPlanResult>.Success(
            new RetryBrewPlanResult(
                operationId,
                sourcePlan.Id,
                details,
                resources,
                equipmentWarnings,
                now,
                WasReplayed: false
            )
        );
    }

    public async Task<CommandResult<ArchiveBrewPlanResult>> ArchivePlanAsync(
        Guid ownerId,
        PreparedArchiveBrewPlan command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(command);

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );
        if (existingOperation is not null)
        {
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                existingOperation,
                archiveOperationKind,
                command.RequestHash,
                command.ExpectedConcurrencyVersion
            );
            if (replayError is not null)
            {
                return CommandResult<ArchiveBrewPlanResult>.Failure(replayError);
            }

            var (ok, payload) =
                await this.LoadAndParseSingleAuditAsync<BrewPlanAuditSnapshots.PlanDetailsAuditPayload>(
                    ownerId,
                    existingOperation.Id,
                    command.BrewPlanId,
                    archiveAuditAction,
                    BrewPlanAuditSnapshots.TryParsePlanArchivedAudit,
                    cancellationToken
                );
            if (!ok || payload is null)
            {
                return CommandResult<ArchiveBrewPlanResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<ArchiveBrewPlanResult>.Success(
                new ArchiveBrewPlanResult(
                    existingOperation.Id,
                    payload.PlanDetails,
                    existingOperation.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        await BrewPlanWriteLocks.AcquireOwnerPlanLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var (planRow, planErr) = await this.LoadOwnedPlanForUpdateAsync(
            ownerId,
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion,
            allowDraft: true,
            allowPlanned: false,
            allowCancelled: true,
            allowCompleted: true,
            requireUnfrozen: false,
            cancellationToken
        );
        if (planErr is not null)
        {
            return CommandResult<ArchiveBrewPlanResult>.Failure(planErr);
        }

        var revision = await this.LoadRevisionAsNoTrackingAsync(
            ownerId,
            planRow!.Id,
            planRow.CurrentRevisionId,
            cancellationToken
        );
        if (revision is null)
        {
            return CommandResult<ArchiveBrewPlanResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "CurrentRevisionId")
            );
        }

        BrewPlanSessionReference? sessionReference = null;
        if (planRow.FrozenRevisionId.HasValue)
        {
            sessionReference = await this
                .unitOfWork.GetTable<BrewSessionRow>()
                .AsNoTracking()
                .Where(s => s.UserId == ownerId && s.BrewPlanId == planRow.Id)
                .Select(s => new BrewPlanSessionReference(
                    s.Id,
                    s.Status,
                    s.PlanRevisionId,
                    s.ArchivedAt
                ))
                .FirstOrDefaultAsync(cancellationToken);
        }

        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        var operationId = Guid.NewGuid();

        planRow.ArchivedAt = now;
        planRow.UpdatedAt = now;
        var nextVersion = this.AdvanceRowVersion(planRow, command.ExpectedConcurrencyVersion);

        var opRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            archiveOperationKind,
            command.IdempotencyKey,
            command.RequestHash,
            now
        );
        opRow.TargetPlanId = planRow.Id;
        this.unitOfWork.Add(opRow);

        var details = await this.BuildCurrentPlanDetailsAsync(
            ownerId,
            planRow,
            revision,
            nextVersion,
            sessionReference,
            cancellationToken
        );

        using var auditDoc = BrewPlanAuditSnapshots.CreatePlanArchivedAudit(details);
        this.unitOfWork.Add(
            CreateAuditRow(ownerId, operationId, planRow.Id, archiveAuditAction, auditDoc, now)
        );

        var saveErr = await this.CommitWithExceptionMappingAsync(transaction, cancellationToken);
        if (saveErr is not null)
        {
            return CommandResult<ArchiveBrewPlanResult>.Failure(saveErr);
        }

        return CommandResult<ArchiveBrewPlanResult>.Success(
            new ArchiveBrewPlanResult(operationId, details, now, WasReplayed: false)
        );
    }

    private async Task<(BrewPlanRow? Plan, CommandError? Error)> LoadOwnedPlanForUpdateAsync(
        Guid ownerId,
        Guid brewPlanId,
        long expectedConcurrencyVersion,
        bool allowDraft,
        bool allowPlanned,
        bool allowCancelled,
        bool allowCompleted,
        bool requireUnfrozen,
        CancellationToken cancellationToken
    )
    {
        var plan = await this
            .unitOfWork.GetTable<BrewPlanRow>()
            .SingleOrDefaultAsync(
                p => p.UserId == ownerId && p.Id == brewPlanId,
                cancellationToken
            );

        if (plan is null)
        {
            return (null, new CommandError(CommandFailureKind.NotFound, "BrewPlanId"));
        }

        if (plan.ArchivedAt.HasValue)
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "ArchivedAt"));
        }

        var statusAllowed =
            (allowDraft && string.Equals(plan.Status, statusDraft, StringComparison.Ordinal))
            || (allowPlanned && string.Equals(plan.Status, statusPlanned, StringComparison.Ordinal))
            || (
                allowCancelled
                && string.Equals(plan.Status, statusCancelled, StringComparison.Ordinal)
            )
            || (
                allowCompleted
                && string.Equals(plan.Status, statusCompleted, StringComparison.Ordinal)
            );

        if (!statusAllowed || (requireUnfrozen && plan.FrozenRevisionId.HasValue))
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "Status"));
        }

        if (
            plan.ConcurrencyVersion == long.MaxValue
            || plan.ConcurrencyVersion != expectedConcurrencyVersion
        )
        {
            return (
                null,
                new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion")
            );
        }

        return (plan, null);
    }

    private async Task<string> ResolveUserTimeZoneAsync(
        Guid ownerId,
        CancellationToken cancellationToken
    )
    {
        var raw = await this
            .unitOfWork.GetTable<UserSettingsRow>()
            .AsNoTracking()
            .Where(s => s.UserId == ownerId)
            .Select(s => s.TimeZone)
            .FirstOrDefaultAsync(cancellationToken);

        if (string.IsNullOrWhiteSpace(raw))
        {
            return "UTC";
        }

        var trimmed = raw.Trim();
        if (string.Equals(trimmed, "UTC", StringComparison.OrdinalIgnoreCase))
        {
            return "UTC";
        }

        return TimeZoneInfo.TryConvertIanaIdToWindowsId(trimmed, out _) ? trimmed : "UTC";
    }

    private static DateOnly DeriveLocalDate(DateTimeOffset utcInstant, string timeZoneId)
    {
        if (string.Equals(timeZoneId, "UTC", StringComparison.Ordinal))
        {
            return DateOnly.FromDateTime(utcInstant.UtcDateTime);
        }

        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
            return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcInstant, tz).DateTime);
        }
        catch (TimeZoneNotFoundException)
        {
            if (TimeZoneInfo.TryConvertIanaIdToWindowsId(timeZoneId, out var winId))
            {
                try
                {
                    var tz = TimeZoneInfo.FindSystemTimeZoneById(winId);
                    return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcInstant, tz).DateTime);
                }
                catch (TimeZoneNotFoundException)
                {
                    return DateOnly.FromDateTime(utcInstant.UtcDateTime);
                }
            }

            return DateOnly.FromDateTime(utcInstant.UtcDateTime);
        }
    }

    private static string BuildRetryPlanName(string sourceName)
    {
        const string suffix = " (Retry)";
        var trimmed = sourceName.Trim();
        if (trimmed.Length + suffix.Length <= 200)
        {
            return trimmed + suffix;
        }

        return trimmed[..(200 - suffix.Length)].TrimEnd() + suffix;
    }

    private async Task<BrewPlanDetails> BuildCurrentPlanDetailsAsync(
        Guid ownerId,
        BrewPlanRow plan,
        BrewPlanRevisionRow revision,
        long concurrencyVersion,
        BrewPlanSessionReference? sessionReference,
        CancellationToken cancellationToken
    )
    {
        var ingredients = await this.LoadIngredientsAsNoTrackingAsync(
            ownerId,
            plan.Id,
            revision.Id,
            cancellationToken
        );
        var steps = await this.LoadStepsAsNoTrackingAsync(
            ownerId,
            plan.Id,
            revision.Id,
            cancellationToken
        );
        var style = await this.LoadStyleAsync(revision.BeerStyleId, cancellationToken);
        var canonicalMap = await this.LoadCanonicalInfoMapAsync(
            ingredients
                .Where(i => i.CanonicalIngredientId.HasValue)
                .Select(i => i.CanonicalIngredientId!.Value),
            cancellationToken
        );

        return BrewPlanWriteRepository.BuildDetailsDto(
            plan,
            concurrencyVersion,
            revision,
            style,
            ingredients,
            canonicalMap,
            steps,
            sessionReference
        );
    }

    private async Task<
        IReadOnlyList<BrewPlanEquipmentWarning>
    > EvaluateClonedEquipmentWarningsAsync(
        Guid ownerId,
        IReadOnlyList<BrewPlanEquipmentRow> clonedEquipment,
        decimal? plannedVolumeMl,
        string? plannedVolumeBasis,
        CancellationToken cancellationToken
    )
    {
        if (clonedEquipment.Count == 0)
        {
            return [];
        }

        var eqIds = clonedEquipment.Select(e => e.EquipmentId).Distinct().ToArray();
        var eqRows = await BrewPlanAdaptationReadRepository
            .BuildEquipmentCandidatesQueryable(
                this.unitOfWork.GetTable<EquipmentRow>(),
                ownerId,
                eqIds
            )
            .ToListAsync(cancellationToken);

        var openUses = await BrewPlanAdaptationReadRepository
            .BuildOpenEquipmentOccupanciesQueryable(
                this.unitOfWork.GetTable<BrewEquipmentUseRow>(),
                this.unitOfWork.GetTable<BrewSessionRow>(),
                ownerId,
                eqIds
            )
            .ToListAsync(cancellationToken);

        var occMap = openUses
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

        var candById = new Dictionary<Guid, BrewPlanEquipmentCandidateRead>(eqRows.Count);
        foreach (var eq in eqRows)
        {
            occMap.TryGetValue(eq.EquipmentId, out var occs);
            candById[eq.EquipmentId] = new BrewPlanEquipmentCandidateRead(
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

        var warnings = new List<BrewPlanEquipmentWarning>();
        var evalPairs =
            new List<(Guid EquipmentId, string Role, BrewPlanEquipmentCandidateRead Candidate)>();
        foreach (var eq in clonedEquipment)
        {
            if (candById.TryGetValue(eq.EquipmentId, out var cand))
            {
                if (cand.IsArchived)
                {
                    warnings.Add(
                        new BrewPlanEquipmentWarning(
                            eq.EquipmentId,
                            eq.Role,
                            cand.Name,
                            "EquipmentArchived",
                            $"Equipment '{cand.Name}' is archived; replace or unarchive before brewing.",
                            null,
                            null,
                            null,
                            plannedVolumeMl
                        )
                    );
                }

                evalPairs.Add((eq.EquipmentId, eq.Role, cand));
            }
        }

        if (evalPairs.Count > 0)
        {
            warnings.AddRange(
                BrewPlanEquipmentWarningsEvaluator.Evaluate(
                    evalPairs,
                    plannedVolumeMl,
                    plannedVolumeBasis,
                    this.volumeCalculator
                )
            );
        }

        return warnings;
    }

    private Task<BrewPlanRevisionRow?> LoadRevisionAsNoTrackingAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid revisionId,
        CancellationToken cancellationToken
    ) =>
        this
            .unitOfWork.GetTable<BrewPlanRevisionRow>()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                r => r.UserId == ownerId && r.BrewPlanId == brewPlanId && r.Id == revisionId,
                cancellationToken
            );

    private Task<List<BrewPlanIngredientRow>> LoadIngredientsAsNoTrackingAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid revisionId,
        CancellationToken cancellationToken
    ) =>
        this
            .unitOfWork.GetTable<BrewPlanIngredientRow>()
            .AsNoTracking()
            .Where(i =>
                i.UserId == ownerId && i.BrewPlanId == brewPlanId && i.PlanRevisionId == revisionId
            )
            .OrderBy(i => i.Position)
            .ThenBy(i => i.Id)
            .ToListAsync(cancellationToken);

    private Task<List<BrewPlanStepRow>> LoadStepsAsNoTrackingAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid revisionId,
        CancellationToken cancellationToken
    ) =>
        this
            .unitOfWork.GetTable<BrewPlanStepRow>()
            .AsNoTracking()
            .Where(s =>
                s.UserId == ownerId && s.BrewPlanId == brewPlanId && s.PlanRevisionId == revisionId
            )
            .OrderBy(s => s.Position)
            .ThenBy(s => s.Id)
            .ToListAsync(cancellationToken);

    private Task<List<BrewPlanEquipmentRow>> LoadEquipmentAsNoTrackingAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid revisionId,
        CancellationToken cancellationToken
    ) =>
        this
            .unitOfWork.GetTable<BrewPlanEquipmentRow>()
            .AsNoTracking()
            .Where(e =>
                e.UserId == ownerId && e.BrewPlanId == brewPlanId && e.PlanRevisionId == revisionId
            )
            .OrderBy(e => e.Role)
            .ThenBy(e => e.Id)
            .ToListAsync(cancellationToken);

    private Task<List<BrewPlanWaterRow>> LoadWaterGroupsAsNoTrackingAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid revisionId,
        CancellationToken cancellationToken
    ) =>
        this
            .unitOfWork.GetTable<BrewPlanWaterRow>()
            .AsNoTracking()
            .Where(w =>
                w.UserId == ownerId && w.BrewPlanId == brewPlanId && w.PlanRevisionId == revisionId
            )
            .OrderBy(w => w.Id)
            .ToListAsync(cancellationToken);

    private Task<List<BrewPlanWaterAdditionRow>> LoadWaterAdditionsAsNoTrackingAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid revisionId,
        CancellationToken cancellationToken
    ) =>
        this
            .unitOfWork.GetTable<BrewPlanWaterAdditionRow>()
            .AsNoTracking()
            .Where(a =>
                a.UserId == ownerId && a.BrewPlanId == brewPlanId && a.PlanRevisionId == revisionId
            )
            .OrderBy(a => a.Id)
            .ToListAsync(cancellationToken);

    private async Task<BrewPlanBeerStyle?> LoadStyleAsync(
        Guid? beerStyleId,
        CancellationToken cancellationToken
    )
    {
        if (!beerStyleId.HasValue)
        {
            return null;
        }

        return await this
            .unitOfWork.GetTable<BeerStyleRow>()
            .AsNoTracking()
            .Where(s => s.Id == beerStyleId.Value)
            .Select(s => new BrewPlanBeerStyle(
                s.Id,
                s.Standard,
                s.StandardVersion,
                s.DatasetRevision,
                s.Code,
                s.Name
            ))
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<
        Dictionary<Guid, BrewPlanWriteRepository.CanonicalInfo>
    > LoadCanonicalInfoMapAsync(IEnumerable<Guid> canonicalIds, CancellationToken cancellationToken)
    {
        var distinct = canonicalIds.Distinct().ToArray();
        if (distinct.Length == 0)
        {
            return new Dictionary<Guid, BrewPlanWriteRepository.CanonicalInfo>();
        }

        var rows = await this
            .unitOfWork.GetTable<CanonicalIngredientRow>()
            .AsNoTracking()
            .Where(c => distinct.Contains(c.Id))
            .Select(c => new BrewPlanWriteRepository.CanonicalInfo(
                c.Id,
                c.Kind,
                c.Name,
                c.IsActive
            ))
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(c => c.Id);
    }

    private long AdvanceRowVersion(BrewPlanRow row, long expectedConcurrencyVersion)
    {
        var nextVersion = checked(expectedConcurrencyVersion + 1L);
        var entry = this.dbContext.Entry(row);
        if (entry.State != EntityState.Detached)
        {
            entry.Property(nameof(BrewPlanRow.UpdatedAt)).IsModified = true;
        }
        else
        {
            row.ConcurrencyVersion = nextVersion;
        }

        return nextVersion;
    }

    private long AdvanceReservationRowVersion(InventoryReservationRow row)
    {
        var nextVersion = checked(row.ConcurrencyVersion + 1L);
        var entry = this.dbContext.Entry(row);
        if (entry.State != EntityState.Detached)
        {
            entry.Property(nameof(InventoryReservationRow.UpdatedAt)).IsModified = true;
        }
        else
        {
            row.ConcurrencyVersion = nextVersion;
        }

        return nextVersion;
    }

    private static DomainAuditRow CreateAuditRow(
        Guid ownerId,
        Guid operationId,
        Guid entityId,
        string action,
        JsonDocument details,
        DateTimeOffset now
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            OperationId = operationId,
            EntityKind = auditEntityKind,
            EntityId = entityId,
            Action = action,
            Details = details,
            CreatedAt = now,
        };

    private async Task<(bool Ok, T? Parsed)> LoadAndParseSingleAuditAsync<T>(
        Guid ownerId,
        Guid operationId,
        Guid? entityId,
        string action,
        InventoryOperationPersistence.AuditDocumentParser<T> parser,
        CancellationToken cancellationToken
    )
    {
        var query = this
            .unitOfWork.GetTable<DomainAuditRow>()
            .AsNoTracking()
            .Where(a =>
                a.UserId == ownerId
                && a.OperationId == operationId
                && a.EntityKind == auditEntityKind
                && a.Action == action
            );

        if (entityId.HasValue)
        {
            query = query.Where(a => a.EntityId == entityId.Value);
        }

        var auditDocs = await query.Select(a => a.Details).ToListAsync(cancellationToken);

        try
        {
            if (auditDocs.Count != 1 || !parser(auditDocs[0], out var parsed))
            {
                return (false, default);
            }

            return (true, parsed);
        }
        finally
        {
            foreach (var doc in auditDocs)
            {
                doc?.Dispose();
            }
        }
    }

    private Task<CommandError?> SaveWithExceptionMappingAsync(
        CancellationToken cancellationToken
    ) =>
        this.ExecuteWithExceptionMappingAsync(() =>
            this.unitOfWork.SaveChangesAsync(cancellationToken)
        );

    private Task<CommandError?> CommitWithExceptionMappingAsync(
        IUnitOfWorkTransaction transaction,
        CancellationToken cancellationToken
    ) => this.ExecuteWithExceptionMappingAsync(() => transaction.CommitAsync(cancellationToken));

    private async Task<CommandError?> ExecuteWithExceptionMappingAsync(Func<Task> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion");
        }
        catch (DbUpdateException exception)
            when (exception.GetBaseException()
                    is PostgresException
                    {
                        SqlState: PostgresErrorCodes.UniqueViolation,
                        ConstraintName: idempotencyUniqueConstraint
                    }
            )
        {
            return new CommandError(CommandFailureKind.Conflict, "IdempotencyKey");
        }
        catch (DbUpdateException exception)
            when (exception.GetBaseException()
                    is PostgresException
                    {
                        SqlState: PostgresErrorCodes.UniqueViolation,
                        ConstraintName: revisionUniqueConstraint
                    }
            )
        {
            return new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion");
        }
        catch (DbUpdateException exception)
            when (exception.GetBaseException()
                    is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation } pgEx
            )
        {
            var field = pgEx.ConstraintName switch
            {
                "fk_brew_plan_user_id_source_recipe_version_id" => "SourceRecipeVersionId",
                _ => "BrewPlanId",
            };
            return new CommandError(CommandFailureKind.NotFound, field);
        }
    }

    private static void ValidateOwner(Guid ownerId)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }
    }

    private sealed record PackageStockInfo(
        Guid PackageId,
        Guid? CanonicalIngredientId,
        string OriginalName,
        string Unit,
        decimal CurrentAmount
    );

    private sealed record ActiveReservationInfo(
        Guid? CanonicalIngredientId,
        Guid? InventoryItemId,
        string RequiredUnit,
        decimal ReservedAmount
    );
}
