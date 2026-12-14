using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.Tests.BrewSessions;

public sealed class BrewSessionLifecycleCommandsTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid planId = Guid.Parse("22222222-2222-2222-2222-222222222201");
    private static readonly Guid sessionId = Guid.Parse("22222222-2222-2222-2222-222222222202");
    private static readonly Guid revisionId = Guid.Parse("22222222-2222-2222-2222-222222222203");
    private static readonly DateTimeOffset fixedNow = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var repo = new FakeSessionWriteRepo();
        var accessService = new CommandAccessService(new ActorFake(ownerId));

        Assert.Throws<ArgumentNullException>(() => new BrewSessionLifecycleCommands(null!, repo));
        Assert.Throws<ArgumentNullException>(() =>
            new BrewSessionLifecycleCommands(accessService, null!)
        );
    }

    [Fact]
    public async Task Commands_check_cancellation_and_authentication()
    {
        var repo = new FakeSessionWriteRepo();
        var authed = CreateSut(ownerId, repo);
        var unauthed = CreateSut(Guid.Empty, repo);
        var viewer = CreateSut(ownerId, repo, canMutateDomain: false);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var startCmd = new StartBrewSessionCommand("k1", planId, 1L);
        var metaCmd = new UpdateBrewSessionMetadataCommand(
            "k2",
            sessionId,
            1L,
            Name: BrewSessionFieldPatch<string?>.Of("My Brew")
        );

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.StartSessionAsync(startCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.UpdateSessionMetadataAsync(metaCmd, cts.Token)
        );

        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.StartSessionAsync(startCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.UpdateSessionMetadataAsync(metaCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await viewer.StartSessionAsync(startCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await viewer.UpdateSessionMetadataAsync(metaCmd)).Error!.Kind
        );
        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task StartSessionAsync_validates_normalizes_and_hashes_deterministically()
    {
        var repo = new FakeSessionWriteRepo();
        var commands = CreateSut(ownerId, repo);

        Assert.Equal("command", (await commands.StartSessionAsync(null!)).Error!.Field);
        Assert.Equal(
            "IdempotencyKey",
            (await commands.StartSessionAsync(new StartBrewSessionCommand(" ", planId, 1L)))
                .Error!
                .Field
        );
        Assert.Equal(
            "BrewPlanId",
            (await commands.StartSessionAsync(new StartBrewSessionCommand("k1", Guid.Empty, 1L)))
                .Error!
                .Field
        );
        Assert.Equal(
            "ExpectedPlanConcurrencyVersion",
            (await commands.StartSessionAsync(new StartBrewSessionCommand("k1", planId, 0L)))
                .Error!
                .Field
        );
        Assert.Equal(
            "Name",
            (
                await commands.StartSessionAsync(
                    new StartBrewSessionCommand("k1", planId, 1L, Name: new string('a', 201))
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "Name",
            (
                await commands.StartSessionAsync(
                    new StartBrewSessionCommand("k1", planId, 1L, Name: "bad\0name")
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "InternalNotes",
            (
                await commands.StartSessionAsync(
                    new StartBrewSessionCommand(
                        "k1",
                        planId,
                        1L,
                        InternalNotes: new string('i', 4001)
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "PublicNotes",
            (
                await commands.StartSessionAsync(
                    new StartBrewSessionCommand(
                        "k1",
                        planId,
                        1L,
                        PublicNotes: new string('p', 4001)
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(0, repo.CallCount);

        var localStart = new DateTimeOffset(2026, 12, 11, 15, 0, 0, TimeSpan.FromHours(3)).AddTicks(
            5
        );
        var ok1 = await commands.StartSessionAsync(
            new StartBrewSessionCommand(
                "  k-start-1 ",
                planId,
                2L,
                ConfirmStartWithShortfalls: true,
                Name: "  Winter Pilsner  ",
                StartedAt: localStart,
                InternalNotes: "   ",
                PublicNotes: "  Clean fermentation  "
            )
        );
        Assert.True(ok1.IsSuccess);
        Assert.Equal("k-start-1", repo.LastStart!.IdempotencyKey);
        Assert.Equal("Winter Pilsner", repo.LastStart.Name);
        Assert.Null(repo.LastStart.InternalNotes);
        Assert.Equal("Clean fermentation", repo.LastStart.PublicNotes);
        Assert.Equal(localStart.ToUniversalTime().AddTicks(-5), repo.LastStart.StartedAt);
        var hash1 = repo.LastStart.RequestHash;

        // Equivalent UTC offset & sub-microsecond ticks produce same RequestHash
        await commands.StartSessionAsync(
            new StartBrewSessionCommand(
                "k-start-2",
                planId,
                2L,
                ConfirmStartWithShortfalls: true,
                Name: "Winter Pilsner",
                StartedAt: localStart.ToUniversalTime().AddTicks(-5),
                InternalNotes: null,
                PublicNotes: "Clean fermentation"
            )
        );
        Assert.Equal(hash1, repo.LastStart!.RequestHash);

        // Changing ConfirmStartWithShortfalls changes RequestHash
        await commands.StartSessionAsync(
            new StartBrewSessionCommand(
                "k-start-3",
                planId,
                2L,
                ConfirmStartWithShortfalls: false,
                Name: "Winter Pilsner",
                StartedAt: localStart.ToUniversalTime(),
                InternalNotes: null,
                PublicNotes: "Clean fermentation"
            )
        );
        Assert.NotEqual(hash1, repo.LastStart!.RequestHash);
    }

    [Fact]
    public async Task UpdateSessionMetadataAsync_validates_patches_normalizes_and_hashes()
    {
        var repo = new FakeSessionWriteRepo();
        var commands = CreateSut(ownerId, repo);

        Assert.Equal("command", (await commands.UpdateSessionMetadataAsync(null!)).Error!.Field);
        Assert.Equal(
            "IdempotencyKey",
            (
                await commands.UpdateSessionMetadataAsync(
                    new UpdateBrewSessionMetadataCommand(
                        " ",
                        sessionId,
                        1L,
                        Name: BrewSessionFieldPatch<string?>.Of("X")
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "BrewSessionId",
            (
                await commands.UpdateSessionMetadataAsync(
                    new UpdateBrewSessionMetadataCommand(
                        "k1",
                        Guid.Empty,
                        1L,
                        Name: BrewSessionFieldPatch<string?>.Of("X")
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "ExpectedConcurrencyVersion",
            (
                await commands.UpdateSessionMetadataAsync(
                    new UpdateBrewSessionMetadataCommand(
                        "k1",
                        sessionId,
                        0L,
                        Name: BrewSessionFieldPatch<string?>.Of("X")
                    )
                )
            )
                .Error!
                .Field
        );
        // Must specify at least one field
        Assert.Equal(
            "command",
            (
                await commands.UpdateSessionMetadataAsync(
                    new UpdateBrewSessionMetadataCommand("k1", sessionId, 1L)
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "Name",
            (
                await commands.UpdateSessionMetadataAsync(
                    new UpdateBrewSessionMetadataCommand(
                        "k1",
                        sessionId,
                        1L,
                        Name: BrewSessionFieldPatch<string?>.Of(new string('n', 201))
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "InternalNotes",
            (
                await commands.UpdateSessionMetadataAsync(
                    new UpdateBrewSessionMetadataCommand(
                        "k1",
                        sessionId,
                        1L,
                        InternalNotes: BrewSessionFieldPatch<string?>.Of("bad\0note")
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "PublicNotes",
            (
                await commands.UpdateSessionMetadataAsync(
                    new UpdateBrewSessionMetadataCommand(
                        "k1",
                        sessionId,
                        1L,
                        PublicNotes: BrewSessionFieldPatch<string?>.Of(new string('p', 4001))
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(0, repo.CallCount);

        var ok = await commands.UpdateSessionMetadataAsync(
            new UpdateBrewSessionMetadataCommand(
                "k-meta-1",
                sessionId,
                3L,
                Name: BrewSessionFieldPatch<string?>.Of("   "), // clears Name to null
                PublicNotes: BrewSessionFieldPatch<string?>.Of("  Crisp finish  ")
            )
        );
        Assert.True(ok.IsSuccess);
        Assert.True(repo.LastMetadata!.Name.IsSpecified);
        Assert.Null(repo.LastMetadata.Name.Value);
        Assert.False(repo.LastMetadata.InternalNotes.IsSpecified);
        Assert.Equal("Crisp finish", repo.LastMetadata.PublicNotes.Value);
        var hash1 = repo.LastMetadata.RequestHash;

        // Unspecified Name vs Specified(null) Name must hash differently!
        await commands.UpdateSessionMetadataAsync(
            new UpdateBrewSessionMetadataCommand(
                "k-meta-2",
                sessionId,
                3L,
                PublicNotes: BrewSessionFieldPatch<string?>.Of("Crisp finish")
            )
        );
        Assert.NotEqual(hash1, repo.LastMetadata!.RequestHash);
    }

    [Theory]
    [MemberData(nameof(InvalidTimestamps))]
    public async Task StartSessionAsync_rejects_default_and_out_of_range_started_at(
        DateTimeOffset invalid
    )
    {
        var commands = CreateSut(ownerId, new FakeSessionWriteRepo());

        var res = await commands.StartSessionAsync(
            new StartBrewSessionCommand("k1", planId, 1L, StartedAt: invalid)
        );

        Assert.Equal(CommandFailureKind.InvalidRequest, res.Error!.Kind);
        Assert.Equal("StartedAt", res.Error.Field);
    }

    public static TheoryData<DateTimeOffset> InvalidTimestamps =>
        [
            default,
            new DateTimeOffset(1969, 12, 31, 23, 59, 59, TimeSpan.Zero),
            new DateTimeOffset(3000, 1, 1, 0, 0, 0, TimeSpan.Zero),
            DateTimeOffset.MaxValue,
        ];

    private static BrewSessionLifecycleCommands CreateSut(
        Guid userId,
        FakeSessionWriteRepo repo,
        bool canMutateDomain = true
    ) => new(new CommandAccessService(new ActorFake(userId, canMutateDomain)), repo);

    private sealed class ActorFake(Guid userId, bool canMutateDomain = true)
        : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain { get; } = canMutateDomain;
    }

    private sealed class FakeSessionWriteRepo : IBrewSessionWriteRepository
    {
        public int CallCount { get; private set; }
        public PreparedStartBrewSession? LastStart { get; private set; }
        public PreparedUpdateBrewSessionMetadata? LastMetadata { get; private set; }

        public Task<CommandResult<StartBrewSessionResult>> StartSessionAsync(
            Guid ownerId,
            PreparedStartBrewSession command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastStart = command;
            return Task.FromResult(
                CommandResult<StartBrewSessionResult>.Success(
                    new StartBrewSessionResult(
                        true,
                        false,
                        Guid.NewGuid(),
                        CreateDummyDetails("Brewing"),
                        1L,
                        command.ExpectedPlanConcurrencyVersion + 1L,
                        new BrewPlanCoverage(
                            planId,
                            "Started",
                            revisionId,
                            1,
                            true,
                            true,
                            [],
                            0,
                            0,
                            0,
                            0
                        ),
                        [],
                        fixedNow,
                        false
                    )
                )
            );
        }

        public Task<CommandResult<UpdateBrewSessionMetadataResult>> UpdateSessionMetadataAsync(
            Guid ownerId,
            PreparedUpdateBrewSessionMetadata command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastMetadata = command;
            return Task.FromResult(
                CommandResult<UpdateBrewSessionMetadataResult>.Success(
                    new UpdateBrewSessionMetadataResult(
                        Guid.NewGuid(),
                        CreateDummyDetails("Brewing"),
                        command.ExpectedConcurrencyVersion + 1L,
                        fixedNow,
                        false
                    )
                )
            );
        }

        public Task<CommandResult<BrewSessionStepTransitionResult>> StartStepAsync(
            Guid ownerId,
            PreparedStartBrewSessionStep command,
            CancellationToken cancellationToken = default
        ) => throw new NotImplementedException();

        public Task<CommandResult<BrewSessionStepTransitionResult>> CompleteStepAsync(
            Guid ownerId,
            PreparedCompleteBrewSessionStep command,
            CancellationToken cancellationToken = default
        ) => throw new NotImplementedException();

        public Task<CommandResult<BrewSessionStepTransitionResult>> ReportTemperatureReachedAsync(
            Guid ownerId,
            PreparedReportBrewTemperatureReached command,
            CancellationToken cancellationToken = default
        ) => throw new NotImplementedException();

        public Task<CommandResult<BrewSessionStepTransitionResult>> CorrectStepTimingAsync(
            Guid ownerId,
            PreparedCorrectBrewSessionStepTiming command,
            CancellationToken cancellationToken = default
        ) => throw new NotImplementedException();

        private static BrewSessionDetails CreateDummyDetails(string status) =>
            new(
                new BrewSessionSummary(
                    sessionId,
                    planId,
                    revisionId,
                    "Pilsner",
                    status,
                    fixedNow,
                    null,
                    null,
                    fixedNow,
                    fixedNow,
                    null
                ),
                new BrewSessionFrozenPlanReference(planId, revisionId, 1, "Pilsner v1"),
                [],
                [],
                true,
                null,
                null
            );
    }
}
