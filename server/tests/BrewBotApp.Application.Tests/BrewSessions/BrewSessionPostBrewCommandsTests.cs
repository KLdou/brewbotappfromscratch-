using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.Tests.BrewSessions;

public sealed class BrewSessionPostBrewCommandsTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid sessionId = Guid.Parse("22222222-2222-2222-2222-222222222201");
    private static readonly Guid stepId1 = Guid.Parse("22222222-2222-2222-2222-222222222202");
    private static readonly Guid stepId2 = Guid.Parse("22222222-2222-2222-2222-222222222203");
    private static readonly Guid equipmentId1 = Guid.Parse("22222222-2222-2222-2222-222222222204");
    private static readonly Guid equipmentId2 = Guid.Parse("22222222-2222-2222-2222-222222222205");
    private static readonly Guid equipmentUseId1 = Guid.Parse(
        "22222222-2222-2222-2222-222222222206"
    );
    private static readonly Guid planEquipmentId1 = Guid.Parse(
        "22222222-2222-2222-2222-222222222207"
    );

    [Fact]
    public async Task PostBrew_commands_enforce_cancellation_auth_and_mutation_permission_before_validation()
    {
        var repo = new FakePostBrewWriteRepo();
        var authed = CreateSut(ownerId, repo);
        var unauthed = CreateSut(Guid.Empty, repo);
        var viewer = CreateSut(ownerId, repo, canMutateDomain: false);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var transitionCmd = new TransitionBrewSessionStageCommand(
            "k1",
            sessionId,
            1L,
            "Fermenting"
        );
        var transferCmd = new RecordBrewEquipmentTransferCommand(
            "k2",
            sessionId,
            1L,
            "Fill",
            TargetEquipmentId: equipmentId1
        );
        var packagingCmd = new RecordBrewPackagingCommand(
            "k3",
            sessionId,
            1L,
            [new BrewPackagingEntryInput("Bottle", 40, 500m)]
        );
        var completeCmd = new CompleteBrewSessionCommand("k4", sessionId, 1L);
        var cancelCmd = new CancelBrewSessionCommand("k5", sessionId, 1L);

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.TransitionStageAsync(transitionCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.RecordEquipmentTransferAsync(transferCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.RecordPackagingAsync(packagingCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.CompleteSessionAsync(completeCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.CancelSessionAsync(cancelCmd, cts.Token)
        );

        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.TransitionStageAsync(transitionCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.RecordEquipmentTransferAsync(transferCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.RecordPackagingAsync(packagingCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.CompleteSessionAsync(completeCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.CancelSessionAsync(cancelCmd)).Error!.Kind
        );

        var viewerRes1 = await viewer.TransitionStageAsync(null!);
        Assert.Equal(CommandFailureKind.PermissionDenied, viewerRes1.Error!.Kind);
        Assert.Null(viewerRes1.Error.Field);

        var viewerRes2 = await viewer.RecordEquipmentTransferAsync(null!);
        Assert.Equal(CommandFailureKind.PermissionDenied, viewerRes2.Error!.Kind);
        Assert.Null(viewerRes2.Error.Field);

        var viewerRes3 = await viewer.RecordPackagingAsync(null!);
        Assert.Equal(CommandFailureKind.PermissionDenied, viewerRes3.Error!.Kind);
        Assert.Null(viewerRes3.Error.Field);

        var viewerRes4 = await viewer.CompleteSessionAsync(null!);
        Assert.Equal(CommandFailureKind.PermissionDenied, viewerRes4.Error!.Kind);
        Assert.Null(viewerRes4.Error.Field);

        var viewerRes5 = await viewer.CancelSessionAsync(null!);
        Assert.Equal(CommandFailureKind.PermissionDenied, viewerRes5.Error!.Kind);
        Assert.Null(viewerRes5.Error.Field);

        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task TransitionStageAsync_validates_inputs_normalizes_and_computes_distinct_hashes()
    {
        var repo = new FakePostBrewWriteRepo();
        var sut = CreateSut(ownerId, repo);

        Assert.Equal("command", (await sut.TransitionStageAsync(null!)).Error!.Field);
        Assert.Equal(
            "TargetStatus",
            (
                await sut.TransitionStageAsync(
                    new TransitionBrewSessionStageCommand("k1", sessionId, 1L, "Completed")
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "StageKind",
            (
                await sut.TransitionStageAsync(
                    new TransitionBrewSessionStageCommand(
                        "k1",
                        sessionId,
                        1L,
                        "Fermenting",
                        StageKind: "Bogus"
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "StageName",
            (
                await sut.TransitionStageAsync(
                    new TransitionBrewSessionStageCommand(
                        "k1",
                        sessionId,
                        1L,
                        "Fermenting",
                        StageKind: "Custom",
                        StageName: "   "
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "TargetTemperatureMaxC",
            (
                await sut.TransitionStageAsync(
                    new TransitionBrewSessionStageCommand(
                        "k1",
                        sessionId,
                        1L,
                        "Fermenting",
                        TargetTemperatureMinC: 22m,
                        TargetTemperatureMaxC: 18m
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "CompleteStepId",
            (
                await sut.TransitionStageAsync(
                    new TransitionBrewSessionStageCommand(
                        "k1",
                        sessionId,
                        1L,
                        "Fermenting",
                        StartStepId: stepId1,
                        CompleteStepId: stepId1
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "FillPlanEquipmentId",
            (
                await sut.TransitionStageAsync(
                    new TransitionBrewSessionStageCommand(
                        "k1",
                        sessionId,
                        1L,
                        "Fermenting",
                        FillPlanEquipmentId: planEquipmentId1
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "FillRole",
            (
                await sut.TransitionStageAsync(
                    new TransitionBrewSessionStageCommand(
                        "k1",
                        sessionId,
                        1L,
                        "Fermenting",
                        FillRole: "Fermenter"
                    )
                )
            )
                .Error!
                .Field
        );

        var ok1 = await sut.TransitionStageAsync(
            new TransitionBrewSessionStageCommand(
                "  key-1  ",
                sessionId,
                2L,
                "fermenting",
                StageKind: "coldcrash",
                StageName: "  Cold Crash  ",
                OccurredAt: new DateTimeOffset(2026, 12, 14, 12, 0, 0, TimeSpan.FromHours(3)),
                TargetTemperatureMinC: 1m,
                TargetTemperatureMaxC: 3m,
                StartStepId: stepId1,
                CompleteStepId: stepId2,
                FillEquipmentId: equipmentId1,
                FillPlanEquipmentId: planEquipmentId1,
                Notes: "  Chilling  "
            )
        );
        Assert.True(ok1.IsSuccess);
        Assert.Equal("Fermenting", repo.LastTransition!.TargetStatus);
        Assert.Equal("ColdCrash", repo.LastTransition.StageKind);
        Assert.Equal("Cold Crash", repo.LastTransition.StageName);
        Assert.Equal("Fermenter", repo.LastTransition.FillRole);
        Assert.Equal("Chilling", repo.LastTransition.Notes);
        var hash1 = repo.LastTransition.RequestHash;

        var ok2 = await sut.TransitionStageAsync(
            new TransitionBrewSessionStageCommand(
                "key-2",
                sessionId,
                2L,
                "Packaging",
                StageKind: "PackagingPrep"
            )
        );
        Assert.True(ok2.IsSuccess);
        Assert.NotEqual(hash1, repo.LastTransition!.RequestHash);
    }

    [Fact]
    public async Task RecordEquipmentTransferAsync_validates_transfer_kind_rules()
    {
        var repo = new FakePostBrewWriteRepo();
        var sut = CreateSut(ownerId, repo);

        Assert.Equal(
            "TransferKind",
            (
                await sut.RecordEquipmentTransferAsync(
                    new RecordBrewEquipmentTransferCommand("k1", sessionId, 1L, "Unknown")
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "SourceEquipmentUseId",
            (
                await sut.RecordEquipmentTransferAsync(
                    new RecordBrewEquipmentTransferCommand(
                        "k1",
                        sessionId,
                        1L,
                        "Fill",
                        SourceEquipmentUseId: equipmentUseId1,
                        TargetEquipmentId: equipmentId1
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "TargetEquipmentId",
            (
                await sut.RecordEquipmentTransferAsync(
                    new RecordBrewEquipmentTransferCommand("k1", sessionId, 1L, "Fill")
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "SourceEquipmentUseId",
            (
                await sut.RecordEquipmentTransferAsync(
                    new RecordBrewEquipmentTransferCommand(
                        "k1",
                        sessionId,
                        1L,
                        "FullTransfer",
                        TargetEquipmentId: equipmentId2
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "TargetEquipmentId",
            (
                await sut.RecordEquipmentTransferAsync(
                    new RecordBrewEquipmentTransferCommand(
                        "k1",
                        sessionId,
                        1L,
                        "Release",
                        SourceEquipmentUseId: equipmentUseId1,
                        TargetEquipmentId: equipmentId2
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "TransferredVolumeMl",
            (
                await sut.RecordEquipmentTransferAsync(
                    new RecordBrewEquipmentTransferCommand(
                        "k1",
                        sessionId,
                        1L,
                        "Release",
                        SourceEquipmentUseId: equipmentUseId1,
                        TransferredVolumeMl: 1000m
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "TransferredVolumeMl",
            (
                await sut.RecordEquipmentTransferAsync(
                    new RecordBrewEquipmentTransferCommand(
                        "k1",
                        sessionId,
                        1L,
                        "PartialTransfer",
                        SourceEquipmentUseId: equipmentUseId1,
                        TargetEquipmentId: equipmentId2,
                        TransferredVolumeMl: 0m
                    )
                )
            )
                .Error!
                .Field
        );

        var ok = await sut.RecordEquipmentTransferAsync(
            new RecordBrewEquipmentTransferCommand(
                "k2",
                sessionId,
                3L,
                "fulltransfer",
                SourceEquipmentUseId: equipmentUseId1,
                TargetEquipmentId: equipmentId2,
                TransferredVolumeMl: 20500m
            )
        );
        Assert.True(ok.IsSuccess);
        Assert.Equal("FullTransfer", repo.LastTransfer!.TransferKind);
        Assert.Equal("Fermenter", repo.LastTransfer.TargetRole);
        Assert.Equal(20500m, repo.LastTransfer.TransferredVolumeMl);
    }

    [Fact]
    public async Task RecordPackagingAsync_CompleteSessionAsync_and_CancelSessionAsync_validate_and_delegate()
    {
        var repo = new FakePostBrewWriteRepo();
        var sut = CreateSut(ownerId, repo);

        Assert.Equal(
            "Entries",
            (
                await sut.RecordPackagingAsync(
                    new RecordBrewPackagingCommand("k1", sessionId, 1L, [])
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "Entries",
            (
                await sut.RecordPackagingAsync(
                    new RecordBrewPackagingCommand(
                        "k1",
                        sessionId,
                        1L,
                        [new BrewPackagingEntryInput("Bottle", 0, 500m)]
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "Entries",
            (
                await sut.RecordPackagingAsync(
                    new RecordBrewPackagingCommand(
                        "k1",
                        sessionId,
                        1L,
                        [new BrewPackagingEntryInput("Bottle", 10, 0m)]
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "ReleaseEquipmentUseIds",
            (
                await sut.RecordPackagingAsync(
                    new RecordBrewPackagingCommand(
                        "k1",
                        sessionId,
                        1L,
                        [new BrewPackagingEntryInput("Bottle", 10, 500m)],
                        ReleaseEquipmentUseIds: [equipmentUseId1, equipmentUseId1]
                    )
                )
            )
                .Error!
                .Field
        );

        var pkgRes = await sut.RecordPackagingAsync(
            new RecordBrewPackagingCommand(
                "k2",
                sessionId,
                4L,
                [new BrewPackagingEntryInput("  Bottle  ", 38, 500m)],
                PackagedOn: new DateOnly(2026, 12, 14),
                ReleaseEquipmentUseIds: [equipmentUseId1]
            )
        );
        Assert.True(pkgRes.IsSuccess);
        Assert.Equal("Bottle", repo.LastPackaging!.Entries[0].ContainerKind);

        Assert.Equal(
            "ReleaseEquipmentUseIds",
            (
                await sut.CompleteSessionAsync(
                    new CompleteBrewSessionCommand(
                        "k3",
                        sessionId,
                        1L,
                        ReleaseEquipmentUseIds: [Guid.Empty]
                    )
                )
            )
                .Error!
                .Field
        );

        var compRes = await sut.CompleteSessionAsync(
            new CompleteBrewSessionCommand("k4", sessionId, 5L, Notes: "  Done  ")
        );
        Assert.True(compRes.IsSuccess);
        Assert.Equal("Done", repo.LastComplete!.Notes);

        var cancelPreview = await sut.CancelSessionAsync(
            new CancelBrewSessionCommand("k5", sessionId, 5L, ConfirmCancellation: false)
        );
        Assert.True(cancelPreview.IsSuccess);
        var previewHash = repo.LastCancel!.RequestHash;

        var cancelConfirm = await sut.CancelSessionAsync(
            new CancelBrewSessionCommand(
                "k6",
                sessionId,
                5L,
                ConfirmCancellation: true,
                Reason: "  Infected batch  "
            )
        );
        Assert.True(cancelConfirm.IsSuccess);
        Assert.Equal("Infected batch", repo.LastCancel!.Reason);
        Assert.Null(repo.LastCancel.ConfirmedPreviewHash);
        Assert.NotEqual(previewHash, repo.LastCancel.RequestHash);
        var legacyConfirmHash = repo.LastCancel.RequestHash;

        var validDigest = new string('a', 64);
        var cancelConfirmV2 = await sut.CancelSessionAsync(
            new CancelBrewSessionCommand(
                "k7",
                sessionId,
                5L,
                ConfirmCancellation: true,
                Reason: "  Infected batch  ",
                ConfirmedPreviewHash: validDigest
            )
        );
        Assert.True(cancelConfirmV2.IsSuccess);
        Assert.Equal(validDigest, repo.LastCancel!.ConfirmedPreviewHash);
        Assert.NotEqual(legacyConfirmHash, repo.LastCancel.RequestHash);

        // Preview + ConfirmedPreviewHash -> InvalidRequest
        var previewWithHash = await sut.CancelSessionAsync(
            new CancelBrewSessionCommand(
                "k8",
                sessionId,
                5L,
                ConfirmCancellation: false,
                ConfirmedPreviewHash: validDigest
            )
        );
        Assert.False(previewWithHash.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, previewWithHash.Error!.Kind);
        Assert.Equal("ConfirmedPreviewHash", previewWithHash.Error.Field);

        // Malformed ConfirmedPreviewHash -> InvalidRequest
        foreach (
            var badHash in new[]
            {
                "",
                "   ",
                new string('A', 64),
                new string('a', 63),
                $" {validDigest}",
            }
        )
        {
            var bad = await sut.CancelSessionAsync(
                new CancelBrewSessionCommand(
                    "k9",
                    sessionId,
                    5L,
                    ConfirmCancellation: true,
                    ConfirmedPreviewHash: badHash
                )
            );
            Assert.False(bad.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidRequest, bad.Error!.Kind);
            Assert.Equal("ConfirmedPreviewHash", bad.Error.Field);
        }
    }

    [Fact]
    public async Task RecordPackagingAsync_forwards_exact_historical_precision_for_replay()
    {
        var repo = new FakePostBrewWriteRepo();
        var sut = CreateSut(ownerId, repo);

        var result = await sut.RecordPackagingAsync(
            new RecordBrewPackagingCommand(
                "legacy-key",
                sessionId,
                9L,
                [new BrewPackagingEntryInput("Bottle", 1, 500.0000004m)]
            )
        );

        Assert.True(result.IsSuccess);
        Assert.Equal(1, repo.CallCount);
        Assert.Equal(500.0000004m, repo.LastPackaging!.Entries[0].NominalVolumeMl);
    }

    [Fact]
    public async Task RecordPackagingAsync_rejects_overprecision_that_rounds_to_zero()
    {
        var repo = new FakePostBrewWriteRepo();
        var sut = CreateSut(ownerId, repo);

        var result = await sut.RecordPackagingAsync(
            new RecordBrewPackagingCommand(
                "tiny-volume",
                sessionId,
                1L,
                [new BrewPackagingEntryInput("Bottle", 1, 0.0000004m)]
            )
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("Entries", result.Error.Field);
        Assert.Equal(0, repo.CallCount);
    }

    private static BrewSessionPostBrewCommands CreateSut(
        Guid actorUserId,
        FakePostBrewWriteRepo repo,
        bool canMutateDomain = true
    ) => new(new CommandAccessService(new StubActor(actorUserId, canMutateDomain)), repo);

    private sealed class StubActor(Guid userId, bool canMutateDomain) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain { get; } = canMutateDomain;
    }

    private sealed class FakePostBrewWriteRepo : IBrewSessionPostBrewWriteRepository
    {
        public int CallCount { get; private set; }
        public PreparedTransitionBrewSessionStage? LastTransition { get; private set; }
        public PreparedRecordBrewEquipmentTransfer? LastTransfer { get; private set; }
        public PreparedRecordBrewPackaging? LastPackaging { get; private set; }
        public PreparedCompleteBrewSession? LastComplete { get; private set; }
        public PreparedCancelBrewSession? LastCancel { get; private set; }

        public Task<CommandResult<TransitionBrewSessionStageResult>> TransitionStageAsync(
            Guid ownerId,
            PreparedTransitionBrewSessionStage command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastTransition = command;
            return Task.FromResult(
                CommandResult<TransitionBrewSessionStageResult>.Success(
                    new TransitionBrewSessionStageResult(
                        Guid.NewGuid(),
                        command.BrewSessionId,
                        "Brewing",
                        command.TargetStatus,
                        command.ExpectedSessionConcurrencyVersion + 1,
                        null,
                        null,
                        null,
                        [],
                        new BrewSessionEventSummary(
                            Guid.NewGuid(),
                            Guid.NewGuid(),
                            "StageTransitioned",
                            null,
                            "Stage transitioned",
                            null,
                            DateTimeOffset.UtcNow
                        ),
                        DateTimeOffset.UtcNow,
                        false
                    )
                )
            );
        }

        public Task<CommandResult<RecordBrewEquipmentTransferResult>> RecordEquipmentTransferAsync(
            Guid ownerId,
            PreparedRecordBrewEquipmentTransfer command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastTransfer = command;
            return Task.FromResult(
                CommandResult<RecordBrewEquipmentTransferResult>.Success(
                    new RecordBrewEquipmentTransferResult(
                        Guid.NewGuid(),
                        command.BrewSessionId,
                        "Fermenting",
                        command.ExpectedSessionConcurrencyVersion + 1,
                        command.TransferKind,
                        null,
                        null,
                        [],
                        new BrewSessionEventSummary(
                            Guid.NewGuid(),
                            Guid.NewGuid(),
                            "EquipmentTransfer",
                            null,
                            "Transfer recorded",
                            null,
                            DateTimeOffset.UtcNow
                        ),
                        DateTimeOffset.UtcNow,
                        false
                    )
                )
            );
        }

        public Task<CommandResult<RecordBrewPackagingResult>> RecordPackagingAsync(
            Guid ownerId,
            PreparedRecordBrewPackaging command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastPackaging = command;
            return Task.FromResult(
                CommandResult<RecordBrewPackagingResult>.Success(
                    new RecordBrewPackagingResult(
                        Guid.NewGuid(),
                        command.BrewSessionId,
                        "Fermenting",
                        "Packaging",
                        command.ExpectedSessionConcurrencyVersion + 1,
                        [],
                        [],
                        19000m,
                        38,
                        new BrewSessionEventSummary(
                            Guid.NewGuid(),
                            Guid.NewGuid(),
                            "PackagingRecorded",
                            null,
                            "Packaging recorded",
                            null,
                            DateTimeOffset.UtcNow
                        ),
                        DateTimeOffset.UtcNow,
                        false
                    )
                )
            );
        }

        public Task<CommandResult<CompleteBrewSessionResult>> CompleteSessionAsync(
            Guid ownerId,
            PreparedCompleteBrewSession command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastComplete = command;
            return Task.FromResult(
                CommandResult<CompleteBrewSessionResult>.Success(
                    new CompleteBrewSessionResult(
                        Guid.NewGuid(),
                        command.BrewSessionId,
                        Guid.NewGuid(),
                        "Packaging",
                        "Completed",
                        command.ExpectedSessionConcurrencyVersion + 1,
                        "Completed",
                        2L,
                        DateTimeOffset.UtcNow,
                        [],
                        [],
                        [],
                        [],
                        new BrewSessionEventSummary(
                            Guid.NewGuid(),
                            Guid.NewGuid(),
                            "SessionCompleted",
                            null,
                            "Completed",
                            null,
                            DateTimeOffset.UtcNow
                        ),
                        DateTimeOffset.UtcNow,
                        false
                    )
                )
            );
        }

        public Task<CommandResult<CancelBrewSessionResult>> CancelSessionAsync(
            Guid ownerId,
            PreparedCancelBrewSession command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastCancel = command;
            return Task.FromResult(
                CommandResult<CancelBrewSessionResult>.Success(
                    new CancelBrewSessionResult(
                        command.ConfirmCancellation,
                        !command.ConfirmCancellation,
                        command.ConfirmCancellation ? Guid.NewGuid() : null,
                        command.BrewSessionId,
                        Guid.NewGuid(),
                        "Brewing",
                        command.ConfirmCancellation ? "Cancelled" : "Brewing",
                        command.ConfirmCancellation
                            ? command.ExpectedSessionConcurrencyVersion + 1
                            : command.ExpectedSessionConcurrencyVersion,
                        command.ConfirmCancellation ? "Cancelled" : "Started",
                        command.ConfirmCancellation ? 2L : null,
                        command.ConfirmCancellation ? DateTimeOffset.UtcNow : null,
                        [],
                        [],
                        [],
                        [],
                        null,
                        command.ConfirmCancellation ? DateTimeOffset.UtcNow : null,
                        false
                    )
                )
            );
        }
    }
}
