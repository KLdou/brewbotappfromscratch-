using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewMeasurementSelectionCommandsTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid sessionId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid measurementId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid revisionId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly DateTimeOffset committedAt = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ChangeSelectionAsync_and_CorrectAsync_honor_cancellation_before_access_and_repository()
    {
        var repository = new RecordingSelectionWriteRepository();
        var sut = new BrewMeasurementSelectionCommands(
            new FakeCommandAccessService(ownerId, null),
            repository
        );
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var selectCmd = new ChangeBrewMeasurementSelectionCommand(
            "sel-1",
            sessionId,
            4,
            "OG",
            "Set",
            measurementId,
            revisionId
        );
        var correctCmd = new CorrectBrewMeasurementCommand(
            "cor-1",
            sessionId,
            4,
            measurementId,
            revisionId
        );

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.ChangeSelectionAsync(selectCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.CorrectAsync(correctCmd, cts.Token)
        );
        Assert.Equal(0, repository.SelectionCalls);
        Assert.Equal(0, repository.CorrectCalls);
    }

    [Theory]
    [InlineData(CommandFailureKind.AuthenticationRequired)]
    [InlineData(CommandFailureKind.PermissionDenied)]
    public async Task ChangeSelectionAsync_and_CorrectAsync_enforce_access_before_validation_and_repository(
        CommandFailureKind failureKind
    )
    {
        var repository = new RecordingSelectionWriteRepository();
        var sut = new BrewMeasurementSelectionCommands(
            new FakeCommandAccessService(Guid.Empty, new CommandError(failureKind, null)),
            repository
        );

        var selResult = await sut.ChangeSelectionAsync(null!);
        var corResult = await sut.CorrectAsync(null!);

        Assert.False(selResult.IsSuccess);
        Assert.Equal(failureKind, selResult.Error?.Kind);
        Assert.Null(selResult.Error?.Field);
        Assert.False(corResult.IsSuccess);
        Assert.Equal(failureKind, corResult.Error?.Kind);
        Assert.Null(corResult.Error?.Field);
        Assert.Equal(0, repository.SelectionCalls);
        Assert.Equal(0, repository.CorrectCalls);
    }

    [Fact]
    public async Task ChangeSelectionAsync_forwards_normalized_command_with_hash_and_rejects_invalid_without_repository_call()
    {
        var repository = new RecordingSelectionWriteRepository();
        var sut = new BrewMeasurementSelectionCommands(
            new FakeCommandAccessService(ownerId, null),
            repository
        );

        var validHash = new string('a', 64);
        var res = await sut.ChangeSelectionAsync(
            new ChangeBrewMeasurementSelectionCommand(
                "  sel-og-1  ",
                sessionId,
                5,
                " og ",
                " set ",
                measurementId,
                revisionId,
                $"  {validHash}  "
            )
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.Equal(1, repository.SelectionCalls);
        Assert.Equal(ownerId, repository.LastOwnerId);
        Assert.Equal("sel-og-1", repository.LastSelection!.Command.IdempotencyKey);
        Assert.Equal("OG", repository.LastSelection.Command.Role);
        Assert.Equal("Set", repository.LastSelection.Command.Action);
        Assert.Equal(validHash, repository.LastSelection.Command.ConfirmedPreviewHash);
        Assert.Matches("^[0-9a-f]{64}$", repository.LastSelection.RequestHash);

        var bad = await sut.ChangeSelectionAsync(
            new ChangeBrewMeasurementSelectionCommand(
                "sel-bad",
                sessionId,
                5,
                "BadRole",
                "Set",
                measurementId,
                revisionId
            )
        );
        Assert.False(bad.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, bad.Error?.Kind);
        Assert.Equal("Role", bad.Error?.Field);
        Assert.Equal(1, repository.SelectionCalls);
    }

    [Fact]
    public async Task CorrectAsync_forwards_normalized_command_with_hash_and_rejects_invalid_without_repository_call()
    {
        var repository = new RecordingSelectionWriteRepository();
        var sut = new BrewMeasurementSelectionCommands(
            new FakeCommandAccessService(ownerId, null),
            repository
        );

        var res = await sut.CorrectAsync(
            new CorrectBrewMeasurementCommand("  cor-1  ", sessionId, 5, measurementId, revisionId)
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.Equal(1, repository.CorrectCalls);
        Assert.Equal(ownerId, repository.LastOwnerId);
        Assert.Equal("cor-1", repository.LastCorrect!.Command.IdempotencyKey);
        Assert.Matches("^[0-9a-f]{64}$", repository.LastCorrect.RequestHash);

        var bad = await sut.CorrectAsync(
            new CorrectBrewMeasurementCommand("cor-2", sessionId, 0, measurementId, revisionId)
        );
        Assert.False(bad.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, bad.Error?.Kind);
        Assert.Equal("ExpectedSessionConcurrencyVersion", bad.Error?.Field);
        Assert.Equal(1, repository.CorrectCalls);
    }

    private sealed class FakeCommandAccessService(Guid userId, CommandError? error)
        : ICommandAccessService
    {
        public (Guid UserId, CommandError? Error) CheckMutationAccess(
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            return (userId, error);
        }
    }

    private sealed class RecordingSelectionWriteRepository
        : IBrewMeasurementSelectionWriteRepository
    {
        public int SelectionCalls { get; private set; }
        public int CorrectCalls { get; private set; }
        public Guid LastOwnerId { get; private set; }
        public PreparedChangeBrewMeasurementSelection? LastSelection { get; private set; }
        public PreparedCorrectBrewMeasurement? LastCorrect { get; private set; }

        public Task<CommandResult<BrewMeasurementSelectionResult>> ChangeSelectionAsync(
            Guid ownerId,
            PreparedChangeBrewMeasurementSelection command,
            CancellationToken cancellationToken = default
        )
        {
            this.SelectionCalls++;
            this.LastOwnerId = ownerId;
            this.LastSelection = command;
            return Task.FromResult(
                CommandResult<BrewMeasurementSelectionResult>.Success(
                    new BrewMeasurementSelectionResult(
                        command.Command.BrewSessionId,
                        command.Command.ExpectedSessionConcurrencyVersion + 1,
                        command.Command.Role,
                        command.Command.Action,
                        command.Command.MeasurementId,
                        command.Command.ExpectedCurrentRevisionId,
                        Committed: true,
                        WasReplayed: false,
                        OperationId: Guid.NewGuid(),
                        CommittedAt: committedAt,
                        PreviousSelection: null,
                        CurrentSelection: null,
                        Corrections: [],
                        Preview: null
                    )
                )
            );
        }

        public Task<CommandResult<BrewMeasurementCorrectionResult>> CorrectAsync(
            Guid ownerId,
            PreparedCorrectBrewMeasurement command,
            CancellationToken cancellationToken = default
        )
        {
            this.CorrectCalls++;
            this.LastOwnerId = ownerId;
            this.LastCorrect = command;
            return Task.FromResult(
                CommandResult<BrewMeasurementCorrectionResult>.Success(
                    new BrewMeasurementCorrectionResult(
                        command.Command.BrewSessionId,
                        command.Command.ExpectedSessionConcurrencyVersion + 1,
                        command.Command.MeasurementId,
                        command.Command.ExpectedCurrentRevisionId,
                        Committed: true,
                        WasReplayed: false,
                        OperationId: Guid.NewGuid(),
                        CommittedAt: committedAt,
                        Corrections: []
                    )
                )
            );
        }
    }
}
