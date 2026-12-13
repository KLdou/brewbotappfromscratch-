using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Commands;
using BrewBotApp.Application.BrewPlans.Models.Commands;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.Tests.BrewPlans;

public sealed class BrewPlanLifecycleCommandsTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid planId = Guid.Parse("22222222-2222-2222-2222-222222222201");
    private static readonly Guid revisionId = Guid.Parse("22222222-2222-2222-2222-222222222202");
    private static readonly Guid recipeVersionId = Guid.Parse(
        "22222222-2222-2222-2222-222222222203"
    );
    private static readonly DateTimeOffset fixedNow = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var repo = new LifecycleWriteRepoFake();
        var accessService = new CommandAccessService(new ActorFake(ownerId));

        Assert.Throws<ArgumentNullException>(() => new BrewPlanLifecycleCommands(null!, repo));
        Assert.Throws<ArgumentNullException>(() =>
            new BrewPlanLifecycleCommands(accessService, null!)
        );
    }

    [Fact]
    public async Task Commands_check_cancellation_and_authentication()
    {
        var repo = new LifecycleWriteRepoFake();
        var authed = CreateSut(ownerId, repo);
        var unauthed = CreateSut(Guid.Empty, repo);
        var viewer = CreateSut(ownerId, repo, canMutateDomain: false);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var scheduleCmd = new ScheduleBrewPlanCommand(
            "k1",
            planId,
            1L,
            "Date",
            new DateOnly(2026, 12, 15)
        );
        var confirmCmd = new ConfirmBrewPlanCommand("k2", planId, 1L);
        var cancelCmd = new CancelBrewPlanCommand("k3", planId, 1L);
        var retryCmd = new RetryBrewPlanCommand("k4", planId);
        var archiveCmd = new ArchiveBrewPlanCommand("k5", planId, 1L);

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.SchedulePlanAsync(scheduleCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.ConfirmPlanAsync(confirmCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.CancelPlanAsync(cancelCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.RetryPlanAsync(retryCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.ArchivePlanAsync(archiveCmd, cts.Token)
        );

        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.SchedulePlanAsync(scheduleCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.ConfirmPlanAsync(confirmCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.CancelPlanAsync(cancelCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.RetryPlanAsync(retryCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.ArchivePlanAsync(archiveCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await viewer.SchedulePlanAsync(scheduleCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await viewer.ConfirmPlanAsync(confirmCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await viewer.CancelPlanAsync(cancelCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await viewer.RetryPlanAsync(retryCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await viewer.ArchivePlanAsync(archiveCmd)).Error!.Kind
        );
        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task SchedulePlanAsync_validates_precision_fields_and_timezone_and_normalizes()
    {
        var repo = new LifecycleWriteRepoFake();
        var commands = CreateSut(ownerId, repo);

        // Invalid null command
        Assert.Equal("command", (await commands.SchedulePlanAsync(null!)).Error!.Field);

        // Invalid precision
        Assert.Equal(
            "SchedulePrecision",
            (
                await commands.SchedulePlanAsync(
                    new ScheduleBrewPlanCommand("k1", planId, 1L, "Hourly")
                )
            )
                .Error!
                .Field
        );

        // Unscheduled forbids date, instant, timezone
        Assert.Equal(
            "ScheduledOn",
            (
                await commands.SchedulePlanAsync(
                    new ScheduleBrewPlanCommand(
                        "k1",
                        planId,
                        1L,
                        "Unscheduled",
                        ScheduledOn: new DateOnly(2026, 12, 15)
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "ScheduledAt",
            (
                await commands.SchedulePlanAsync(
                    new ScheduleBrewPlanCommand(
                        "k1",
                        planId,
                        1L,
                        "Unscheduled",
                        ScheduledAt: fixedNow
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "ScheduleTimeZone",
            (
                await commands.SchedulePlanAsync(
                    new ScheduleBrewPlanCommand(
                        "k1",
                        planId,
                        1L,
                        "Unscheduled",
                        ScheduleTimeZone: "UTC"
                    )
                )
            )
                .Error!
                .Field
        );

        // Date requires ScheduledOn, forbids ScheduledAt, validates IANA timezone
        Assert.Equal(
            "ScheduledOn",
            (
                await commands.SchedulePlanAsync(
                    new ScheduleBrewPlanCommand("k1", planId, 1L, "Date")
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "ScheduledAt",
            (
                await commands.SchedulePlanAsync(
                    new ScheduleBrewPlanCommand(
                        "k1",
                        planId,
                        1L,
                        "Date",
                        ScheduledOn: new DateOnly(2026, 12, 15),
                        ScheduledAt: fixedNow
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "ScheduleTimeZone",
            (
                await commands.SchedulePlanAsync(
                    new ScheduleBrewPlanCommand(
                        "k1",
                        planId,
                        1L,
                        "Date",
                        ScheduledOn: new DateOnly(2026, 12, 15),
                        ScheduleTimeZone: "Not/A_Real_Zone"
                    )
                )
            )
                .Error!
                .Field
        );

        // Instant requires ScheduledAt
        Assert.Equal(
            "ScheduledAt",
            (
                await commands.SchedulePlanAsync(
                    new ScheduleBrewPlanCommand("k1", planId, 1L, "Instant")
                )
            )
                .Error!
                .Field
        );

        // Schedule boundary guards: IdempotencyKey, BrewPlanId, ExpectedConcurrencyVersion, ScheduleTimeZone length/whitespace
        Assert.Equal(
            "IdempotencyKey",
            (
                await commands.SchedulePlanAsync(
                    new ScheduleBrewPlanCommand("   ", planId, 1L, "Unscheduled")
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "BrewPlanId",
            (
                await commands.SchedulePlanAsync(
                    new ScheduleBrewPlanCommand("k1", Guid.Empty, 1L, "Unscheduled")
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "ExpectedConcurrencyVersion",
            (
                await commands.SchedulePlanAsync(
                    new ScheduleBrewPlanCommand("k1", planId, 0L, "Unscheduled")
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "ScheduleTimeZone",
            (
                await commands.SchedulePlanAsync(
                    new ScheduleBrewPlanCommand(
                        "k1",
                        planId,
                        1L,
                        "Date",
                        ScheduledOn: new DateOnly(2026, 12, 15),
                        ScheduleTimeZone: "   "
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "ScheduleTimeZone",
            (
                await commands.SchedulePlanAsync(
                    new ScheduleBrewPlanCommand(
                        "k1",
                        planId,
                        1L,
                        "Date",
                        ScheduledOn: new DateOnly(2026, 12, 15),
                        ScheduleTimeZone: new string('z', 101)
                    )
                )
            )
                .Error!
                .Field
        );

        Assert.Equal(0, repo.CallCount);

        // Valid Instant normalizes precision, UTC offset, and UTC literal timezone; sub-microsecond ticks & equivalent offsets hash identically
        var localTime = new DateTimeOffset(2026, 12, 15, 11, 0, 0, TimeSpan.FromHours(3)).AddTicks(
            5
        );
        var okRes = await commands.SchedulePlanAsync(
            new ScheduleBrewPlanCommand(
                "  k-sched  ",
                planId,
                2L,
                " instant ",
                ScheduledAt: localTime,
                ScheduleTimeZone: " utc "
            )
        );
        Assert.True(okRes.IsSuccess);
        Assert.NotNull(repo.LastSchedule);
        var hashInstant1 = repo.LastSchedule!.RequestHash;
        Assert.Equal("k-sched", repo.LastSchedule.IdempotencyKey);
        Assert.Equal("Instant", repo.LastSchedule.SchedulePrecision);
        Assert.Equal(localTime.ToUniversalTime(), repo.LastSchedule.ScheduledAt);
        Assert.Equal(TimeSpan.Zero, repo.LastSchedule.ScheduledAt!.Value.Offset);
        Assert.Equal("UTC", repo.LastSchedule.ScheduleTimeZone);
        Assert.Null(repo.LastSchedule.ScheduledOn);

        var okUtcEquiv = await commands.SchedulePlanAsync(
            new ScheduleBrewPlanCommand(
                "k-sched-2",
                planId,
                2L,
                "Instant",
                ScheduledAt: localTime.ToUniversalTime().AddTicks(-5),
                ScheduleTimeZone: "UTC"
            )
        );
        Assert.True(okUtcEquiv.IsSuccess);
        Assert.Equal(hashInstant1, repo.LastSchedule!.RequestHash);

        // Valid Date with IANA timezone + hash sensitivity
        var okDate = await commands.SchedulePlanAsync(
            new ScheduleBrewPlanCommand(
                "k-date",
                planId,
                2L,
                "date",
                ScheduledOn: new DateOnly(2026, 12, 20),
                ScheduleTimeZone: "  Europe/Minsk  "
            )
        );
        Assert.True(okDate.IsSuccess);
        Assert.Equal("Date", repo.LastSchedule!.SchedulePrecision);
        Assert.Equal("Europe/Minsk", repo.LastSchedule.ScheduleTimeZone);
        Assert.NotEqual(hashInstant1, repo.LastSchedule.RequestHash);

        // Valid Unscheduled
        var okUnsched = await commands.SchedulePlanAsync(
            new ScheduleBrewPlanCommand("k-unsched", planId, 2L, "unscheduled")
        );
        Assert.True(okUnsched.IsSuccess);
        Assert.Equal("Unscheduled", repo.LastSchedule!.SchedulePrecision);
        Assert.Null(repo.LastSchedule.ScheduledOn);
        Assert.Null(repo.LastSchedule.ScheduledAt);
        Assert.Null(repo.LastSchedule.ScheduleTimeZone);
        Assert.NotEqual(hashInstant1, repo.LastSchedule.RequestHash);
    }

    [Fact]
    public async Task Confirm_Cancel_Retry_Archive_validate_inputs_and_produce_deterministic_hashes()
    {
        var repo = new LifecycleWriteRepoFake();
        var commands = CreateSut(ownerId, repo);

        Assert.Equal("command", (await commands.ConfirmPlanAsync(null!)).Error!.Field);
        Assert.Equal(
            "IdempotencyKey",
            (await commands.ConfirmPlanAsync(new ConfirmBrewPlanCommand(" ", planId, 1L)))
                .Error!
                .Field
        );
        Assert.Equal(
            "BrewPlanId",
            (await commands.ConfirmPlanAsync(new ConfirmBrewPlanCommand("k1", Guid.Empty, 1L)))
                .Error!
                .Field
        );
        Assert.Equal(
            "ExpectedConcurrencyVersion",
            (await commands.ConfirmPlanAsync(new ConfirmBrewPlanCommand("k1", planId, 0L)))
                .Error!
                .Field
        );

        Assert.Equal("command", (await commands.CancelPlanAsync(null!)).Error!.Field);
        Assert.Equal(
            "IdempotencyKey",
            (await commands.CancelPlanAsync(new CancelBrewPlanCommand("", planId, 1L))).Error!.Field
        );
        Assert.Equal(
            "BrewPlanId",
            (await commands.CancelPlanAsync(new CancelBrewPlanCommand("k2", Guid.Empty, 1L)))
                .Error!
                .Field
        );
        Assert.Equal(
            "ExpectedConcurrencyVersion",
            (await commands.CancelPlanAsync(new CancelBrewPlanCommand("k2", planId, 0L)))
                .Error!
                .Field
        );
        Assert.Equal(
            "Reason",
            (
                await commands.CancelPlanAsync(
                    new CancelBrewPlanCommand("k2", planId, 1L, new string('x', 501))
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "Reason",
            (
                await commands.CancelPlanAsync(
                    new CancelBrewPlanCommand("k2", planId, 1L, "bad\0reason")
                )
            )
                .Error!
                .Field
        );

        Assert.Equal("command", (await commands.RetryPlanAsync(null!)).Error!.Field);
        Assert.Equal(
            "IdempotencyKey",
            (await commands.RetryPlanAsync(new RetryBrewPlanCommand(" ", planId))).Error!.Field
        );
        Assert.Equal(
            "SourceBrewPlanId",
            (await commands.RetryPlanAsync(new RetryBrewPlanCommand("k3", Guid.Empty))).Error!.Field
        );
        Assert.Equal(
            "Name",
            (await commands.RetryPlanAsync(new RetryBrewPlanCommand("k3", planId, Name: "   ")))
                .Error!
                .Field
        );
        Assert.Equal(
            "Name",
            (
                await commands.RetryPlanAsync(
                    new RetryBrewPlanCommand("k3", planId, Name: new string('a', 201))
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "Name",
            (
                await commands.RetryPlanAsync(
                    new RetryBrewPlanCommand("k3", planId, Name: "bad\0name")
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "Notes",
            (
                await commands.RetryPlanAsync(
                    new RetryBrewPlanCommand("k3", planId, Notes: new string('n', 4001))
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "Notes",
            (
                await commands.RetryPlanAsync(
                    new RetryBrewPlanCommand("k3", planId, Notes: "bad\0notes")
                )
            )
                .Error!
                .Field
        );

        Assert.Equal("command", (await commands.ArchivePlanAsync(null!)).Error!.Field);
        Assert.Equal(
            "IdempotencyKey",
            (await commands.ArchivePlanAsync(new ArchiveBrewPlanCommand(" ", planId, 1L)))
                .Error!
                .Field
        );
        Assert.Equal(
            "BrewPlanId",
            (await commands.ArchivePlanAsync(new ArchiveBrewPlanCommand("k4", Guid.Empty, 1L)))
                .Error!
                .Field
        );
        Assert.Equal(
            "ExpectedConcurrencyVersion",
            (await commands.ArchivePlanAsync(new ArchiveBrewPlanCommand("k4", planId, -1L)))
                .Error!
                .Field
        );

        Assert.Equal(0, repo.CallCount);

        var c1 = await commands.ConfirmPlanAsync(new ConfirmBrewPlanCommand("k-c1", planId, 3L));
        Assert.True(c1.IsSuccess);
        var confirmHash1 = repo.LastConfirm!.RequestHash;
        await commands.ConfirmPlanAsync(new ConfirmBrewPlanCommand("k-c2", planId, 4L));
        Assert.NotEqual(confirmHash1, repo.LastConfirm!.RequestHash);

        var x1 = await commands.CancelPlanAsync(
            new CancelBrewPlanCommand("k-x1", planId, 3L, "  Rain check  ")
        );
        Assert.True(x1.IsSuccess);
        Assert.Equal("Rain check", repo.LastCancel!.Reason);
        var cancelHash1 = repo.LastCancel.RequestHash;
        await commands.CancelPlanAsync(new CancelBrewPlanCommand("k-x2", planId, 3L, "   "));
        Assert.Null(repo.LastCancel!.Reason);
        Assert.NotEqual(cancelHash1, repo.LastCancel.RequestHash);

        var r1 = await commands.RetryPlanAsync(
            new RetryBrewPlanCommand(
                "k-r1",
                planId,
                Name: "  Retry Pilsner  ",
                Notes: "   ",
                AllowArchivedSource: true
            )
        );
        Assert.True(r1.IsSuccess);
        Assert.Equal("Retry Pilsner", repo.LastRetry!.Name);
        Assert.Null(repo.LastRetry.Notes);
        Assert.True(repo.LastRetry.AllowArchivedSource);
        var retryHash1 = repo.LastRetry.RequestHash;
        await commands.RetryPlanAsync(
            new RetryBrewPlanCommand(
                "k-r2",
                planId,
                Name: "Retry Pilsner",
                Notes: "Notes",
                AllowArchivedSource: false
            )
        );
        Assert.NotEqual(retryHash1, repo.LastRetry!.RequestHash);

        var a1 = await commands.ArchivePlanAsync(new ArchiveBrewPlanCommand("k-a1", planId, 5L));
        Assert.True(a1.IsSuccess);
        Assert.Equal(5L, repo.LastArchive!.ExpectedConcurrencyVersion);
        var archiveHash1 = repo.LastArchive.RequestHash;
        await commands.ArchivePlanAsync(new ArchiveBrewPlanCommand("k-a2", planId, 6L));
        Assert.NotEqual(archiveHash1, repo.LastArchive!.RequestHash);
    }

    private static BrewPlanLifecycleCommands CreateSut(
        Guid userId,
        LifecycleWriteRepoFake repo,
        bool canMutateDomain = true
    ) => new(new CommandAccessService(new ActorFake(userId, canMutateDomain)), repo);

    private sealed class ActorFake(Guid userId, bool canMutateDomain = true)
        : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain { get; } = canMutateDomain;
    }

    private sealed class LifecycleWriteRepoFake : IBrewPlanLifecycleWriteRepository
    {
        public int CallCount { get; private set; }
        public PreparedScheduleBrewPlan? LastSchedule { get; private set; }
        public PreparedConfirmBrewPlan? LastConfirm { get; private set; }
        public PreparedCancelBrewPlan? LastCancel { get; private set; }
        public PreparedRetryBrewPlan? LastRetry { get; private set; }
        public PreparedArchiveBrewPlan? LastArchive { get; private set; }

        public Task<CommandResult<ScheduleBrewPlanResult>> SchedulePlanAsync(
            Guid ownerId,
            PreparedScheduleBrewPlan command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastSchedule = command;
            return Task.FromResult(
                CommandResult<ScheduleBrewPlanResult>.Success(
                    new ScheduleBrewPlanResult(
                        Guid.NewGuid(),
                        CreateDummyDetails("Planned", command.ExpectedConcurrencyVersion + 1L),
                        fixedNow,
                        false
                    )
                )
            );
        }

        public Task<CommandResult<ConfirmBrewPlanResult>> ConfirmPlanAsync(
            Guid ownerId,
            PreparedConfirmBrewPlan command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastConfirm = command;
            return Task.FromResult(
                CommandResult<ConfirmBrewPlanResult>.Success(
                    new ConfirmBrewPlanResult(
                        Guid.NewGuid(),
                        CreateDummyDetails("Planned", command.ExpectedConcurrencyVersion + 1L),
                        new BrewPlanCoverage(
                            planId,
                            "Planned",
                            revisionId,
                            1,
                            true,
                            false,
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

        public Task<CommandResult<CancelBrewPlanResult>> CancelPlanAsync(
            Guid ownerId,
            PreparedCancelBrewPlan command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastCancel = command;
            return Task.FromResult(
                CommandResult<CancelBrewPlanResult>.Success(
                    new CancelBrewPlanResult(
                        Guid.NewGuid(),
                        CreateDummyDetails("Cancelled", command.ExpectedConcurrencyVersion + 1L),
                        [],
                        fixedNow,
                        false
                    )
                )
            );
        }

        public Task<CommandResult<RetryBrewPlanResult>> RetryPlanAsync(
            Guid ownerId,
            PreparedRetryBrewPlan command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastRetry = command;
            return Task.FromResult(
                CommandResult<RetryBrewPlanResult>.Success(
                    new RetryBrewPlanResult(
                        Guid.NewGuid(),
                        command.SourceBrewPlanId,
                        CreateDummyDetails("Draft", 1L),
                        new BrewPlanResources(
                            new BrewPlanResourceContext(
                                planId,
                                revisionId,
                                1,
                                recipeVersionId,
                                recipeVersionId,
                                true,
                                false
                            ),
                            [],
                            []
                        ),
                        [],
                        fixedNow,
                        false
                    )
                )
            );
        }

        public Task<CommandResult<ArchiveBrewPlanResult>> ArchivePlanAsync(
            Guid ownerId,
            PreparedArchiveBrewPlan command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastArchive = command;
            return Task.FromResult(
                CommandResult<ArchiveBrewPlanResult>.Success(
                    new ArchiveBrewPlanResult(
                        Guid.NewGuid(),
                        CreateDummyDetails(
                            "Cancelled",
                            command.ExpectedConcurrencyVersion + 1L,
                            fixedNow
                        ),
                        fixedNow,
                        false
                    )
                )
            );
        }

        private static BrewPlanDetails CreateDummyDetails(
            string status,
            long concurrencyVersion,
            DateTimeOffset? archivedAt = null
        ) =>
            new(
                new BrewPlanMetadata(
                    planId,
                    "Pilsner",
                    status,
                    recipeVersionId,
                    "Pilsner",
                    new BrewPlanSchedule("Unscheduled", null, null, null),
                    revisionId,
                    null,
                    null,
                    null,
                    concurrencyVersion,
                    null,
                    fixedNow,
                    fixedNow,
                    archivedAt
                ),
                new BrewPlanRevisionSummary(
                    revisionId,
                    1,
                    "Pilsner v1",
                    recipeVersionId,
                    fixedNow,
                    null,
                    new BrewPlanTargets(
                        25000m,
                        "IntoFermenter",
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null
                    ),
                    null
                ),
                true,
                false,
                [],
                [],
                null
            );
    }
}
