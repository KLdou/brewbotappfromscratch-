using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Equipment.Models.Commands;
using BrewBotApp.Application.Equipment.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class EquipmentWriteReplayTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid otherOwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    private static readonly Guid equipmentId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");
    private static readonly string validRequestHash = new('a', 64);

    [Fact]
    public async Task Boundary_guards_reject_cancelled_empty_owner_and_null_payload()
    {
        var uow = new AuditCapturingUnitOfWork();
        var repo = CreateRepository(uow, DateTimeOffset.UtcNow);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.CreateEquipmentAsync(
                ownerId,
                new PreparedCreateEquipment(
                    "k",
                    validRequestHash,
                    "Kettle",
                    "Kettle",
                    "Unknown",
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    []
                ),
                cts.Token
            )
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.ArchiveEquipmentAsync(
                Guid.Empty,
                new PreparedArchiveEquipment("k", validRequestHash, equipmentId, 1L, null)
            )
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.SetEquipmentPowersAsync(ownerId, null!)
        );
    }

    [Fact]
    public async Task Create_equipment_creates_powers_writes_audit_and_replays_immutably()
    {
        var now = new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
        var uow = new AuditCapturingUnitOfWork();
        uow.RegisterTable([
            new AppUserRow
            {
                Id = ownerId,
                DisplayName = "Brewer",
                CreatedAt = now.AddDays(-1),
                UpdatedAt = now.AddDays(-1),
                ConcurrencyVersion = 1L,
            },
        ]);
        var repo = CreateRepository(uow, now);

        var prepared = new PreparedCreateEquipment(
            "eq-create-1",
            validRequestHash,
            "Kettle",
            "Main Kettle",
            "Serviceable",
            null,
            40000m,
            10000m,
            25000m,
            35000m,
            null,
            2500m,
            "Electric AIO",
            [1000, 1800]
        );

        var created = await repo.CreateEquipmentAsync(ownerId, prepared);
        Assert.True(created.IsSuccess, $"Unexpected error: {created.Error}");
        Assert.False(created.Value!.WasReplayed);
        Assert.Equal("Main Kettle", created.Value.Equipment.Equipment.Name);
        Assert.Equal(1L, created.Value.Equipment.ConcurrencyVersion);
        Assert.Equal(
            new[] { 1000, 1800 },
            created.Value.Equipment.Powers.Select(p => p.Watts).ToArray()
        );

        var eqRow = Assert.Single(uow.AddedEntities.OfType<EquipmentRow>());
        Assert.Equal(ownerId, eqRow.UserId);
        Assert.Equal(2, uow.AddedEntities.OfType<EquipmentPowerRow>().Count());
        var opRow = Assert.Single(uow.AddedEntities.OfType<DomainOperationRow>());
        var auditRow = Assert.Single(uow.AddedEntities.OfType<DomainAuditRow>());
        Assert.Equal("CreateEquipment", opRow.Kind);
        Assert.Equal("EquipmentCreated", auditRow.Action);

        // Mutate live equipment and replay from audit snapshot
        eqRow.Name = "Mutated Live Name";
        using var auditDoc = JsonDocument.Parse(Assert.Single(uow.CapturedAuditJson));
        uow.RegisterTable([opRow]);
        uow.RegisterTable([CloneAuditWithDocument(auditRow, auditDoc)]);

        var commitsBeforeReplay = uow.CommitCallCount;
        var rollbacksCleanBeforeReplay = uow.RollbackCleanCallCount;
        var replay = await repo.CreateEquipmentAsync(ownerId, prepared);
        Assert.True(replay.IsSuccess);
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(commitsBeforeReplay, uow.CommitCallCount);
        Assert.Equal(rollbacksCleanBeforeReplay + 1, uow.RollbackCleanCallCount);
        Assert.Equal("Main Kettle", replay.Value.Equipment.Equipment.Name);
        Assert.Equal(
            created.Value.Equipment.Equipment.EquipmentId,
            replay.Value.Equipment.Equipment.EquipmentId
        );

        // Mismatched hash conflicts
        var mismatch = await repo.CreateEquipmentAsync(
            ownerId,
            prepared with
            {
                RequestHash = new string('b', 64),
            }
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "IdempotencyKey"),
            mismatch.Error
        );
    }

    [Fact]
    public async Task Update_equipment_merges_volume_bounds_rejects_foreign_or_archived_and_replays()
    {
        var now = new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);
        var uow = new AuditCapturingUnitOfWork();
        var eq = new EquipmentRow
        {
            Id = equipmentId,
            UserId = ownerId,
            Kind = "Kettle",
            Name = "Kettle A",
            OperationalStatus = "Unknown",
            CapacityMl = 40000m,
            WorkingMinMl = 10000m,
            WorkingMaxMl = 35000m,
            CreatedAt = now.AddDays(-1),
            UpdatedAt = now.AddDays(-1),
            ConcurrencyVersion = 1L,
        };
        var foreignEq = new EquipmentRow
        {
            Id = Guid.NewGuid(),
            UserId = otherOwnerId,
            Kind = "Kettle",
            Name = "Foreign Kettle",
            OperationalStatus = "Serviceable",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };
        var openUse = new BrewEquipmentUseRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            EquipmentId = equipmentId,
            BrewPlanId = Guid.NewGuid(),
            PlanRevisionId = Guid.NewGuid(),
            BrewSessionId = Guid.NewGuid(),
            Role = "Kettle",
            NameSnapshot = "Kettle A",
            StartedAt = now.AddHours(-2),
            EndedAt = null,
        };
        uow.RegisterTable([ActiveUser(now)]);
        uow.RegisterTable([eq, foreignEq]);
        uow.RegisterTable([openUse]);
        var repo = CreateRepository(uow, now);

        // Foreign equipment returns NotFound
        var foreignRes = await repo.UpdateEquipmentAsync(
            ownerId,
            new PreparedUpdateEquipment(
                "k-foreign",
                validRequestHash,
                foreignEq.Id,
                1L,
                EquipmentFieldPatch<string>.Set("X"),
                default,
                default,
                default,
                default,
                default,
                default,
                default,
                default,
                default
            )
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.NotFound, "EquipmentId"),
            foreignRes.Error
        );

        // Merged bounds violation: WorkingMinMl (10000 existing) > new WorkingMaxMl (8000)
        var invalidMerged = await repo.UpdateEquipmentAsync(
            ownerId,
            new PreparedUpdateEquipment(
                "k-bad-bounds",
                validRequestHash,
                equipmentId,
                1L,
                default,
                default,
                default,
                default,
                default,
                default,
                EquipmentFieldPatch<decimal?>.Set(8000m),
                default,
                default,
                default
            )
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "WorkingMinMl"),
            invalidMerged.Error
        );

        // Valid status + note update does not close open BrewEquipmentUseRow
        var updateRes = await repo.UpdateEquipmentAsync(
            ownerId,
            new PreparedUpdateEquipment(
                "k-upd-1",
                validRequestHash,
                equipmentId,
                1L,
                default,
                EquipmentFieldPatch<string>.Set("Faulty"),
                EquipmentFieldPatch<string>.Set("Element burned"),
                default,
                default,
                default,
                default,
                default,
                EquipmentFieldPatch<decimal?>.Set(0m),
                default
            )
        );
        Assert.True(updateRes.IsSuccess, $"Unexpected error: {updateRes.Error}");
        Assert.Equal(2L, updateRes.Value!.Equipment.ConcurrencyVersion);
        Assert.Equal("Faulty", updateRes.Value.Equipment.Equipment.OperationalStatus);
        Assert.Equal("Element burned", updateRes.Value.Equipment.Equipment.StatusNote);
        Assert.Equal(0m, updateRes.Value.Equipment.BoilOffMlPerHour);
        Assert.Null(openUse.EndedAt);

        // Replay returns original snapshot even after later change
        var opRow = Assert.Single(uow.AddedEntities.OfType<DomainOperationRow>());
        var auditRow = Assert.Single(uow.AddedEntities.OfType<DomainAuditRow>());
        eq.OperationalStatus = "Serviceable";
        using var auditDoc = JsonDocument.Parse(Assert.Single(uow.CapturedAuditJson));
        uow.RegisterTable([opRow]);
        uow.RegisterTable([CloneAuditWithDocument(auditRow, auditDoc)]);

        var commitsBeforeReplay = uow.CommitCallCount;
        var rollbacksCleanBeforeReplay = uow.RollbackCleanCallCount;
        var replay = await repo.UpdateEquipmentAsync(
            ownerId,
            new PreparedUpdateEquipment(
                "k-upd-1",
                validRequestHash,
                equipmentId,
                1L,
                default,
                EquipmentFieldPatch<string>.Set("Faulty"),
                EquipmentFieldPatch<string>.Set("Element burned"),
                default,
                default,
                default,
                default,
                default,
                EquipmentFieldPatch<decimal?>.Set(0m),
                default
            )
        );
        Assert.True(replay.IsSuccess);
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(commitsBeforeReplay, uow.CommitCallCount);
        Assert.Equal(rollbacksCleanBeforeReplay + 1, uow.RollbackCleanCallCount);
        Assert.Equal("Faulty", replay.Value.Equipment.Equipment.OperationalStatus);
    }

    [Fact]
    public async Task Set_powers_reactivates_archived_inserts_new_soft_archives_omitted_and_advances_parent()
    {
        var now = new DateTimeOffset(2026, 12, 8, 11, 0, 0, TimeSpan.Zero);
        var uow = new AuditCapturingUnitOfWork();
        var eq = new EquipmentRow
        {
            Id = equipmentId,
            UserId = ownerId,
            Kind = "Kettle",
            Name = "Kettle A",
            OperationalStatus = "Serviceable",
            CreatedAt = now.AddDays(-2),
            UpdatedAt = now.AddDays(-2),
            ConcurrencyVersion = 3L,
        };
        var p1000 = new EquipmentPowerRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            EquipmentId = equipmentId,
            Watts = 1000,
            CreatedAt = now.AddDays(-2),
            UpdatedAt = now.AddDays(-2),
            ConcurrencyVersion = 1L,
            ArchivedAt = null,
        };
        var p1800 = new EquipmentPowerRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            EquipmentId = equipmentId,
            Watts = 1800,
            CreatedAt = now.AddDays(-2),
            UpdatedAt = now.AddDays(-2),
            ConcurrencyVersion = 1L,
            ArchivedAt = null,
        };
        var p2500Archived = new EquipmentPowerRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            EquipmentId = equipmentId,
            Watts = 2500,
            CreatedAt = now.AddDays(-2),
            UpdatedAt = now.AddDays(-1),
            ConcurrencyVersion = 2L,
            ArchivedAt = now.AddDays(-1),
        };
        uow.RegisterTable([ActiveUser(now)]);
        uow.RegisterTable([eq]);
        uow.RegisterTable([p1000, p1800, p2500Archived]);
        var repo = CreateRepository(uow, now);

        var prepared = new PreparedSetEquipmentPowers(
            "pwr-sync-1",
            validRequestHash,
            equipmentId,
            3L,
            [1000, 2500, 3000]
        );
        var res = await repo.SetEquipmentPowersAsync(ownerId, prepared);

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.Equal(4L, res.Value!.EquipmentConcurrencyVersion);
        Assert.Equal(new[] { 1000, 2500, 3000 }, res.Value.Powers.Select(p => p.Watts).ToArray());

        // Existing active 1000 kept; archived 2500 reactivated; 1800 soft-archived (not deleted); 3000 added
        Assert.Null(p1000.ArchivedAt);
        Assert.Equal(1L, p1000.ConcurrencyVersion);
        Assert.Null(p2500Archived.ArchivedAt);
        Assert.Equal(3L, p2500Archived.ConcurrencyVersion);
        Assert.Equal(now, p1800.ArchivedAt);
        Assert.Equal(2L, p1800.ConcurrencyVersion);
        Assert.Empty(uow.RemovedEntities);
        var addedPower = Assert.Single(uow.AddedEntities.OfType<EquipmentPowerRow>());
        Assert.Equal(3000, addedPower.Watts);
    }

    [Fact]
    public async Task Archive_equipment_keeps_open_occupancy_returns_active_uses_and_replays()
    {
        var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        var uow = new AuditCapturingUnitOfWork();
        var eq = new EquipmentRow
        {
            Id = equipmentId,
            UserId = ownerId,
            Kind = "Fermenter",
            Name = "Unitank 30L",
            OperationalStatus = "Serviceable",
            CreatedAt = now.AddDays(-5),
            UpdatedAt = now.AddDays(-1),
            ConcurrencyVersion = 2L,
        };
        var sessionId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var useId = Guid.NewGuid();
        var session = new BrewSessionRow
        {
            Id = sessionId,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = Guid.NewGuid(),
            Name = "Winter Stout",
            Status = "Brewing",
            StartedAt = now.AddDays(-2),
            CreatedAt = now.AddDays(-2),
            UpdatedAt = now.AddDays(-2),
            ConcurrencyVersion = 1L,
        };
        var openUse = new BrewEquipmentUseRow
        {
            Id = useId,
            UserId = ownerId,
            EquipmentId = equipmentId,
            BrewSessionId = sessionId,
            BrewPlanId = planId,
            PlanRevisionId = session.PlanRevisionId,
            Role = "Fermenter",
            NameSnapshot = "Unitank 30L",
            StartedAt = now.AddDays(-2),
            EndedAt = null,
        };
        uow.RegisterTable([ActiveUser(now)]);
        uow.RegisterTable([eq]);
        uow.RegisterTable([session]);
        uow.RegisterTable([openUse]);
        var repo = CreateRepository(uow, now);

        var prepared = new PreparedArchiveEquipment(
            "arch-eq-1",
            validRequestHash,
            equipmentId,
            2L,
            "Retired after batch"
        );
        var res = await repo.ArchiveEquipmentAsync(ownerId, prepared);

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.Equal(now, res.Value!.ArchivedAt);
        Assert.Equal(3L, res.Value.ConcurrencyVersion);
        Assert.Null(openUse.EndedAt);
        var occ = Assert.Single(res.Value.ActiveOccupancies);
        Assert.Equal(useId, occ.EquipmentUseId);
        Assert.Equal("Winter Stout", occ.BrewSessionName);
        Assert.Equal("Brewing", occ.BrewSessionStatus);

        // Subsequent archive on already archived fails with Conflict
        var secondAttempt = await repo.ArchiveEquipmentAsync(
            ownerId,
            new PreparedArchiveEquipment("arch-eq-2", validRequestHash, equipmentId, 3L, null)
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "EquipmentId"),
            secondAttempt.Error
        );

        // Replay still succeeds and returns original active occupancy snapshot even if brew ends later
        var opRow = Assert.Single(uow.AddedEntities.OfType<DomainOperationRow>());
        var auditRow = Assert.Single(uow.AddedEntities.OfType<DomainAuditRow>());
        openUse.EndedAt = now.AddHours(1);
        using var auditDoc = JsonDocument.Parse(Assert.Single(uow.CapturedAuditJson));
        uow.RegisterTable([opRow]);
        uow.RegisterTable([CloneAuditWithDocument(auditRow, auditDoc)]);

        var commitsBeforeReplay = uow.CommitCallCount;
        var rollbacksCleanBeforeReplay = uow.RollbackCleanCallCount;
        var replay = await repo.ArchiveEquipmentAsync(ownerId, prepared);
        Assert.True(replay.IsSuccess);
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(commitsBeforeReplay, uow.CommitCallCount);
        Assert.Equal(rollbacksCleanBeforeReplay + 1, uow.RollbackCleanCallCount);
        Assert.Single(replay.Value.ActiveOccupancies);
    }

    [Fact]
    public async Task Create_rejects_missing_or_archived_user_and_guards_long_max_version_and_power_replay()
    {
        var now = new DateTimeOffset(2026, 12, 8, 12, 30, 0, TimeSpan.Zero);
        var uow = new AuditCapturingUnitOfWork();
        var archivedUser = new AppUserRow
        {
            Id = otherOwnerId,
            DisplayName = "Archived",
            ArchivedAt = now.AddDays(-1),
            CreatedAt = now.AddDays(-2),
            UpdatedAt = now.AddDays(-1),
            ConcurrencyVersion = 1L,
        };
        uow.RegisterTable([archivedUser]);
        var repo = CreateRepository(uow, now);

        var createMissing = await repo.CreateEquipmentAsync(
            ownerId,
            new PreparedCreateEquipment(
                "k-missing-user",
                validRequestHash,
                "Kettle",
                "Kettle",
                "Unknown",
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                []
            )
        );
        Assert.Equal(new CommandError(CommandFailureKind.NotFound, "UserId"), createMissing.Error);

        var createArchived = await repo.CreateEquipmentAsync(
            otherOwnerId,
            new PreparedCreateEquipment(
                "k-arch-user",
                validRequestHash,
                "Kettle",
                "Kettle",
                "Unknown",
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                []
            )
        );
        Assert.Equal(new CommandError(CommandFailureKind.Conflict, "UserId"), createArchived.Error);

        // Update, SetPowers, and Archive also reject missing or archived owner
        var existingEqForOwnerCheck = new EquipmentRow
        {
            Id = equipmentId,
            UserId = ownerId,
            Kind = "Kettle",
            Name = "Kettle Missing Owner",
            OperationalStatus = "Serviceable",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };
        var archivedUserEq = new EquipmentRow
        {
            Id = Guid.NewGuid(),
            UserId = otherOwnerId,
            Kind = "Kettle",
            Name = "Kettle Archived Owner",
            OperationalStatus = "Serviceable",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };
        uow.RegisterTable([existingEqForOwnerCheck, archivedUserEq]);

        var updateMissingOwner = await repo.UpdateEquipmentAsync(
            ownerId,
            new PreparedUpdateEquipment(
                "k-upd-missing-user",
                validRequestHash,
                existingEqForOwnerCheck.Id,
                1L,
                EquipmentFieldPatch<string>.Set("Renamed"),
                default,
                default,
                default,
                default,
                default,
                default,
                default,
                default,
                default
            )
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.NotFound, "UserId"),
            updateMissingOwner.Error
        );

        var updateArchivedOwner = await repo.UpdateEquipmentAsync(
            otherOwnerId,
            new PreparedUpdateEquipment(
                "k-upd-arch-user",
                validRequestHash,
                archivedUserEq.Id,
                1L,
                EquipmentFieldPatch<string>.Set("Renamed"),
                default,
                default,
                default,
                default,
                default,
                default,
                default,
                default,
                default
            )
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "UserId"),
            updateArchivedOwner.Error
        );

        var powersMissingOwner = await repo.SetEquipmentPowersAsync(
            ownerId,
            new PreparedSetEquipmentPowers(
                "k-pwr-missing-user",
                validRequestHash,
                existingEqForOwnerCheck.Id,
                1L,
                [1500]
            )
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.NotFound, "UserId"),
            powersMissingOwner.Error
        );

        var powersArchivedOwner = await repo.SetEquipmentPowersAsync(
            otherOwnerId,
            new PreparedSetEquipmentPowers(
                "k-pwr-arch-user",
                validRequestHash,
                archivedUserEq.Id,
                1L,
                [1500]
            )
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "UserId"),
            powersArchivedOwner.Error
        );

        var archiveMissingOwner = await repo.ArchiveEquipmentAsync(
            ownerId,
            new PreparedArchiveEquipment(
                "k-arch-missing-user",
                validRequestHash,
                existingEqForOwnerCheck.Id,
                1L,
                null
            )
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.NotFound, "UserId"),
            archiveMissingOwner.Error
        );

        var archiveArchivedOwner = await repo.ArchiveEquipmentAsync(
            otherOwnerId,
            new PreparedArchiveEquipment(
                "k-arch-arch-user",
                validRequestHash,
                archivedUserEq.Id,
                1L,
                null
            )
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "UserId"),
            archiveArchivedOwner.Error
        );

        // long.MaxValue version guard on parent and power row
        var eqMax = new EquipmentRow
        {
            Id = equipmentId,
            UserId = ownerId,
            Kind = "Kettle",
            Name = "MaxVer",
            OperationalStatus = "Serviceable",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = long.MaxValue,
        };
        var eqNormal = new EquipmentRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            Kind = "Kettle",
            Name = "Normal",
            OperationalStatus = "Serviceable",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 2L,
        };
        var powerMax = new EquipmentPowerRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            EquipmentId = eqNormal.Id,
            Watts = 1500,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = long.MaxValue,
        };
        uow.RegisterTable([archivedUser, ActiveUser(now)]);
        uow.RegisterTable([eqMax, eqNormal]);
        uow.RegisterTable([powerMax]);

        var parentMaxRes = await repo.UpdateEquipmentAsync(
            ownerId,
            new PreparedUpdateEquipment(
                "k-parent-max",
                validRequestHash,
                equipmentId,
                long.MaxValue,
                EquipmentFieldPatch<string>.Set("New"),
                default,
                default,
                default,
                default,
                default,
                default,
                default,
                default,
                default
            )
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion"),
            parentMaxRes.Error
        );

        var powerMaxRes = await repo.SetEquipmentPowersAsync(
            ownerId,
            new PreparedSetEquipmentPowers("k-pwr-max", validRequestHash, eqNormal.Id, 2L, [])
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion"),
            powerMaxRes.Error
        );

        // SetEquipmentPowers replay
        var normalPower = new EquipmentPowerRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            EquipmentId = eqNormal.Id,
            Watts = 2000,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };
        uow.RegisterTable([normalPower]);
        var setReq = new PreparedSetEquipmentPowers(
            "k-pwr-replay",
            validRequestHash,
            eqNormal.Id,
            2L,
            [2000, 3000]
        );
        var setOk = await repo.SetEquipmentPowersAsync(ownerId, setReq);
        Assert.True(setOk.IsSuccess, $"Unexpected error: {setOk.Error}");

        var opRow = Assert.Single(uow.AddedEntities.OfType<DomainOperationRow>());
        var auditRow = Assert.Single(uow.AddedEntities.OfType<DomainAuditRow>());
        using var auditDoc = JsonDocument.Parse(Assert.Single(uow.CapturedAuditJson));
        uow.RegisterTable([opRow]);
        uow.RegisterTable([CloneAuditWithDocument(auditRow, auditDoc)]);

        var commitsBeforeReplay = uow.CommitCallCount;
        var rollbacksCleanBeforeReplay = uow.RollbackCleanCallCount;
        var setReplay = await repo.SetEquipmentPowersAsync(ownerId, setReq);
        Assert.True(setReplay.IsSuccess);
        Assert.True(setReplay.Value!.WasReplayed);
        Assert.Equal(commitsBeforeReplay, uow.CommitCallCount);
        Assert.Equal(rollbacksCleanBeforeReplay + 1, uow.RollbackCleanCallCount);
        Assert.Equal(new[] { 2000, 3000 }, setReplay.Value.Powers.Select(p => p.Watts).ToArray());
    }

    [Fact]
    public async Task Tracked_dbcontext_advances_reactivated_power_version_in_result_and_audit_snapshot()
    {
        var now = new DateTimeOffset(2026, 12, 8, 13, 0, 0, TimeSpan.Zero);
        var eq = new EquipmentRow
        {
            Id = equipmentId,
            UserId = ownerId,
            Kind = "Kettle",
            Name = "Tracked Kettle",
            OperationalStatus = "Serviceable",
            CreatedAt = now.AddDays(-2),
            UpdatedAt = now.AddDays(-2),
            ConcurrencyVersion = 3L,
        };
        var p1800Archived = new EquipmentPowerRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            EquipmentId = equipmentId,
            Watts = 1800,
            CreatedAt = now.AddDays(-2),
            UpdatedAt = now.AddDays(-1),
            ConcurrencyVersion = 2L,
            ArchivedAt = now.AddDays(-1),
        };
        var interceptor = new TrackedAuditInterceptor();
        var dbOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(new SuppressLockCommandInterceptor(), interceptor)
            .Options;
        await using var dbContext = OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(dbOptions, new FixedTimeProvider(now))
        );
        dbContext.Attach(eq);
        dbContext.Attach(p1800Archived);

        var trackedUow = new TrackedEquipmentUnitOfWork(dbContext, [eq], [p1800Archived], [], []);
        var repo = new EquipmentWriteRepository(trackedUow, dbContext, new FixedTimeProvider(now));

        var res = await repo.SetEquipmentPowersAsync(
            ownerId,
            new PreparedSetEquipmentPowers(
                "k-tracked-pwr",
                validRequestHash,
                equipmentId,
                3L,
                [1800]
            )
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.Equal(4L, res.Value!.EquipmentConcurrencyVersion);
        var reactivated = Assert.Single(res.Value.Powers);
        Assert.Equal(3L, reactivated.ConcurrencyVersion);

        // Verify the serialized audit JSON also captured ConcurrencyVersion == 3L (not stale 2L)
        using var parsed = JsonDocument.Parse(Assert.Single(interceptor.CapturedAuditJson));
        Assert.True(EquipmentAuditSnapshots.TryParseSetPowersAudit(parsed, out var snapshot));
        Assert.Equal(4L, snapshot!.EquipmentConcurrencyVersion);
        Assert.Equal(3L, Assert.Single(snapshot.Powers).ConcurrencyVersion);
    }

    [Fact]
    public async Task Update_with_device_conflict_mapping_long_max_precheck_and_corrupt_audit_handling()
    {
        var now = new DateTimeOffset(2026, 12, 8, 13, 30, 0, TimeSpan.Zero);
        var uow = new AuditCapturingUnitOfWork();
        var eq = new EquipmentRow
        {
            Id = equipmentId,
            UserId = ownerId,
            Kind = "MeasuringDevice",
            Name = "Digital Refractometer",
            OperationalStatus = "Serviceable",
            CreatedAt = now.AddDays(-1),
            UpdatedAt = now.AddDays(-1),
            ConcurrencyVersion = 1L,
        };
        var dev = new MeasurementDeviceRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            EquipmentId = equipmentId,
            Kind = "Refractometer",
            RawOffset = -0.15m,
            OffsetUnit = "Brix",
            CalibrationTemperatureC = 20m,
            WortCorrectionFactor = 1.04m,
            CreatedAt = now.AddDays(-1),
            UpdatedAt = now.AddDays(-1),
            ConcurrencyVersion = 1L,
        };
        uow.RegisterTable([ActiveUser(now)]);
        uow.RegisterTable([eq]);
        uow.RegisterTable([dev]);
        var repo = CreateRepository(uow, now);

        var updReq = new PreparedUpdateEquipment(
            "k-dev-upd",
            validRequestHash,
            equipmentId,
            1L,
            EquipmentFieldPatch<string>.Set("Refractometer Pro"),
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default
        );
        var updRes = await repo.UpdateEquipmentAsync(ownerId, updReq);
        Assert.True(updRes.IsSuccess, $"Unexpected error: {updRes.Error}");
        Assert.NotNull(updRes.Value!.Equipment.MeasurementDevice);
        Assert.Equal(-0.15m, updRes.Value.Equipment.MeasurementDevice!.RawOffset);

        var opRow = Assert.Single(uow.AddedEntities.OfType<DomainOperationRow>());
        var auditRow = Assert.Single(uow.AddedEntities.OfType<DomainAuditRow>());
        using var auditDoc = JsonDocument.Parse(Assert.Single(uow.CapturedAuditJson));
        uow.RegisterTable([opRow]);
        uow.RegisterTable([CloneAuditWithDocument(auditRow, auditDoc)]);

        var updReplay = await repo.UpdateEquipmentAsync(ownerId, updReq);
        Assert.True(updReplay.IsSuccess);
        Assert.True(updReplay.Value!.WasReplayed);
        Assert.Equal(-0.15m, updReplay.Value.Equipment.MeasurementDevice!.RawOffset);

        // Operation-kind mismatch -> Conflict("IdempotencyKey")
        var kindMismatch = await repo.ArchiveEquipmentAsync(
            ownerId,
            new PreparedArchiveEquipment("k-dev-upd", validRequestHash, equipmentId, 1L, null)
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "IdempotencyKey"),
            kindMismatch.Error
        );

        // Missing/corrupt audit -> InvalidData("IdempotencyKey")
        uow.RegisterTable(Array.Empty<DomainAuditRow>());
        var missingAudit = await repo.UpdateEquipmentAsync(ownerId, updReq);
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"),
            missingAudit.Error
        );

        // long.MaxValue pre-check in SetEquipmentPowersAsync leaves earlier rows untouched
        var eqId2 = Guid.NewGuid();
        var eq2 = new EquipmentRow
        {
            Id = eqId2,
            UserId = ownerId,
            Kind = "Kettle",
            Name = "PreCheck Kettle",
            OperationalStatus = "Serviceable",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };
        var pReactivate = new EquipmentPowerRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            EquipmentId = eqId2,
            Watts = 1000,
            ArchivedAt = now.AddDays(-1),
            CreatedAt = now.AddDays(-2),
            UpdatedAt = now.AddDays(-1),
            ConcurrencyVersion = 1L,
        };
        var pMaxArchive = new EquipmentPowerRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            EquipmentId = eqId2,
            Watts = 2000,
            ArchivedAt = null,
            CreatedAt = now.AddDays(-2),
            UpdatedAt = now.AddDays(-1),
            ConcurrencyVersion = long.MaxValue,
        };
        uow.RegisterTable([eq2]);
        uow.RegisterTable([pReactivate, pMaxArchive]);

        var precheckFail = await repo.SetEquipmentPowersAsync(
            ownerId,
            new PreparedSetEquipmentPowers("k-precheck", validRequestHash, eqId2, 1L, [1000])
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion"),
            precheckFail.Error
        );
        Assert.NotNull(pReactivate.ArchivedAt); // untouched!

        // Unique constraint uq_equipment_power_watts -> Conflict("PowerWatts")
        var conflictUow = new FailingSaveUnitOfWork(
            new DbUpdateException(
                "duplicate",
                new InvalidOperationException(
                    "nested",
                    new Npgsql.PostgresException(
                        "dup",
                        "ERROR",
                        "ERROR",
                        "23505",
                        constraintName: "uq_equipment_power_watts"
                    )
                )
            )
        );
        conflictUow.RegisterTable([ActiveUser(now)]);
        conflictUow.RegisterTable([
            new EquipmentRow
            {
                Id = eqId2,
                UserId = ownerId,
                Kind = "Kettle",
                Name = "Conflict Kettle",
                OperationalStatus = "Serviceable",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);
        var conflictRepo = CreateRepository(conflictUow, now);
        var powerDupRes = await conflictRepo.SetEquipmentPowersAsync(
            ownerId,
            new PreparedSetEquipmentPowers("k-pg-dup", validRequestHash, eqId2, 1L, [1500])
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "PowerWatts"),
            powerDupRes.Error
        );
    }

    [Fact]
    public async Task Archive_equipment_acquires_owner_equipment_lock_matching_EquipmentWriteLocks_and_reports_active_use_from_fill()
    {
        var now = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
        var refInterceptor = new SuppressLockCommandInterceptor();
        var refOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(refInterceptor)
            .Options;
        await using var refDb = OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(refOptions, new FixedTimeProvider(now))
        );
        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            refDb,
            ownerId,
            "arch-lock-order-1",
            CancellationToken.None
        );
        await EquipmentWriteLocks.AcquireOwnerEquipmentLockAsync(
            refDb,
            ownerId,
            CancellationToken.None
        );
        Assert.Equal(2, refInterceptor.CapturedAdvisoryLockKeys.Count);
        var expectedIdemKey = refInterceptor.CapturedAdvisoryLockKeys[0];
        var expectedOwnerEquipmentKey = refInterceptor.CapturedAdvisoryLockKeys[1];

        var uow = new AuditCapturingUnitOfWork();
        var eq = new EquipmentRow
        {
            Id = equipmentId,
            UserId = ownerId,
            Kind = "Fermenter",
            Name = "Unitank 30L",
            OperationalStatus = "Serviceable",
            CreatedAt = now.AddDays(-5),
            UpdatedAt = now.AddDays(-1),
            ConcurrencyVersion = 1L,
        };
        var sessionId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var useId = Guid.NewGuid();
        var session = new BrewSessionRow
        {
            Id = sessionId,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = Guid.NewGuid(),
            Name = "Fill-First IPA",
            Status = "Fermenting",
            StartedAt = now.AddHours(-2),
            CreatedAt = now.AddHours(-2),
            UpdatedAt = now.AddHours(-1),
            ConcurrencyVersion = 2L,
        };
        var openUse = new BrewEquipmentUseRow
        {
            Id = useId,
            UserId = ownerId,
            EquipmentId = equipmentId,
            BrewSessionId = sessionId,
            BrewPlanId = planId,
            PlanRevisionId = session.PlanRevisionId,
            Role = "Primary",
            NameSnapshot = "Unitank 30L",
            StartedAt = now.AddMinutes(-5),
            EndedAt = null,
            CreatedAt = now.AddMinutes(-5),
            UpdatedAt = now.AddMinutes(-5),
            ConcurrencyVersion = 1L,
        };
        uow.RegisterTable([ActiveUser(now)]);
        uow.RegisterTable([eq]);
        uow.RegisterTable([session]);
        uow.RegisterTable([openUse]);

        var archiveInterceptor = new SuppressLockCommandInterceptor();
        var repo = CreateRepository(uow, now, archiveInterceptor);
        var prepared = new PreparedArchiveEquipment(
            "arch-lock-order-1",
            validRequestHash,
            equipmentId,
            1L,
            "Retiring while occupied"
        );

        var res = await repo.ArchiveEquipmentAsync(ownerId, prepared);
        Assert.True(res.IsSuccess, $"Unexpected archive error: {res.Error}");
        Assert.Equal(
            new[] { expectedIdemKey, expectedOwnerEquipmentKey },
            archiveInterceptor.CapturedAdvisoryLockKeys
        );
        var occupancy = Assert.Single(res.Value!.ActiveOccupancies);
        Assert.Equal(useId, occupancy.EquipmentUseId);
        Assert.Equal(sessionId, occupancy.BrewSessionId);
        Assert.Null(openUse.EndedAt);

        // Replay must acquire ONLY Idempotency lock (no OwnerEquipment lock)
        using var auditDoc = JsonDocument.Parse(Assert.Single(uow.CapturedAuditJson));
        var addedOp = Assert.Single(uow.AddedEntities.OfType<DomainOperationRow>());
        var addedAudit = Assert.Single(uow.AddedEntities.OfType<DomainAuditRow>());
        uow.RegisterTable([addedOp]);
        uow.RegisterTable([CloneAuditWithDocument(addedAudit, auditDoc)]);

        archiveInterceptor.CapturedAdvisoryLockKeys.Clear();
        var replay = await repo.ArchiveEquipmentAsync(ownerId, prepared);
        Assert.True(replay.IsSuccess, $"Unexpected replay error: {replay.Error}");
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(new[] { expectedIdemKey }, archiveInterceptor.CapturedAdvisoryLockKeys);
    }

    private static AppUserRow ActiveUser(DateTimeOffset now) =>
        new()
        {
            Id = ownerId,
            DisplayName = "Brewer",
            CreatedAt = now.AddDays(-5),
            UpdatedAt = now.AddDays(-5),
            ConcurrencyVersion = 1L,
        };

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

    private static EquipmentWriteRepository CreateRepository(
        IUnitOfWork unitOfWork,
        DateTimeOffset now,
        SuppressLockCommandInterceptor? lockInterceptor = null
    )
    {
        var dbOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(lockInterceptor ?? new SuppressLockCommandInterceptor())
            .Options;
        var dbContext = OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(dbOptions, new FixedTimeProvider(now))
        );
        return new EquipmentWriteRepository(unitOfWork, dbContext, new FixedTimeProvider(now));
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

    private sealed class AuditCapturingUnitOfWork : IUnitOfWork
    {
        private readonly RepositoryTestUnitOfWork inner = new();
        private readonly List<string> capturedAuditJson = [];
        private readonly HashSet<Guid> capturedAuditIds = [];

        public IReadOnlyList<object> AddedEntities => this.inner.AddedEntities;
        public IReadOnlyList<object> RemovedEntities => this.inner.RemovedEntities;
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

    private sealed class SuppressLockCommandInterceptor : DbCommandInterceptor
    {
        public List<long> CapturedAdvisoryLockKeys { get; } = [];

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (
                command.CommandText.Contains("pg_advisory_xact_lock", StringComparison.Ordinal)
                && command.Parameters.Count > 0
                && command.Parameters[0].Value is long lockKey
            )
            {
                this.CapturedAdvisoryLockKeys.Add(lockKey);
            }

            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));
        }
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

    private sealed class TrackedEquipmentUnitOfWork(
        BrewBotDbContext dbContext,
        IReadOnlyList<EquipmentRow> equipment,
        IReadOnlyList<EquipmentPowerRow> powers,
        IReadOnlyList<DomainOperationRow> operations,
        IReadOnlyList<DomainAuditRow> audits
    ) : IUnitOfWork
    {
        public IRepository<T> GetRepository<T>()
            where T : class => throw new NotSupportedException();

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (typeof(T) == typeof(AppUserRow))
            {
                return new[] { ActiveUser(DateTimeOffset.UtcNow) }.Cast<T>().AsTestAsyncQueryable();
            }

            if (typeof(T) == typeof(EquipmentRow))
            {
                return equipment.Cast<T>().AsTestAsyncQueryable();
            }

            if (typeof(T) == typeof(EquipmentPowerRow))
            {
                return powers.Cast<T>().AsTestAsyncQueryable();
            }

            if (typeof(T) == typeof(DomainOperationRow))
            {
                return operations.Cast<T>().AsTestAsyncQueryable();
            }

            if (typeof(T) == typeof(DomainAuditRow))
            {
                return audits.Cast<T>().AsTestAsyncQueryable();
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

        private sealed class DummyTransaction(TrackedEquipmentUnitOfWork owner)
            : IUnitOfWorkTransaction
        {
            public Task CommitAsync(CancellationToken cancellationToken = default) =>
                owner.SaveChangesAsync(cancellationToken);

            public Task RollbackAsync(CancellationToken cancellationToken = default) =>
                Task.CompletedTask;

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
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

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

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

        public ValueTask DisposeAsync() => this.inner.DisposeAsync();
    }
}
