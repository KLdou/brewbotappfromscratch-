using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Notifications;

namespace BrewBotApp.Application.Tests.Notifications;

public sealed class SessionReminderCommandsTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly Guid stepId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly DateTimeOffset now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SetSessionRemindersAsync_checks_cancellation_and_access_before_validation_and_repository()
    {
        var repo = new RecordingRepository();
        var denied = new SessionReminderCommands(
            new FakeCommandAccessService(
                Guid.Empty,
                new CommandError(CommandFailureKind.PermissionDenied)
            ),
            repo
        );

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            denied.SetSessionRemindersAsync(null!, cts.Token)
        );

        var result = await denied.SetSessionRemindersAsync(
            new SetSessionRemindersCommand("", Guid.Empty, 0, null)
        );
        Assert.False(result.IsSuccess);
        Assert.Equal(CommandFailureKind.PermissionDenied, result.Error!.Kind);
        Assert.Null(result.Error.Field);
        Assert.Equal(0, repo.ToggleCalls);
    }

    [Fact]
    public async Task SetSessionRemindersAsync_validates_inputs_including_omitted_boolean_and_computes_distinct_hashes()
    {
        var repo = new RecordingRepository();
        var service = new SessionReminderCommands(
            new FakeCommandAccessService(ownerId, null),
            repo
        );

        var nullCmd = await service.SetSessionRemindersAsync(null!);
        Assert.Equal(CommandFailureKind.InvalidRequest, nullCmd.Error!.Kind);
        Assert.Equal("command", nullCmd.Error.Field);

        var omittedBool = await service.SetSessionRemindersAsync(
            new SetSessionRemindersCommand("key-1", sessionId, 1, null)
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, omittedBool.Error!.Kind);
        Assert.Equal("RemindersEnabled", omittedBool.Error.Field);

        var badKey = await service.SetSessionRemindersAsync(
            new SetSessionRemindersCommand("   ", sessionId, 1, false)
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, badKey.Error!.Kind);
        Assert.Equal("IdempotencyKey", badKey.Error.Field);

        var badSession = await service.SetSessionRemindersAsync(
            new SetSessionRemindersCommand("key-1", Guid.Empty, 1, false)
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, badSession.Error!.Kind);
        Assert.Equal("BrewSessionId", badSession.Error.Field);

        var badVersion = await service.SetSessionRemindersAsync(
            new SetSessionRemindersCommand("key-1", sessionId, 0, false)
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, badVersion.Error!.Kind);
        Assert.Equal("ExpectedSessionConcurrencyVersion", badVersion.Error.Field);

        Assert.Equal(0, repo.ToggleCalls);

        var enableRes = await service.SetSessionRemindersAsync(
            new SetSessionRemindersCommand("  key-enable  ", sessionId, 2, true)
        );
        Assert.True(enableRes.IsSuccess);
        Assert.Equal("key-enable", repo.LastToggle!.Command.IdempotencyKey);
        Assert.True(repo.LastToggle.RemindersEnabled);
        var hashTrue = repo.LastToggle.RequestHash;

        var disableRes = await service.SetSessionRemindersAsync(
            new SetSessionRemindersCommand("key-disable", sessionId, 2, false)
        );
        Assert.True(disableRes.IsSuccess);
        var hashFalse = repo.LastToggle!.RequestHash;

        Assert.Matches("^[0-9a-f]{64}$", hashTrue);
        Assert.Matches("^[0-9a-f]{64}$", hashFalse);
        Assert.NotEqual(hashTrue, hashFalse);
    }

    [Fact]
    public async Task ChangeReminderStepAsync_validates_defined_enums_ids_versions_and_computes_distinct_hashes()
    {
        var repo = new RecordingRepository();
        var service = new SessionReminderCommands(
            new FakeCommandAccessService(ownerId, null),
            repo
        );

        var omittedRole = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "k-1",
                sessionId,
                1,
                default,
                SessionReminderStepAction.Set,
                stepId,
                1
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, omittedRole.Error!.Kind);
        Assert.Equal("Role", omittedRole.Error.Field);

        var omittedAction = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "k-1",
                sessionId,
                1,
                SessionReminderStepRole.MashIn,
                default,
                stepId,
                1
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, omittedAction.Error!.Kind);
        Assert.Equal("Action", omittedAction.Error.Field);

        var emptyStep = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "k-1",
                sessionId,
                1,
                SessionReminderStepRole.MashOut,
                SessionReminderStepAction.Set,
                Guid.Empty,
                1
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, emptyStep.Error!.Kind);
        Assert.Equal("StepId", emptyStep.Error.Field);

        var badStepVer = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "k-1",
                sessionId,
                1,
                SessionReminderStepRole.GravityCheck,
                SessionReminderStepAction.Clear,
                stepId,
                0
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, badStepVer.Error!.Kind);
        Assert.Equal("ExpectedStepConcurrencyVersion", badStepVer.Error.Field);

        Assert.Equal(0, repo.StepCalls);

        var r1 = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "  k-set-mashin  ",
                sessionId,
                3,
                SessionReminderStepRole.MashIn,
                SessionReminderStepAction.Set,
                stepId,
                2
            )
        );
        Assert.True(r1.IsSuccess);
        Assert.Equal("k-set-mashin", repo.LastStep!.Command.IdempotencyKey);
        var h1 = repo.LastStep.RequestHash;

        var r2 = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "k-set-mashout",
                sessionId,
                3,
                SessionReminderStepRole.MashOut,
                SessionReminderStepAction.Set,
                stepId,
                2
            )
        );
        Assert.True(r2.IsSuccess);
        var h2 = repo.LastStep!.RequestHash;

        var r3 = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "k-clear-mashin",
                sessionId,
                3,
                SessionReminderStepRole.MashIn,
                SessionReminderStepAction.Clear,
                stepId,
                2
            )
        );
        Assert.True(r3.IsSuccess);
        var h3 = repo.LastStep!.RequestHash;

        Assert.NotEqual(h1, h2);
        Assert.NotEqual(h1, h3);
        Assert.NotEqual(h2, h3);
    }

    private sealed class FakeCommandAccessService(Guid ownerId, CommandError? error)
        : ICommandAccessService
    {
        public (Guid UserId, CommandError? Error) CheckMutationAccess(
            CancellationToken cancellationToken = default
        ) => (ownerId, error);
    }

    private sealed class RecordingRepository : ISessionReminderWriteRepository
    {
        public int ToggleCalls { get; private set; }
        public int StepCalls { get; private set; }
        public PreparedSetSessionReminders? LastToggle { get; private set; }
        public PreparedChangeSessionReminderStep? LastStep { get; private set; }

        public Task<CommandResult<SessionReminderSettingsResult>> SetSessionRemindersAsync(
            Guid ownerId,
            PreparedSetSessionReminders command,
            CancellationToken cancellationToken = default
        )
        {
            this.ToggleCalls++;
            this.LastToggle = command;
            return Task.FromResult(
                CommandResult<SessionReminderSettingsResult>.Success(
                    new SessionReminderSettingsResult(
                        command.Command.BrewSessionId,
                        command.Command.ExpectedSessionConcurrencyVersion + 1,
                        command.RemindersEnabled,
                        null,
                        null,
                        null,
                        null,
                        WasReplayed: false,
                        OperationId: Guid.NewGuid(),
                        CommittedAt: now
                    )
                )
            );
        }

        public Task<CommandResult<SessionReminderSettingsResult>> ChangeReminderStepAsync(
            Guid ownerId,
            PreparedChangeSessionReminderStep command,
            CancellationToken cancellationToken = default
        )
        {
            this.StepCalls++;
            this.LastStep = command;
            return Task.FromResult(
                CommandResult<SessionReminderSettingsResult>.Success(
                    new SessionReminderSettingsResult(
                        command.Command.BrewSessionId,
                        command.Command.ExpectedSessionConcurrencyVersion + 1,
                        RemindersEnabled: true,
                        null,
                        command.Command.Role == SessionReminderStepRole.MashIn
                        && command.Command.Action == SessionReminderStepAction.Set
                            ? command.Command.StepId
                            : null,
                        command.Command.Role == SessionReminderStepRole.MashOut
                        && command.Command.Action == SessionReminderStepAction.Set
                            ? command.Command.StepId
                            : null,
                        command.Command.Role == SessionReminderStepRole.GravityCheck
                        && command.Command.Action == SessionReminderStepAction.Set
                            ? command.Command.StepId
                            : null,
                        WasReplayed: false,
                        OperationId: Guid.NewGuid(),
                        CommittedAt: now
                    )
                )
            );
        }
    }
}
