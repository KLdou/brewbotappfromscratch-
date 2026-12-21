using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.Tests.BrewSessions;

public sealed class BrewSessionBoilStepCommandsTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid sessionId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid stepId = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly DateTimeOffset committedAt = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ChangeBoilStepAsync_honors_cancellation_before_access_and_repository()
    {
        var repository = new RecordingBoilStepWriteRepository();
        var sut = new BrewSessionBoilStepCommands(
            new FakeCommandAccessService(ownerId, null),
            repository
        );
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var cmd = new ChangeBrewSessionBoilStepCommand("boil-1", sessionId, 7L, "Set", stepId, 3L);

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.ChangeBoilStepAsync(cmd, cts.Token)
        );
        Assert.Equal(0, repository.Calls);
    }

    [Theory]
    [InlineData(CommandFailureKind.AuthenticationRequired)]
    [InlineData(CommandFailureKind.PermissionDenied)]
    public async Task ChangeBoilStepAsync_enforces_access_before_validation_and_repository_including_viewer(
        CommandFailureKind failureKind
    )
    {
        var repository = new RecordingBoilStepWriteRepository();
        var sut = new BrewSessionBoilStepCommands(
            new FakeCommandAccessService(Guid.Empty, new CommandError(failureKind, null)),
            repository
        );

        var result = await sut.ChangeBoilStepAsync(null!);

        Assert.False(result.IsSuccess);
        Assert.Equal(failureKind, result.Error?.Kind);
        Assert.Null(result.Error?.Field);
        Assert.Equal(0, repository.Calls);
    }

    [Fact]
    public async Task ChangeBoilStepAsync_normalizes_valid_inputs_including_256_byte_multibyte_key_and_computes_request_hash()
    {
        var repository = new RecordingBoilStepWriteRepository();
        var sut = new BrewSessionBoilStepCommands(
            new FakeCommandAccessService(ownerId, null),
            repository
        );

        var validHash = new string('a', 64);
        var multibyte256 = string.Concat(Enumerable.Repeat("🍺", 64)); // 64 * 4 = 256 UTF-8 bytes
        var res = await sut.ChangeBoilStepAsync(
            new ChangeBrewSessionBoilStepCommand(
                $"  {multibyte256}  ",
                sessionId,
                7L,
                " cLeAr ",
                stepId,
                3L,
                $"  {validHash}  "
            )
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.Equal(1, repository.Calls);
        Assert.Equal(ownerId, repository.LastOwnerId);
        Assert.Equal(multibyte256, repository.LastPrepared!.Command.IdempotencyKey);
        Assert.Equal("Clear", repository.LastPrepared.Command.Action);
        Assert.Equal(validHash, repository.LastPrepared.Command.ConfirmedPreviewHash);
        Assert.Equal(
            BrewSessionBoilStepHash.ComputeChangeBoilStepHash(repository.LastPrepared.Command),
            repository.LastPrepared.RequestHash
        );
    }

    [Theory]
    [InlineData(null, "IdempotencyKey")]
    [InlineData("", "IdempotencyKey")]
    [InlineData("   ", "IdempotencyKey")]
    [InlineData("bad\0key", "IdempotencyKey")]
    public async Task ChangeBoilStepAsync_rejects_invalid_idempotency_key_without_repository_call(
        string? rawKey,
        string expectedField
    )
    {
        var repository = new RecordingBoilStepWriteRepository();
        var sut = new BrewSessionBoilStepCommands(
            new FakeCommandAccessService(ownerId, null),
            repository
        );

        var res = await sut.ChangeBoilStepAsync(
            new ChangeBrewSessionBoilStepCommand(rawKey!, sessionId, 7L, "Set", stepId, 3L)
        );

        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, res.Error?.Kind);
        Assert.Equal(expectedField, res.Error?.Field);
        Assert.Equal(0, repository.Calls);
    }

    [Fact]
    public async Task ChangeBoilStepAsync_rejects_over_256_byte_multibyte_key_and_invalid_fields()
    {
        var repository = new RecordingBoilStepWriteRepository();
        var sut = new BrewSessionBoilStepCommands(
            new FakeCommandAccessService(ownerId, null),
            repository
        );

        var over256Bytes = string.Concat(Enumerable.Repeat("🍺", 64)) + "a"; // 257 UTF-8 bytes
        var invalidCases = new (ChangeBrewSessionBoilStepCommand? Cmd, string Field)[]
        {
            (null, "command"),
            (new(over256Bytes, sessionId, 7L, "Set", stepId, 3L), "IdempotencyKey"),
            (new("k", Guid.Empty, 7L, "Set", stepId, 3L), "BrewSessionId"),
            (new("k", sessionId, 0L, "Set", stepId, 3L), "ExpectedSessionConcurrencyVersion"),
            (new("k", sessionId, -1L, "Set", stepId, 3L), "ExpectedSessionConcurrencyVersion"),
            (new("k", sessionId, 7L, "Replace", stepId, 3L), "Action"),
            (new("k", sessionId, 7L, "Set\0", stepId, 3L), "Action"),
            (new("k", sessionId, 7L, "Set", Guid.Empty, 3L), "StepId"),
            (new("k", sessionId, 7L, "Set", stepId, 0L), "ExpectedStepConcurrencyVersion"),
            (new("k", sessionId, 7L, "Set", stepId, -5L), "ExpectedStepConcurrencyVersion"),
            (new("k", sessionId, 7L, "Set", stepId, 3L, ""), "ConfirmedPreviewHash"),
            (new("k", sessionId, 7L, "Set", stepId, 3L, "   "), "ConfirmedPreviewHash"),
            (
                new("k", sessionId, 7L, "Set", stepId, 3L, new string('a', 63)),
                "ConfirmedPreviewHash"
            ),
            (
                new("k", sessionId, 7L, "Set", stepId, 3L, new string('A', 64)),
                "ConfirmedPreviewHash"
            ),
            (
                new("k", sessionId, 7L, "Set", stepId, 3L, new string('g', 64)),
                "ConfirmedPreviewHash"
            ),
            (
                new("k", sessionId, 7L, "Set", stepId, 3L, new string('a', 63) + "\0"),
                "ConfirmedPreviewHash"
            ),
        };

        foreach (var (cmd, expectedField) in invalidCases)
        {
            var res = await sut.ChangeBoilStepAsync(cmd!);
            Assert.False(res.IsSuccess, $"Expected failure on {expectedField}");
            Assert.Equal(CommandFailureKind.InvalidRequest, res.Error?.Kind);
            Assert.Equal(expectedField, res.Error?.Field);
        }

        Assert.Equal(0, repository.Calls);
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

    private sealed class RecordingBoilStepWriteRepository : IBrewSessionBoilStepWriteRepository
    {
        public int Calls { get; private set; }
        public Guid LastOwnerId { get; private set; }
        public PreparedChangeBrewSessionBoilStep? LastPrepared { get; private set; }

        public Task<CommandResult<BrewSessionBoilStepResult>> ChangeBoilStepAsync(
            Guid ownerId,
            PreparedChangeBrewSessionBoilStep command,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls++;
            this.LastOwnerId = ownerId;
            this.LastPrepared = command;
            return Task.FromResult(
                CommandResult<BrewSessionBoilStepResult>.Success(
                    new BrewSessionBoilStepResult(
                        command.Command.BrewSessionId,
                        command.Command.ExpectedSessionConcurrencyVersion + 1,
                        command.Command.Action,
                        command.Command.StepId,
                        PreviousSelection: null,
                        CurrentSelection: null,
                        Committed: true,
                        WasReplayed: false,
                        OperationId: Guid.NewGuid(),
                        CommittedAt: committedAt,
                        Preview: null
                    )
                )
            );
        }
    }
}
