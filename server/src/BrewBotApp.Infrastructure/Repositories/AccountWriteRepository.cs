using System.Text.Json;
using BrewBotApp.Application.Account;
using BrewBotApp.Application.Account.Models.Commands;
using BrewBotApp.Application.Account.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Repositories;

/// <summary>
/// Write repository for updating account profile display name and user settings with idempotent replay.
/// </summary>
public sealed class AccountWriteRepository : IAccountWriteRepository
{
    private const string profileOperationKind = "UpdateAccountProfile";
    private const string profileAuditEntityKind = "AppUser";
    private const string profileAuditAction = "AccountProfileUpdated";

    private const string settingsOperationKind = "UpdateAccountSettings";
    private const string settingsAuditEntityKind = "UserSettings";
    private const string settingsAuditAction = "AccountSettingsUpdated";
    private const string userSettingsUniqueConstraint = "uq_user_settings_one_per_user";
    private const int minRepeatSeconds = 1;
    private const int maxRepeatSeconds = 86400;
    private const int defaultRepeatSeconds = 300;

    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;

    public AccountWriteRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider timeProvider
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<CommandResult<UpdateAccountProfileResult>> UpdateProfileAsync(
        Guid ownerId,
        PreparedAccountProfileUpdate update,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(update);

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            update.IdempotencyKey,
            cancellationToken
        );
        await AccountWriteLocks.AcquireOwnerAccountLockAsync(
            this.dbContext,
            ownerId,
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
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                existingOperation,
                profileOperationKind,
                update.RequestHash,
                update.ExpectedConcurrencyVersion
            );
            if (replayError is not null)
            {
                return CommandResult<UpdateAccountProfileResult>.Failure(replayError);
            }

            var snapshot = await this.LoadProfileAuditSnapshotAsync(
                ownerId,
                existingOperation.Id,
                cancellationToken
            );
            if (snapshot is null)
            {
                return CommandResult<UpdateAccountProfileResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<UpdateAccountProfileResult>.Success(
                new UpdateAccountProfileResult(
                    existingOperation.Id,
                    snapshot.UserId,
                    snapshot.DisplayName,
                    snapshot.ProfileConcurrencyVersion,
                    snapshot.UpdatedAt,
                    existingOperation.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        var user = await this
            .unitOfWork.GetTable<AppUserRow>()
            .SingleOrDefaultAsync(u => u.Id == ownerId, cancellationToken);
        if (user is null)
        {
            return CommandResult<UpdateAccountProfileResult>.Failure(
                new CommandError(CommandFailureKind.NotFound, "UserId")
            );
        }

        if (user.ArchivedAt is not null)
        {
            return CommandResult<UpdateAccountProfileResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "UserId")
            );
        }

        if (
            user.ConcurrencyVersion == long.MaxValue
            || user.ConcurrencyVersion != update.ExpectedConcurrencyVersion
        )
        {
            return CommandResult<UpdateAccountProfileResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion")
            );
        }

        var committedAt = InventoryAuditJson.TruncateToUtcMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        user.DisplayName = update.DisplayName.Value;
        user.UpdatedAt = committedAt;

        long nextVersion;
        if (this.dbContext.Entry(user).State != EntityState.Detached)
        {
            this.dbContext.Entry(user).Property(nameof(AppUserRow.UpdatedAt)).IsModified = true;
            nextVersion = checked(update.ExpectedConcurrencyVersion + 1L);
        }
        else
        {
            nextVersion = checked(update.ExpectedConcurrencyVersion + 1L);
            user.ConcurrencyVersion = nextVersion;
        }

        var operationId = Guid.NewGuid();
        var operationRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            profileOperationKind,
            update.IdempotencyKey,
            update.RequestHash,
            committedAt
        );
        using var auditDocument = AccountProfileAuditSnapshot.CreateAuditDetails(
            ownerId,
            user.DisplayName,
            nextVersion,
            committedAt
        );
        var auditRow = CreateAuditRow(
            ownerId,
            operationId,
            profileAuditEntityKind,
            ownerId,
            profileAuditAction,
            auditDocument,
            committedAt
        );

        this.unitOfWork.Add(operationRow);
        this.unitOfWork.Add(auditRow);

        var commitError = await CommitWithAccountConflictMappingAsync(
            transaction,
            cancellationToken
        );
        if (commitError is not null)
        {
            return CommandResult<UpdateAccountProfileResult>.Failure(commitError);
        }

        return CommandResult<UpdateAccountProfileResult>.Success(
            new UpdateAccountProfileResult(
                operationId,
                ownerId,
                user.DisplayName,
                user.ConcurrencyVersion,
                user.UpdatedAt,
                committedAt,
                WasReplayed: false
            )
        );
    }

    public async Task<CommandResult<UpdateAccountSettingsResult>> UpdateSettingsAsync(
        Guid ownerId,
        PreparedAccountSettingsUpdate update,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(update);

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            update.IdempotencyKey,
            cancellationToken
        );
        await AccountWriteLocks.AcquireOwnerAccountLockAsync(
            this.dbContext,
            ownerId,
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
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                existingOperation,
                settingsOperationKind,
                update.RequestHash,
                update.ExpectedConcurrencyVersion ?? 1L
            );
            if (replayError is not null)
            {
                return CommandResult<UpdateAccountSettingsResult>.Failure(replayError);
            }

            var snapshot = await this.LoadSettingsAuditSnapshotAsync(
                ownerId,
                existingOperation.Id,
                cancellationToken
            );
            if (snapshot is null)
            {
                return CommandResult<UpdateAccountSettingsResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<UpdateAccountSettingsResult>.Success(
                new UpdateAccountSettingsResult(
                    existingOperation.Id,
                    snapshot.Settings,
                    snapshot.WasCreated,
                    existingOperation.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        if (
            update.DefaultDensityDeviceId.IsSpecified
            && update.DefaultDensityDeviceId.Value.HasValue
        )
        {
            // Keep Account -> Equipment global lock order so DefaultDensityDeviceId checks serialize with UpdateDeviceAsync(Kind).
            await EquipmentWriteLocks.AcquireOwnerEquipmentLockAsync(
                this.dbContext,
                ownerId,
                cancellationToken
            );
        }

        var user = await this
            .unitOfWork.GetTable<AppUserRow>()
            .AsNoTracking()
            .Where(u => u.Id == ownerId)
            .Select(u => new { u.Id, u.ArchivedAt })
            .SingleOrDefaultAsync(cancellationToken);
        if (user is null)
        {
            return CommandResult<UpdateAccountSettingsResult>.Failure(
                new CommandError(CommandFailureKind.NotFound, "UserId")
            );
        }

        if (user.ArchivedAt is not null)
        {
            return CommandResult<UpdateAccountSettingsResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "UserId")
            );
        }

        var settings = await this
            .unitOfWork.GetTable<UserSettingsRow>()
            .SingleOrDefaultAsync(s => s.UserId == ownerId, cancellationToken);

        bool wasCreated;
        if (!update.ExpectedConcurrencyVersion.HasValue)
        {
            if (settings is not null)
            {
                return CommandResult<UpdateAccountSettingsResult>.Failure(
                    new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion")
                );
            }

            wasCreated = true;
        }
        else
        {
            if (
                settings is null
                || settings.ConcurrencyVersion == long.MaxValue
                || settings.ConcurrencyVersion != update.ExpectedConcurrencyVersion.Value
            )
            {
                return CommandResult<UpdateAccountSettingsResult>.Failure(
                    new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion")
                );
            }

            wasCreated = false;
        }

        var currentMethod = settings?.DensityMethod;
        var currentDeviceId = settings?.DefaultDensityDeviceId;

        var (nextDensityMethod, nextDefaultDensityDeviceId, deviceSummary, deviceMethodError) =
            await this.ResolveDeviceAndMethodAsync(
                ownerId,
                currentMethod,
                currentDeviceId,
                update.DensityMethod,
                update.DefaultDensityDeviceId,
                cancellationToken
            );
        if (deviceMethodError is not null)
        {
            return CommandResult<UpdateAccountSettingsResult>.Failure(deviceMethodError);
        }

        var effectiveRepeatSeconds = wasCreated
            ? (
                update.RepeatSeconds.IsSpecified
                    ? update.RepeatSeconds.Value!.Value
                    : defaultRepeatSeconds
            )
            : (
                update.RepeatSeconds.IsSpecified
                    ? update.RepeatSeconds.Value!.Value
                    : settings!.RepeatSeconds
            );
        if (effectiveRepeatSeconds < minRepeatSeconds || effectiveRepeatSeconds > maxRepeatSeconds)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<UpdateAccountSettingsResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "RepeatSeconds")
            );
        }

        var committedAt = InventoryAuditJson.TruncateToUtcMicroseconds(
            this.timeProvider.GetUtcNow()
        );

        long nextVersion;
        if (wasCreated)
        {
            nextVersion = 1L;
            settings = new UserSettingsRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                TimeZone = update.TimeZone.Value!,
                Language = update.Language.IsSpecified ? update.Language.Value! : "ru",
                UnitSystem = update.UnitSystem.IsSpecified ? update.UnitSystem.Value! : "Metric",
                DensityUnit = update.DensityUnit.IsSpecified ? update.DensityUnit.Value! : "Brix",
                DensityMethod = nextDensityMethod,
                DefaultDensityDeviceId = nextDefaultDensityDeviceId,
                RemindersEnabled = update.RemindersEnabled.IsSpecified
                    ? update.RemindersEnabled.Value!.Value
                    : true,
                RepeatSeconds = effectiveRepeatSeconds,
                CreatedAt = committedAt,
                UpdatedAt = committedAt,
                ConcurrencyVersion = nextVersion,
            };
            this.unitOfWork.Add(settings);
        }
        else
        {
            settings!.TimeZone = update.TimeZone.IsSpecified
                ? update.TimeZone.Value!
                : settings.TimeZone;
            settings.Language = update.Language.IsSpecified
                ? update.Language.Value!
                : settings.Language;
            settings.UnitSystem = update.UnitSystem.IsSpecified
                ? update.UnitSystem.Value!
                : settings.UnitSystem;
            settings.DensityUnit = update.DensityUnit.IsSpecified
                ? update.DensityUnit.Value!
                : settings.DensityUnit;
            settings.DensityMethod = nextDensityMethod;
            settings.DefaultDensityDeviceId = nextDefaultDensityDeviceId;
            settings.RemindersEnabled = update.RemindersEnabled.IsSpecified
                ? update.RemindersEnabled.Value!.Value
                : settings.RemindersEnabled;
            settings.RepeatSeconds = effectiveRepeatSeconds;
            settings.UpdatedAt = committedAt;

            nextVersion = checked(update.ExpectedConcurrencyVersion!.Value + 1L);
            if (this.dbContext.Entry(settings).State != EntityState.Detached)
            {
                this
                    .dbContext.Entry(settings)
                    .Property(nameof(UserSettingsRow.UpdatedAt))
                    .IsModified = true;
            }
            else
            {
                settings.ConcurrencyVersion = nextVersion;
            }
        }

        var settingsDetails = new AccountSettingsDetails(
            settings.Id,
            settings.TimeZone,
            settings.Language,
            settings.UnitSystem,
            settings.DensityUnit,
            settings.DensityMethod,
            settings.DefaultDensityDeviceId,
            deviceSummary,
            settings.RemindersEnabled,
            settings.RepeatSeconds,
            settings.CreatedAt,
            committedAt,
            nextVersion
        );

        var operationId = Guid.NewGuid();
        var operationRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            settingsOperationKind,
            update.IdempotencyKey,
            update.RequestHash,
            committedAt
        );
        using var auditDocument = AccountSettingsAuditSnapshot.CreateAuditDetails(
            settingsDetails,
            wasCreated
        );
        var auditRow = CreateAuditRow(
            ownerId,
            operationId,
            settingsAuditEntityKind,
            settings.Id,
            settingsAuditAction,
            auditDocument,
            committedAt
        );

        this.unitOfWork.Add(operationRow);
        this.unitOfWork.Add(auditRow);

        var commitError = await CommitWithAccountConflictMappingAsync(
            transaction,
            cancellationToken
        );
        if (commitError is not null)
        {
            return CommandResult<UpdateAccountSettingsResult>.Failure(commitError);
        }

        var finalDetails = settingsDetails with
        {
            ConcurrencyVersion = settings.ConcurrencyVersion,
            UpdatedAt = settings.UpdatedAt,
        };

        return CommandResult<UpdateAccountSettingsResult>.Success(
            new UpdateAccountSettingsResult(
                operationId,
                finalDetails,
                wasCreated,
                committedAt,
                WasReplayed: false
            )
        );
    }

    private async Task<(
        string? DensityMethod,
        Guid? DefaultDensityDeviceId,
        AccountDensityDeviceSummary? DeviceSummary,
        CommandError? Error
    )> ResolveDeviceAndMethodAsync(
        Guid ownerId,
        string? currentMethod,
        Guid? currentDeviceId,
        AccountFieldPatch<string> methodPatch,
        AccountFieldPatch<Guid?> deviceIdPatch,
        CancellationToken cancellationToken
    )
    {
        if (deviceIdPatch.IsSpecified)
        {
            if (!deviceIdPatch.Value.HasValue)
            {
                var clearedNextMethod = methodPatch.IsSpecified ? methodPatch.Value : currentMethod;
                return (clearedNextMethod, null, null, null);
            }

            var requestedDeviceId = deviceIdPatch.Value.Value;
            var device = await this.LoadOwnedDeviceSummaryRowAsync(
                ownerId,
                requestedDeviceId,
                cancellationToken
            );
            if (device is null)
            {
                return (
                    null,
                    null,
                    null,
                    new CommandError(CommandFailureKind.NotFound, "DefaultDensityDeviceId")
                );
            }

            if (device.IsArchived)
            {
                return (
                    null,
                    null,
                    null,
                    new CommandError(CommandFailureKind.Conflict, "DefaultDensityDeviceId")
                );
            }

            if (
                !string.Equals(device.DeviceKind, "Hydrometer", StringComparison.Ordinal)
                && !string.Equals(device.DeviceKind, "Refractometer", StringComparison.Ordinal)
            )
            {
                return (
                    null,
                    null,
                    null,
                    new CommandError(CommandFailureKind.InvalidRequest, "DefaultDensityDeviceId")
                );
            }

            string alignedMethod;
            if (!methodPatch.IsSpecified)
            {
                alignedMethod = device.DeviceKind;
            }
            else if (
                methodPatch.Value is null
                || !string.Equals(methodPatch.Value, device.DeviceKind, StringComparison.Ordinal)
            )
            {
                return (
                    null,
                    null,
                    null,
                    new CommandError(CommandFailureKind.InvalidRequest, "DensityMethod")
                );
            }
            else
            {
                alignedMethod = methodPatch.Value;
            }

            return (alignedMethod, device.DeviceId, device, null);
        }

        if (methodPatch.IsSpecified)
        {
            if (methodPatch.Value is null)
            {
                return (null, null, null, null);
            }

            if (!currentDeviceId.HasValue)
            {
                return (methodPatch.Value, null, null, null);
            }

            var existingDevice = await this.LoadOwnedDeviceSummaryRowAsync(
                ownerId,
                currentDeviceId.Value,
                cancellationToken
            );
            if (
                existingDevice is null
                || !string.Equals(
                    existingDevice.DeviceKind,
                    methodPatch.Value,
                    StringComparison.Ordinal
                )
            )
            {
                return (methodPatch.Value, null, null, null);
            }

            return (methodPatch.Value, currentDeviceId, existingDevice, null);
        }

        if (!currentDeviceId.HasValue)
        {
            return (currentMethod, null, null, null);
        }

        var unchangedDevice = await this.LoadOwnedDeviceSummaryRowAsync(
            ownerId,
            currentDeviceId.Value,
            cancellationToken
        );
        return (currentMethod, currentDeviceId, unchangedDevice, null);
    }

    private Task<AccountDensityDeviceSummary?> LoadOwnedDeviceSummaryRowAsync(
        Guid ownerId,
        Guid deviceId,
        CancellationToken cancellationToken
    ) =>
        (
            from device in this.unitOfWork.GetTable<MeasurementDeviceRow>().AsNoTracking()
            join equipment in this.unitOfWork.GetTable<EquipmentRow>().AsNoTracking()
                on device.EquipmentId equals equipment.Id
            where device.Id == deviceId && device.UserId == ownerId && equipment.UserId == ownerId
            select new AccountDensityDeviceSummary(
                device.Id,
                equipment.Id,
                equipment.Name,
                device.Kind,
                device.ArchivedAt != null || equipment.ArchivedAt != null
            )
        ).SingleOrDefaultAsync(cancellationToken);

    private async Task<AccountProfileAuditSnapshot?> LoadProfileAuditSnapshotAsync(
        Guid ownerId,
        Guid operationId,
        CancellationToken cancellationToken
    )
    {
        var (ok, snapshot) =
            await InventoryOperationPersistence.LoadAndParseSingleAuditAsync<AccountProfileAuditSnapshot>(
                this.unitOfWork,
                ownerId,
                operationId,
                profileAuditEntityKind,
                ownerId,
                profileAuditAction,
                AccountProfileAuditSnapshot.TryParse,
                cancellationToken
            );
        return ok ? snapshot : null;
    }

    private async Task<AccountSettingsAuditSnapshot?> LoadSettingsAuditSnapshotAsync(
        Guid ownerId,
        Guid operationId,
        CancellationToken cancellationToken
    )
    {
        var (ok, snapshot) =
            await InventoryOperationPersistence.LoadAndParseSingleAuditAsync<AccountSettingsAuditSnapshot>(
                this.unitOfWork,
                ownerId,
                operationId,
                settingsAuditEntityKind,
                entityId: null,
                settingsAuditAction,
                AccountSettingsAuditSnapshot.TryParse,
                cancellationToken
            );
        return ok ? snapshot : null;
    }

    private static DomainAuditRow CreateAuditRow(
        Guid ownerId,
        Guid operationId,
        string entityKind,
        Guid entityId,
        string action,
        JsonDocument auditDetails,
        DateTimeOffset committedAt
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            OperationId = operationId,
            EntityKind = entityKind,
            EntityId = entityId,
            Action = action,
            Details = auditDetails,
            CreatedAt = committedAt,
        };

    private static async Task<CommandError?> CommitWithAccountConflictMappingAsync(
        IUnitOfWorkTransaction transaction,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await InventoryOperationPersistence.ExecuteCommitWithConflictMappingAsync(
                transaction,
                cancellationToken
            );
        }
        catch (DbUpdateException ex)
            when (ex.GetBaseException() is PostgresException pg
                && pg.SqlState == PostgresErrorCodes.UniqueViolation
                && string.Equals(
                    pg.ConstraintName,
                    userSettingsUniqueConstraint,
                    StringComparison.Ordinal
                )
            )
        {
            return new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion");
        }
    }
}
