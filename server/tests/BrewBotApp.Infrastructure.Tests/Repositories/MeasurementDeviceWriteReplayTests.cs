using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Equipment.Models.Commands;
using BrewBotApp.Application.Equipment.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class MeasurementDeviceWriteReplayTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid otherOwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    private static readonly Guid equipmentId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");
    private static readonly Guid deviceId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc1");
    private static readonly string validRequestHash = new('a', 64);

    [Fact]
    public async Task Boundary_guards_reject_cancelled_empty_owner_and_null_payload()
    {
        var uow = new AuditCapturingUnitOfWork();
        var repo = CreateRepository(uow, DateTimeOffset.UtcNow);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.CreateDeviceAsync(
                ownerId,
                new PreparedCreateMeasurementDevice(
                    "k",
                    validRequestHash,
                    "Hydrometer",
                    null,
                    "H1",
                    "Unknown",
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null
                ),
                cts.Token
            )
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.UpdateDeviceAsync(
                Guid.Empty,
                new PreparedUpdateMeasurementDevice(
                    "k",
                    validRequestHash,
                    deviceId,
                    1L,
                    EquipmentFieldPatch<string>.Set("Refractometer"),
                    EquipmentFieldPatch<decimal?>.Unchanged,
                    EquipmentFieldPatch<string>.Unchanged,
                    EquipmentFieldPatch<decimal?>.Unchanged,
                    EquipmentFieldPatch<decimal?>.Unchanged,
                    EquipmentFieldPatch<string>.Unchanged
                )
            )
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.CreateDeviceAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.UpdateDeviceAsync(ownerId, null!)
        );
    }

    [Fact]
    public async Task CreateDeviceAsync_mode_a_creates_equipment_and_device_and_replays_idempotently()
    {
        var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, 123, 456, TimeSpan.Zero);
        var uow = new AuditCapturingUnitOfWork();
        uow.RegisterTable([ActiveUser(ownerId, now.AddDays(-1))]);
        var repo = CreateRepository(uow, now);

        var prepared = new PreparedCreateMeasurementDevice(
            "dev-create-a",
            validRequestHash,
            "Refractometer",
            null,
            "Digital Brix",
            "Serviceable",
            "Fresh battery",
            "In case",
            -0.125m,
            "Brix",
            20m,
            1.04m,
            "Primary refractometer"
        );

        var first = await repo.CreateDeviceAsync(ownerId, prepared);
        Assert.True(first.IsSuccess, $"Unexpected error: {first.Error}");
        Assert.False(first.Value!.WasReplayed);
        Assert.Equal("Digital Brix", first.Value.Device.EquipmentName);
        Assert.Equal("MeasuringDevice", first.Value.Device.EquipmentKind);
        Assert.Equal("Serviceable", first.Value.Device.EquipmentOperationalStatus);
        Assert.Equal("Fresh battery", first.Value.Device.EquipmentStatusNote);
        Assert.Equal("In case", first.Value.Device.EquipmentNotes);
        Assert.Equal("Refractometer", first.Value.Device.Kind);
        Assert.Equal(-0.125m, first.Value.Device.RawOffset);
        Assert.Equal("Brix", first.Value.Device.OffsetUnit);
        Assert.Equal(1.04m, first.Value.Device.WortCorrectionFactor);
        Assert.Equal(1L, first.Value.Device.ConcurrencyVersion);
        Assert.Equal(2, uow.AddedEntities.OfType<DomainAuditRow>().Count());
        Assert.Single(uow.AddedEntities.OfType<EquipmentRow>());
        Assert.Single(uow.AddedEntities.OfType<MeasurementDeviceRow>());

        var opRow = Assert.Single(uow.AddedEntities.OfType<DomainOperationRow>());
        var auditRows = uow.AddedEntities.OfType<DomainAuditRow>().ToList();
        var clonedAudits = new List<DomainAuditRow>();
        var parsedDocs = new List<JsonDocument>();
        try
        {
            for (var i = 0; i < auditRows.Count; i++)
            {
                var doc = JsonDocument.Parse(uow.CapturedAuditJson[i]);
                parsedDocs.Add(doc);
                clonedAudits.Add(CloneAuditWithDocument(auditRows[i], doc));
            }

            uow.RegisterTable([opRow]);
            uow.RegisterTable(clonedAudits);

            var commitsBeforeReplay = uow.CommitCallCount;
            var rollbacksCleanBeforeReplay = uow.RollbackCleanCallCount;
            var replay = await repo.CreateDeviceAsync(ownerId, prepared);
            Assert.True(replay.IsSuccess, $"Unexpected replay error: {replay.Error}");
            Assert.True(replay.Value!.WasReplayed);
            Assert.Equal(commitsBeforeReplay, uow.CommitCallCount);
            Assert.Equal(rollbacksCleanBeforeReplay + 1, uow.RollbackCleanCallCount);
            Assert.Equal(first.Value.OperationId, replay.Value.OperationId);
            Assert.Equal(first.Value.Device, replay.Value.Device);

            var hashConflict = await repo.CreateDeviceAsync(
                ownerId,
                prepared with
                {
                    RequestHash = new string('b', 64),
                }
            );
            Assert.Equal(
                new CommandError(CommandFailureKind.Conflict, "IdempotencyKey"),
                hashConflict.Error
            );
        }
        finally
        {
            foreach (var d in parsedDocs)
            {
                d.Dispose();
            }
        }
    }

    [Fact]
    public async Task CreateDeviceAsync_mode_b_attaches_and_enforces_equipment_and_unique_constraints()
    {
        var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        var kettleId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb2");
        var archivedEqId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb3");
        var foreignEqId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb4");
        var linkedEqId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb5");

        var uow = new AuditCapturingUnitOfWork();
        uow.RegisterTable([
            ActiveUser(ownerId, now.AddDays(-1)),
            ActiveUser(otherOwnerId, now.AddDays(-1)),
        ]);
        uow.RegisterTable([
            Equipment(equipmentId, ownerId, "MeasuringDevice", "Hydrometer Body", null, now),
            Equipment(kettleId, ownerId, "Kettle", "Kettle", null, now),
            Equipment(
                archivedEqId,
                ownerId,
                "MeasuringDevice",
                "Archived Meter",
                now.AddHours(-1),
                now
            ),
            Equipment(foreignEqId, otherOwnerId, "MeasuringDevice", "Other Meter", null, now),
            Equipment(linkedEqId, ownerId, "MeasuringDevice", "Linked Meter", null, now),
        ]);
        uow.RegisterTable([
            new MeasurementDeviceRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                EquipmentId = linkedEqId,
                Kind = "PhMeter",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
                ArchivedAt = now.AddHours(-1),
            },
        ]);

        var repo = CreateRepository(uow, now);

        Assert.Equal(
            new CommandError(CommandFailureKind.NotFound, "EquipmentId"),
            (
                await repo.CreateDeviceAsync(
                    ownerId,
                    ModeB("k-missing", Guid.NewGuid(), "Hydrometer")
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.NotFound, "EquipmentId"),
            (
                await repo.CreateDeviceAsync(ownerId, ModeB("k-foreign", foreignEqId, "Hydrometer"))
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "EquipmentId"),
            (await repo.CreateDeviceAsync(ownerId, ModeB("k-kettle", kettleId, "Hydrometer"))).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "EquipmentId"),
            (
                await repo.CreateDeviceAsync(
                    ownerId,
                    ModeB("k-archived", archivedEqId, "Hydrometer")
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "EquipmentId"),
            (
                await repo.CreateDeviceAsync(ownerId, ModeB("k-linked", linkedEqId, "Hydrometer"))
            ).Error
        );

        var ok = await repo.CreateDeviceAsync(
            ownerId,
            ModeB("k-attach", equipmentId, "Hydrometer")
        );
        Assert.True(ok.IsSuccess, $"Unexpected error: {ok.Error}");
        Assert.Equal(equipmentId, ok.Value!.Device.EquipmentId);
        Assert.Equal("Hydrometer Body", ok.Value.Device.EquipmentName);
        Assert.Single(uow.AddedEntities.OfType<DomainAuditRow>());
    }

    [Fact]
    public void TryMapUniqueViolation_maps_uq_measurement_device_equipment_to_conflict()
    {
        var ex = new DbUpdateException(
            "duplicate",
            new PostgresException(
                "duplicate",
                "ERROR",
                "ERROR",
                PostgresErrorCodes.UniqueViolation,
                constraintName: "uq_measurement_device_equipment"
            )
        );
        var mapped = MeasurementDeviceWriteRepository.TryMapUniqueViolation(ex);
        Assert.Equal(new CommandError(CommandFailureKind.Conflict, "EquipmentId"), mapped);
    }

    [Fact]
    public async Task UpdateDeviceAsync_tracked_dbcontext_advances_version_validates_pairing_density_guard_and_replays()
    {
        var created = new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
        var updatedAt = new DateTimeOffset(2026, 12, 8, 12, 30, 0, 456, 789, TimeSpan.Zero);
        var timeProvider = new FixedTimeProvider(updatedAt);
        var interceptor = new TrackedAuditInterceptor();
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(new SuppressLockCommandInterceptor(), interceptor)
            .Options;

        await using var dbContext = OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(options, timeProvider)
        );
        var user = ActiveUser(ownerId, created);
        var eq = Equipment(equipmentId, ownerId, "MeasuringDevice", "Tilt 2", null, created);
        var dev = new MeasurementDeviceRow
        {
            Id = deviceId,
            UserId = ownerId,
            EquipmentId = equipmentId,
            Kind = "Hydrometer",
            RawOffset = -0.002m,
            OffsetUnit = "SG",
            CalibrationTemperatureC = 20m,
            Notes = "Initial",
            CreatedAt = created,
            UpdatedAt = created,
            ConcurrencyVersion = 1L,
        };
        var settings = new UserSettingsRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            TimeZone = "UTC",
            Language = "ru",
            UnitSystem = "Metric",
            DensityUnit = "SG",
            DensityMethod = "Hydrometer",
            DefaultDensityDeviceId = deviceId,
            RemindersEnabled = true,
            RepeatSeconds = 300,
            CreatedAt = created,
            UpdatedAt = created,
            ConcurrencyVersion = 1L,
        };
        dbContext.Attach(user);
        dbContext.Attach(eq);
        dbContext.Attach(dev);
        dbContext.Attach(settings);

        var trackedUow = new TrackedDeviceUnitOfWork(dbContext, [user], [eq], [dev], [settings]);
        var repo = new MeasurementDeviceWriteRepository(trackedUow, dbContext, timeProvider);

        // Changing a referenced DefaultDensityDeviceId to a different kind (non-density or different density kind) is rejected
        var nonDensityConflict = await repo.UpdateDeviceAsync(
            ownerId,
            new PreparedUpdateMeasurementDevice(
                "k-guard",
                validRequestHash,
                deviceId,
                1L,
                EquipmentFieldPatch<string>.Set("PhMeter"),
                EquipmentFieldPatch<decimal?>.Unchanged,
                EquipmentFieldPatch<string>.Unchanged,
                EquipmentFieldPatch<decimal?>.Unchanged,
                EquipmentFieldPatch<decimal?>.Unchanged,
                EquipmentFieldPatch<string>.Unchanged
            )
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "Kind"),
            nonDensityConflict.Error
        );

        var otherDensityKindConflict = await repo.UpdateDeviceAsync(
            ownerId,
            new PreparedUpdateMeasurementDevice(
                "k-guard-2",
                validRequestHash,
                deviceId,
                1L,
                EquipmentFieldPatch<string>.Set("Refractometer"),
                EquipmentFieldPatch<decimal?>.Unchanged,
                EquipmentFieldPatch<string>.Unchanged,
                EquipmentFieldPatch<decimal?>.Unchanged,
                EquipmentFieldPatch<decimal?>.Unchanged,
                EquipmentFieldPatch<string>.Unchanged
            )
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "Kind"),
            otherDensityKindConflict.Error
        );

        // Half-paired clearing (RawOffset cleared while OffsetUnit remains set) is rejected
        var halfPairConflict = await repo.UpdateDeviceAsync(
            ownerId,
            new PreparedUpdateMeasurementDevice(
                "k-pair",
                validRequestHash,
                deviceId,
                1L,
                EquipmentFieldPatch<string>.Unchanged,
                EquipmentFieldPatch<decimal?>.Clear,
                EquipmentFieldPatch<string>.Unchanged,
                EquipmentFieldPatch<decimal?>.Unchanged,
                EquipmentFieldPatch<decimal?>.Unchanged,
                EquipmentFieldPatch<string>.Unchanged
            )
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "RawOffset"),
            halfPairConflict.Error
        );

        // Valid update keeping same Kind advances ConcurrencyVersion to 2 via AdvanceConcurrencyVersions()
        var validUpdate = new PreparedUpdateMeasurementDevice(
            "k-ok",
            validRequestHash,
            deviceId,
            1L,
            EquipmentFieldPatch<string>.Set("Hydrometer"),
            EquipmentFieldPatch<decimal?>.Clear,
            EquipmentFieldPatch<string>.Clear,
            EquipmentFieldPatch<decimal?>.Unchanged,
            EquipmentFieldPatch<decimal?>.Set(1.04m),
            EquipmentFieldPatch<string>.Set("Recalibrated optical check")
        );
        var updated = await repo.UpdateDeviceAsync(ownerId, validUpdate);
        Assert.True(updated.IsSuccess, $"Unexpected error: {updated.Error}");
        Assert.False(updated.Value!.WasReplayed);
        Assert.Equal(2L, updated.Value.Device.ConcurrencyVersion);
        Assert.Equal("Hydrometer", updated.Value.Device.Kind);
        Assert.Null(updated.Value.Device.RawOffset);
        Assert.Null(updated.Value.Device.OffsetUnit);
        Assert.Equal(1.04m, updated.Value.Device.WortCorrectionFactor);
        Assert.Equal(2L, dev.ConcurrencyVersion);

        // Captured JSON audit reflects ConcurrencyVersion == 2L
        using var parsed = JsonDocument.Parse(Assert.Single(interceptor.CapturedAuditJson));
        Assert.True(
            MeasurementDeviceAuditSnapshots.TryParseDeviceDetailsAudit(parsed, out var snapshot)
        );
        Assert.Equal(2L, snapshot!.ConcurrencyVersion);
    }

    [Fact]
    public async Task UpdateDeviceAsync_enforces_archive_concurrency_and_corrupt_audit_handling()
    {
        var created = new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
        var updatedAt = new DateTimeOffset(2026, 12, 8, 12, 30, 0, TimeSpan.Zero);
        var archivedEqId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb2");
        var devArchivedEqId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc2");

        var uow = new AuditCapturingUnitOfWork();
        uow.RegisterTable([ActiveUser(ownerId, created)]);
        uow.RegisterTable([
            Equipment(equipmentId, ownerId, "MeasuringDevice", "Hydrometer 1", null, created),
            Equipment(
                archivedEqId,
                ownerId,
                "MeasuringDevice",
                "Archived Parent",
                created.AddHours(1),
                created
            ),
        ]);
        uow.RegisterTable([
            new MeasurementDeviceRow
            {
                Id = deviceId,
                UserId = ownerId,
                EquipmentId = equipmentId,
                Kind = "Hydrometer",
                CreatedAt = created,
                UpdatedAt = created,
                ConcurrencyVersion = 2L,
            },
            new MeasurementDeviceRow
            {
                Id = devArchivedEqId,
                UserId = ownerId,
                EquipmentId = archivedEqId,
                Kind = "Thermometer",
                CreatedAt = created,
                UpdatedAt = created,
                ConcurrencyVersion = 1L,
            },
        ]);

        var repo = CreateRepository(uow, updatedAt);

        Assert.Equal(
            new CommandError(CommandFailureKind.NotFound, "MeasurementDeviceId"),
            (await repo.UpdateDeviceAsync(ownerId, UpdateNotes("k1", Guid.NewGuid(), 1L))).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "MeasurementDeviceId"),
            (await repo.UpdateDeviceAsync(ownerId, UpdateNotes("k2", devArchivedEqId, 1L))).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion"),
            (await repo.UpdateDeviceAsync(ownerId, UpdateNotes("k3", deviceId, 1L))).Error
        );

        var update = UpdateNotes("k4", deviceId, 2L);
        var first = await repo.UpdateDeviceAsync(ownerId, update);
        Assert.True(first.IsSuccess, $"Unexpected error: {first.Error}");

        var opRow = Assert.Single(uow.AddedEntities.OfType<DomainOperationRow>());
        var auditRow = Assert.Single(uow.AddedEntities.OfType<DomainAuditRow>());
        using var auditDoc = JsonDocument.Parse(Assert.Single(uow.CapturedAuditJson));
        uow.RegisterTable([opRow]);
        uow.RegisterTable([CloneAuditWithDocument(auditRow, auditDoc)]);

        var commitsBeforeReplay = uow.CommitCallCount;
        var rollbacksCleanBeforeReplay = uow.RollbackCleanCallCount;
        var replay = await repo.UpdateDeviceAsync(ownerId, update);
        Assert.True(replay.IsSuccess);
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(commitsBeforeReplay, uow.CommitCallCount);
        Assert.Equal(rollbacksCleanBeforeReplay + 1, uow.RollbackCleanCallCount);
        Assert.Equal(first.Value!.Device, replay.Value.Device);

        using var corrupted = JsonDocument.Parse("""{"SchemaVersion":1}""");
        uow.RegisterTable([CloneAuditWithDocument(auditRow, corrupted)]);
        var corruptReplay = await repo.UpdateDeviceAsync(ownerId, update);
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"),
            corruptReplay.Error
        );
    }

    [Fact]
    public async Task CreateDeviceAsync_and_UpdateDeviceAsync_cover_user_status_mode_b_replay_and_pairing_edge_cases()
    {
        var now = new DateTimeOffset(2026, 12, 8, 13, 0, 0, TimeSpan.Zero);
        var uow = new AuditCapturingUnitOfWork();
        using var repoScope = CreateDisposableRepository(uow, now);
        var repo = repoScope.Repository;

        // 1. Missing user -> NotFound("UserId"), Archived user -> Conflict("UserId")
        Assert.Equal(
            new CommandError(CommandFailureKind.NotFound, "UserId"),
            (
                await repo.CreateDeviceAsync(ownerId, ModeB("k-nouser", equipmentId, "Hydrometer"))
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.NotFound, "UserId"),
            (await repo.UpdateDeviceAsync(ownerId, UpdateNotes("k-nouser-u", deviceId, 1L))).Error
        );

        var archivedUser = new AppUserRow
        {
            Id = ownerId,
            DisplayName = "Archived",
            CreatedAt = now.AddDays(-2),
            UpdatedAt = now.AddDays(-1),
            ConcurrencyVersion = 1L,
            ArchivedAt = now.AddDays(-1),
        };
        uow.RegisterTable([archivedUser]);
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "UserId"),
            (
                await repo.CreateDeviceAsync(
                    ownerId,
                    ModeB("k-archuser", equipmentId, "Hydrometer")
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "UserId"),
            (await repo.UpdateDeviceAsync(ownerId, UpdateNotes("k-archuser-u", deviceId, 1L))).Error
        );

        // 2. Active user, Mode B create + replay + wrong kind + corrupt audit
        uow.RegisterTable([ActiveUser(ownerId, now.AddDays(-2))]);
        uow.RegisterTable([
            Equipment(equipmentId, ownerId, "MeasuringDevice", "Host Hydrometer", null, now),
        ]);
        var attachReq = ModeB("k-mode-b-replay", equipmentId, "Hydrometer");
        var attached = await repo.CreateDeviceAsync(ownerId, attachReq);
        Assert.True(attached.IsSuccess);

        var createOp = uow
            .AddedEntities.OfType<DomainOperationRow>()
            .Single(o => o.Id == attached.Value!.OperationId);
        var createAudit = uow
            .AddedEntities.OfType<DomainAuditRow>()
            .Single(a => a.OperationId == attached.Value!.OperationId);
        using var createAuditDoc = JsonDocument.Parse(uow.CapturedAuditJson[^1]);
        uow.RegisterTable([createOp]);
        uow.RegisterTable([CloneAuditWithDocument(createAudit, createAuditDoc)]);

        var modeBReplay = await repo.CreateDeviceAsync(ownerId, attachReq);
        Assert.True(modeBReplay.IsSuccess);
        Assert.True(modeBReplay.Value!.WasReplayed);
        Assert.Equal(attached.Value!.Device, modeBReplay.Value.Device);

        // Wrong OperationKind on Update replay -> Conflict("IdempotencyKey")
        var wrongKind = await repo.UpdateDeviceAsync(
            ownerId,
            UpdateNotes("k-mode-b-replay", deviceId, 1L)
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "IdempotencyKey"),
            wrongKind.Error
        );

        // Corrupt Create audit -> InvalidData("IdempotencyKey")
        using var badCreateDoc = JsonDocument.Parse("""{"schemaVersion":99}""");
        uow.RegisterTable([CloneAuditWithDocument(createAudit, badCreateDoc)]);
        var badCreateReplay = await repo.CreateDeviceAsync(ownerId, attachReq);
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"),
            badCreateReplay.Error
        );

        // 3. Update negative paths: archived device itself, foreign owner, long.MaxValue, unreferenced Kind change allowed, pairing cases
        var archivedSelfId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc3");
        var foreignDevId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc4");
        var maxVersionDevId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc5");
        var pairedDevId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc6");
        var legacyUnpairedDevId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc7");
        var legacyWcfZeroDevId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc8");

        var eqOther = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb9");
        uow.RegisterTable([
            Equipment(equipmentId, ownerId, "MeasuringDevice", "Host Hydrometer", null, now),
            Equipment(eqOther, otherOwnerId, "MeasuringDevice", "Other Meter", null, now),
        ]);
        uow.RegisterTable([
            new MeasurementDeviceRow
            {
                Id = archivedSelfId,
                UserId = ownerId,
                EquipmentId = equipmentId,
                Kind = "Hydrometer",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
                ArchivedAt = now.AddMinutes(-5),
            },
            new MeasurementDeviceRow
            {
                Id = foreignDevId,
                UserId = otherOwnerId,
                EquipmentId = eqOther,
                Kind = "PhMeter",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new MeasurementDeviceRow
            {
                Id = maxVersionDevId,
                UserId = ownerId,
                EquipmentId = equipmentId,
                Kind = "Thermometer",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = long.MaxValue,
            },
            new MeasurementDeviceRow
            {
                Id = pairedDevId,
                UserId = ownerId,
                EquipmentId = equipmentId,
                Kind = "Hydrometer",
                RawOffset = -0.002m,
                OffsetUnit = "SG",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new MeasurementDeviceRow
            {
                Id = legacyUnpairedDevId,
                UserId = ownerId,
                EquipmentId = equipmentId,
                Kind = "PhMeter",
                RawOffset = 0m,
                OffsetUnit = null,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new MeasurementDeviceRow
            {
                Id = legacyWcfZeroDevId,
                UserId = ownerId,
                EquipmentId = equipmentId,
                Kind = "Refractometer",
                WortCorrectionFactor = 0m,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);

        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "MeasurementDeviceId"),
            (
                await repo.UpdateDeviceAsync(
                    ownerId,
                    UpdateNotes("u-arch-self", archivedSelfId, 1L)
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.NotFound, "MeasurementDeviceId"),
            (
                await repo.UpdateDeviceAsync(ownerId, UpdateNotes("u-foreign", foreignDevId, 1L))
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion"),
            (
                await repo.UpdateDeviceAsync(
                    ownerId,
                    UpdateNotes("u-max", maxVersionDevId, long.MaxValue)
                )
            ).Error
        );

        // Clearing OffsetUnit while RawOffset stays set -> InvalidRequest("OffsetUnit")
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "OffsetUnit"),
            (
                await repo.UpdateDeviceAsync(
                    ownerId,
                    new PreparedUpdateMeasurementDevice(
                        "u-clear-unit",
                        validRequestHash,
                        pairedDevId,
                        1L,
                        EquipmentFieldPatch<string>.Unchanged,
                        EquipmentFieldPatch<decimal?>.Unchanged,
                        EquipmentFieldPatch<string>.Clear,
                        EquipmentFieldPatch<decimal?>.Unchanged,
                        EquipmentFieldPatch<decimal?>.Unchanged,
                        EquipmentFieldPatch<string>.Unchanged
                    )
                )
            ).Error
        );

        // Setting OffsetUnit alone when RawOffset == null -> InvalidRequest("RawOffset")
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "RawOffset"),
            (
                await repo.UpdateDeviceAsync(
                    ownerId,
                    new PreparedUpdateMeasurementDevice(
                        "u-set-unit-only",
                        validRequestHash,
                        legacyWcfZeroDevId,
                        1L,
                        EquipmentFieldPatch<string>.Unchanged,
                        EquipmentFieldPatch<decimal?>.Unchanged,
                        EquipmentFieldPatch<string>.Set("Brix"),
                        EquipmentFieldPatch<decimal?>.Unchanged,
                        EquipmentFieldPatch<decimal?>.Unchanged,
                        EquipmentFieldPatch<string>.Unchanged
                    )
                )
            ).Error
        );

        // Updating RawOffset alone when OffsetUnit already set AND changing Kind when unreferenced succeeds
        var updateRawAndKind = await repo.UpdateDeviceAsync(
            ownerId,
            new PreparedUpdateMeasurementDevice(
                "u-raw-and-kind",
                validRequestHash,
                pairedDevId,
                1L,
                EquipmentFieldPatch<string>.Set("Refractometer"),
                EquipmentFieldPatch<decimal?>.Set(0.25m),
                EquipmentFieldPatch<string>.Unchanged,
                EquipmentFieldPatch<decimal?>.Unchanged,
                EquipmentFieldPatch<decimal?>.Unchanged,
                EquipmentFieldPatch<string>.Unchanged
            )
        );
        Assert.True(updateRawAndKind.IsSuccess, $"Unexpected error: {updateRawAndKind.Error}");
        Assert.Equal("Refractometer", updateRawAndKind.Value!.Device.Kind);
        Assert.Equal(0.25m, updateRawAndKind.Value.Device.RawOffset);
        Assert.Equal("SG", updateRawAndKind.Value.Device.OffsetUnit);

        // Updating Notes alone on pre-existing (0m, null) row succeeds
        var legacyNotesOk = await repo.UpdateDeviceAsync(
            ownerId,
            UpdateNotes("u-legacy-notes", legacyUnpairedDevId, 1L)
        );
        Assert.True(legacyNotesOk.IsSuccess);
        Assert.Equal(0m, legacyNotesOk.Value!.Device.RawOffset);
        Assert.Null(legacyNotesOk.Value.Device.OffsetUnit);

        // Replaying update on pre-existing WortCorrectionFactor == 0m succeeds cleanly
        var wcfZeroUpd = UpdateNotes("u-wcf-zero", legacyWcfZeroDevId, 1L);
        var wcfZeroFirst = await repo.UpdateDeviceAsync(ownerId, wcfZeroUpd);
        Assert.True(wcfZeroFirst.IsSuccess);
        var wcfZeroOp = uow
            .AddedEntities.OfType<DomainOperationRow>()
            .Single(o => o.Id == wcfZeroFirst.Value!.OperationId);
        var wcfZeroAudit = uow
            .AddedEntities.OfType<DomainAuditRow>()
            .Single(a => a.OperationId == wcfZeroFirst.Value!.OperationId);
        using var wcfZeroDoc = JsonDocument.Parse(uow.CapturedAuditJson[^1]);
        uow.RegisterTable([wcfZeroOp]);
        uow.RegisterTable([CloneAuditWithDocument(wcfZeroAudit, wcfZeroDoc)]);
        var wcfZeroReplay = await repo.UpdateDeviceAsync(ownerId, wcfZeroUpd);
        Assert.True(wcfZeroReplay.IsSuccess);
        Assert.True(wcfZeroReplay.Value!.WasReplayed);
        Assert.Equal(0m, wcfZeroReplay.Value.Device.WortCorrectionFactor);

        // Setting RawOffset alone when OffsetUnit == null -> InvalidRequest("OffsetUnit")
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "OffsetUnit"),
            (
                await repo.UpdateDeviceAsync(
                    ownerId,
                    new PreparedUpdateMeasurementDevice(
                        "u-set-raw-only",
                        validRequestHash,
                        legacyWcfZeroDevId,
                        2L,
                        EquipmentFieldPatch<string>.Unchanged,
                        EquipmentFieldPatch<decimal?>.Set(0.1m),
                        EquipmentFieldPatch<string>.Unchanged,
                        EquipmentFieldPatch<decimal?>.Unchanged,
                        EquipmentFieldPatch<decimal?>.Unchanged,
                        EquipmentFieldPatch<string>.Unchanged
                    )
                )
            ).Error
        );

        // End-to-end unique violation mapping in CommitWithDeviceConflictMappingAsync + unrelated constraint returns null
        var unrelated = new DbUpdateException(
            "other",
            new PostgresException(
                "other",
                "ERROR",
                "ERROR",
                PostgresErrorCodes.UniqueViolation,
                constraintName: "uq_other_constraint"
            )
        );
        Assert.Null(MeasurementDeviceWriteRepository.TryMapUniqueViolation(unrelated));

        var failingUow = new FailingSaveUnitOfWork(
            new DbUpdateException(
                "duplicate",
                new PostgresException(
                    "duplicate",
                    "ERROR",
                    "ERROR",
                    PostgresErrorCodes.UniqueViolation,
                    constraintName: "uq_measurement_device_equipment"
                )
            )
        );
        failingUow.RegisterTable([ActiveUser(ownerId, now.AddDays(-2))]);
        failingUow.RegisterTable([
            Equipment(equipmentId, ownerId, "MeasuringDevice", "Host Hydrometer", null, now),
        ]);
        using var failingRepoScope = CreateDisposableRepository(failingUow, now);
        var uniqueRace = await failingRepoScope.Repository.CreateDeviceAsync(
            ownerId,
            ModeB("k-race-uq", equipmentId, "Hydrometer")
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "EquipmentId"),
            uniqueRace.Error
        );
    }

    private static DomainAuditRow CloneAuditWithDocument(
        DomainAuditRow original,
        JsonDocument document
    ) =>
        new()
        {
            Id = original.Id,
            UserId = original.UserId,
            OperationId = original.OperationId,
            EntityKind = original.EntityKind,
            EntityId = original.EntityId,
            Action = original.Action,
            Details = document,
            CreatedAt = original.CreatedAt,
        };

    private static PreparedCreateMeasurementDevice ModeB(string key, Guid eqId, string kind) =>
        new(
            key,
            validRequestHash,
            kind,
            eqId,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null
        );

    private static PreparedUpdateMeasurementDevice UpdateNotes(
        string key,
        Guid id,
        long expectedVersion
    ) =>
        new(
            key,
            validRequestHash,
            id,
            expectedVersion,
            EquipmentFieldPatch<string>.Unchanged,
            EquipmentFieldPatch<decimal?>.Unchanged,
            EquipmentFieldPatch<string>.Unchanged,
            EquipmentFieldPatch<decimal?>.Unchanged,
            EquipmentFieldPatch<decimal?>.Unchanged,
            EquipmentFieldPatch<string>.Set("Updated notes")
        );

    private static MeasurementDeviceWriteRepository CreateRepository(
        IUnitOfWork unitOfWork,
        DateTimeOffset now
    ) => CreateDisposableRepository(unitOfWork, now).Repository;

    private static RepositoryScope CreateDisposableRepository(
        IUnitOfWork unitOfWork,
        DateTimeOffset now
    )
    {
        var timeProvider = new FixedTimeProvider(now);
        var dbOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(new SuppressLockCommandInterceptor())
            .Options;
        var dbContext = OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(dbOptions, timeProvider)
        );
        return new RepositoryScope(
            dbContext,
            new MeasurementDeviceWriteRepository(unitOfWork, dbContext, timeProvider)
        );
    }

    private sealed class RepositoryScope(
        BrewBotDbContext dbContext,
        MeasurementDeviceWriteRepository repository
    ) : IDisposable
    {
        public MeasurementDeviceWriteRepository Repository { get; } = repository;

        public void Dispose() => dbContext.Dispose();
    }

    private sealed class FailingSaveUnitOfWork(Exception exceptionToThrow) : IUnitOfWork
    {
        private readonly RepositoryTestUnitOfWork inner = new();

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

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            Task.FromException(exceptionToThrow);

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        ) => Task.FromResult<IUnitOfWorkTransaction>(new FailingTransaction(this));

        private sealed class FailingTransaction(FailingSaveUnitOfWork owner)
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

    private static AppUserRow ActiveUser(Guid id, DateTimeOffset now) =>
        new()
        {
            Id = id,
            DisplayName = "Brewer",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };

    private static EquipmentRow Equipment(
        Guid id,
        Guid userId,
        string kind,
        string name,
        DateTimeOffset? archivedAt,
        DateTimeOffset now
    ) =>
        new()
        {
            Id = id,
            UserId = userId,
            Kind = kind,
            Name = name,
            OperationalStatus = "Serviceable",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
            ArchivedAt = archivedAt,
        };

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class AuditCapturingUnitOfWork : IUnitOfWork
    {
        private readonly RepositoryTestUnitOfWork inner = new();
        private readonly List<string> capturedAuditJson = [];
        private readonly HashSet<Guid> capturedAuditIds = [];

        public IReadOnlyList<object> AddedEntities => this.inner.AddedEntities;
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

        public int CommitCallCount { get; private set; }
        public int RollbackCleanCallCount { get; private set; }

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        ) => Task.FromResult<IUnitOfWorkTransaction>(new CapturingTransaction(this));

        private sealed class CapturingTransaction(AuditCapturingUnitOfWork owner)
            : IUnitOfWorkTransaction
        {
            public Task CommitAsync(CancellationToken cancellationToken = default)
            {
                owner.CommitCallCount++;
                return owner.SaveChangesAsync(cancellationToken);
            }

            public Task RollbackAsync(CancellationToken cancellationToken = default) =>
                Task.CompletedTask;

            public Task RollbackCleanAsync(CancellationToken cancellationToken = default)
            {
                owner.RollbackCleanCallCount++;
                return Task.CompletedTask;
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => this.inner.ExecuteAsync(action, cancellationToken);

        public ValueTask DisposeAsync() => this.inner.DisposeAsync();
    }

    private sealed class TrackedDeviceUnitOfWork(
        BrewBotDbContext dbContext,
        IReadOnlyList<AppUserRow> users,
        IReadOnlyList<EquipmentRow> equipment,
        IReadOnlyList<MeasurementDeviceRow> devices,
        IReadOnlyList<UserSettingsRow> settings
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

            if (typeof(T) == typeof(EquipmentRow))
            {
                return equipment.Cast<T>().AsTestAsyncQueryable();
            }

            if (typeof(T) == typeof(MeasurementDeviceRow))
            {
                return devices.Cast<T>().AsTestAsyncQueryable();
            }

            if (typeof(T) == typeof(UserSettingsRow))
            {
                return settings.Cast<T>().AsTestAsyncQueryable();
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

        private sealed class DummyTransaction(TrackedDeviceUnitOfWork owner)
            : IUnitOfWorkTransaction
        {
            public Task CommitAsync(CancellationToken cancellationToken = default) =>
                owner.SaveChangesAsync(cancellationToken);

            public Task RollbackAsync(CancellationToken cancellationToken = default) =>
                Task.CompletedTask;

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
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

    private sealed class TrackedAuditInterceptor : SaveChangesInterceptor
    {
        public List<string> CapturedAuditJson { get; } = [];

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            foreach (var audit in eventData.Context!.ChangeTracker.Entries<DomainAuditRow>())
            {
                if (audit.Entity.Details is not null)
                {
                    this.CapturedAuditJson.Add(
                        JsonSerializer.Serialize(audit.Entity.Details.RootElement)
                    );
                }
            }

            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(1));
        }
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
}
