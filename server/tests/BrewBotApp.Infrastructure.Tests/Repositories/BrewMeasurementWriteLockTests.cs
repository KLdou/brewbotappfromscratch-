using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewMeasurementWriteLockTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly Guid refDeviceId = Guid.Parse("66666666-6666-6666-6666-666666666602");
    private static readonly Guid refEquipId = Guid.Parse("66666666-6666-6666-6666-666666666612");
    private static readonly DateTimeOffset fixedNow = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly observedDate = new(2026, 12, 13);

    private static long ComputeRefLockKey(string scopeKey)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(scopeKey));
        return BinaryPrimitives.ReadInt64BigEndian(hash);
    }

    [Fact]
    public async Task RecordAsync_with_settings_and_default_device_acquires_idempotency_account_equipment_session_in_order()
    {
        var capturedLocks = new List<long>();
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        BrewMeasurementWriteRepositoryTests.SeedSession(uow, "Fermenting", version: 4);
        BrewMeasurementWriteRepositoryTests.SeedSettings(
            uow,
            "Europe/Minsk",
            "Brix",
            "Refractometer",
            refDeviceId
        );
        BrewMeasurementWriteRepositoryTests.SeedDevice(
            uow,
            refDeviceId,
            refEquipId,
            "Refractometer",
            "ATC Refractometer",
            wcf: 1.04m
        );

        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(fixedNow, capturedLocks);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            new UnavailableBrewMeasurementConfirmationContext(),
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new BrewMeasurementWriteRepositoryTests.FixedTimeProvider(fixedNow)
        );

        // Omitted timezone, unit, method, deviceId -> needs Account + Equipment + Session
        var prepared = BrewMeasurementWriteRepositoryTests.PrepareRecord(
            "lock-all",
            sessionId,
            4,
            new BrewObservationInput("Density", 7m, observedDate)
        );
        var res = await repo.RecordAsync(ownerId, prepared);

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.Equal(
            [
                InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "lock-all"),
                ComputeRefLockKey($"brewbot:account:v1:{ownerId:N}"),
                ComputeRefLockKey($"brewbot:equipment:v1:{ownerId:N}"),
                BrewSessionWriteLocks.ComputeOwnerSessionLockKey(ownerId),
            ],
            capturedLocks
        );

        // Replay acquires ONLY idempotency lock
        capturedLocks.Clear();
        var replay = await repo.RecordAsync(ownerId, prepared);
        Assert.True(replay.IsSuccess);
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(
            [InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "lock-all")],
            capturedLocks
        );
    }

    [Fact]
    public async Task RecordAsync_explicit_without_device_acquires_only_idempotency_and_session_while_explicit_device_acquires_equipment()
    {
        var capturedLocks = new List<long>();
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        BrewMeasurementWriteRepositoryTests.SeedSession(uow, "Fermenting", version: 4);
        BrewMeasurementWriteRepositoryTests.SeedDevice(
            uow,
            refDeviceId,
            refEquipId,
            "Refractometer",
            "ATC Refractometer",
            wcf: 1.04m
        );

        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(fixedNow, capturedLocks);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            new UnavailableBrewMeasurementConfirmationContext(),
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new BrewMeasurementWriteRepositoryTests.FixedTimeProvider(fixedNow)
        );

        // Explicit timezone, unit, method, no device -> Idempotency -> Session
        var res1 = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "lock-explicit-nodev",
                sessionId,
                4,
                new BrewObservationInput(
                    "Density",
                    1.020m,
                    observedDate,
                    "SG",
                    "Hydrometer",
                    ObservedTimeZone: "UTC"
                )
            )
        );
        Assert.True(res1.IsSuccess);
        Assert.Equal(
            [
                InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "lock-explicit-nodev"),
                BrewSessionWriteLocks.ComputeOwnerSessionLockKey(ownerId),
            ],
            capturedLocks
        );

        // Explicit timezone, unit, method, WITH device -> Idempotency -> Equipment -> Session
        capturedLocks.Clear();
        var res2 = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "lock-explicit-dev",
                sessionId,
                5,
                new BrewObservationInput(
                    "Density",
                    12m,
                    observedDate,
                    "Brix",
                    "Refractometer",
                    DeviceId: refDeviceId,
                    ObservedTimeZone: "UTC"
                )
            )
        );
        Assert.True(res2.IsSuccess);
        Assert.Equal(
            [
                InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "lock-explicit-dev"),
                ComputeRefLockKey($"brewbot:equipment:v1:{ownerId:N}"),
                BrewSessionWriteLocks.ComputeOwnerSessionLockKey(ownerId),
            ],
            capturedLocks
        );
    }

    [Fact]
    public async Task ReviseAsync_acquires_equipment_lock_when_device_specified_even_if_unchanged_without_re_reading_calibration_and_detects_new_device_change_after_preview()
    {
        var hydroDeviceId = Guid.Parse("66666666-6666-6666-6666-666666666601");
        var hydroEquipId = Guid.Parse("66666666-6666-6666-6666-666666666611");
        var capturedLocks = new List<long>();
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        BrewMeasurementWriteRepositoryTests.SeedSession(uow, "Fermenting", version: 4);
        BrewMeasurementWriteRepositoryTests.SeedDevice(
            uow,
            hydroDeviceId,
            hydroEquipId,
            "Hydrometer",
            "Glass Hydrometer",
            rawOffset: -0.002m,
            offsetUnit: "SG",
            calTempC: 20m
        );
        BrewMeasurementWriteRepositoryTests.SeedDevice(
            uow,
            refDeviceId,
            refEquipId,
            "Refractometer",
            "ATC Refractometer",
            wcf: 1.04m
        );

        var confirmationContext = new TestBrewMeasurementConfirmationContext();
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(fixedNow, capturedLocks);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            confirmationContext,
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new BrewMeasurementWriteRepositoryTests.FixedTimeProvider(fixedNow)
        );

        var rec = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "lock-rev-rec",
                sessionId,
                4,
                new BrewObservationInput(
                    "Density",
                    1.052m,
                    observedDate,
                    "SG",
                    "Hydrometer",
                    DeviceId: hydroDeviceId,
                    ObservedTimeZone: "UTC",
                    Stage: "PostBoil",
                    FermentationContext: "BeforeAlcohol"
                )
            )
        );
        Assert.True(rec.IsSuccess);
        var mId = rec.Value!.MeasurementId;
        var r1Id = rec.Value.RevisionId!.Value;

        // Change old hydrometer calibration after recording
        uow.Devices[0].RawOffset = 0.015m;
        uow.Equipment[0].Name = "Recalibrated Hydrometer";

        // Revise with SAME DeviceId -> still acquires Equipment before Session, no Account lock, keeps historical snapshot
        capturedLocks.Clear();
        var revSameDevCmd = BrewMeasurementWriteRepositoryTests.PrepareRevise(
            "lock-rev-same-dev",
            sessionId,
            5,
            mId,
            r1Id,
            new BrewObservationReplacement(
                "Density",
                1.051m,
                observedDate,
                "SG",
                "Hydrometer",
                hydroDeviceId,
                "UTC",
                null,
                "PostBoil",
                null,
                "BeforeAlcohol",
                null,
                null
            )
        );
        var revSameDev = await repo.ReviseAsync(ownerId, revSameDevCmd);
        Assert.True(revSameDev.IsSuccess, $"Unexpected error: {revSameDev.Error}");
        Assert.Equal("Glass Hydrometer", revSameDev.Value!.Observation.DeviceNameSnapshot);
        Assert.Equal(-0.002m, revSameDev.Value.Observation.InstrumentOffset);
        Assert.Equal(
            [
                InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "lock-rev-same-dev"),
                ComputeRefLockKey($"brewbot:equipment:v1:{ownerId:N}"),
                BrewSessionWriteLocks.ComputeOwnerSessionLockKey(ownerId),
            ],
            capturedLocks
        );

        // Replay of Revise acquires ONLY idempotency lock even after device settings changed
        capturedLocks.Clear();
        var revReplay = await repo.ReviseAsync(ownerId, revSameDevCmd);
        Assert.True(revReplay.IsSuccess);
        Assert.True(revReplay.Value!.WasReplayed);
        Assert.Equal(
            [InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "lock-rev-same-dev")],
            capturedLocks
        );

        // Select measurement as OG, preview switching to refDeviceId (WCF=1.04)
        uow.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "OG",
                MeasurementId = mId,
                OperationId = rec.Value.OperationId!.Value,
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 1L,
            }
        );

        var switchToRefObs = new BrewObservationReplacement(
            "Density",
            12.5m,
            observedDate,
            "Brix",
            "Refractometer",
            refDeviceId,
            "UTC",
            null,
            "PostBoil",
            null,
            "BeforeAlcohol",
            null,
            null
        );
        var preview1 = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "lock-rev-switch-og",
                sessionId,
                6,
                mId,
                revSameDev.Value.RevisionId!.Value,
                switchToRefObs
            )
        );
        Assert.True(preview1.IsSuccess);
        Assert.False(preview1.Value!.Committed);
        Assert.Equal(1.04m, preview1.Value.Observation.WortCorrectionFactor);
        var oldPreviewHash = preview1.Value.Preview!.PreviewHash;

        // Mutate target refractometer WCF from 1.04 to 1.06 AFTER preview!
        uow.Devices[1].WortCorrectionFactor = 1.06m;

        // Confirming with oldPreviewHash must fail with Conflict(ConfirmedPreviewHash), 0 writes, key unconsumed
        confirmationContext.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "lock-rev-switch-og",
            sessionId,
            mId,
            oldPreviewHash,
            preview1.Value.Preview.IssuedAtUtc,
            preview1.Value.Preview.ExpiresAtUtc,
            fixedNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x77, 32).ToArray()
        );
        var staleConfirm = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "lock-rev-switch-og",
                sessionId,
                6,
                mId,
                revSameDev.Value.RevisionId.Value,
                switchToRefObs,
                oldPreviewHash
            )
        );
        Assert.False(staleConfirm.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, staleConfirm.Error?.Kind);
        Assert.Equal("ConfirmedPreviewHash", staleConfirm.Error?.Field);
        Assert.Equal(2, uow.Revisions.Count);

        // Fresh preview reflects the new WCF = 1.06 and produces a new preview hash
        confirmationContext.Current = null;
        var preview2 = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "lock-rev-switch-og",
                sessionId,
                6,
                mId,
                revSameDev.Value.RevisionId.Value,
                switchToRefObs
            )
        );
        Assert.True(preview2.IsSuccess);
        Assert.Equal(1.06m, preview2.Value!.Observation.WortCorrectionFactor);
        Assert.NotEqual(oldPreviewHash, preview2.Value.Preview!.PreviewHash);
    }
}
