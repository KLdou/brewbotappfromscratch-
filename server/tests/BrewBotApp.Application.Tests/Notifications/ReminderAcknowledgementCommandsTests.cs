using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Notifications;

namespace BrewBotApp.Application.Tests.Notifications;

public sealed class ReminderAcknowledgementCommandsTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid notificationId = Guid.Parse(
        "22222222-2222-2222-2222-222222222222"
    );
    private static readonly DateTimeOffset committedAt = new(
        2026,
        12,
        29,
        15,
        30,
        0,
        TimeSpan.Zero
    );

    [Fact]
    public async Task AcknowledgeReminderAsync_checks_authentication_before_validation_or_repository()
    {
        var repo = new RecordingRepository();
        var sut = CreateSut(Guid.Empty, canMutateDomain: true, repo);

        var result = await sut.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("", Guid.Empty, 0L)
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(CommandFailureKind.AuthenticationRequired, result.Error!.Kind);
        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task AcknowledgeReminderAsync_checks_mutation_permission_before_validation_or_repository()
    {
        var repo = new RecordingRepository();
        var sut = CreateSut(ownerId, canMutateDomain: false, repo);

        var result = await sut.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("", Guid.Empty, 0L)
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(CommandFailureKind.PermissionDenied, result.Error!.Kind);
        Assert.Null(result.Error.Field);
        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task AcknowledgeReminderAsync_rejects_null_command_and_invalid_inputs()
    {
        var repo = new RecordingRepository();
        var sut = CreateSut(ownerId, canMutateDomain: true, repo);

        var nullResult = await sut.AcknowledgeReminderAsync(null!);
        Assert.False(nullResult.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, nullResult.Error!.Kind);
        Assert.Equal("command", nullResult.Error.Field);

        var badKeyBlank = await sut.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("   ", notificationId, 1L)
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, badKeyBlank.Error!.Kind);
        Assert.Equal("IdempotencyKey", badKeyBlank.Error.Field);

        var badKeyNul = await sut.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("abc\0def", notificationId, 1L)
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, badKeyNul.Error!.Kind);
        Assert.Equal("IdempotencyKey", badKeyNul.Error.Field);

        var badKeyTooLong = await sut.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand(new string('a', 257), notificationId, 1L)
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, badKeyTooLong.Error!.Kind);
        Assert.Equal("IdempotencyKey", badKeyTooLong.Error.Field);

        var badNotificationId = await sut.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("ack-key-1", Guid.Empty, 1L)
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, badNotificationId.Error!.Kind);
        Assert.Equal("NotificationId", badNotificationId.Error.Field);

        var badVersion = await sut.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("ack-key-1", notificationId, 0L)
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, badVersion.Error!.Kind);
        Assert.Equal("ExpectedNotificationConcurrencyVersion", badVersion.Error.Field);

        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task AcknowledgeReminderAsync_normalizes_key_computes_stable_hash_and_delegates_with_trusted_owner()
    {
        var expectedResult = new ReminderAcknowledgementResult(
            notificationId,
            ReminderNotificationStatuses.Acknowledged,
            committedAt,
            3L,
            WasReplayed: false,
            OperationId: Guid.Parse("33333333-3333-3333-3333-333333333333"),
            CommittedAt: committedAt
        );
        var repo = new RecordingRepository
        {
            NextResult = CommandResult<ReminderAcknowledgementResult>.Success(expectedResult),
        };
        var sut = CreateSut(ownerId, canMutateDomain: true, repo);

        var first = await sut.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("  ack-key-1  ", notificationId, 2L)
        );
        var firstPrepared = repo.LastPrepared;

        var second = await sut.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("ack-key-1", notificationId, 2L)
        );
        var secondPrepared = repo.LastPrepared;

        var differentVersion = await sut.AcknowledgeReminderAsync(
            new AcknowledgeReminderCommand("ack-key-1", notificationId, 3L)
        );
        var thirdPrepared = repo.LastPrepared;

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.True(differentVersion.IsSuccess);
        Assert.Equal(expectedResult, first.Value);
        Assert.Equal(ownerId, repo.LastOwnerId);
        Assert.NotNull(firstPrepared);
        Assert.NotNull(secondPrepared);
        Assert.NotNull(thirdPrepared);
        Assert.Equal("ack-key-1", firstPrepared!.Command.IdempotencyKey);
        Assert.Equal(firstPrepared.RequestHash, secondPrepared!.RequestHash);
        Assert.NotEqual(firstPrepared.RequestHash, thirdPrepared!.RequestHash);
    }

    [Fact]
    public async Task AcknowledgeReminderAsync_respects_cancellation_token()
    {
        var repo = new RecordingRepository();
        var sut = CreateSut(ownerId, canMutateDomain: true, repo);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.AcknowledgeReminderAsync(
                new AcknowledgeReminderCommand("ack-key-1", notificationId, 1L),
                cts.Token
            )
        );
        Assert.Equal(0, repo.CallCount);
    }

    private static ReminderAcknowledgementCommands CreateSut(
        Guid userId,
        bool canMutateDomain,
        IReminderAcknowledgementWriteRepository repository
    )
    {
        var access = new CommandAccessService(new FixedActor(userId, canMutateDomain));
        return new ReminderAcknowledgementCommands(access, repository);
    }

    private sealed class FixedActor(Guid userId, bool canMutateDomain) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;
        public bool CanMutateDomain { get; } = canMutateDomain;
    }

    private sealed class RecordingRepository : IReminderAcknowledgementWriteRepository
    {
        public int CallCount { get; private set; }
        public Guid LastOwnerId { get; private set; }
        public PreparedAcknowledgeReminder? LastPrepared { get; private set; }
        public CommandResult<ReminderAcknowledgementResult> NextResult { get; set; } =
            CommandResult<ReminderAcknowledgementResult>.Failure(
                new CommandError(CommandFailureKind.NotFound, "NotificationId")
            );

        public Task<CommandResult<ReminderAcknowledgementResult>> AcknowledgeReminderAsync(
            Guid ownerId,
            PreparedAcknowledgeReminder command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastOwnerId = ownerId;
            this.LastPrepared = command;
            return Task.FromResult(this.NextResult);
        }
    }
}
