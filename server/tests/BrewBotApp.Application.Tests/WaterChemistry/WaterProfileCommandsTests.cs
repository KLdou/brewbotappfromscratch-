using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.WaterChemistry;
using BrewBotApp.Application.WaterChemistry.Commands;
using BrewBotApp.Application.WaterChemistry.Models.Commands;
using BrewBotApp.Application.WaterChemistry.Models.Results;
using BrewBotApp.BrewingCalculations.Water;

namespace BrewBotApp.Application.Tests.WaterChemistry;

public sealed class WaterProfileCommandsTests
{
    private static readonly Guid ownerA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid profileId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid docVersionId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var repo = new WriteRepositoryFake();
        var accessService = new CommandAccessService(new Actor(ownerA));

        Assert.Throws<ArgumentNullException>(() => new WaterProfileCommands(null!, accessService));
        Assert.Throws<ArgumentNullException>(() => new WaterProfileCommands(repo, null!));
    }

    [Fact]
    public async Task Cancellation_precedes_authentication_and_validation()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.CreateProfileAsync(null!, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.UpdateProfileAsync(null!, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.ArchiveProfileAsync(null!, cts.Token)
        );
        Assert.Empty(repo.CreateCalls);
        Assert.Empty(repo.UpdateCalls);
        Assert.Empty(repo.ArchiveCalls);
    }

    [Fact]
    public async Task Unauthenticated_actor_precedes_validation_and_repository()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);

        Assert.Equal(
            new CommandError(CommandFailureKind.AuthenticationRequired),
            (await sut.CreateProfileAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.AuthenticationRequired),
            (await sut.UpdateProfileAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.AuthenticationRequired),
            (await sut.ArchiveProfileAsync(null!)).Error
        );
        Assert.Empty(repo.CreateCalls);
        Assert.Empty(repo.UpdateCalls);
        Assert.Empty(repo.ArchiveCalls);
    }

    [Fact]
    public async Task ReadOnly_viewer_returns_permission_denied_before_validation_and_repository()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA, canMutateDomain: false);

        Assert.Equal(
            new CommandError(CommandFailureKind.PermissionDenied),
            (await sut.CreateProfileAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.PermissionDenied),
            (await sut.UpdateProfileAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.PermissionDenied),
            (await sut.ArchiveProfileAsync(null!)).Error
        );
        Assert.Empty(repo.CreateCalls);
        Assert.Empty(repo.UpdateCalls);
        Assert.Empty(repo.ArchiveCalls);
    }

    [Fact]
    public async Task CreateProfileAsync_validates_all_fields_and_bounds()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "command"),
            (await sut.CreateProfileAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "IdempotencyKey"),
            (await sut.CreateProfileAsync(new CreateWaterProfileCommand("k\0bad", "Tap"))).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "IdempotencyKey"),
            (await sut.CreateProfileAsync(new CreateWaterProfileCommand("   ", "Tap"))).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "IdempotencyKey"),
            (
                await sut.CreateProfileAsync(
                    new CreateWaterProfileCommand(new string('k', 257), "Tap")
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "Name"),
            (await sut.CreateProfileAsync(new CreateWaterProfileCommand("k1", "   "))).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "Name"),
            (
                await sut.CreateProfileAsync(
                    new CreateWaterProfileCommand("k1", new string('n', 201))
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "Name"),
            (await sut.CreateProfileAsync(new CreateWaterProfileCommand("k1", "Tap\0Water"))).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "CaPpm"),
            (
                await sut.CreateProfileAsync(
                    new CreateWaterProfileCommand("k1", "Tap", CaPpm: -0.01m)
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "So4Ppm"),
            (
                await sut.CreateProfileAsync(
                    new CreateWaterProfileCommand("k1", "Tap", So4Ppm: 50000.01m)
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "Hco3Ppm"),
            (
                await sut.CreateProfileAsync(
                    new CreateWaterProfileCommand("k1", "Tap", Hco3Ppm: 50000.0000009m)
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "Ph"),
            (
                await sut.CreateProfileAsync(new CreateWaterProfileCommand("k1", "Tap", Ph: -0.1m))
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "Ph"),
            (
                await sut.CreateProfileAsync(new CreateWaterProfileCommand("k1", "Tap", Ph: 14.01m))
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "SourceDocumentVersionId"),
            (
                await sut.CreateProfileAsync(
                    new CreateWaterProfileCommand("k1", "Tap", SourceDocumentVersionId: Guid.Empty)
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "Notes"),
            (
                await sut.CreateProfileAsync(
                    new CreateWaterProfileCommand("k1", "Tap", Notes: "bad\0note")
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "Notes"),
            (
                await sut.CreateProfileAsync(
                    new CreateWaterProfileCommand("k1", "Tap", Notes: new string('a', 4001))
                )
            ).Error
        );
        Assert.Empty(repo.CreateCalls);
    }

    [Fact]
    public async Task CreateProfileAsync_normalizes_rounds_to_6dp_and_allows_unknown_or_ro_chemistry()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        var unknown = await sut.CreateProfileAsync(
            new CreateWaterProfileCommand(
                "  key-unknown  ",
                "  My Tap Water  ",
                Ph: 7.4123456m,
                Notes: "   "
            )
        );
        Assert.True(unknown.IsSuccess);

        var ro = await sut.CreateProfileAsync(
            new CreateWaterProfileCommand(
                "key-ro",
                "RO",
                CaPpm: 0m,
                MgPpm: 0m,
                NaPpm: 0m,
                ClPpm: 0m,
                So4Ppm: 0m,
                Hco3Ppm: 0m,
                Ph: 6.5m,
                SourceDocumentVersionId: docVersionId,
                Notes: "  Reverse osmosis  "
            )
        );
        Assert.True(ro.IsSuccess);

        var equivalentRounding = await sut.CreateProfileAsync(
            new CreateWaterProfileCommand("  key-unknown  ", "My Tap Water", Ph: 7.412346m)
        );
        Assert.True(equivalentRounding.IsSuccess);

        Assert.Equal(3, repo.CreateCalls.Count);
        var first = repo.CreateCalls[0].Prepared;
        Assert.Equal("key-unknown", first.IdempotencyKey);
        Assert.Equal("My Tap Water", first.Name);
        Assert.Null(first.CaPpm);
        Assert.Equal(7.412346m, first.Ph);
        Assert.Null(first.Notes);

        var second = repo.CreateCalls[1].Prepared;
        Assert.Equal(0m, second.CaPpm);
        Assert.Equal(docVersionId, second.SourceDocumentVersionId);
        Assert.Equal("Reverse osmosis", second.Notes);

        Assert.Equal(first.RequestHash, repo.CreateCalls[2].Prepared.RequestHash);
        Assert.NotEqual(first.RequestHash, second.RequestHash);
    }

    [Fact]
    public async Task UpdateProfileAsync_validates_patches_and_rejects_empty_update_or_blank_notes_set()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "command"),
            (await sut.UpdateProfileAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "WaterProfileId"),
            (
                await sut.UpdateProfileAsync(
                    new UpdateWaterProfileCommand(
                        "k1",
                        Guid.Empty,
                        1L,
                        Name: WaterProfileFieldPatch<string>.Set("X")
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "ExpectedConcurrencyVersion"),
            (
                await sut.UpdateProfileAsync(
                    new UpdateWaterProfileCommand(
                        "k1",
                        profileId,
                        0L,
                        Name: WaterProfileFieldPatch<string>.Set("X")
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "command"),
            (await sut.UpdateProfileAsync(new UpdateWaterProfileCommand("k1", profileId, 1L))).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "Name"),
            (
                await sut.UpdateProfileAsync(
                    new UpdateWaterProfileCommand(
                        "k1",
                        profileId,
                        1L,
                        Name: WaterProfileFieldPatch<string>.Clear
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "Notes"),
            (
                await sut.UpdateProfileAsync(
                    new UpdateWaterProfileCommand(
                        "k1",
                        profileId,
                        1L,
                        Notes: WaterProfileFieldPatch<string>.Set("   ")
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "ClPpm"),
            (
                await sut.UpdateProfileAsync(
                    new UpdateWaterProfileCommand(
                        "k1",
                        profileId,
                        1L,
                        ClPpm: WaterProfileFieldPatch<decimal?>.Set(-1m)
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "Ph"),
            (
                await sut.UpdateProfileAsync(
                    new UpdateWaterProfileCommand(
                        "k1",
                        profileId,
                        1L,
                        Ph: WaterProfileFieldPatch<decimal?>.Set(14.5m)
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "SourceDocumentVersionId"),
            (
                await sut.UpdateProfileAsync(
                    new UpdateWaterProfileCommand(
                        "k1",
                        profileId,
                        1L,
                        SourceDocumentVersionId: WaterProfileFieldPatch<Guid?>.Set(Guid.Empty)
                    )
                )
            ).Error
        );
        Assert.Empty(repo.UpdateCalls);

        var clearNotes = await sut.UpdateProfileAsync(
            new UpdateWaterProfileCommand(
                "k-update",
                profileId,
                2L,
                CaPpm: WaterProfileFieldPatch<decimal?>.Set(55.1234567m),
                MgPpm: WaterProfileFieldPatch<decimal?>.Clear,
                SourceDocumentVersionId: WaterProfileFieldPatch<Guid?>.Clear,
                Notes: WaterProfileFieldPatch<string>.Clear
            )
        );
        Assert.True(clearNotes.IsSuccess);
        var equivalentUpdate = await sut.UpdateProfileAsync(
            new UpdateWaterProfileCommand(
                "k-update",
                profileId,
                2L,
                CaPpm: WaterProfileFieldPatch<decimal?>.Set(55.123457m),
                MgPpm: WaterProfileFieldPatch<decimal?>.Clear,
                SourceDocumentVersionId: WaterProfileFieldPatch<Guid?>.Clear,
                Notes: WaterProfileFieldPatch<string>.Clear
            )
        );
        Assert.True(equivalentUpdate.IsSuccess);
        var differentUpdate = await sut.UpdateProfileAsync(
            new UpdateWaterProfileCommand(
                "k-update",
                profileId,
                2L,
                CaPpm: WaterProfileFieldPatch<decimal?>.Set(56m)
            )
        );
        Assert.True(differentUpdate.IsSuccess);
        Assert.Equal(3, repo.UpdateCalls.Count);
        var call = repo.UpdateCalls[0];
        Assert.Equal(ownerA, call.OwnerId);
        Assert.Equal(55.123457m, call.Prepared.CaPpm.Value);
        Assert.True(call.Prepared.MgPpm.IsSpecified);
        Assert.Null(call.Prepared.MgPpm.Value);
        Assert.True(call.Prepared.SourceDocumentVersionId.IsSpecified);
        Assert.Null(call.Prepared.SourceDocumentVersionId.Value);
        Assert.True(call.Prepared.Notes.IsSpecified);
        Assert.Null(call.Prepared.Notes.Value);
        Assert.Equal(call.Prepared.RequestHash, repo.UpdateCalls[1].Prepared.RequestHash);
        Assert.NotEqual(call.Prepared.RequestHash, repo.UpdateCalls[2].Prepared.RequestHash);
    }

    [Fact]
    public async Task ArchiveProfileAsync_validates_inputs_and_normalizes_reason()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "command"),
            (await sut.ArchiveProfileAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "WaterProfileId"),
            (
                await sut.ArchiveProfileAsync(new ArchiveWaterProfileCommand("k1", Guid.Empty, 1L))
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "ExpectedConcurrencyVersion"),
            (
                await sut.ArchiveProfileAsync(new ArchiveWaterProfileCommand("k1", profileId, 0L))
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, "Reason"),
            (
                await sut.ArchiveProfileAsync(
                    new ArchiveWaterProfileCommand("k1", profileId, 1L, new string('r', 501))
                )
            ).Error
        );
        Assert.Empty(repo.ArchiveCalls);

        var ok = await sut.ArchiveProfileAsync(
            new ArchiveWaterProfileCommand("  k-arch  ", profileId, 3L, "  Moved house  ")
        );
        Assert.True(ok.IsSuccess);
        var call = Assert.Single(repo.ArchiveCalls);
        Assert.Equal("k-arch", call.Prepared.IdempotencyKey);
        Assert.Equal("Moved house", call.Prepared.Reason);
    }

    private static WaterProfileCommands CreateSut(
        WriteRepositoryFake repo,
        Guid userId,
        bool canMutateDomain = true
    ) => new(repo, new CommandAccessService(new Actor(userId, canMutateDomain)));

    private sealed class Actor(Guid userId, bool canMutateDomain = true) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain { get; } = canMutateDomain;
    }

    private sealed class WriteRepositoryFake : IWaterProfileWriteRepository
    {
        public List<(Guid OwnerId, PreparedCreateWaterProfile Prepared)> CreateCalls { get; } = [];
        public List<(Guid OwnerId, PreparedUpdateWaterProfile Prepared)> UpdateCalls { get; } = [];
        public List<(Guid OwnerId, PreparedArchiveWaterProfile Prepared)> ArchiveCalls { get; } =
        [];

        public Task<CommandResult<CreateWaterProfileResult>> CreateProfileAsync(
            Guid ownerId,
            PreparedCreateWaterProfile create,
            CancellationToken cancellationToken = default
        )
        {
            this.CreateCalls.Add((ownerId, create));
            var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
            var eval = WaterProfileChemistryEvaluator.Evaluate(
                create.CaPpm,
                create.MgPpm,
                create.NaPpm,
                create.ClPpm,
                create.So4Ppm,
                create.Hco3Ppm,
                create.Ph
            );
            var details = new WaterProfileDetails(
                profileId,
                create.Name,
                create.CaPpm,
                create.MgPpm,
                create.NaPpm,
                create.ClPpm,
                create.So4Ppm,
                create.Hco3Ppm,
                create.Ph,
                eval.ChemistryStatus,
                eval.KnownIons,
                eval.UnknownIons,
                eval.IsPhKnown,
                create.SourceDocumentVersionId,
                create.Notes,
                now,
                now,
                1L,
                null
            );
            return Task.FromResult(
                CommandResult<CreateWaterProfileResult>.Success(
                    new CreateWaterProfileResult(Guid.NewGuid(), details, now, WasReplayed: false)
                )
            );
        }

        public Task<CommandResult<UpdateWaterProfileResult>> UpdateProfileAsync(
            Guid ownerId,
            PreparedUpdateWaterProfile update,
            CancellationToken cancellationToken = default
        )
        {
            this.UpdateCalls.Add((ownerId, update));
            var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
            var details = new WaterProfileDetails(
                update.WaterProfileId,
                "Updated",
                update.CaPpm.Value,
                null,
                null,
                null,
                null,
                null,
                null,
                WaterSourceStatus.PartialSource,
                ["Ca"],
                ["Mg", "Na", "Cl", "SO4", "HCO3"],
                false,
                null,
                update.Notes.Value,
                now,
                now,
                update.ExpectedConcurrencyVersion + 1L,
                null
            );
            return Task.FromResult(
                CommandResult<UpdateWaterProfileResult>.Success(
                    new UpdateWaterProfileResult(Guid.NewGuid(), details, now, WasReplayed: false)
                )
            );
        }

        public Task<CommandResult<ArchiveWaterProfileResult>> ArchiveProfileAsync(
            Guid ownerId,
            PreparedArchiveWaterProfile archive,
            CancellationToken cancellationToken = default
        )
        {
            this.ArchiveCalls.Add((ownerId, archive));
            var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
            return Task.FromResult(
                CommandResult<ArchiveWaterProfileResult>.Success(
                    new ArchiveWaterProfileResult(
                        Guid.NewGuid(),
                        archive.WaterProfileId,
                        "Archived",
                        now,
                        archive.ExpectedConcurrencyVersion + 1L,
                        now,
                        WasReplayed: false
                    )
                )
            );
        }
    }
}
