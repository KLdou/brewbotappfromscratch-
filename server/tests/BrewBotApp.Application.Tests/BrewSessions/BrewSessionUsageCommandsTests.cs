using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.Tests.BrewSessions;

public sealed class BrewSessionUsageCommandsTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid sessionId = Guid.Parse("22222222-2222-2222-2222-222222222201");
    private static readonly Guid packageId = Guid.Parse("22222222-2222-2222-2222-222222222202");
    private static readonly Guid usageId = Guid.Parse("22222222-2222-2222-2222-222222222203");
    private static readonly Guid txId = Guid.Parse("22222222-2222-2222-2222-222222222204");

    [Fact]
    public async Task Usage_commands_enforce_cancellation_auth_and_mutation_permission_before_validation()
    {
        var repo = new FakeUsageWriteRepo();
        var authed = CreateSut(ownerId, repo);
        var unauthed = CreateSut(Guid.Empty, repo);
        var viewer = CreateSut(ownerId, repo, canMutateDomain: false);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var recordCmd = new RecordBrewIngredientUsageCommand(
            "k1",
            sessionId,
            1L,
            "Tracked",
            packageId,
            20m,
            "g"
        );
        var correctCmd = new CorrectBrewIngredientUsageCommand(
            "k2",
            sessionId,
            usageId,
            1L,
            NewAmount: 15m
        );
        var assocCmd = new AssociateBrewUsageTransactionCommand("k3", sessionId, 1L, txId, 100m);

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.RecordIngredientUsageAsync(recordCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.CorrectIngredientUsageAsync(correctCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.AssociateStandaloneTransactionAsync(assocCmd, cts.Token)
        );

        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.RecordIngredientUsageAsync(recordCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.CorrectIngredientUsageAsync(correctCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.AssociateStandaloneTransactionAsync(assocCmd)).Error!.Kind
        );

        var viewerRes1 = await viewer.RecordIngredientUsageAsync(null!);
        Assert.Equal(CommandFailureKind.PermissionDenied, viewerRes1.Error!.Kind);
        Assert.Null(viewerRes1.Error.Field);

        var viewerRes2 = await viewer.CorrectIngredientUsageAsync(null!);
        Assert.Equal(CommandFailureKind.PermissionDenied, viewerRes2.Error!.Kind);
        Assert.Null(viewerRes2.Error.Field);

        var viewerRes3 = await viewer.AssociateStandaloneTransactionAsync(null!);
        Assert.Equal(CommandFailureKind.PermissionDenied, viewerRes3.Error!.Kind);
        Assert.Null(viewerRes3.Error.Field);

        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task RecordIngredientUsageAsync_validates_inputs_and_normalizes_request_hash()
    {
        var repo = new FakeUsageWriteRepo();
        var sut = CreateSut(ownerId, repo);

        var badUnit = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "k1",
                sessionId,
                1L,
                "Tracked",
                packageId,
                10m,
                "kg"
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, badUnit.Error!.Kind);
        Assert.Equal("Unit", badUnit.Error.Field);

        var badEach = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "k1",
                sessionId,
                1L,
                "Tracked",
                packageId,
                1.5m,
                "each"
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, badEach.Error!.Kind);
        Assert.Equal("Amount", badEach.Error.Field);

        var badAssumedPkg = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "k1",
                sessionId,
                1L,
                "AssumedAvailable",
                packageId,
                10m,
                "g",
                OriginalName: "Sugar"
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, badAssumedPkg.Error!.Kind);
        Assert.Equal("InventoryItemId", badAssumedPkg.Error.Field);

        var badExtractBasis = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "k1",
                sessionId,
                1L,
                "Tracked",
                packageId,
                10m,
                "g",
                ExtractPercent: 80m,
                ExtractBasis: null
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, badExtractBasis.Error!.Kind);
        Assert.Equal("ExtractBasis", badExtractBasis.Error.Field);

        var ok = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "k1",
                sessionId,
                1L,
                "Tracked",
                packageId,
                20m,
                "g",
                Notes: "  boil addition  "
            )
        );
        Assert.True(ok.IsSuccess);
        Assert.Equal("boil addition", repo.LastRecord!.Notes);
        Assert.Equal(64, repo.LastRecord.RequestHash.Length);
    }

    [Fact]
    public async Task CorrectIngredientUsageAsync_rejects_empty_patch_and_conflicting_void()
    {
        var repo = new FakeUsageWriteRepo();
        var sut = CreateSut(ownerId, repo);

        var empty = await sut.CorrectIngredientUsageAsync(
            new CorrectBrewIngredientUsageCommand("k1", sessionId, usageId, 1L)
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, empty.Error!.Kind);
        Assert.Equal("command", empty.Error.Field);

        var conflictVoid = await sut.CorrectIngredientUsageAsync(
            new CorrectBrewIngredientUsageCommand(
                "k1",
                sessionId,
                usageId,
                1L,
                VoidUsage: true,
                NewAmount: 10m
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, conflictVoid.Error!.Kind);
        Assert.Equal("NewAmount", conflictVoid.Error.Field);

        var partialExtractOk = await sut.CorrectIngredientUsageAsync(
            new CorrectBrewIngredientUsageCommand(
                "k2",
                sessionId,
                usageId,
                1L,
                ExtractPercent: BrewSessionFieldPatch<decimal?>.Of(81.5m)
            )
        );
        Assert.True(partialExtractOk.IsSuccess);
    }

    private static BrewSessionUsageCommands CreateSut(
        Guid userId,
        FakeUsageWriteRepo repo,
        bool canMutateDomain = true
    ) => new(new CommandAccessService(new ActorFake(userId, canMutateDomain)), repo);

    private sealed class ActorFake(Guid userId, bool canMutateDomain = true)
        : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;
        public bool CanMutateDomain { get; } = canMutateDomain;
    }

    private sealed class FakeUsageWriteRepo : IBrewSessionUsageWriteRepository
    {
        public int CallCount { get; private set; }
        public PreparedRecordBrewIngredientUsage? LastRecord { get; private set; }

        public Task<CommandResult<BrewIngredientUsageOperationResult>> RecordIngredientUsageAsync(
            Guid ownerId,
            PreparedRecordBrewIngredientUsage command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastRecord = command;
            return Task.FromResult(
                CommandResult<BrewIngredientUsageOperationResult>.Success(
                    new BrewIngredientUsageOperationResult(
                        BrewIngredientUsageOperationStatus.Committed,
                        Guid.NewGuid(),
                        command.BrewSessionId,
                        "Brewing",
                        2L,
                        null,
                        null,
                        command.InventoryItemId,
                        2L,
                        80m,
                        -command.Amount,
                        command.Unit,
                        null,
                        null,
                        false,
                        false,
                        false,
                        false,
                        null,
                        [],
                        null,
                        [],
                        DateTimeOffset.UtcNow,
                        false
                    )
                )
            );
        }

        public Task<CommandResult<BrewIngredientUsageOperationResult>> CorrectIngredientUsageAsync(
            Guid ownerId,
            PreparedCorrectBrewIngredientUsage command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            return Task.FromResult(
                CommandResult<BrewIngredientUsageOperationResult>.Success(
                    new BrewIngredientUsageOperationResult(
                        BrewIngredientUsageOperationStatus.Committed,
                        Guid.NewGuid(),
                        command.BrewSessionId,
                        "Brewing",
                        2L,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        false,
                        false,
                        false,
                        false,
                        null,
                        [],
                        null,
                        [],
                        DateTimeOffset.UtcNow,
                        false
                    )
                )
            );
        }

        public Task<
            CommandResult<BrewIngredientUsageOperationResult>
        > AssociateStandaloneTransactionAsync(
            Guid ownerId,
            PreparedAssociateBrewUsageTransaction command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            throw new NotImplementedException();
        }
    }
}
