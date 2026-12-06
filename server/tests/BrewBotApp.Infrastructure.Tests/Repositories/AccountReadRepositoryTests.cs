using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class AccountReadRepositoryTests
{
    private readonly RepositoryTestUnitOfWork uow = new();
    private readonly AccountReadRepository repository;
    private readonly Guid ownerA = Guid.NewGuid();
    private readonly Guid ownerB = Guid.NewGuid();

    public AccountReadRepositoryTests()
    {
        this.repository = new AccountReadRepository(this.uow);
    }

    [Fact]
    public async Task Boundary_guards_reject_cancelled_or_empty_owner()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            this.repository.GetProfileAsync(this.ownerA, cts.Token)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            this.repository.GetProfileAsync(Guid.Empty)
        );
    }

    [Fact]
    public async Task Missing_or_archived_user_returns_null_and_settings_and_device_are_projected_with_owner_isolation()
    {
        var now = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
        var archivedUserId = Guid.NewGuid();
        var equipmentId = Guid.NewGuid();
        var deviceId = Guid.NewGuid();
        var settingsId = Guid.NewGuid();

        var equipment = new EquipmentRow
        {
            Id = equipmentId,
            UserId = this.ownerA,
            Kind = "MeasurementDevice",
            Name = "EasyDens",
            OperationalStatus = "Serviceable",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };
        var device = new MeasurementDeviceRow
        {
            Id = deviceId,
            UserId = this.ownerA,
            EquipmentId = equipmentId,
            Equipment = equipment,
            Kind = "Refractometer",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };

        this.uow.RegisterTable([
            new AppUserRow
            {
                Id = this.ownerA,
                DisplayName = "Owner A",
                CreatedAt = now,
                UpdatedAt = now.AddMinutes(5),
                ConcurrencyVersion = 3L,
            },
            new AppUserRow
            {
                Id = this.ownerB,
                DisplayName = "Owner B",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new AppUserRow
            {
                Id = archivedUserId,
                DisplayName = "Archived",
                ArchivedAt = now,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);
        this.uow.RegisterTable([
            new UserSettingsRow
            {
                Id = settingsId,
                UserId = this.ownerA,
                TimeZone = "Europe/Moscow",
                Language = "ru",
                UnitSystem = "Metric",
                DensityUnit = "Brix",
                DensityMethod = "Refractometer",
                DefaultDensityDeviceId = deviceId,
                MeasurementDevice = device,
                RemindersEnabled = true,
                RepeatSeconds = 300,
                CreatedAt = now,
                UpdatedAt = now.AddMinutes(2),
                ConcurrencyVersion = 4L,
            },
        ]);
        this.uow.RegisterTable([equipment]);
        this.uow.RegisterTable([device]);

        Assert.Null(await this.repository.GetProfileAsync(Guid.NewGuid()));
        Assert.Null(await this.repository.GetProfileAsync(archivedUserId));

        var profileB = await this.repository.GetProfileAsync(this.ownerB);
        Assert.NotNull(profileB);
        Assert.Equal("Owner B", profileB!.DisplayName);
        Assert.Null(profileB.Settings);

        var profileA = await this.repository.GetProfileAsync(this.ownerA);
        Assert.NotNull(profileA);
        Assert.Equal(this.ownerA, profileA!.UserId);
        Assert.Equal("Owner A", profileA.DisplayName);
        Assert.Equal(3L, profileA.ProfileConcurrencyVersion);
        Assert.NotNull(profileA.Settings);
        Assert.Equal(settingsId, profileA.Settings!.Id);
        Assert.Equal("Europe/Moscow", profileA.Settings.TimeZone);
        Assert.Equal("Refractometer", profileA.Settings.DensityMethod);
        Assert.Equal(deviceId, profileA.Settings.DefaultDensityDeviceId);
        Assert.NotNull(profileA.Settings.DefaultDensityDevice);
        Assert.Equal("EasyDens", profileA.Settings.DefaultDensityDevice!.EquipmentName);
        Assert.Equal("Refractometer", profileA.Settings.DefaultDensityDevice.DeviceKind);
        Assert.False(profileA.Settings.DefaultDensityDevice.IsArchived);
    }
}
