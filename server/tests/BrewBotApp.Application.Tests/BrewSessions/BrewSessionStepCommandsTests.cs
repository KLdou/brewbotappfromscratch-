using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.Tests.BrewSessions;

public sealed class BrewSessionStepCommandsTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid sessionId = Guid.Parse("22222222-2222-2222-2222-222222222201");
    private static readonly Guid stepId = Guid.Parse("22222222-2222-2222-2222-222222222202");
    private static readonly DateTimeOffset fixedNow = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var repo = new FakeStepWriteRepo();
        var accessService = new CommandAccessService(new ActorFake(ownerId));

        Assert.Throws<ArgumentNullException>(() => new BrewSessionStepCommands(null!, repo));
        Assert.Throws<ArgumentNullException>(() =>
            new BrewSessionStepCommands(accessService, null!)
        );
    }

    [Fact]
    public async Task Step_commands_check_cancellation_and_authentication()
    {
        var repo = new FakeStepWriteRepo();
        var authed = CreateSut(ownerId, repo);
        var unauthed = CreateSut(Guid.Empty, repo);
        var viewer = CreateSut(ownerId, repo, canMutateDomain: false);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var startCmd = new StartBrewSessionStepCommand("k1", sessionId, stepId, 1L);
        var completeCmd = new CompleteBrewSessionStepCommand("k2", sessionId, stepId, 1L);
        var tempCmd = new ReportBrewTemperatureReachedCommand("k3", sessionId, stepId, 1L);
        var correctCmd = new CorrectBrewSessionStepTimingCommand(
            "k4",
            sessionId,
            stepId,
            1L,
            ActualStartAt: BrewSessionFieldPatch<DateTimeOffset>.Of(fixedNow)
        );

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.StartStepAsync(startCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.CompleteStepAsync(completeCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.ReportTemperatureReachedAsync(tempCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.CorrectStepTimingAsync(correctCmd, cts.Token)
        );

        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.StartStepAsync(startCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.CompleteStepAsync(completeCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.ReportTemperatureReachedAsync(tempCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.CorrectStepTimingAsync(correctCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await viewer.StartStepAsync(startCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await viewer.CompleteStepAsync(completeCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await viewer.ReportTemperatureReachedAsync(tempCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await viewer.CorrectStepTimingAsync(correctCmd)).Error!.Kind
        );
        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task Step_commands_validate_inputs_normalize_and_produce_deterministic_hashes()
    {
        var repo = new FakeStepWriteRepo();
        var commands = CreateSut(ownerId, repo);

        // StartStep validation
        Assert.Equal("command", (await commands.StartStepAsync(null!)).Error!.Field);
        Assert.Equal(
            "IdempotencyKey",
            (
                await commands.StartStepAsync(
                    new StartBrewSessionStepCommand(" ", sessionId, stepId, 1L)
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "BrewSessionId",
            (
                await commands.StartStepAsync(
                    new StartBrewSessionStepCommand("k1", Guid.Empty, stepId, 1L)
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "StepId",
            (
                await commands.StartStepAsync(
                    new StartBrewSessionStepCommand("k1", sessionId, Guid.Empty, 1L)
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "ExpectedSessionConcurrencyVersion",
            (
                await commands.StartStepAsync(
                    new StartBrewSessionStepCommand("k1", sessionId, stepId, 0L)
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "ExpectedStepConcurrencyVersion",
            (
                await commands.StartStepAsync(
                    new StartBrewSessionStepCommand("k1", sessionId, stepId, 1L, 0L)
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "Notes",
            (
                await commands.StartStepAsync(
                    new StartBrewSessionStepCommand(
                        "k1",
                        sessionId,
                        stepId,
                        1L,
                        Notes: new string('n', 4001)
                    )
                )
            )
                .Error!
                .Field
        );

        // CompleteStep validation
        Assert.Equal("command", (await commands.CompleteStepAsync(null!)).Error!.Field);
        // ReportTemperatureReached validation
        Assert.Equal("command", (await commands.ReportTemperatureReachedAsync(null!)).Error!.Field);
        Assert.Equal(
            "ReportedTemperatureC",
            (
                await commands.ReportTemperatureReachedAsync(
                    new ReportBrewTemperatureReachedCommand(
                        "k3",
                        sessionId,
                        stepId,
                        1L,
                        ReportedTemperatureC: -300m
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "ReportedTemperatureC",
            (
                await commands.ReportTemperatureReachedAsync(
                    new ReportBrewTemperatureReachedCommand(
                        "k3",
                        sessionId,
                        stepId,
                        1L,
                        ReportedTemperatureC: 501m
                    )
                )
            )
                .Error!
                .Field
        );

        // CorrectStepTiming validation
        Assert.Equal("command", (await commands.CorrectStepTimingAsync(null!)).Error!.Field);
        Assert.Equal(
            "command",
            (
                await commands.CorrectStepTimingAsync(
                    new CorrectBrewSessionStepTimingCommand("k4", sessionId, stepId, 1L)
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "ActualEndAt",
            (
                await commands.CorrectStepTimingAsync(
                    new CorrectBrewSessionStepTimingCommand(
                        "k4",
                        sessionId,
                        stepId,
                        1L,
                        ActualStartAt: BrewSessionFieldPatch<DateTimeOffset>.Of(fixedNow),
                        ActualEndAt: BrewSessionFieldPatch<DateTimeOffset>.Of(
                            fixedNow.AddMinutes(-1)
                        )
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "Reason",
            (
                await commands.CorrectStepTimingAsync(
                    new CorrectBrewSessionStepTimingCommand(
                        "k4",
                        sessionId,
                        stepId,
                        1L,
                        ActualStartAt: BrewSessionFieldPatch<DateTimeOffset>.Of(fixedNow),
                        Reason: new string('r', 501)
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "ActualStartAt",
            (
                await commands.CorrectStepTimingAsync(
                    new CorrectBrewSessionStepTimingCommand(
                        "k4",
                        sessionId,
                        stepId,
                        1L,
                        ActualStartAt: BrewSessionFieldPatch<DateTimeOffset>.Of(default)
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "ActualEndAt",
            (
                await commands.CorrectStepTimingAsync(
                    new CorrectBrewSessionStepTimingCommand(
                        "k4",
                        sessionId,
                        stepId,
                        1L,
                        ActualEndAt: BrewSessionFieldPatch<DateTimeOffset>.Of(default)
                    )
                )
            )
                .Error!
                .Field
        );

        Assert.Equal(0, repo.CallCount);

        // Happy paths + UTC normalization + hash sensitivity
        var completedWithIgnoredStart = await commands.CompleteStepAsync(
            new CompleteBrewSessionStepCommand(
                "k2",
                sessionId,
                stepId,
                1L,
                OccurredAt: fixedNow,
                ActualStartAt: fixedNow.AddMinutes(5)
            )
        );
        Assert.True(completedWithIgnoredStart.IsSuccess);
        Assert.Equal(fixedNow, repo.LastComplete!.OccurredAt);
        Assert.Equal(fixedNow.AddMinutes(5), repo.LastComplete.ActualStartAt);

        var local = new DateTimeOffset(2026, 12, 11, 15, 0, 0, TimeSpan.FromHours(3)).AddTicks(7);
        var startOk = await commands.StartStepAsync(
            new StartBrewSessionStepCommand(
                "  ks-1 ",
                sessionId,
                stepId,
                2L,
                1L,
                local,
                "  Mashed in  "
            )
        );
        Assert.True(startOk.IsSuccess);
        Assert.Equal("ks-1", repo.LastStart!.IdempotencyKey);
        Assert.Equal(local.ToUniversalTime().AddTicks(-7), repo.LastStart.OccurredAt);
        Assert.Equal("Mashed in", repo.LastStart.Notes);
        var startHash = repo.LastStart.RequestHash;

        await commands.StartStepAsync(
            new StartBrewSessionStepCommand(
                "ks-2",
                sessionId,
                stepId,
                2L,
                1L,
                local.ToUniversalTime().AddTicks(-7),
                "Mashed in"
            )
        );
        Assert.Equal(startHash, repo.LastStart!.RequestHash);

        var completeOk = await commands.CompleteStepAsync(
            new CompleteBrewSessionStepCommand(
                "kc-1",
                sessionId,
                stepId,
                3L,
                null,
                local,
                null,
                " "
            )
        );
        Assert.True(completeOk.IsSuccess);
        Assert.Null(repo.LastComplete!.Notes);

        var redundantStart = local.AddMinutes(5);
        var beforeStartEnd = local.AddMinutes(4);
        var ignoredStartOk = await commands.CompleteStepAsync(
            new CompleteBrewSessionStepCommand(
                "kc-ignored-start",
                sessionId,
                stepId,
                3L,
                OccurredAt: beforeStartEnd,
                ActualStartAt: redundantStart
            )
        );
        Assert.True(ignoredStartOk.IsSuccess);
        var ignoredStartHash = repo.LastComplete!.RequestHash;
        Assert.Equal(beforeStartEnd.AddTicks(-7).ToUniversalTime(), repo.LastComplete.OccurredAt);
        Assert.Equal(
            redundantStart.AddTicks(-7).ToUniversalTime(),
            repo.LastComplete.ActualStartAt
        );
        var priorCalls = repo.CallCount;
        var equivalent = await commands.CompleteStepAsync(
            new CompleteBrewSessionStepCommand(
                "kc-ignored-start-equivalent-offset",
                sessionId,
                stepId,
                3L,
                OccurredAt: beforeStartEnd.ToUniversalTime(),
                ActualStartAt: redundantStart.ToUniversalTime()
            )
        );
        Assert.True(equivalent.IsSuccess);
        Assert.Equal(priorCalls + 1, repo.CallCount);
        Assert.Equal(ignoredStartHash, repo.LastComplete!.RequestHash);
        await commands.CompleteStepAsync(
            new CompleteBrewSessionStepCommand(
                "kc-ignored-start-different",
                sessionId,
                stepId,
                3L,
                OccurredAt: beforeStartEnd,
                ActualStartAt: redundantStart.AddMinutes(1)
            )
        );
        Assert.NotEqual(ignoredStartHash, repo.LastComplete!.RequestHash);

        var tempOk = await commands.ReportTemperatureReachedAsync(
            new ReportBrewTemperatureReachedCommand(
                "kt-1",
                sessionId,
                stepId,
                4L,
                2L,
                local,
                72.0m,
                AutoStartNextStep: true,
                Notes: "  Reached 72C  "
            )
        );
        Assert.True(tempOk.IsSuccess);
        Assert.Equal(72.0m, repo.LastTemp!.ReportedTemperatureC);
        var tempHash1 = repo.LastTemp.RequestHash;

        // Canonical decimal hash equivalence: 72.0m == 72m with identical AutoStartNextStep
        await commands.ReportTemperatureReachedAsync(
            new ReportBrewTemperatureReachedCommand(
                "kt-1b",
                sessionId,
                stepId,
                4L,
                2L,
                local,
                72m,
                AutoStartNextStep: true,
                Notes: "Reached 72C"
            )
        );
        Assert.Equal(tempHash1, repo.LastTemp!.RequestHash);

        // Toggling AutoStartNextStep changes request hash
        await commands.ReportTemperatureReachedAsync(
            new ReportBrewTemperatureReachedCommand(
                "kt-2",
                sessionId,
                stepId,
                4L,
                2L,
                local,
                72m,
                AutoStartNextStep: false,
                Notes: "Reached 72C"
            )
        );
        Assert.NotEqual(tempHash1, repo.LastTemp!.RequestHash);

        var correctOk = await commands.CorrectStepTimingAsync(
            new CorrectBrewSessionStepTimingCommand(
                "kx-1",
                sessionId,
                stepId,
                5L,
                2L,
                ActualStartAt: BrewSessionFieldPatch<DateTimeOffset>.Of(local),
                Reason: "   "
            )
        );
        Assert.True(correctOk.IsSuccess);
        Assert.Equal(TimeSpan.Zero, repo.LastCorrect!.ActualStartAt.Value.Offset);
        Assert.Null(repo.LastCorrect.Reason);
    }

    public static TheoryData<DateTimeOffset> InvalidTimestamps =>
        [
            default,
            new DateTimeOffset(1969, 12, 31, 23, 59, 59, TimeSpan.Zero),
            new DateTimeOffset(3000, 1, 1, 0, 0, 0, TimeSpan.Zero),
            DateTimeOffset.MaxValue,
        ];

    [Theory]
    [MemberData(nameof(InvalidTimestamps))]
    public async Task Step_commands_reject_default_and_out_of_range_timestamps(
        DateTimeOffset invalid
    )
    {
        var repo = new FakeStepWriteRepo();
        var commands = CreateSut(ownerId, repo);

        var start = await commands.StartStepAsync(
            new StartBrewSessionStepCommand("k", sessionId, stepId, 1L, OccurredAt: invalid)
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, start.Error!.Kind);
        Assert.Equal("OccurredAt", start.Error.Field);

        var completeEnd = await commands.CompleteStepAsync(
            new CompleteBrewSessionStepCommand("k", sessionId, stepId, 1L, OccurredAt: invalid)
        );
        Assert.Equal("OccurredAt", completeEnd.Error!.Field);

        var completeStart = await commands.CompleteStepAsync(
            new CompleteBrewSessionStepCommand("k", sessionId, stepId, 1L, ActualStartAt: invalid)
        );
        Assert.Equal("ActualStartAt", completeStart.Error!.Field);

        var reached = await commands.ReportTemperatureReachedAsync(
            new ReportBrewTemperatureReachedCommand("k", sessionId, stepId, 1L, ReachedAt: invalid)
        );
        Assert.Equal("ReachedAt", reached.Error!.Field);

        var correctStart = await commands.CorrectStepTimingAsync(
            new CorrectBrewSessionStepTimingCommand(
                "k",
                sessionId,
                stepId,
                1L,
                ActualStartAt: BrewSessionFieldPatch<DateTimeOffset>.Of(invalid)
            )
        );
        Assert.Equal("ActualStartAt", correctStart.Error!.Field);

        var correctEnd = await commands.CorrectStepTimingAsync(
            new CorrectBrewSessionStepTimingCommand(
                "k",
                sessionId,
                stepId,
                1L,
                ActualEndAt: BrewSessionFieldPatch<DateTimeOffset>.Of(invalid)
            )
        );
        Assert.Equal("ActualEndAt", correctEnd.Error!.Field);
    }

    private static BrewSessionStepCommands CreateSut(
        Guid userId,
        FakeStepWriteRepo repo,
        bool canMutateDomain = true
    ) => new(new CommandAccessService(new ActorFake(userId, canMutateDomain)), repo);

    private sealed class ActorFake(Guid userId, bool canMutateDomain = true)
        : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain { get; } = canMutateDomain;
    }

    private sealed class FakeStepWriteRepo : IBrewSessionWriteRepository
    {
        public int CallCount { get; private set; }
        public PreparedStartBrewSessionStep? LastStart { get; private set; }
        public PreparedCompleteBrewSessionStep? LastComplete { get; private set; }
        public PreparedReportBrewTemperatureReached? LastTemp { get; private set; }
        public PreparedCorrectBrewSessionStepTiming? LastCorrect { get; private set; }

        public Task<CommandResult<StartBrewSessionResult>> StartSessionAsync(
            Guid ownerId,
            PreparedStartBrewSession command,
            CancellationToken cancellationToken = default
        ) => throw new NotImplementedException();

        public Task<CommandResult<UpdateBrewSessionMetadataResult>> UpdateSessionMetadataAsync(
            Guid ownerId,
            PreparedUpdateBrewSessionMetadata command,
            CancellationToken cancellationToken = default
        ) => throw new NotImplementedException();

        public Task<CommandResult<BrewSessionStepTransitionResult>> StartStepAsync(
            Guid ownerId,
            PreparedStartBrewSessionStep command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastStart = command;
            return Task.FromResult(
                CommandResult<BrewSessionStepTransitionResult>.Success(DummyResult())
            );
        }

        public Task<CommandResult<BrewSessionStepTransitionResult>> CompleteStepAsync(
            Guid ownerId,
            PreparedCompleteBrewSessionStep command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastComplete = command;
            return Task.FromResult(
                CommandResult<BrewSessionStepTransitionResult>.Success(DummyResult())
            );
        }

        public Task<CommandResult<BrewSessionStepTransitionResult>> ReportTemperatureReachedAsync(
            Guid ownerId,
            PreparedReportBrewTemperatureReached command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastTemp = command;
            return Task.FromResult(
                CommandResult<BrewSessionStepTransitionResult>.Success(DummyResult())
            );
        }

        public Task<CommandResult<BrewSessionStepTransitionResult>> CorrectStepTimingAsync(
            Guid ownerId,
            PreparedCorrectBrewSessionStepTiming command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastCorrect = command;
            return Task.FromResult(
                CommandResult<BrewSessionStepTransitionResult>.Success(DummyResult())
            );
        }

        private static BrewSessionStepTransitionResult DummyResult()
        {
            var step = new BrewSessionStepProgressItem(
                stepId,
                null,
                null,
                "Heating",
                "Heat to 72C",
                0,
                "Completed",
                2L,
                fixedNow,
                fixedNow.AddMinutes(5),
                fixedNow,
                fixedNow.AddMinutes(4),
                fixedNow.AddMinutes(5),
                null,
                300,
                null,
                72m,
                72m,
                null,
                null,
                "Temperature",
                null,
                null,
                null,
                false
            );
            return new BrewSessionStepTransitionResult(
                Guid.NewGuid(),
                sessionId,
                "Brewing",
                2L,
                step,
                null,
                [step],
                [],
                fixedNow,
                false
            );
        }
    }
}
