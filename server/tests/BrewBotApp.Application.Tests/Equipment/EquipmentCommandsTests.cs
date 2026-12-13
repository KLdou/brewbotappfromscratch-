using System.Text;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Equipment.Commands;
using BrewBotApp.Application.Equipment.Models.Commands;
using BrewBotApp.Application.Equipment.Models.Results;

namespace BrewBotApp.Application.Tests.Equipment;

public sealed class EquipmentCommandsTests
{
    private static readonly Guid ownerA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid equipmentA = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var repo = new WriteRepositoryFake();
        var accessService = new CommandAccessService(new Actor(ownerA));

        Assert.Throws<ArgumentNullException>(() => new EquipmentCommands(null!, accessService));
        Assert.Throws<ArgumentNullException>(() => new EquipmentCommands(repo, null!));
    }

    [Fact]
    public async Task Cancellation_precedes_authentication_and_validation()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.CreateEquipmentAsync(null!, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.UpdateEquipmentAsync(null!, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.SetEquipmentPowersAsync(null!, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.ArchiveEquipmentAsync(null!, cts.Token)
        );
        Assert.Empty(repo.CreateCalls);
        Assert.Empty(repo.UpdateCalls);
        Assert.Empty(repo.SetPowersCalls);
        Assert.Empty(repo.ArchiveCalls);
    }

    [Fact]
    public async Task ReadOnly_viewer_returns_permission_denied_before_validation_and_repository()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA, canMutateDomain: false);

        Assert.Equal(
            new CommandError(CommandFailureKind.PermissionDenied),
            (await sut.CreateEquipmentAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.PermissionDenied),
            (await sut.UpdateEquipmentAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.PermissionDenied),
            (await sut.SetEquipmentPowersAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.PermissionDenied),
            (await sut.ArchiveEquipmentAsync(null!)).Error
        );
        Assert.Empty(repo.CreateCalls);
        Assert.Empty(repo.UpdateCalls);
        Assert.Empty(repo.SetPowersCalls);
        Assert.Empty(repo.ArchiveCalls);
    }

    [Fact]
    public async Task Unauthenticated_actor_precedes_validation_and_repository()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);

        Assert.Equal(
            new CommandError(CommandFailureKind.AuthenticationRequired),
            (await sut.CreateEquipmentAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.AuthenticationRequired),
            (await sut.UpdateEquipmentAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.AuthenticationRequired),
            (await sut.SetEquipmentPowersAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.AuthenticationRequired),
            (await sut.ArchiveEquipmentAsync(null!)).Error
        );
        Assert.Empty(repo.CreateCalls);
        Assert.Empty(repo.UpdateCalls);
        Assert.Empty(repo.SetPowersCalls);
        Assert.Empty(repo.ArchiveCalls);
    }

    [Theory]
    [InlineData("command-null", "command")]
    [InlineData("idempotency-empty", "IdempotencyKey")]
    [InlineData("idempotency-nul", "IdempotencyKey")]
    [InlineData("idempotency-too-long", "IdempotencyKey")]
    [InlineData("kind-invalid", "Kind")]
    [InlineData("kind-empty", "Kind")]
    [InlineData("name-empty", "Name")]
    [InlineData("name-nul", "Name")]
    [InlineData("name-too-long", "Name")]
    [InlineData("status-invalid", "OperationalStatus")]
    [InlineData("status-note-nul", "StatusNote")]
    [InlineData("status-note-too-long", "StatusNote")]
    [InlineData("capacity-negative", "CapacityMl")]
    [InlineData("capacity-overflow", "CapacityMl")]
    [InlineData("working-min-negative", "WorkingMinMl")]
    [InlineData("working-rec-negative", "WorkingRecommendedMl")]
    [InlineData("working-max-negative", "WorkingMaxMl")]
    [InlineData("fermentation-max-negative", "FermentationMaxMl")]
    [InlineData("boil-off-negative", "BoilOffMlPerHour")]
    [InlineData("min-gt-max", "WorkingMinMl")]
    [InlineData("min-gt-rec", "WorkingMinMl")]
    [InlineData("rec-gt-max", "WorkingRecommendedMl")]
    [InlineData("min-gt-capacity", "WorkingMinMl")]
    [InlineData("rec-gt-capacity", "WorkingRecommendedMl")]
    [InlineData("max-gt-capacity", "WorkingMaxMl")]
    [InlineData("ferm-gt-capacity", "FermentationMaxMl")]
    [InlineData("notes-nul", "Notes")]
    [InlineData("notes-too-long", "Notes")]
    [InlineData("power-zero", "PowerWatts")]
    [InlineData("power-negative", "PowerWatts")]
    [InlineData("power-duplicate", "PowerWatts")]
    [InlineData("power-too-many", "PowerWatts")]
    public async Task Create_equipment_validation_enforces_rules_and_precedence(
        string scenario,
        string expectedField
    )
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        var command = scenario switch
        {
            "command-null" => null!,
            "idempotency-empty" => ValidCreate() with { IdempotencyKey = "  " },
            "idempotency-nul" => ValidCreate() with { IdempotencyKey = "k\0" },
            "idempotency-too-long" => ValidCreate() with { IdempotencyKey = new string('я', 129) },
            "kind-invalid" => ValidCreate() with { Kind = "Boiler" },
            "kind-empty" => ValidCreate() with { Kind = "  " },
            "name-empty" => ValidCreate() with { Name = "  " },
            "name-nul" => ValidCreate() with { Name = "Kettle\0A" },
            "name-too-long" => ValidCreate() with { Name = new string('k', 201) },
            "status-invalid" => ValidCreate() with { OperationalStatus = "Broken" },
            "status-note-nul" => ValidCreate() with { StatusNote = "bad\0" },
            "status-note-too-long" => ValidCreate() with { StatusNote = new string('s', 1001) },
            "capacity-negative" => ValidCreate() with { CapacityMl = -0.1m },
            "capacity-overflow" => ValidCreate() with { CapacityMl = 1_000_000_000_000m },
            "working-min-negative" => ValidCreate() with { WorkingMinMl = -1m },
            "working-rec-negative" => ValidCreate() with { WorkingRecommendedMl = -1m },
            "working-max-negative" => ValidCreate() with { WorkingMaxMl = -1m },
            "fermentation-max-negative" => ValidCreate() with { FermentationMaxMl = -1m },
            "boil-off-negative" => ValidCreate() with { BoilOffMlPerHour = -0.01m },
            "min-gt-max" => ValidCreate() with { WorkingMinMl = 30000m, WorkingMaxMl = 25000m },
            "min-gt-rec" => ValidCreate() with
            {
                WorkingMinMl = 20000m,
                WorkingRecommendedMl = 15000m,
            },
            "rec-gt-max" => ValidCreate() with
            {
                WorkingRecommendedMl = 28000m,
                WorkingMaxMl = 25000m,
            },
            "min-gt-capacity" => ValidCreate() with { CapacityMl = 20000m, WorkingMinMl = 21000m },
            "rec-gt-capacity" => ValidCreate() with
            {
                CapacityMl = 20000m,
                WorkingRecommendedMl = 21000m,
            },
            "max-gt-capacity" => ValidCreate() with { CapacityMl = 20000m, WorkingMaxMl = 21000m },
            "ferm-gt-capacity" => ValidCreate() with
            {
                CapacityMl = 20000m,
                FermentationMaxMl = 21000m,
            },
            "notes-nul" => ValidCreate() with { Notes = "n\0" },
            "notes-too-long" => ValidCreate() with { Notes = new string('n', 4001) },
            "power-zero" => ValidCreate() with { PowerWatts = [0] },
            "power-negative" => ValidCreate() with { PowerWatts = [-500] },
            "power-duplicate" => ValidCreate() with { PowerWatts = [1800, 1800] },
            "power-too-many" => ValidCreate() with
            {
                PowerWatts = Enumerable.Range(1, 51).ToArray(),
            },
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var result = await sut.CreateEquipmentAsync(command);
        Assert.False(result.IsSuccess);
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, expectedField),
            result.Error
        );
        Assert.Empty(repo.CreateCalls);
    }

    [Fact]
    public async Task Create_equipment_normalizes_inputs_preserves_zero_and_hashes_deterministically()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        var cmd1 = new CreateEquipmentCommand(
            IdempotencyKey: "  eq-create-1  ",
            Kind: "  kettle ",
            Name: "  BrewZilla 35L  ",
            OperationalStatus: "  ",
            StatusNote: "   ",
            CapacityMl: 0m,
            WorkingMinMl: 0.0000004m,
            WorkingRecommendedMl: null,
            WorkingMaxMl: 0m,
            FermentationMaxMl: 0m,
            BoilOffMlPerHour: 0m,
            Notes: "  Dual element  ",
            PowerWatts: [2500, 1000, 1800]
        );
        var cmd2 = new CreateEquipmentCommand(
            IdempotencyKey: "eq-create-1",
            Kind: "Kettle",
            Name: "BrewZilla 35L",
            OperationalStatus: "unknown",
            StatusNote: null,
            CapacityMl: 0.00m,
            WorkingMinMl: 0.0m,
            WorkingRecommendedMl: null,
            WorkingMaxMl: 0.000m,
            FermentationMaxMl: 0.000m,
            BoilOffMlPerHour: 0.0m,
            Notes: "Dual element",
            PowerWatts: [1000, 1800, 2500]
        );

        var res1 = await sut.CreateEquipmentAsync(cmd1);
        var res2 = await sut.CreateEquipmentAsync(cmd2);
        Assert.True(res1.IsSuccess);
        Assert.True(res2.IsSuccess);

        var (owner, p1) = repo.CreateCalls[0];
        var (_, p2) = repo.CreateCalls[1];
        Assert.Equal(ownerA, owner);
        Assert.Equal("eq-create-1", p1.IdempotencyKey);
        Assert.Equal("Kettle", p1.Kind);
        Assert.Equal("BrewZilla 35L", p1.Name);
        Assert.Equal("Unknown", p1.OperationalStatus);
        Assert.Null(p1.StatusNote);
        Assert.Equal(0m, p1.CapacityMl);
        Assert.Equal(0m, p1.WorkingMinMl);
        Assert.Equal(0m, p1.BoilOffMlPerHour);
        Assert.Equal("Dual element", p1.Notes);
        Assert.Equal(new[] { 1000, 1800, 2500 }, p1.PowerWatts);
        Assert.Equal(p1.RequestHash, p2.RequestHash);
        Assert.Equal(64, p1.RequestHash.Length);
    }

    [Theory]
    [InlineData("command-null", "command")]
    [InlineData("idempotency-empty", "IdempotencyKey")]
    [InlineData("equipment-empty", "EquipmentId")]
    [InlineData("no-patch", "command")]
    [InlineData("name-clear", "Name")]
    [InlineData("name-whitespace", "Name")]
    [InlineData("status-clear", "OperationalStatus")]
    [InlineData("status-invalid", "OperationalStatus")]
    [InlineData("status-note-whitespace", "StatusNote")]
    [InlineData("notes-whitespace", "Notes")]
    [InlineData("capacity-negative", "CapacityMl")]
    [InlineData("min-gt-max", "WorkingMinMl")]
    [InlineData("version-zero", "ExpectedConcurrencyVersion")]
    public async Task Update_equipment_validation_enforces_rules_and_precedence(
        string scenario,
        string expectedField
    )
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        var command = scenario switch
        {
            "command-null" => null!,
            "idempotency-empty" => ValidUpdate() with { IdempotencyKey = "" },
            "equipment-empty" => ValidUpdate() with { EquipmentId = Guid.Empty },
            "no-patch" => new UpdateEquipmentCommand("k", equipmentA, 1L),
            "name-clear" => ValidUpdate() with { Name = EquipmentFieldPatch<string>.Clear },
            "name-whitespace" => ValidUpdate() with
            {
                Name = EquipmentFieldPatch<string>.Set("  "),
            },
            "status-clear" => ValidUpdate() with
            {
                OperationalStatus = EquipmentFieldPatch<string>.Clear,
            },
            "status-invalid" => ValidUpdate() with
            {
                OperationalStatus = EquipmentFieldPatch<string>.Set("Retired"),
            },
            "status-note-whitespace" => ValidUpdate() with
            {
                StatusNote = EquipmentFieldPatch<string>.Set("  "),
            },
            "notes-whitespace" => ValidUpdate() with
            {
                Notes = EquipmentFieldPatch<string>.Set("\t"),
            },
            "capacity-negative" => ValidUpdate() with
            {
                CapacityMl = EquipmentFieldPatch<decimal?>.Set(-5m),
            },
            "min-gt-max" => ValidUpdate() with
            {
                WorkingMinMl = EquipmentFieldPatch<decimal?>.Set(30000m),
                WorkingMaxMl = EquipmentFieldPatch<decimal?>.Set(20000m),
            },
            "version-zero" => ValidUpdate() with { ExpectedConcurrencyVersion = 0L },
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var result = await sut.UpdateEquipmentAsync(command);
        Assert.False(result.IsSuccess);
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, expectedField),
            result.Error
        );
        Assert.Empty(repo.UpdateCalls);
    }

    [Fact]
    public async Task Update_equipment_canonicalizes_status_and_produces_stable_hash_for_clear_and_zero()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        var res1 = await sut.UpdateEquipmentAsync(
            new UpdateEquipmentCommand(
                "  upd-1 ",
                equipmentA,
                2L,
                Name: EquipmentFieldPatch<string>.Set("  Updated Kettle "),
                OperationalStatus: EquipmentFieldPatch<string>.Set("  faulty "),
                StatusNote: EquipmentFieldPatch<string>.Set("  Heater tripped "),
                BoilOffMlPerHour: EquipmentFieldPatch<decimal?>.Set(0.00m),
                Notes: EquipmentFieldPatch<string>.Clear
            )
        );
        var res2 = await sut.UpdateEquipmentAsync(
            new UpdateEquipmentCommand(
                "upd-1",
                equipmentA,
                2L,
                Name: EquipmentFieldPatch<string>.Set("Updated Kettle"),
                OperationalStatus: EquipmentFieldPatch<string>.Set("Faulty"),
                StatusNote: EquipmentFieldPatch<string>.Set("Heater tripped"),
                BoilOffMlPerHour: EquipmentFieldPatch<decimal?>.Set(0m),
                Notes: EquipmentFieldPatch<string>.Clear
            )
        );

        Assert.True(res1.IsSuccess);
        Assert.True(res2.IsSuccess);
        var (_, p1) = repo.UpdateCalls[0];
        var (_, p2) = repo.UpdateCalls[1];
        Assert.Equal("Updated Kettle", p1.Name.Value);
        Assert.Equal("Faulty", p1.OperationalStatus.Value);
        Assert.Equal("Heater tripped", p1.StatusNote.Value);
        Assert.Equal(0m, p1.BoilOffMlPerHour.Value);
        Assert.True(p1.Notes.IsSpecified);
        Assert.Null(p1.Notes.Value);
        Assert.Equal(p1.RequestHash, p2.RequestHash);
    }

    [Fact]
    public async Task Update_equipment_produces_distinct_hashes_for_unchanged_clear_and_zero_decimal_patches()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        await sut.UpdateEquipmentAsync(
            new UpdateEquipmentCommand(
                "hash-1",
                equipmentA,
                1L,
                Name: EquipmentFieldPatch<string>.Set("Kettle"),
                BoilOffMlPerHour: EquipmentFieldPatch<decimal?>.Unchanged
            )
        );
        await sut.UpdateEquipmentAsync(
            new UpdateEquipmentCommand(
                "hash-2",
                equipmentA,
                1L,
                Name: EquipmentFieldPatch<string>.Set("Kettle"),
                BoilOffMlPerHour: EquipmentFieldPatch<decimal?>.Clear
            )
        );
        await sut.UpdateEquipmentAsync(
            new UpdateEquipmentCommand(
                "hash-3",
                equipmentA,
                1L,
                Name: EquipmentFieldPatch<string>.Set("Kettle"),
                BoilOffMlPerHour: EquipmentFieldPatch<decimal?>.Set(0m)
            )
        );

        var hUnchanged = repo.UpdateCalls[0].Command.RequestHash;
        var hClear = repo.UpdateCalls[1].Command.RequestHash;
        var hZero = repo.UpdateCalls[2].Command.RequestHash;
        Assert.NotEqual(hUnchanged, hClear);
        Assert.NotEqual(hUnchanged, hZero);
        Assert.NotEqual(hClear, hZero);
    }

    [Theory]
    [InlineData("command-null", "command")]
    [InlineData("idempotency-empty", "IdempotencyKey")]
    [InlineData("equipment-empty", "EquipmentId")]
    [InlineData("powers-null", "PowerWatts")]
    [InlineData("power-zero", "PowerWatts")]
    [InlineData("power-duplicate", "PowerWatts")]
    [InlineData("power-too-many", "PowerWatts")]
    [InlineData("version-zero", "ExpectedConcurrencyVersion")]
    public async Task Set_powers_validation_and_sorting(string scenario, string expectedField)
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        var command = scenario switch
        {
            "command-null" => null!,
            "idempotency-empty" => new SetEquipmentPowersCommand(" ", equipmentA, 1L, [1000]),
            "equipment-empty" => new SetEquipmentPowersCommand("k", Guid.Empty, 1L, [1000]),
            "powers-null" => new SetEquipmentPowersCommand("k", equipmentA, 1L, null!),
            "power-zero" => new SetEquipmentPowersCommand("k", equipmentA, 1L, [1000, 0]),
            "power-duplicate" => new SetEquipmentPowersCommand("k", equipmentA, 1L, [1500, 1500]),
            "power-too-many" => new SetEquipmentPowersCommand(
                "k",
                equipmentA,
                1L,
                Enumerable.Range(1, 51).ToArray()
            ),
            "version-zero" => new SetEquipmentPowersCommand("k", equipmentA, 0L, [1500]),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var res = await sut.SetEquipmentPowersAsync(command);
        Assert.False(res.IsSuccess);
        Assert.Equal(new CommandError(CommandFailureKind.InvalidRequest, expectedField), res.Error);
        Assert.Empty(repo.SetPowersCalls);
    }

    [Fact]
    public async Task Set_powers_allows_empty_list_and_sorts_deterministically_for_hash()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        var r1 = await sut.SetEquipmentPowersAsync(
            new SetEquipmentPowersCommand("pwr-1", equipmentA, 3L, [2500, 1000])
        );
        var r2 = await sut.SetEquipmentPowersAsync(
            new SetEquipmentPowersCommand("pwr-1", equipmentA, 3L, [1000, 2500])
        );
        var rEmpty = await sut.SetEquipmentPowersAsync(
            new SetEquipmentPowersCommand("pwr-2", equipmentA, 4L, [])
        );

        Assert.True(r1.IsSuccess);
        Assert.True(r2.IsSuccess);
        Assert.True(rEmpty.IsSuccess);
        Assert.Equal(new[] { 1000, 2500 }, repo.SetPowersCalls[0].Command.PowerWatts);
        Assert.Equal(
            repo.SetPowersCalls[0].Command.RequestHash,
            repo.SetPowersCalls[1].Command.RequestHash
        );
        Assert.Empty(repo.SetPowersCalls[2].Command.PowerWatts);
    }

    [Theory]
    [InlineData("command-null", "command")]
    [InlineData("idempotency-empty", "IdempotencyKey")]
    [InlineData("equipment-empty", "EquipmentId")]
    [InlineData("reason-nul", "Reason")]
    [InlineData("reason-too-long", "Reason")]
    [InlineData("version-zero", "ExpectedConcurrencyVersion")]
    public async Task Archive_equipment_validation_enforces_rules_and_precedence(
        string scenario,
        string expectedField
    )
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        var command = scenario switch
        {
            "command-null" => null!,
            "idempotency-empty" => new ArchiveEquipmentCommand("  ", equipmentA, 1L),
            "equipment-empty" => new ArchiveEquipmentCommand("k", Guid.Empty, 1L),
            "reason-nul" => new ArchiveEquipmentCommand("k", equipmentA, 1L, "bad\0"),
            "reason-too-long" => new ArchiveEquipmentCommand(
                "k",
                equipmentA,
                1L,
                new string('r', 501)
            ),
            "version-zero" => new ArchiveEquipmentCommand("k", equipmentA, 0L, "Retired"),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var res = await sut.ArchiveEquipmentAsync(command);
        Assert.False(res.IsSuccess);
        Assert.Equal(new CommandError(CommandFailureKind.InvalidRequest, expectedField), res.Error);
        Assert.Empty(repo.ArchiveCalls);
    }

    [Fact]
    public async Task Archive_equipment_normalizes_blank_reason_to_null_with_stable_hash()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        await sut.ArchiveEquipmentAsync(
            new ArchiveEquipmentCommand("  arch-1 ", equipmentA, 1L, "   ")
        );
        await sut.ArchiveEquipmentAsync(
            new ArchiveEquipmentCommand("arch-1", equipmentA, 1L, null)
        );

        Assert.Null(repo.ArchiveCalls[0].Command.Reason);
        Assert.Equal(
            repo.ArchiveCalls[0].Command.RequestHash,
            repo.ArchiveCalls[1].Command.RequestHash
        );
    }

    private static CreateEquipmentCommand ValidCreate() =>
        new("key-1", "Kettle", "Main Kettle", "Serviceable");

    private static UpdateEquipmentCommand ValidUpdate() =>
        new("key-1", equipmentA, 1L, Name: EquipmentFieldPatch<string>.Set("Kettle A"));

    private static EquipmentCommands CreateSut(
        WriteRepositoryFake repo,
        Guid userId,
        bool canMutateDomain = true
    ) => new(repo, new CommandAccessService(new Actor(userId, canMutateDomain)));

    private sealed class Actor(Guid userId, bool canMutateDomain = true) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain { get; } = canMutateDomain;
    }

    private sealed class WriteRepositoryFake : IEquipmentWriteRepository
    {
        public List<(Guid OwnerId, PreparedCreateEquipment Command)> CreateCalls { get; } = [];
        public List<(Guid OwnerId, PreparedUpdateEquipment Command)> UpdateCalls { get; } = [];
        public List<(Guid OwnerId, PreparedSetEquipmentPowers Command)> SetPowersCalls { get; } =
        [];
        public List<(Guid OwnerId, PreparedArchiveEquipment Command)> ArchiveCalls { get; } = [];

        public Task<CommandResult<CreateEquipmentResult>> CreateEquipmentAsync(
            Guid ownerId,
            PreparedCreateEquipment create,
            CancellationToken cancellationToken = default
        )
        {
            this.CreateCalls.Add((ownerId, create));
            var now = DateTimeOffset.UtcNow;
            return Task.FromResult(
                CommandResult<CreateEquipmentResult>.Success(
                    new CreateEquipmentResult(
                        Guid.NewGuid(),
                        new EquipmentDetails(
                            new EquipmentSummary(
                                Guid.NewGuid(),
                                create.Kind,
                                create.Name,
                                create.OperationalStatus,
                                create.StatusNote,
                                create.CapacityMl,
                                create.WorkingMinMl,
                                create.WorkingRecommendedMl,
                                create.WorkingMaxMl,
                                create.FermentationMaxMl,
                                now,
                                now,
                                null
                            ),
                            create.BoilOffMlPerHour,
                            create.Notes,
                            1L,
                            [],
                            null
                        ),
                        now,
                        false
                    )
                )
            );
        }

        public Task<CommandResult<UpdateEquipmentResult>> UpdateEquipmentAsync(
            Guid ownerId,
            PreparedUpdateEquipment update,
            CancellationToken cancellationToken = default
        )
        {
            this.UpdateCalls.Add((ownerId, update));
            var now = DateTimeOffset.UtcNow;
            return Task.FromResult(
                CommandResult<UpdateEquipmentResult>.Success(
                    new UpdateEquipmentResult(
                        Guid.NewGuid(),
                        new EquipmentDetails(
                            new EquipmentSummary(
                                update.EquipmentId,
                                "Kettle",
                                update.Name.Value ?? "Kettle",
                                update.OperationalStatus.Value ?? "Unknown",
                                update.StatusNote.Value,
                                null,
                                null,
                                null,
                                null,
                                null,
                                now,
                                now,
                                null
                            ),
                            update.BoilOffMlPerHour.Value,
                            update.Notes.Value,
                            update.ExpectedConcurrencyVersion + 1L,
                            [],
                            null
                        ),
                        now,
                        false
                    )
                )
            );
        }

        public Task<CommandResult<SetEquipmentPowersResult>> SetEquipmentPowersAsync(
            Guid ownerId,
            PreparedSetEquipmentPowers setPowers,
            CancellationToken cancellationToken = default
        )
        {
            this.SetPowersCalls.Add((ownerId, setPowers));
            var now = DateTimeOffset.UtcNow;
            return Task.FromResult(
                CommandResult<SetEquipmentPowersResult>.Success(
                    new SetEquipmentPowersResult(
                        Guid.NewGuid(),
                        setPowers.EquipmentId,
                        setPowers.ExpectedConcurrencyVersion + 1L,
                        now,
                        setPowers
                            .PowerWatts.Select(w => new EquipmentPower(
                                Guid.NewGuid(),
                                w,
                                now,
                                now,
                                1L,
                                null
                            ))
                            .ToList(),
                        now,
                        false
                    )
                )
            );
        }

        public Task<CommandResult<ArchiveEquipmentResult>> ArchiveEquipmentAsync(
            Guid ownerId,
            PreparedArchiveEquipment archive,
            CancellationToken cancellationToken = default
        )
        {
            this.ArchiveCalls.Add((ownerId, archive));
            var now = DateTimeOffset.UtcNow;
            return Task.FromResult(
                CommandResult<ArchiveEquipmentResult>.Success(
                    new ArchiveEquipmentResult(
                        Guid.NewGuid(),
                        archive.EquipmentId,
                        "Kettle",
                        "Kettle",
                        now,
                        archive.ExpectedConcurrencyVersion + 1L,
                        [],
                        now,
                        false
                    )
                )
            );
        }
    }
}
