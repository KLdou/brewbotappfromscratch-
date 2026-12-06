using BrewBotApp.Application.Account;
using BrewBotApp.Application.Account.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

/// <summary>
/// Read-only PostgreSQL/EF Core repository for the actor's account profile and user settings.
/// </summary>
public sealed class AccountReadRepository : IAccountReadRepository
{
    private readonly IUnitOfWork unitOfWork;

    public AccountReadRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<AccountProfileDetails?> GetProfileAsync(
        Guid ownerId,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }

        var row = await (
            from user in this.unitOfWork.GetTable<AppUserRow>().AsNoTracking()
            where user.Id == ownerId && user.ArchivedAt == null
            from settings in this
                .unitOfWork.GetTable<UserSettingsRow>()
                .AsNoTracking()
                .Where(s => s.UserId == user.Id)
                .DefaultIfEmpty()
            from device in this
                .unitOfWork.GetTable<MeasurementDeviceRow>()
                .AsNoTracking()
                .Where(d =>
                    settings != null
                    && settings.DefaultDensityDeviceId != null
                    && d.Id == settings.DefaultDensityDeviceId.Value
                    && d.UserId == ownerId
                )
                .DefaultIfEmpty()
            from equipment in this
                .unitOfWork.GetTable<EquipmentRow>()
                .AsNoTracking()
                .Where(e => device != null && e.Id == device.EquipmentId && e.UserId == ownerId)
                .DefaultIfEmpty()
            select new
            {
                user.Id,
                user.DisplayName,
                user.CreatedAt,
                user.UpdatedAt,
                user.ConcurrencyVersion,
                HasSettings = settings != null,
                SettingsId = settings != null ? settings.Id : Guid.Empty,
                TimeZone = settings != null ? settings.TimeZone : null,
                Language = settings != null ? settings.Language : null,
                UnitSystem = settings != null ? settings.UnitSystem : null,
                DensityUnit = settings != null ? settings.DensityUnit : null,
                DensityMethod = settings != null ? settings.DensityMethod : null,
                DefaultDensityDeviceId = settings != null ? settings.DefaultDensityDeviceId : null,
                RemindersEnabled = settings != null && settings.RemindersEnabled,
                RepeatSeconds = settings != null ? settings.RepeatSeconds : 0,
                SettingsCreatedAt = settings != null ? settings.CreatedAt : default,
                SettingsUpdatedAt = settings != null ? settings.UpdatedAt : default,
                SettingsConcurrencyVersion = settings != null ? settings.ConcurrencyVersion : 0L,
                HasDevice = device != null && equipment != null,
                DeviceId = device != null ? device.Id : Guid.Empty,
                EquipmentId = equipment != null ? equipment.Id : Guid.Empty,
                EquipmentName = equipment != null ? equipment.Name : null,
                DeviceKind = device != null ? device.Kind : null,
                DeviceIsArchived = (device != null && device.ArchivedAt != null)
                    || (equipment != null && equipment.ArchivedAt != null),
            }
        ).SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return null;
        }

        AccountSettingsDetails? settingsDetails = null;
        if (row.HasSettings)
        {
            AccountDensityDeviceSummary? deviceSummary = row.HasDevice
                ? new AccountDensityDeviceSummary(
                    row.DeviceId,
                    row.EquipmentId,
                    row.EquipmentName!,
                    row.DeviceKind!,
                    row.DeviceIsArchived
                )
                : null;

            settingsDetails = new AccountSettingsDetails(
                row.SettingsId,
                row.TimeZone!,
                row.Language!,
                row.UnitSystem!,
                row.DensityUnit!,
                row.DensityMethod,
                row.DefaultDensityDeviceId,
                deviceSummary,
                row.RemindersEnabled,
                row.RepeatSeconds,
                row.SettingsCreatedAt,
                row.SettingsUpdatedAt,
                row.SettingsConcurrencyVersion
            );
        }

        return new AccountProfileDetails(
            row.Id,
            row.DisplayName,
            row.CreatedAt,
            row.UpdatedAt,
            row.ConcurrencyVersion,
            settingsDetails
        );
    }
}
