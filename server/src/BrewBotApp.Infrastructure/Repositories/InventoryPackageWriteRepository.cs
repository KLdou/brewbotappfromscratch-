using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class InventoryPackageWriteRepository : IInventoryPackageWriteRepository
{
    private const string updateOperationKind = "UpdateInventoryPackage";
    private const string archiveOperationKind = "ArchiveInventoryPackage";
    private const string auditActionUpdated = "InventoryPackageUpdated";
    private const string auditActionArchived = "InventoryPackageArchived";

    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;

    public InventoryPackageWriteRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider timeProvider
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<CommandResult<UpdateInventoryPackageResult>> UpdatePackageAsync(
        Guid ownerId,
        PreparedInventoryPackageUpdate update,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(update);
        cancellationToken.ThrowIfCancellationRequested();

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            update.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            update.IdempotencyKey,
            cancellationToken
        );
        if (existingOperation is not null)
        {
            var replayResult = await this.ReplayUpdateAsync(
                ownerId,
                update,
                existingOperation,
                cancellationToken
            );
            if (replayResult.IsSuccess)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
            }

            return replayResult;
        }

        await InventoryWriteLocks.AcquireOwnerStockLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var (package, loadError) =
            await InventoryOperationPersistence.LoadOwnedPackageForWriteAsync(
                this.unitOfWork,
                ownerId,
                update.PackageId,
                update.ExpectedConcurrencyVersion,
                cancellationToken
            );
        if (loadError is not null)
        {
            return CommandResult<UpdateInventoryPackageResult>.Failure(loadError);
        }

        if (!TryResolvePatchedFields(package!, update, out var resolved, out var validationError))
        {
            return CommandResult<UpdateInventoryPackageResult>.Failure(validationError!);
        }

        string? canonicalName = null;
        if (package!.CanonicalIngredientId is Guid canonicalId)
        {
            canonicalName = await InventoryOperationPersistence.ResolveCanonicalNameAsync(
                this.unitOfWork,
                canonicalId,
                cancellationToken
            );
        }

        var committedAt = InventoryAuditJson.TruncateToUtcMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        var operationId = Guid.NewGuid();
        var auditId = Guid.NewGuid();
        var snapshot = this.ApplyPatchAndBuildSnapshot(
            package,
            resolved!,
            canonicalName,
            committedAt
        );

        this.unitOfWork.Add(
            InventoryOperationPersistence.CreateOperationRow(
                operationId,
                ownerId,
                updateOperationKind,
                update.IdempotencyKey,
                update.RequestHash,
                committedAt
            )
        );

        using var auditDetails = InventoryPackageUpdateAuditSnapshot.Serialize(snapshot);
        this.unitOfWork.Add(
            InventoryOperationPersistence.CreateAuditRow(
                auditId,
                ownerId,
                operationId,
                package.Id,
                auditActionUpdated,
                auditDetails,
                committedAt
            )
        );

        var commitError = await InventoryOperationPersistence.ExecuteCommitWithConflictMappingAsync(
            transaction,
            cancellationToken
        );
        if (commitError is not null)
        {
            return CommandResult<UpdateInventoryPackageResult>.Failure(commitError);
        }

        return CommandResult<UpdateInventoryPackageResult>.Success(
            new UpdateInventoryPackageResult(operationId, snapshot, committedAt, false)
        );
    }

    public async Task<CommandResult<ArchiveInventoryPackageResult>> ArchivePackageAsync(
        Guid ownerId,
        PreparedInventoryPackageArchive archive,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(archive);
        cancellationToken.ThrowIfCancellationRequested();

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            archive.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            archive.IdempotencyKey,
            cancellationToken
        );
        if (existingOperation is not null)
        {
            var replayResult = await this.ReplayArchiveAsync(
                ownerId,
                archive,
                existingOperation,
                cancellationToken
            );
            if (replayResult.IsSuccess)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
            }

            return replayResult;
        }

        await InventoryWriteLocks.AcquireOwnerStockLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var (package, loadError) =
            await InventoryOperationPersistence.LoadOwnedPackageForWriteAsync(
                this.unitOfWork,
                ownerId,
                archive.PackageId,
                archive.ExpectedConcurrencyVersion,
                cancellationToken
            );
        if (loadError is not null)
        {
            return CommandResult<ArchiveInventoryPackageResult>.Failure(loadError);
        }

        var archivePreconditionError = await this.ValidateArchivePreconditionsAsync(
            ownerId,
            package!,
            cancellationToken
        );
        if (archivePreconditionError is not null)
        {
            return CommandResult<ArchiveInventoryPackageResult>.Failure(archivePreconditionError);
        }

        var committedAt = InventoryAuditJson.TruncateToUtcMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        var resultingVersion = package!.ConcurrencyVersion + 1L;
        var operationId = Guid.NewGuid();
        var auditId = Guid.NewGuid();

        package.ArchivedAt = committedAt;
        package.UpdatedAt = committedAt;
        InventoryOperationPersistence.MarkUpdatedAtModifiedIfAttached(this.dbContext, package);

        this.unitOfWork.Add(
            InventoryOperationPersistence.CreateOperationRow(
                operationId,
                ownerId,
                archiveOperationKind,
                archive.IdempotencyKey,
                archive.RequestHash,
                committedAt
            )
        );

        using var auditDetails = InventoryPackageArchiveAuditSnapshot.Serialize(
            committedAt,
            archive.Reason
        );
        this.unitOfWork.Add(
            InventoryOperationPersistence.CreateAuditRow(
                auditId,
                ownerId,
                operationId,
                package.Id,
                auditActionArchived,
                auditDetails,
                committedAt
            )
        );

        var commitError = await InventoryOperationPersistence.ExecuteCommitWithConflictMappingAsync(
            transaction,
            cancellationToken
        );
        if (commitError is not null)
        {
            return CommandResult<ArchiveInventoryPackageResult>.Failure(commitError);
        }

        return CommandResult<ArchiveInventoryPackageResult>.Success(
            new ArchiveInventoryPackageResult(
                operationId,
                package.Id,
                committedAt,
                resultingVersion,
                committedAt,
                false
            )
        );
    }

    private static bool TryResolvePatchedFields(
        InventoryItemRow package,
        PreparedInventoryPackageUpdate update,
        out ResolvedPackageFields? resolved,
        out CommandError? error
    )
    {
        resolved = null;
        error = null;

        var originalName = update.OriginalName.IsSpecified
            ? update.OriginalName.Value!
            : package.OriginalName;
        var ingredientKind = update.IngredientKind.IsSpecified
            ? update.IngredientKind.Value
            : package.IngredientKind;
        var manufacturerName = update.ManufacturerName.IsSpecified
            ? update.ManufacturerName.Value
            : package.ManufacturerName;
        var countryOfOrigin = update.CountryOfOrigin.IsSpecified
            ? update.CountryOfOrigin.Value
            : package.CountryOfOrigin;
        var form = update.Form.IsSpecified ? update.Form.Value : package.Form;
        var cropYear = update.CropYear.IsSpecified ? update.CropYear.Value : package.CropYear;
        var alphaAcidPercent = update.AlphaAcidPercent.IsSpecified
            ? update.AlphaAcidPercent.Value
            : package.AlphaAcidPercent;
        var colorEbc = update.ColorEbc.IsSpecified ? update.ColorEbc.Value : package.ColorEbc;
        var extractPercent = update.ExtractPercent.IsSpecified
            ? update.ExtractPercent.Value
            : package.ExtractPercent;
        var extractBasis = update.ExtractBasis.IsSpecified
            ? update.ExtractBasis.Value
            : package.ExtractBasis;
        var moisturePercent = update.MoisturePercent.IsSpecified
            ? update.MoisturePercent.Value
            : package.MoisturePercent;
        var concentrationPercent = update.ConcentrationPercent.IsSpecified
            ? update.ConcentrationPercent.Value
            : package.ConcentrationPercent;
        var concentrationBasis = update.ConcentrationBasis.IsSpecified
            ? update.ConcentrationBasis.Value
            : package.ConcentrationBasis;
        var densityGPerMl = update.DensityGPerMl.IsSpecified
            ? update.DensityGPerMl.Value
            : package.DensityGPerMl;
        var grainState = update.GrainState.IsSpecified
            ? update.GrainState.Value
            : package.GrainState;
        var packageState = update.PackageState.IsSpecified
            ? update.PackageState.Value!
            : package.PackageState;
        var purchasedOn = update.PurchasedOn.IsSpecified
            ? update.PurchasedOn.Value
            : package.PurchasedOn;
        var openedOn = update.OpenedOn.IsSpecified ? update.OpenedOn.Value : package.OpenedOn;
        var bestBefore = update.BestBefore.IsSpecified
            ? update.BestBefore.Value
            : package.BestBefore;
        var milledOn = update.MilledOn.IsSpecified ? update.MilledOn.Value : package.MilledOn;
        var storageLocation = update.StorageLocation.IsSpecified
            ? update.StorageLocation.Value
            : package.StorageLocation;
        var notes = update.Notes.IsSpecified ? update.Notes.Value : package.Notes;

        if (
            update.OpenedOn.IsSpecified
            && update.OpenedOn.Value is not null
            && !update.PackageState.IsSpecified
        )
        {
            packageState = "Open";
        }
        else if (
            update.PackageState.IsSpecified
            && update.PackageState.Value is "Sealed" or "Unknown"
            && !update.OpenedOn.IsSpecified
        )
        {
            openedOn = null;
        }

        if (openedOn is not null && !string.Equals(packageState, "Open", StringComparison.Ordinal))
        {
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                nameof(PreparedInventoryPackageUpdate.OpenedOn)
            );
            return false;
        }

        if (
            update.MilledOn.IsSpecified
            && update.MilledOn.Value is not null
            && !update.GrainState.IsSpecified
        )
        {
            grainState = "Milled";
        }
        else if (
            update.GrainState.IsSpecified
            && update.GrainState.Value is "Whole" or null
            && !update.MilledOn.IsSpecified
        )
        {
            milledOn = null;
        }

        if (
            (update.GrainState.IsSpecified || update.MilledOn.IsSpecified)
            && milledOn is not null
            && !string.Equals(grainState, "Milled", StringComparison.Ordinal)
        )
        {
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                nameof(PreparedInventoryPackageUpdate.MilledOn)
            );
            return false;
        }

        if (extractPercent is not null && extractBasis is null)
        {
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                nameof(PreparedInventoryPackageUpdate.ExtractBasis)
            );
            return false;
        }

        if (concentrationPercent is not null && concentrationBasis is null)
        {
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                nameof(PreparedInventoryPackageUpdate.ConcentrationBasis)
            );
            return false;
        }

        resolved = new ResolvedPackageFields(
            originalName,
            ingredientKind,
            manufacturerName,
            countryOfOrigin,
            form,
            cropYear,
            alphaAcidPercent,
            colorEbc,
            extractPercent,
            extractBasis,
            moisturePercent,
            concentrationPercent,
            concentrationBasis,
            densityGPerMl,
            grainState,
            packageState,
            purchasedOn,
            openedOn,
            bestBefore,
            milledOn,
            storageLocation,
            notes
        );
        return true;
    }

    private InventoryPackageDetails ApplyPatchAndBuildSnapshot(
        InventoryItemRow package,
        ResolvedPackageFields resolved,
        string? canonicalName,
        DateTimeOffset committedAt
    )
    {
        var resultingVersion = package.ConcurrencyVersion + 1L;

        package.OriginalName = resolved.OriginalName;
        package.IngredientKind = resolved.IngredientKind;
        package.ManufacturerName = resolved.ManufacturerName;
        package.CountryOfOrigin = resolved.CountryOfOrigin;
        package.Form = resolved.Form;
        package.CropYear = resolved.CropYear;
        package.AlphaAcidPercent = resolved.AlphaAcidPercent;
        package.ColorEbc = resolved.ColorEbc;
        package.ExtractPercent = resolved.ExtractPercent;
        package.ExtractBasis = resolved.ExtractBasis;
        package.MoisturePercent = resolved.MoisturePercent;
        package.ConcentrationPercent = resolved.ConcentrationPercent;
        package.ConcentrationBasis = resolved.ConcentrationBasis;
        package.DensityGPerMl = resolved.DensityGPerMl;
        package.GrainState = resolved.GrainState;
        package.PackageState = resolved.PackageState;
        package.PurchasedOn = resolved.PurchasedOn;
        package.OpenedOn = resolved.OpenedOn;
        package.BestBefore = resolved.BestBefore;
        package.MilledOn = resolved.MilledOn;
        package.StorageLocation = resolved.StorageLocation;
        package.Notes = resolved.Notes;
        package.UpdatedAt = committedAt;

        InventoryOperationPersistence.MarkUpdatedAtModifiedIfAttached(this.dbContext, package);

        return new InventoryPackageDetails(
            new InventoryPackageSummary(
                package.Id,
                new IngredientIdentity(resolved.IngredientKind, package.CanonicalIngredientId),
                canonicalName,
                resolved.OriginalName,
                package.CurrentAmount,
                package.InitialUnit,
                resolved.PackageState,
                resolved.AlphaAcidPercent,
                resolved.OpenedOn,
                resolved.BestBefore,
                package.CreatedAt,
                package.ArchivedAt,
                resultingVersion
            ),
            package.InitialAmount,
            resolved.ManufacturerName,
            resolved.CountryOfOrigin,
            resolved.Form,
            resolved.CropYear,
            resolved.ColorEbc,
            resolved.ExtractPercent,
            resolved.ExtractBasis,
            resolved.MoisturePercent,
            resolved.ConcentrationPercent,
            resolved.ConcentrationBasis,
            resolved.DensityGPerMl,
            resolved.GrainState,
            resolved.PurchasedOn,
            resolved.MilledOn,
            resolved.StorageLocation,
            resolved.Notes,
            committedAt
        );
    }

    private async Task<CommandError?> ValidateArchivePreconditionsAsync(
        Guid ownerId,
        InventoryItemRow package,
        CancellationToken cancellationToken
    )
    {
        if (package.CurrentAmount != 0m)
        {
            return new CommandError(
                CommandFailureKind.Conflict,
                nameof(PreparedInventoryPackageArchive.PackageId)
            );
        }

        var hasActiveReservation = await this
            .unitOfWork.GetTable<InventoryReservationRow>()
            .AsNoTracking()
            .AnyAsync(
                r =>
                    r.UserId == ownerId
                    && r.InventoryItemId == package.Id
                    && r.Status == InventoryOperationPersistence.ReservationStatusActive,
                cancellationToken
            );

        if (hasActiveReservation)
        {
            return new CommandError(
                CommandFailureKind.Conflict,
                nameof(PreparedInventoryPackageArchive.PackageId)
            );
        }

        return null;
    }

    private async Task<CommandResult<UpdateInventoryPackageResult>> ReplayUpdateAsync(
        Guid ownerId,
        PreparedInventoryPackageUpdate update,
        InventoryOperationPersistence.ExistingOperation existingOperation,
        CancellationToken cancellationToken
    )
    {
        var headerError = InventoryOperationPersistence.ValidateReplayHeader(
            existingOperation,
            updateOperationKind,
            update.RequestHash,
            update.ExpectedConcurrencyVersion
        );
        if (headerError is not null)
        {
            return CommandResult<UpdateInventoryPackageResult>.Failure(headerError);
        }

        var expectedResultVersion = update.ExpectedConcurrencyVersion + 1L;
        var (ok, snapshot) =
            await InventoryOperationPersistence.LoadAndParseSingleAuditAsync<InventoryPackageDetails>(
                this.unitOfWork,
                ownerId,
                existingOperation.Id,
                update.PackageId,
                auditActionUpdated,
                (System.Text.Json.JsonDocument? document, out InventoryPackageDetails? parsed) =>
                    InventoryPackageUpdateAuditSnapshot.TryParse(
                        document,
                        update.PackageId,
                        expectedResultVersion,
                        out parsed
                    ),
                cancellationToken
            );
        if (!ok)
        {
            return CommandResult<UpdateInventoryPackageResult>.Failure(
                new CommandError(
                    CommandFailureKind.InvalidData,
                    nameof(PreparedInventoryPackageUpdate.IdempotencyKey)
                )
            );
        }

        return CommandResult<UpdateInventoryPackageResult>.Success(
            new UpdateInventoryPackageResult(
                existingOperation.Id,
                snapshot!,
                existingOperation.CommittedAt!.Value,
                true
            )
        );
    }

    private async Task<CommandResult<ArchiveInventoryPackageResult>> ReplayArchiveAsync(
        Guid ownerId,
        PreparedInventoryPackageArchive archive,
        InventoryOperationPersistence.ExistingOperation existingOperation,
        CancellationToken cancellationToken
    )
    {
        var headerError = InventoryOperationPersistence.ValidateReplayHeader(
            existingOperation,
            archiveOperationKind,
            archive.RequestHash,
            archive.ExpectedConcurrencyVersion
        );
        if (headerError is not null)
        {
            return CommandResult<ArchiveInventoryPackageResult>.Failure(headerError);
        }

        var (ok, archivedAt) =
            await InventoryOperationPersistence.LoadAndParseSingleAuditAsync<DateTimeOffset>(
                this.unitOfWork,
                ownerId,
                existingOperation.Id,
                archive.PackageId,
                auditActionArchived,
                (System.Text.Json.JsonDocument? document, out DateTimeOffset parsed) =>
                    InventoryPackageArchiveAuditSnapshot.TryParse(
                        document,
                        archive.Reason,
                        out parsed
                    ),
                cancellationToken
            );
        if (!ok)
        {
            return CommandResult<ArchiveInventoryPackageResult>.Failure(
                new CommandError(
                    CommandFailureKind.InvalidData,
                    nameof(PreparedInventoryPackageArchive.IdempotencyKey)
                )
            );
        }

        return CommandResult<ArchiveInventoryPackageResult>.Success(
            new ArchiveInventoryPackageResult(
                existingOperation.Id,
                archive.PackageId,
                archivedAt,
                archive.ExpectedConcurrencyVersion + 1L,
                existingOperation.CommittedAt!.Value,
                true
            )
        );
    }

    private sealed record ResolvedPackageFields(
        string OriginalName,
        string? IngredientKind,
        string? ManufacturerName,
        string? CountryOfOrigin,
        string? Form,
        int? CropYear,
        decimal? AlphaAcidPercent,
        decimal? ColorEbc,
        decimal? ExtractPercent,
        string? ExtractBasis,
        decimal? MoisturePercent,
        decimal? ConcentrationPercent,
        string? ConcentrationBasis,
        decimal? DensityGPerMl,
        string? GrainState,
        string PackageState,
        DateOnly? PurchasedOn,
        DateOnly? OpenedOn,
        DateOnly? BestBefore,
        DateOnly? MilledOn,
        string? StorageLocation,
        string? Notes
    );
}
