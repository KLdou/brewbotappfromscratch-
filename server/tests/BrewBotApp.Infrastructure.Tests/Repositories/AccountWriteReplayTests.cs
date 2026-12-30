using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Application.Account.Models.Commands;
using BrewBotApp.Application.Account.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class AccountWriteReplayTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid otherOwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaab");
    private static readonly Guid deviceId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
    private static readonly Guid equipmentId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");
    private static readonly Guid settingsId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
    private static readonly string validRequestHash = new('a', 64);

    [Fact]
    public async Task Update_profile_sets_clears_rejects_invalid_live_state_and_replays_immutably()
    {
        var now = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
        var uow = new AuditCapturingUnitOfWork();
        var user = new AppUserRow
        {
            Id = ownerId,
            DisplayName = "Old Name",
            CreatedAt = now.AddDays(-1),
            UpdatedAt = now.AddDays(-1),
            ConcurrencyVersion = 2L,
        };
        uow.RegisterTable([user]);
        var repo = CreateRepository(uow, now);

        // Stale version fails
        var stale = await repo.UpdateProfileAsync(
            ownerId,
            new PreparedAccountProfileUpdate(
                "k-stale",
                validRequestHash,
                1L,
                AccountFieldPatch<string>.Set("New Name")
            )
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion"),
            stale.Error
        );

        // Set succeeds
        var setRes = await repo.UpdateProfileAsync(
            ownerId,
            new PreparedAccountProfileUpdate(
                "k-set",
                validRequestHash,
                2L,
                AccountFieldPatch<string>.Set("New Name")
            )
        );
        Assert.True(setRes.IsSuccess, $"Unexpected error: {setRes.Error}");
        Assert.Equal("New Name", setRes.Value!.DisplayName);
        Assert.Equal(3L, setRes.Value.ProfileConcurrencyVersion);
        Assert.Equal(now, setRes.Value.CommittedAt);
        Assert.False(setRes.Value.WasReplayed);
        Assert.Equal("New Name", user.DisplayName);

        var op = Assert.Single(uow.AddedEntities.OfType<DomainOperationRow>());
        Assert.Equal("UpdateAccountProfile", op.Kind);
        var audit = Assert.Single(uow.AddedEntities.OfType<DomainAuditRow>());
        Assert.Equal("AppUser", audit.EntityKind);
        Assert.Equal(ownerId, audit.EntityId);
        Assert.Equal("AccountProfileUpdated", audit.Action);

        // Replay returns historical "New Name" even if live user row was subsequently cleared/mutated
        user.DisplayName = "Later Changed";
        user.ConcurrencyVersion = 9L;
        using var auditDoc = JsonDocument.Parse(Assert.Single(uow.CapturedAuditJson));
        var replayAudit = new DomainAuditRow
        {
            Id = audit.Id,
            UserId = ownerId,
            OperationId = op.Id,
            EntityKind = audit.EntityKind,
            EntityId = audit.EntityId,
            Action = audit.Action,
            Details = auditDoc,
            CreatedAt = op.CreatedAt,
        };
        uow.RegisterTable([op]);
        uow.RegisterTable([replayAudit]);

        var replayRes = await repo.UpdateProfileAsync(
            ownerId,
            new PreparedAccountProfileUpdate(
                "k-set",
                validRequestHash,
                2L,
                AccountFieldPatch<string>.Set("New Name")
            )
        );
        Assert.True(replayRes.IsSuccess);
        Assert.True(replayRes.Value!.WasReplayed);
        Assert.Equal("New Name", replayRes.Value.DisplayName);
        Assert.Equal(3L, replayRes.Value.ProfileConcurrencyVersion);

        // Replay with wrong hash fails Conflict
        var wrongHash = await repo.UpdateProfileAsync(
            ownerId,
            new PreparedAccountProfileUpdate(
                "k-set",
                new string('b', 64),
                2L,
                AccountFieldPatch<string>.Set("New Name")
            )
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "IdempotencyKey"),
            wrongHash.Error
        );
    }

    [Fact]
    public async Task Update_profile_missing_archived_max_version_and_corrupt_audit_return_expected_errors()
    {
        var now = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);

        var missingUow = new AuditCapturingUnitOfWork();
        missingUow.RegisterTable(Array.Empty<AppUserRow>());
        var missing = await CreateRepository(missingUow, now)
            .UpdateProfileAsync(
                ownerId,
                new PreparedAccountProfileUpdate(
                    "k1",
                    validRequestHash,
                    1L,
                    AccountFieldPatch<string>.Clear
                )
            );
        Assert.Equal(new CommandError(CommandFailureKind.NotFound, "UserId"), missing.Error);

        var archivedUow = new AuditCapturingUnitOfWork();
        archivedUow.RegisterTable([
            new AppUserRow
            {
                Id = ownerId,
                ArchivedAt = now,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);
        var archived = await CreateRepository(archivedUow, now)
            .UpdateProfileAsync(
                ownerId,
                new PreparedAccountProfileUpdate(
                    "k2",
                    validRequestHash,
                    1L,
                    AccountFieldPatch<string>.Clear
                )
            );
        Assert.Equal(new CommandError(CommandFailureKind.Conflict, "UserId"), archived.Error);

        var maxVerUow = new AuditCapturingUnitOfWork();
        maxVerUow.RegisterTable([
            new AppUserRow
            {
                Id = ownerId,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = long.MaxValue,
            },
        ]);
        var maxVer = await CreateRepository(maxVerUow, now)
            .UpdateProfileAsync(
                ownerId,
                new PreparedAccountProfileUpdate(
                    "k3",
                    validRequestHash,
                    long.MaxValue,
                    AccountFieldPatch<string>.Clear
                )
            );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion"),
            maxVer.Error
        );

        var corruptUow = new AuditCapturingUnitOfWork();
        var opId = Guid.NewGuid();
        corruptUow.RegisterTable([
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = "UpdateAccountProfile",
                IdempotencyKey = "k-corrupt",
                RequestHash = validRequestHash,
                Status = "Committed",
                CommittedAt = now,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);
        corruptUow.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = opId,
                EntityKind = "AppUser",
                EntityId = ownerId,
                Action = "AccountProfileUpdated",
                Details = JsonDocument.Parse("{\"schemaVersion\":99}"),
                CreatedAt = now,
            },
        ]);
        var corrupt = await CreateRepository(corruptUow, now)
            .UpdateProfileAsync(
                ownerId,
                new PreparedAccountProfileUpdate(
                    "k-corrupt",
                    validRequestHash,
                    1L,
                    AccountFieldPatch<string>.Set("A")
                )
            );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"),
            corrupt.Error
        );

        // Duplicate audit rows for same OperationId -> InvalidData (and disposes all JsonDocuments)
        var dupUow = new AuditCapturingUnitOfWork();
        var dupOpId = Guid.NewGuid();
        dupUow.RegisterTable([
            new DomainOperationRow
            {
                Id = dupOpId,
                UserId = ownerId,
                Kind = "UpdateAccountProfile",
                IdempotencyKey = "k-dup",
                RequestHash = validRequestHash,
                Status = "Committed",
                CommittedAt = now,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);
        using var dupProfileDoc1 = AccountProfileAuditSnapshot.CreateAuditDetails(
            ownerId,
            "A",
            2L,
            now
        );
        using var dupProfileDoc2 = AccountProfileAuditSnapshot.CreateAuditDetails(
            ownerId,
            "B",
            3L,
            now.AddSeconds(1)
        );
        dupUow.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = dupOpId,
                EntityKind = "AppUser",
                EntityId = ownerId,
                Action = "AccountProfileUpdated",
                Details = dupProfileDoc1,
                CreatedAt = now,
            },
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = dupOpId,
                EntityKind = "AppUser",
                EntityId = ownerId,
                Action = "AccountProfileUpdated",
                Details = dupProfileDoc2,
                CreatedAt = now.AddSeconds(1),
            },
        ]);
        var dupProfileRes = await CreateRepository(dupUow, now)
            .UpdateProfileAsync(
                ownerId,
                new PreparedAccountProfileUpdate(
                    "k-dup",
                    validRequestHash,
                    1L,
                    AccountFieldPatch<string>.Set("A")
                )
            );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"),
            dupProfileRes.Error
        );

        var dupSettingsUow = new AuditCapturingUnitOfWork();
        var dupSettingsOpId = Guid.NewGuid();
        dupSettingsUow.RegisterTable([
            new DomainOperationRow
            {
                Id = dupSettingsOpId,
                UserId = ownerId,
                Kind = "UpdateAccountSettings",
                IdempotencyKey = "k-dup-settings",
                RequestHash = validRequestHash,
                Status = "Committed",
                CommittedAt = now,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);
        using var dupSettingsDoc1 = AccountSettingsAuditSnapshot.CreateAuditDetails(
            new AccountSettingsDetails(
                settingsId,
                "UTC",
                "en",
                "Metric",
                "SG",
                null,
                null,
                null,
                false,
                300,
                now,
                now,
                2L
            ),
            wasCreated: false
        );
        using var dupSettingsDoc2 = AccountSettingsAuditSnapshot.CreateAuditDetails(
            new AccountSettingsDetails(
                settingsId,
                "UTC",
                "ru",
                "Metric",
                "SG",
                null,
                null,
                null,
                false,
                300,
                now,
                now.AddSeconds(1),
                3L
            ),
            wasCreated: false
        );
        dupSettingsUow.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = dupSettingsOpId,
                EntityKind = "UserSettings",
                EntityId = settingsId,
                Action = "AccountSettingsUpdated",
                Details = dupSettingsDoc1,
                CreatedAt = now,
            },
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = dupSettingsOpId,
                EntityKind = "UserSettings",
                EntityId = settingsId,
                Action = "AccountSettingsUpdated",
                Details = dupSettingsDoc2,
                CreatedAt = now.AddSeconds(1),
            },
        ]);
        var dupSettingsRes = await CreateRepository(dupSettingsUow, now)
            .UpdateSettingsAsync(
                ownerId,
                CreatePreparedSettings(
                    "k-dup-settings",
                    expectedVersion: 1L,
                    language: AccountFieldPatch<string>.Set("en")
                )
            );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"),
            dupSettingsRes.Error
        );
    }

    [Fact]
    public async Task Update_profile_noop_patch_on_tracked_db_context_marks_updated_at_modified_and_advances_version()
    {
        var committedAt = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
        var driftedContextClock = committedAt.AddMinutes(5);
        var user = new AppUserRow
        {
            Id = ownerId,
            DisplayName = "Same Name",
            CreatedAt = committedAt.AddDays(-1),
            UpdatedAt = committedAt.AddDays(-1),
            ConcurrencyVersion = 1L,
        };

        var interceptor = new TrackedSaveAssertionInterceptor();
        var dbOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(new SuppressLockCommandInterceptor(), interceptor)
            .Options;
        await using var dbContext = OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(dbOptions, new FixedTimeProvider(driftedContextClock))
        );
        dbContext.Attach(user);

        var uow = new TrackedUserUnitOfWork(dbContext, [user]);
        var repo = new AccountWriteRepository(uow, dbContext, new FixedTimeProvider(committedAt));

        var res = await repo.UpdateProfileAsync(
            ownerId,
            new PreparedAccountProfileUpdate(
                "k-noop",
                validRequestHash,
                1L,
                AccountFieldPatch<string>.Set("Same Name")
            )
        );

        Assert.True(res.IsSuccess);
        Assert.Equal(1, interceptor.SavingChangesCalls);
        Assert.True(interceptor.ObservedUpdatedAtModified);
        Assert.Equal(2L, user.ConcurrencyVersion);
        Assert.Equal(committedAt, user.UpdatedAt);
        Assert.Equal(2L, res.Value!.ProfileConcurrencyVersion);
        Assert.Equal(committedAt, res.Value.UpdatedAt);
    }

    [Fact]
    public async Task Update_settings_creates_with_defaults_updates_aligns_device_and_replays_immutably()
    {
        var now = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        var uow = new AuditCapturingUnitOfWork();

        var user = new AppUserRow
        {
            Id = ownerId,
            DisplayName = "Brewer",
            CreatedAt = now.AddDays(-1),
            UpdatedAt = now.AddDays(-1),
            ConcurrencyVersion = 1L,
        };
        var equipment = new EquipmentRow
        {
            Id = equipmentId,
            UserId = ownerId,
            Kind = "MeasurementDevice",
            Name = "EasyDens",
            OperationalStatus = "Serviceable",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };
        var refractometer = new MeasurementDeviceRow
        {
            Id = deviceId,
            UserId = ownerId,
            EquipmentId = equipmentId,
            Equipment = equipment,
            Kind = "Refractometer",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };

        uow.RegisterTable([user]);
        uow.RegisterTable([equipment]);
        uow.RegisterTable([refractometer]);
        uow.RegisterTable(Array.Empty<UserSettingsRow>());

        var repo = CreateRepository(uow, now);

        // Create initial settings pairing Refractometer without explicit DensityMethod -> auto-aligns DensityMethod = "Refractometer"
        var createRes = await repo.UpdateSettingsAsync(
            ownerId,
            CreatePreparedSettings(
                "s-create",
                expectedVersion: null,
                timeZone: AccountFieldPatch<string>.Set("Europe/Moscow"),
                defaultDensityDeviceId: AccountFieldPatch<Guid?>.Set(deviceId)
            )
        );

        Assert.True(createRes.IsSuccess, $"Unexpected error: {createRes.Error}");
        var created = createRes.Value!;
        Assert.True(created.WasCreated);
        Assert.False(created.WasReplayed);
        Assert.Equal("Europe/Moscow", created.Settings.TimeZone);
        Assert.Equal("ru", created.Settings.Language);
        Assert.Equal("Metric", created.Settings.UnitSystem);
        Assert.Equal("Brix", created.Settings.DensityUnit);
        Assert.Equal("Refractometer", created.Settings.DensityMethod);
        Assert.Equal(deviceId, created.Settings.DefaultDensityDeviceId);
        Assert.Equal("EasyDens", created.Settings.DefaultDensityDevice!.EquipmentName);
        Assert.True(created.Settings.RemindersEnabled);
        Assert.Equal(300, created.Settings.RepeatSeconds);
        Assert.Equal(1L, created.Settings.ConcurrencyVersion);

        var addedRow = Assert.Single(uow.AddedEntities.OfType<UserSettingsRow>());
        var op = Assert.Single(uow.AddedEntities.OfType<DomainOperationRow>());
        var audit = Assert.Single(uow.AddedEntities.OfType<DomainAuditRow>());
        Assert.Equal("UpdateAccountSettings", op.Kind);
        Assert.Equal("UserSettings", audit.EntityKind);
        Assert.Equal(addedRow.Id, audit.EntityId);
        Assert.Equal("AccountSettingsUpdated", audit.Action);

        // Creating again with ExpectedConcurrencyVersion == null fails Conflict
        uow.RegisterTable([addedRow]);
        var duplicateCreate = await repo.UpdateSettingsAsync(
            ownerId,
            CreatePreparedSettings(
                "s-create-2",
                expectedVersion: null,
                timeZone: AccountFieldPatch<string>.Set("UTC")
            )
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion"),
            duplicateCreate.Error
        );

        // Update DensityMethod = "Hydrometer" without touching DefaultDensityDeviceId -> auto-clears DefaultDensityDeviceId
        var updateRes = await repo.UpdateSettingsAsync(
            ownerId,
            CreatePreparedSettings(
                "s-update-method",
                expectedVersion: 1L,
                densityMethod: AccountFieldPatch<string>.Set("Hydrometer"),
                densityUnit: AccountFieldPatch<string>.Set("SG"),
                repeatSeconds: AccountFieldPatch<int?>.Set(600)
            )
        );
        Assert.True(updateRes.IsSuccess, $"Unexpected error: {updateRes.Error}");
        Assert.False(updateRes.Value!.WasCreated);
        Assert.Equal("Hydrometer", updateRes.Value.Settings.DensityMethod);
        Assert.Null(updateRes.Value.Settings.DefaultDensityDeviceId);
        Assert.Null(updateRes.Value.Settings.DefaultDensityDevice);
        Assert.Equal("SG", updateRes.Value.Settings.DensityUnit);
        Assert.Equal(600, updateRes.Value.Settings.RepeatSeconds);
        Assert.Equal(2L, updateRes.Value.Settings.ConcurrencyVersion);

        // Replay of s-create still returns WasCreated=true and historical Refractometer snapshot
        using var createAuditDoc = JsonDocument.Parse(uow.CapturedAuditJson[0]);
        var replayAudit = new DomainAuditRow
        {
            Id = audit.Id,
            UserId = ownerId,
            OperationId = op.Id,
            EntityKind = audit.EntityKind,
            EntityId = audit.EntityId,
            Action = audit.Action,
            Details = createAuditDoc,
            CreatedAt = op.CreatedAt,
        };
        uow.RegisterTable([op]);
        uow.RegisterTable([replayAudit]);

        var replayCreate = await repo.UpdateSettingsAsync(
            ownerId,
            CreatePreparedSettings(
                "s-create",
                expectedVersion: null,
                timeZone: AccountFieldPatch<string>.Set("Europe/Moscow"),
                defaultDensityDeviceId: AccountFieldPatch<Guid?>.Set(deviceId)
            )
        );
        Assert.True(replayCreate.IsSuccess);
        Assert.True(replayCreate.Value!.WasReplayed);
        Assert.True(replayCreate.Value.WasCreated);
        Assert.Equal("Refractometer", replayCreate.Value.Settings.DensityMethod);
        Assert.Equal(deviceId, replayCreate.Value.Settings.DefaultDensityDeviceId);
    }

    [Theory]
    [InlineData("missing-device", CommandFailureKind.NotFound, "DefaultDensityDeviceId")]
    [InlineData("foreign-device", CommandFailureKind.NotFound, "DefaultDensityDeviceId")]
    [InlineData("archived-device", CommandFailureKind.Conflict, "DefaultDensityDeviceId")]
    [InlineData("archived-equipment", CommandFailureKind.Conflict, "DefaultDensityDeviceId")]
    [InlineData("non-density-device", CommandFailureKind.InvalidRequest, "DefaultDensityDeviceId")]
    [InlineData("mismatched-method", CommandFailureKind.InvalidRequest, "DensityMethod")]
    [InlineData("cleared-method-with-device", CommandFailureKind.InvalidRequest, "DensityMethod")]
    [InlineData(
        "missing-settings-for-update",
        CommandFailureKind.Conflict,
        "ExpectedConcurrencyVersion"
    )]
    public async Task Update_settings_device_and_precondition_errors_match_spec(
        string scenario,
        CommandFailureKind expectedKind,
        string expectedField
    )
    {
        var now = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        var uow = new AuditCapturingUnitOfWork();
        uow.RegisterTable([
            new AppUserRow
            {
                Id = ownerId,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);

        if (scenario == "missing-settings-for-update")
        {
            uow.RegisterTable(Array.Empty<UserSettingsRow>());
            var resMissing = await CreateRepository(uow, now)
                .UpdateSettingsAsync(
                    ownerId,
                    CreatePreparedSettings(
                        "k",
                        expectedVersion: 1L,
                        language: AccountFieldPatch<string>.Set("en")
                    )
                );
            Assert.Equal(new CommandError(expectedKind, expectedField), resMissing.Error);
            return;
        }

        uow.RegisterTable([
            new UserSettingsRow
            {
                Id = settingsId,
                UserId = ownerId,
                TimeZone = "UTC",
                Language = "ru",
                UnitSystem = "Metric",
                DensityUnit = "Brix",
                RemindersEnabled = true,
                RepeatSeconds = 300,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);

        if (scenario != "missing-device")
        {
            var devOwner = scenario == "foreign-device" ? otherOwnerId : ownerId;
            var eq = new EquipmentRow
            {
                Id = equipmentId,
                UserId = devOwner,
                Kind = "MeasurementDevice",
                Name = "Meter",
                OperationalStatus = "Serviceable",
                ArchivedAt = scenario == "archived-equipment" ? now : null,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            };
            var dev = new MeasurementDeviceRow
            {
                Id = deviceId,
                UserId = devOwner,
                EquipmentId = equipmentId,
                Equipment = eq,
                Kind = scenario == "non-density-device" ? "PhMeter" : "Refractometer",
                ArchivedAt = scenario == "archived-device" ? now : null,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            };
            uow.RegisterTable([eq]);
            uow.RegisterTable([dev]);
        }

        var methodPatch = scenario switch
        {
            "mismatched-method" => AccountFieldPatch<string>.Set("Hydrometer"),
            "cleared-method-with-device" => AccountFieldPatch<string>.Clear,
            _ => AccountFieldPatch<string>.Unchanged,
        };

        var result = await CreateRepository(uow, now)
            .UpdateSettingsAsync(
                ownerId,
                CreatePreparedSettings(
                    "k-err",
                    expectedVersion: 1L,
                    densityMethod: methodPatch,
                    defaultDensityDeviceId: AccountFieldPatch<Guid?>.Set(deviceId)
                )
            );

        Assert.Equal(new CommandError(expectedKind, expectedField), result.Error);
        Assert.Equal(0, uow.SaveChangesCallCount);
    }

    [Theory]
    [InlineData(86401)]
    [InlineData(0)]
    public async Task Update_settings_omitted_out_of_range_stored_repeat_seconds_returns_invalid_data_without_mutation(
        int storedRepeatSeconds
    )
    {
        var initialTime = new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
        var now = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        var uow = new AuditCapturingUnitOfWork();
        var user = new AppUserRow
        {
            Id = ownerId,
            CreatedAt = initialTime,
            UpdatedAt = initialTime,
            ConcurrencyVersion = 1L,
        };
        var settings = new UserSettingsRow
        {
            Id = settingsId,
            UserId = ownerId,
            TimeZone = "UTC",
            Language = "ru",
            UnitSystem = "Metric",
            DensityUnit = "Brix",
            RemindersEnabled = true,
            RepeatSeconds = storedRepeatSeconds,
            CreatedAt = initialTime,
            UpdatedAt = initialTime,
            ConcurrencyVersion = 1L,
        };
        uow.RegisterTable([user]);
        uow.RegisterTable([settings]);

        var dbOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(new SuppressLockCommandInterceptor())
            .Options;
        await using var dbContext = OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(dbOptions, new FixedTimeProvider(now))
        );
        dbContext.Attach(settings);

        var repo = new AccountWriteRepository(uow, dbContext, new FixedTimeProvider(now));
        var result = await repo.UpdateSettingsAsync(
            ownerId,
            CreatePreparedSettings(
                $"k-bad-stored-{storedRepeatSeconds}",
                expectedVersion: 1L,
                language: AccountFieldPatch<string>.Set("en")
            )
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidData, "RepeatSeconds"),
            result.Error
        );
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.Empty(uow.AddedEntities);
        Assert.Equal(EntityState.Unchanged, dbContext.Entry(settings).State);
        Assert.Equal("ru", settings.Language);
        Assert.Equal(storedRepeatSeconds, settings.RepeatSeconds);
        Assert.Equal(1L, settings.ConcurrencyVersion);
        Assert.Equal(initialTime, settings.UpdatedAt);
    }

    [Fact]
    public async Task Update_settings_explicit_valid_repeat_seconds_repairs_out_of_range_row_and_replays_immutably()
    {
        var initialTime = new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
        var now = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        var uow = new AuditCapturingUnitOfWork();
        var user = new AppUserRow
        {
            Id = ownerId,
            CreatedAt = initialTime,
            UpdatedAt = initialTime,
            ConcurrencyVersion = 1L,
        };
        var settings = new UserSettingsRow
        {
            Id = settingsId,
            UserId = ownerId,
            TimeZone = "UTC",
            Language = "ru",
            UnitSystem = "Metric",
            DensityUnit = "Brix",
            RemindersEnabled = true,
            RepeatSeconds = 86401,
            CreatedAt = initialTime,
            UpdatedAt = initialTime,
            ConcurrencyVersion = 1L,
        };
        uow.RegisterTable([user]);
        uow.RegisterTable([settings]);

        var repo = CreateRepository(uow, now);
        var repairPatch = CreatePreparedSettings(
            "k-repair-86400",
            expectedVersion: 1L,
            language: AccountFieldPatch<string>.Set("en"),
            repeatSeconds: AccountFieldPatch<int?>.Set(86400)
        );

        var first = await repo.UpdateSettingsAsync(ownerId, repairPatch);
        Assert.True(first.IsSuccess, $"Unexpected error: {first.Error}");
        Assert.False(first.Value!.WasReplayed);
        Assert.False(first.Value.WasCreated);
        Assert.Equal("en", first.Value.Settings.Language);
        Assert.Equal(86400, first.Value.Settings.RepeatSeconds);
        Assert.Equal(2L, first.Value.Settings.ConcurrencyVersion);
        Assert.Equal(1, uow.SaveChangesCallCount);

        var op = Assert.Single(uow.AddedEntities.OfType<DomainOperationRow>());
        var audit = Assert.Single(uow.AddedEntities.OfType<DomainAuditRow>());
        using var auditDoc = JsonDocument.Parse(Assert.Single(uow.CapturedAuditJson));
        uow.RegisterTable([op]);
        uow.RegisterTable([
            new DomainAuditRow
            {
                Id = audit.Id,
                UserId = audit.UserId,
                OperationId = audit.OperationId,
                EntityKind = audit.EntityKind,
                EntityId = audit.EntityId,
                Action = audit.Action,
                Details = auditDoc,
                CreatedAt = audit.CreatedAt,
            },
        ]);

        var replayed = await repo.UpdateSettingsAsync(ownerId, repairPatch);
        Assert.True(replayed.IsSuccess, $"Unexpected replay error: {replayed.Error}");
        Assert.True(replayed.Value!.WasReplayed);
        Assert.Equal(first.Value.OperationId, replayed.Value.OperationId);
        Assert.Equal(first.Value.Settings, replayed.Value.Settings);
        Assert.Equal(1, uow.SaveChangesCallCount);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(86400)]
    public async Task Update_settings_retains_valid_boundary_repeat_seconds_on_omitted_patch(
        int storedRepeatSeconds
    )
    {
        var now = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        var uow = new AuditCapturingUnitOfWork();
        uow.RegisterTable([
            new AppUserRow
            {
                Id = ownerId,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);
        uow.RegisterTable([
            new UserSettingsRow
            {
                Id = settingsId,
                UserId = ownerId,
                TimeZone = "UTC",
                Language = "ru",
                UnitSystem = "Metric",
                DensityUnit = "Brix",
                RemindersEnabled = true,
                RepeatSeconds = storedRepeatSeconds,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);

        var repo = CreateRepository(uow, now);
        var patch = CreatePreparedSettings(
            $"k-boundary-{storedRepeatSeconds}",
            expectedVersion: 1L,
            language: AccountFieldPatch<string>.Set("en")
        );

        var first = await repo.UpdateSettingsAsync(ownerId, patch);
        Assert.True(first.IsSuccess, $"Unexpected error: {first.Error}");
        Assert.Equal(storedRepeatSeconds, first.Value!.Settings.RepeatSeconds);
        Assert.Equal(2L, first.Value.Settings.ConcurrencyVersion);

        var op = Assert.Single(uow.AddedEntities.OfType<DomainOperationRow>());
        var audit = Assert.Single(uow.AddedEntities.OfType<DomainAuditRow>());
        using var auditDoc = JsonDocument.Parse(Assert.Single(uow.CapturedAuditJson));
        uow.RegisterTable([op]);
        uow.RegisterTable([
            new DomainAuditRow
            {
                Id = audit.Id,
                UserId = audit.UserId,
                OperationId = audit.OperationId,
                EntityKind = audit.EntityKind,
                EntityId = audit.EntityId,
                Action = audit.Action,
                Details = auditDoc,
                CreatedAt = audit.CreatedAt,
            },
        ]);

        var replayed = await repo.UpdateSettingsAsync(ownerId, patch);
        Assert.True(replayed.IsSuccess);
        Assert.True(replayed.Value!.WasReplayed);
        Assert.Equal(storedRepeatSeconds, replayed.Value.Settings.RepeatSeconds);
        Assert.Equal(1, uow.SaveChangesCallCount);
    }

    [Fact]
    public async Task Update_settings_valid_replay_ignores_current_invalid_row_and_corrupt_v1_86401_is_rejected()
    {
        var now = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

        // Valid historical v1 snapshot replays cleanly even when live row has out-of-range 86401.
        var validReplayUow = new AuditCapturingUnitOfWork();
        var validOpId = Guid.NewGuid();
        validReplayUow.RegisterTable([
            new UserSettingsRow
            {
                Id = settingsId,
                UserId = ownerId,
                TimeZone = "UTC",
                Language = "ru",
                UnitSystem = "Metric",
                DensityUnit = "Brix",
                RemindersEnabled = true,
                RepeatSeconds = 86401,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 5L,
            },
        ]);
        validReplayUow.RegisterTable([
            new DomainOperationRow
            {
                Id = validOpId,
                UserId = ownerId,
                Kind = "UpdateAccountSettings",
                IdempotencyKey = "k-valid-replay",
                RequestHash = validRequestHash,
                Status = "Committed",
                CommittedAt = now,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);
        using var validDoc = AccountSettingsAuditSnapshot.CreateAuditDetails(
            new AccountSettingsDetails(
                settingsId,
                "UTC",
                "en",
                "Metric",
                "Brix",
                null,
                null,
                null,
                true,
                300,
                now,
                now,
                2L
            ),
            wasCreated: false
        );
        validReplayUow.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = validOpId,
                EntityKind = "UserSettings",
                EntityId = settingsId,
                Action = "AccountSettingsUpdated",
                Details = validDoc,
                CreatedAt = now,
            },
        ]);

        var validReplay = await CreateRepository(validReplayUow, now)
            .UpdateSettingsAsync(
                ownerId,
                CreatePreparedSettings(
                    "k-valid-replay",
                    expectedVersion: 1L,
                    language: AccountFieldPatch<string>.Set("en")
                )
            );
        Assert.True(validReplay.IsSuccess);
        Assert.True(validReplay.Value!.WasReplayed);
        Assert.Equal(300, validReplay.Value.Settings.RepeatSeconds);
        Assert.Equal(0, validReplayUow.SaveChangesCallCount);

        // Corrupt historical v1 snapshot with repeatSeconds = 86401 stays fail-closed InvalidData/IdempotencyKey.
        var badReplayUow = new AuditCapturingUnitOfWork();
        var badOpId = Guid.NewGuid();
        badReplayUow.RegisterTable([
            new DomainOperationRow
            {
                Id = badOpId,
                UserId = ownerId,
                Kind = "UpdateAccountSettings",
                IdempotencyKey = "k-bad-v1-86401",
                RequestHash = validRequestHash,
                Status = "Committed",
                CommittedAt = now,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);
        using var badDoc = AccountSettingsAuditSnapshot.CreateAuditDetails(
            new AccountSettingsDetails(
                settingsId,
                "UTC",
                "en",
                "Metric",
                "Brix",
                null,
                null,
                null,
                true,
                86401,
                now,
                now,
                2L
            ),
            wasCreated: false
        );
        badReplayUow.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = badOpId,
                EntityKind = "UserSettings",
                EntityId = settingsId,
                Action = "AccountSettingsUpdated",
                Details = badDoc,
                CreatedAt = now,
            },
        ]);

        var badReplay = await CreateRepository(badReplayUow, now)
            .UpdateSettingsAsync(
                ownerId,
                CreatePreparedSettings(
                    "k-bad-v1-86401",
                    expectedVersion: 1L,
                    language: AccountFieldPatch<string>.Set("en")
                )
            );
        Assert.False(badReplay.IsSuccess);
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"),
            badReplay.Error
        );
        Assert.Equal(0, badReplayUow.SaveChangesCallCount);
    }

    private static PreparedAccountSettingsUpdate CreatePreparedSettings(
        string key,
        long? expectedVersion,
        AccountFieldPatch<string> timeZone = default,
        AccountFieldPatch<string> language = default,
        AccountFieldPatch<string> unitSystem = default,
        AccountFieldPatch<string> densityUnit = default,
        AccountFieldPatch<string> densityMethod = default,
        AccountFieldPatch<Guid?> defaultDensityDeviceId = default,
        AccountFieldPatch<bool?> remindersEnabled = default,
        AccountFieldPatch<int?> repeatSeconds = default
    ) =>
        new(
            key,
            validRequestHash,
            expectedVersion,
            timeZone,
            language,
            unitSystem,
            densityUnit,
            densityMethod,
            defaultDensityDeviceId,
            remindersEnabled,
            repeatSeconds
        );

    private static AccountWriteRepository CreateRepository(
        IUnitOfWork unitOfWork,
        DateTimeOffset now
    )
    {
        var dbOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(new SuppressLockCommandInterceptor())
            .Options;
        var dbContext = OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(dbOptions, new FixedTimeProvider(now))
        );
        return new AccountWriteRepository(unitOfWork, dbContext, new FixedTimeProvider(now));
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class SuppressOpenDbConnection : DbConnection
    {
        private string connectionString = "Host=localhost;Database=unused";

        [AllowNull]
        public override string ConnectionString
        {
            get => this.connectionString;
            set => this.connectionString = value ?? string.Empty;
        }

        public override string Database => "unused";
        public override string DataSource => "localhost";
        public override string ServerVersion => "18.6";
        public override System.Data.ConnectionState State => System.Data.ConnectionState.Open;

        public override void ChangeDatabase(string databaseName) { }

        public override void Close() { }

        public override void Open() { }

        public override Task OpenAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        protected override DbTransaction BeginDbTransaction(
            System.Data.IsolationLevel isolationLevel
        ) => throw new NotSupportedException();

        protected override DbCommand CreateDbCommand() => new SuppressDbCommand(this);
    }

    private sealed class SuppressDbCommand(DbConnection connection) : DbCommand
    {
        private readonly DbParameterCollection parameters = new SuppressParameterCollection();

        [AllowNull]
        public override string CommandText { get; set; } = string.Empty;
        public override int CommandTimeout { get; set; }
        public override System.Data.CommandType CommandType { get; set; }
        public override bool DesignTimeVisible { get; set; }
        public override System.Data.UpdateRowSource UpdatedRowSource { get; set; }

        [AllowNull]
        protected override DbConnection DbConnection { get; set; } = connection;
        protected override DbParameterCollection DbParameterCollection => this.parameters;
        protected override DbTransaction? DbTransaction { get; set; }

        public override void Cancel() { }

        public override int ExecuteNonQuery() => 0;

        public override object? ExecuteScalar() => null;

        public override void Prepare() { }

        protected override DbParameter CreateDbParameter() => new SuppressDbParameter();

        protected override DbDataReader ExecuteDbDataReader(System.Data.CommandBehavior behavior) =>
            throw new NotSupportedException();
    }

    private sealed class SuppressDbParameter : DbParameter
    {
        public override System.Data.DbType DbType { get; set; }
        public override System.Data.ParameterDirection Direction { get; set; }
        public override bool IsNullable { get; set; }

        [AllowNull]
        public override string ParameterName { get; set; } = string.Empty;

        [AllowNull]
        public override string SourceColumn { get; set; } = string.Empty;
        public override object? Value { get; set; }
        public override bool SourceColumnNullMapping { get; set; }
        public override int Size { get; set; }

        public override void ResetDbType() { }
    }

    private sealed class SuppressParameterCollection : DbParameterCollection
    {
        private readonly List<object> items = [];
        public override int Count => this.items.Count;
        public override object SyncRoot => this.items;

        public override int Add(object value)
        {
            this.items.Add(value);
            return this.items.Count - 1;
        }

        public override void AddRange(Array values)
        {
            foreach (var v in values)
            {
                this.items.Add(v!);
            }
        }

        public override void Clear() => this.items.Clear();

        public override bool Contains(object value) => this.items.Contains(value);

        public override bool Contains(string value) => false;

        public override void CopyTo(Array array, int index) =>
            this.items.ToArray().CopyTo(array, index);

        public override System.Collections.IEnumerator GetEnumerator() =>
            this.items.GetEnumerator();

        public override int IndexOf(object value) => this.items.IndexOf(value);

        public override int IndexOf(string parameterName) => -1;

        public override void Insert(int index, object value) => this.items.Insert(index, value);

        public override void Remove(object value) => this.items.Remove(value);

        public override void RemoveAt(int index) => this.items.RemoveAt(index);

        public override void RemoveAt(string parameterName) { }

        protected override DbParameter GetParameter(int index) => (DbParameter)this.items[index];

        protected override DbParameter GetParameter(string parameterName) =>
            throw new NotSupportedException();

        protected override void SetParameter(int index, DbParameter value) =>
            this.items[index] = value;

        protected override void SetParameter(string parameterName, DbParameter value) { }
    }

    private sealed class TrackedSaveAssertionInterceptor : SaveChangesInterceptor
    {
        public int SavingChangesCalls { get; private set; }
        public bool ObservedUpdatedAtModified { get; private set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            this.SavingChangesCalls++;
            var entry = eventData.Context!.ChangeTracker.Entries<AppUserRow>().Single();
            this.ObservedUpdatedAtModified = entry.Property(x => x.UpdatedAt).IsModified;
            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(1));
        }
    }

    private sealed class TrackedUserUnitOfWork(
        BrewBotDbContext dbContext,
        IReadOnlyList<AppUserRow> users
    ) : IUnitOfWork
    {
        public IRepository<T> GetRepository<T>()
            where T : class => throw new NotSupportedException();

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (typeof(T) == typeof(AppUserRow))
            {
                return users.Cast<T>().AsTestAsyncQueryable();
            }

            return Enumerable.Empty<T>().AsTestAsyncQueryable();
        }

        public void Add<T>(T entity)
            where T : class => dbContext.Add(entity);

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class => dbContext.AddRange(entities);

        public void Remove<T>(T entity)
            where T : class => dbContext.Remove(entity);

        public void RemoveRange<T>(IEnumerable<T> entities)
            where T : class => dbContext.RemoveRange(entities);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            dbContext.SaveChangesAsync(cancellationToken);

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        ) => Task.FromResult<IUnitOfWorkTransaction>(new DummyTransaction(this));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private sealed class DummyTransaction(TrackedUserUnitOfWork owner) : IUnitOfWorkTransaction
        {
            public Task CommitAsync(CancellationToken cancellationToken = default) =>
                owner.SaveChangesAsync(cancellationToken);

            public Task RollbackAsync(CancellationToken cancellationToken = default) =>
                Task.CompletedTask;

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class AuditCapturingUnitOfWork : IUnitOfWork
    {
        private readonly RepositoryTestUnitOfWork inner = new();
        private readonly List<string> capturedAuditJson = [];
        private readonly HashSet<Guid> capturedAuditIds = [];

        public IReadOnlyList<object> AddedEntities => this.inner.AddedEntities;
        public int SaveChangesCallCount => this.inner.SaveChangesCallCount;
        public IReadOnlyList<string> CapturedAuditJson => this.capturedAuditJson;

        public void RegisterTable<T>(IEnumerable<T> rows)
            where T : class => this.inner.RegisterTable(rows);

        public IRepository<T> GetRepository<T>()
            where T : class => this.inner.GetRepository<T>();

        public IQueryable<T> GetTable<T>()
            where T : class => this.inner.GetTable<T>();

        public void Add<T>(T entity)
            where T : class => this.inner.Add(entity);

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class => this.inner.AddRange(entities);

        public void Remove<T>(T entity)
            where T : class => this.inner.Remove(entity);

        public void RemoveRange<T>(IEnumerable<T> entities)
            where T : class => this.inner.RemoveRange(entities);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            foreach (var audit in this.inner.AddedEntities.OfType<DomainAuditRow>())
            {
                if (this.capturedAuditIds.Add(audit.Id) && audit.Details is not null)
                {
                    this.capturedAuditJson.Add(JsonSerializer.Serialize(audit.Details.RootElement));
                }
            }

            return this.inner.SaveChangesAsync(cancellationToken);
        }

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        ) => Task.FromResult<IUnitOfWorkTransaction>(new CapturingTransaction(this));

        private sealed class CapturingTransaction(AuditCapturingUnitOfWork owner)
            : IUnitOfWorkTransaction
        {
            public Task CommitAsync(CancellationToken cancellationToken = default) =>
                owner.SaveChangesAsync(cancellationToken);

            public Task RollbackAsync(CancellationToken cancellationToken = default) =>
                Task.CompletedTask;

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => this.inner.ExecuteAsync(action, cancellationToken);

        public ValueTask DisposeAsync() => this.inner.DisposeAsync();
    }

    private sealed class SuppressLockCommandInterceptor : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));
    }
}
