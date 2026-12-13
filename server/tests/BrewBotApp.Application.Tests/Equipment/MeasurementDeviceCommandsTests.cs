using System.Text;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Equipment.Commands;
using BrewBotApp.Application.Equipment.Models.Commands;
using BrewBotApp.Application.Equipment.Models.Results;

namespace BrewBotApp.Application.Tests.Equipment;

public sealed class MeasurementDeviceCommandsTests
{
    private static readonly Guid ownerA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid equipmentA = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");
    private static readonly Guid deviceA = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc1");

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var repo = new WriteRepositoryFake();
        var accessService = new CommandAccessService(new Actor(ownerA));

        Assert.Throws<ArgumentNullException>(() =>
            new MeasurementDeviceCommands(null!, accessService)
        );
        Assert.Throws<ArgumentNullException>(() => new MeasurementDeviceCommands(repo, null!));
    }

    [Fact]
    public async Task Cancellation_precedes_authentication_and_validation()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.CreateDeviceAsync(null!, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.UpdateDeviceAsync(null!, cts.Token)
        );
        Assert.Empty(repo.CreateCalls);
        Assert.Empty(repo.UpdateCalls);
    }

    [Fact]
    public async Task ReadOnly_viewer_returns_permission_denied_before_validation_and_repository()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA, canMutateDomain: false);

        Assert.Equal(
            new CommandError(CommandFailureKind.PermissionDenied),
            (await sut.CreateDeviceAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.PermissionDenied),
            (await sut.UpdateDeviceAsync(null!)).Error
        );
        Assert.Empty(repo.CreateCalls);
        Assert.Empty(repo.UpdateCalls);
    }

    [Fact]
    public async Task Unauthenticated_actor_precedes_validation_and_repository()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);

        Assert.Equal(
            new CommandError(CommandFailureKind.AuthenticationRequired),
            (await sut.CreateDeviceAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.AuthenticationRequired),
            (await sut.UpdateDeviceAsync(null!)).Error
        );
        Assert.Empty(repo.CreateCalls);
        Assert.Empty(repo.UpdateCalls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("bad\0key")]
    public async Task Null_and_invalid_idempotency_keys_are_rejected(string? key)
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "command"),
            (await sut.CreateDeviceAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "IdempotencyKey"),
            (
                await sut.CreateDeviceAsync(
                    new CreateMeasurementDeviceCommand(key!, "Hydrometer", Name: "Hydro 1")
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "IdempotencyKey"),
            (
                await sut.UpdateDeviceAsync(
                    new UpdateMeasurementDeviceCommand(
                        key!,
                        deviceA,
                        1L,
                        Notes: EquipmentFieldPatch<string>.Set("Updated")
                    )
                )
            ).Error
        );
        Assert.Empty(repo.CreateCalls);
        Assert.Empty(repo.UpdateCalls);
    }

    [Fact]
    public async Task Long_idempotency_key_over_256_utf8_bytes_is_rejected()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);
        var tooLong = new string('é', 129);
        Assert.True(Encoding.UTF8.GetByteCount(tooLong) > 256);

        var result = await sut.CreateDeviceAsync(
            new CreateMeasurementDeviceCommand(tooLong, "Hydrometer", Name: "Hydro")
        );

        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "IdempotencyKey"),
            result.Error
        );
        Assert.Empty(repo.CreateCalls);
    }

    [Fact]
    public async Task CreateDeviceAsync_mode_a_validates_fields_pairing_and_bounds()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "Kind"),
            (
                await sut.CreateDeviceAsync(
                    new CreateMeasurementDeviceCommand("k1", "Scale", Name: "Scale")
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "Name"),
            (
                await sut.CreateDeviceAsync(
                    new CreateMeasurementDeviceCommand("k1", "Hydrometer", Name: "   ")
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "OperationalStatus"),
            (
                await sut.CreateDeviceAsync(
                    new CreateMeasurementDeviceCommand(
                        "k1",
                        "Hydrometer",
                        Name: "H1",
                        OperationalStatus: "Broken"
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "OffsetUnit"),
            (
                await sut.CreateDeviceAsync(
                    new CreateMeasurementDeviceCommand(
                        "k1",
                        "Hydrometer",
                        Name: "H1",
                        RawOffset: -0.002m,
                        OffsetUnit: null
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "RawOffset"),
            (
                await sut.CreateDeviceAsync(
                    new CreateMeasurementDeviceCommand(
                        "k1",
                        "Hydrometer",
                        Name: "H1",
                        RawOffset: null,
                        OffsetUnit: "SG"
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "CalibrationTemperatureC"),
            (
                await sut.CreateDeviceAsync(
                    new CreateMeasurementDeviceCommand(
                        "k1",
                        "Thermometer",
                        Name: "T1",
                        CalibrationTemperatureC: -273.150001m
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "WortCorrectionFactor"),
            (
                await sut.CreateDeviceAsync(
                    new CreateMeasurementDeviceCommand(
                        "k1",
                        "Refractometer",
                        Name: "R1",
                        WortCorrectionFactor: 0m
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "WortCorrectionFactor"),
            (
                await sut.CreateDeviceAsync(
                    new CreateMeasurementDeviceCommand(
                        "k1",
                        "Refractometer",
                        Name: "R1",
                        WortCorrectionFactor: 0.0000001m
                    )
                )
            ).Error
        );
        Assert.Empty(repo.CreateCalls);
    }

    [Fact]
    public async Task CreateDeviceAsync_mode_b_rejects_empty_equipment_id_and_equipment_fields()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "EquipmentId"),
            (
                await sut.CreateDeviceAsync(
                    new CreateMeasurementDeviceCommand("k1", "Hydrometer", EquipmentId: Guid.Empty)
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "Name"),
            (
                await sut.CreateDeviceAsync(
                    new CreateMeasurementDeviceCommand(
                        "k1",
                        "Hydrometer",
                        EquipmentId: equipmentA,
                        Name: "H1"
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "OperationalStatus"),
            (
                await sut.CreateDeviceAsync(
                    new CreateMeasurementDeviceCommand(
                        "k1",
                        "Hydrometer",
                        EquipmentId: equipmentA,
                        OperationalStatus: "Serviceable"
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "StatusNote"),
            (
                await sut.CreateDeviceAsync(
                    new CreateMeasurementDeviceCommand(
                        "k1",
                        "Hydrometer",
                        EquipmentId: equipmentA,
                        StatusNote: "Note"
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "EquipmentNotes"),
            (
                await sut.CreateDeviceAsync(
                    new CreateMeasurementDeviceCommand(
                        "k1",
                        "Hydrometer",
                        EquipmentId: equipmentA,
                        EquipmentNotes: "Note"
                    )
                )
            ).Error
        );
        Assert.Empty(repo.CreateCalls);
    }

    [Fact]
    public async Task CreateDeviceAsync_canonicalizes_and_produces_deterministic_hashes()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        var r1 = await sut.CreateDeviceAsync(
            new CreateMeasurementDeviceCommand(
                "  k-mode-a  ",
                "refractometer",
                Name: "  Digital Brix  ",
                OperationalStatus: null,
                RawOffset: -0.1254321m,
                OffsetUnit: "  Brix ",
                CalibrationTemperatureC: 20.1234567m,
                WortCorrectionFactor: 1.04m,
                Notes: "  ATC calibrated "
            )
        );
        var r2 = await sut.CreateDeviceAsync(
            new CreateMeasurementDeviceCommand(
                "k-mode-a",
                "Refractometer",
                Name: "Digital Brix",
                OperationalStatus: "Unknown",
                RawOffset: -0.125432m,
                OffsetUnit: "Brix",
                CalibrationTemperatureC: 20.123457m,
                WortCorrectionFactor: 1.040000m,
                Notes: "ATC calibrated"
            )
        );
        var r3 = await sut.CreateDeviceAsync(
            new CreateMeasurementDeviceCommand(
                "k-mode-b",
                "phmeter",
                EquipmentId: equipmentA,
                RawOffset: 0.05m,
                OffsetUnit: "pH"
            )
        );

        Assert.True(r1.IsSuccess);
        Assert.True(r2.IsSuccess);
        Assert.True(r3.IsSuccess);
        Assert.Equal(3, repo.CreateCalls.Count);
        Assert.Equal(
            repo.CreateCalls[0].Prepared.RequestHash,
            repo.CreateCalls[1].Prepared.RequestHash
        );
        Assert.Equal(64, repo.CreateCalls[0].Prepared.RequestHash.Length);
        Assert.Equal("Unknown", repo.CreateCalls[0].Prepared.OperationalStatus);
        Assert.Equal(-0.125432m, repo.CreateCalls[0].Prepared.RawOffset);
        Assert.Equal(20.123457m, repo.CreateCalls[0].Prepared.CalibrationTemperatureC);
        Assert.Equal("PhMeter", repo.CreateCalls[2].Prepared.Kind);
        Assert.Equal(equipmentA, repo.CreateCalls[2].Prepared.EquipmentId);
        Assert.NotEqual(
            repo.CreateCalls[0].Prepared.RequestHash,
            repo.CreateCalls[2].Prepared.RequestHash
        );
    }

    [Fact]
    public async Task UpdateDeviceAsync_validates_target_version_empty_patch_and_fields()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "MeasurementDeviceId"),
            (
                await sut.UpdateDeviceAsync(
                    new UpdateMeasurementDeviceCommand(
                        "k1",
                        Guid.Empty,
                        1L,
                        Notes: EquipmentFieldPatch<string>.Set("n")
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "ExpectedConcurrencyVersion"),
            (
                await sut.UpdateDeviceAsync(
                    new UpdateMeasurementDeviceCommand(
                        "k1",
                        deviceA,
                        0L,
                        Notes: EquipmentFieldPatch<string>.Set("n")
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "command"),
            (
                await sut.UpdateDeviceAsync(new UpdateMeasurementDeviceCommand("k1", deviceA, 1L))
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "Kind"),
            (
                await sut.UpdateDeviceAsync(
                    new UpdateMeasurementDeviceCommand(
                        "k1",
                        deviceA,
                        1L,
                        Kind: EquipmentFieldPatch<string>.Clear
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "WortCorrectionFactor"),
            (
                await sut.UpdateDeviceAsync(
                    new UpdateMeasurementDeviceCommand(
                        "k1",
                        deviceA,
                        1L,
                        WortCorrectionFactor: EquipmentFieldPatch<decimal?>.Set(0m)
                    )
                )
            ).Error
        );
        Assert.Empty(repo.UpdateCalls);
    }

    [Fact]
    public async Task UpdateDeviceAsync_allows_half_specified_patch_for_repository_merged_pairing_and_hashes_cleanly()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        var r1 = await sut.UpdateDeviceAsync(
            new UpdateMeasurementDeviceCommand(
                "  k-upd ",
                deviceA,
                2L,
                Kind: EquipmentFieldPatch<string>.Set("hydrometer"),
                RawOffset: EquipmentFieldPatch<decimal?>.Set(-0.002m),
                Notes: EquipmentFieldPatch<string>.Clear
            )
        );
        var r2 = await sut.UpdateDeviceAsync(
            new UpdateMeasurementDeviceCommand(
                "k-upd",
                deviceA,
                2L,
                Kind: EquipmentFieldPatch<string>.Set("Hydrometer"),
                RawOffset: EquipmentFieldPatch<decimal?>.Set(-0.0020m),
                Notes: EquipmentFieldPatch<string>.Clear
            )
        );

        Assert.True(r1.IsSuccess);
        Assert.True(r2.IsSuccess);
        Assert.Equal(2, repo.UpdateCalls.Count);
        Assert.Equal(
            repo.UpdateCalls[0].Prepared.RequestHash,
            repo.UpdateCalls[1].Prepared.RequestHash
        );
        Assert.False(repo.UpdateCalls[0].Prepared.OffsetUnit.IsSpecified);
        Assert.True(repo.UpdateCalls[0].Prepared.Notes.IsSpecified);
        Assert.Null(repo.UpdateCalls[0].Prepared.Notes.Value);

        var r3 = await sut.UpdateDeviceAsync(
            new UpdateMeasurementDeviceCommand(
                "k-upd",
                deviceA,
                2L,
                Kind: EquipmentFieldPatch<string>.Set("Refractometer"),
                CalibrationTemperatureC: EquipmentFieldPatch<decimal?>.Set(-273.15m)
            )
        );
        Assert.True(r3.IsSuccess);
        Assert.NotEqual(
            repo.UpdateCalls[0].Prepared.RequestHash,
            repo.UpdateCalls[2].Prepared.RequestHash
        );
    }

    [Fact]
    public async Task CreateDeviceAsync_and_UpdateDeviceAsync_enforce_bounds_whitespace_and_fail_fast_pairing()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "command"),
            (await sut.UpdateDeviceAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "ExpectedConcurrencyVersion"),
            (
                await sut.UpdateDeviceAsync(
                    new UpdateMeasurementDeviceCommand(
                        "k",
                        deviceA,
                        -5L,
                        Notes: EquipmentFieldPatch<string>.Set("n")
                    )
                )
            ).Error
        );
        // Fail-fast offset pairing on Update when both patches are specified
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "OffsetUnit"),
            (
                await sut.UpdateDeviceAsync(
                    new UpdateMeasurementDeviceCommand(
                        "k",
                        deviceA,
                        1L,
                        RawOffset: EquipmentFieldPatch<decimal?>.Set(0.1m),
                        OffsetUnit: EquipmentFieldPatch<string>.Clear
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "RawOffset"),
            (
                await sut.UpdateDeviceAsync(
                    new UpdateMeasurementDeviceCommand(
                        "k",
                        deviceA,
                        1L,
                        RawOffset: EquipmentFieldPatch<decimal?>.Clear,
                        OffsetUnit: EquipmentFieldPatch<string>.Set("Brix")
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "OffsetUnit"),
            (
                await sut.UpdateDeviceAsync(
                    new UpdateMeasurementDeviceCommand(
                        "k",
                        deviceA,
                        1L,
                        OffsetUnit: EquipmentFieldPatch<string>.Set("   ")
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "Notes"),
            (
                await sut.UpdateDeviceAsync(
                    new UpdateMeasurementDeviceCommand(
                        "k",
                        deviceA,
                        1L,
                        Notes: EquipmentFieldPatch<string>.Set("   ")
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "RawOffset"),
            (
                await sut.CreateDeviceAsync(
                    new CreateMeasurementDeviceCommand(
                        "k",
                        "Hydrometer",
                        Name: "H1",
                        RawOffset: 1_000_000_000_000m,
                        OffsetUnit: "SG"
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "OffsetUnit"),
            (
                await sut.CreateDeviceAsync(
                    new CreateMeasurementDeviceCommand(
                        "k",
                        "Hydrometer",
                        Name: "H1",
                        RawOffset: 0m,
                        OffsetUnit: new string('u', 65)
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "OperationalStatus"),
            (
                await sut.CreateDeviceAsync(
                    new CreateMeasurementDeviceCommand(
                        "k",
                        "Hydrometer",
                        Name: "H1",
                        OperationalStatus: "\0"
                    )
                )
            ).Error
        );
        Assert.Empty(repo.CreateCalls);
        Assert.Empty(repo.UpdateCalls);

        // Inclusive lower/upper numeric bounds & consistent optional whitespace normalization
        var okBoundary = await sut.CreateDeviceAsync(
            new CreateMeasurementDeviceCommand(
                "k-boundary",
                "Thermometer",
                Name: "Cryo",
                OperationalStatus: "   ",
                StatusNote: "   ",
                EquipmentNotes: "   ",
                RawOffset: -999999999999.999999m,
                OffsetUnit: "C",
                CalibrationTemperatureC: -273.15m,
                WortCorrectionFactor: 999999999999.999999m,
                Notes: "   "
            )
        );
        Assert.True(okBoundary.IsSuccess);
        var prepared = Assert.Single(repo.CreateCalls).Prepared;
        Assert.Equal("Unknown", prepared.OperationalStatus);
        Assert.Null(prepared.StatusNote);
        Assert.Null(prepared.EquipmentNotes);
        Assert.Null(prepared.Notes);
        Assert.Equal(-273.15m, prepared.CalibrationTemperatureC);
    }

    private static MeasurementDeviceCommands CreateSut(
        WriteRepositoryFake repo,
        Guid actorId,
        bool canMutateDomain = true
    ) => new(repo, new CommandAccessService(new Actor(actorId, canMutateDomain)));

    private sealed class Actor(Guid userId, bool canMutateDomain = true) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain { get; } = canMutateDomain;
    }

    private sealed class WriteRepositoryFake : IMeasurementDeviceWriteRepository
    {
        public List<(Guid OwnerId, PreparedCreateMeasurementDevice Prepared)> CreateCalls { get; } =
        [];
        public List<(Guid OwnerId, PreparedUpdateMeasurementDevice Prepared)> UpdateCalls { get; } =
        [];

        public Task<CommandResult<CreateMeasurementDeviceResult>> CreateDeviceAsync(
            Guid ownerId,
            PreparedCreateMeasurementDevice create,
            CancellationToken cancellationToken = default
        )
        {
            this.CreateCalls.Add((ownerId, create));
            return Task.FromResult(
                CommandResult<CreateMeasurementDeviceResult>.Success(
                    new CreateMeasurementDeviceResult(
                        Guid.NewGuid(),
                        SampleDetails(ownerId),
                        DateTimeOffset.UtcNow,
                        false
                    )
                )
            );
        }

        public Task<CommandResult<UpdateMeasurementDeviceResult>> UpdateDeviceAsync(
            Guid ownerId,
            PreparedUpdateMeasurementDevice update,
            CancellationToken cancellationToken = default
        )
        {
            this.UpdateCalls.Add((ownerId, update));
            return Task.FromResult(
                CommandResult<UpdateMeasurementDeviceResult>.Success(
                    new UpdateMeasurementDeviceResult(
                        Guid.NewGuid(),
                        SampleDetails(ownerId),
                        DateTimeOffset.UtcNow,
                        false
                    )
                )
            );
        }

        private static MeasurementDeviceDetails SampleDetails(Guid id)
        {
            var now = new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);
            return new MeasurementDeviceDetails(
                deviceA,
                equipmentA,
                "Device",
                "MeasuringDevice",
                "Unknown",
                null,
                null,
                now,
                now,
                1L,
                null,
                "Hydrometer",
                null,
                null,
                null,
                null,
                null,
                now,
                now,
                1L,
                null
            );
        }
    }
}
