using System.Text.Json;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Notifications;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class SessionReminderWriteRepositoryTests
{
    private static readonly Guid ownerId = BrewSessionBoilStepTestData.OwnerId;
    private static readonly Guid otherOwnerId = BrewSessionBoilStepTestData.OtherOwnerId;
    private static readonly Guid sessionId = BrewSessionBoilStepTestData.SessionId;
    private static readonly Guid otherSessionId = BrewSessionBoilStepTestData.OtherSessionId;
    private static readonly Guid planId = BrewSessionBoilStepTestData.PlanId;
    private static readonly Guid planRevisionId = BrewSessionBoilStepTestData.PlanRevisionId;
    private static readonly Guid boilStepId = Guid.Parse("10000000-0000-0000-0000-000000000000");
    private static readonly Guid step1Id = BrewSessionBoilStepTestData.StepAId;
    private static readonly Guid step2Id = BrewSessionBoilStepTestData.StepBId;
    private static readonly Guid step3Id = BrewSessionBoilStepTestData.StepOtherId;
    private static readonly DateTimeOffset baseNow = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task DependencyInjection_registers_session_reminder_commands_and_repository_with_ValidateOnBuild()
    {
        var services = new ServiceCollection();
        services.AddBrewBotApplication();
        services.AddBrewBotPersistence(
            "Host=localhost;Database=brewbot_offline_di;Username=unused;Password=unused"
        );
        services.AddScoped<IApplicationActorContext>(_ => new FixedActor(ownerId, true));

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        await using var scope = provider.CreateAsyncScope();

        Assert.IsType<SessionReminderCommands>(
            scope.ServiceProvider.GetRequiredService<ISessionReminderCommands>()
        );
        Assert.IsType<SessionReminderWriteRepository>(
            scope.ServiceProvider.GetRequiredService<ISessionReminderWriteRepository>()
        );
    }

    [Fact]
    public async Task SetSessionRemindersAsync_toggles_independently_rejects_redundant_or_terminal_and_replays_stably()
    {
        var store = new BrewSessionBoilStepTestSession();
        var sessionRow = CreateSession(remindersEnabled: true, boilStepId: boilStepId);
        store.Sessions.Add(sessionRow);

        var capturedLocks = new List<long>();
        var repo = CreateRepository(store, capturedLocks);
        var service = CreateService(repo, ownerId);

        // Redundant write (already true) -> Conflict without mutation
        var redundant = await service.SetSessionRemindersAsync(
            new SetSessionRemindersCommand("toggle-redundant", sessionId, 4L, true)
        );
        Assert.False(redundant.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, redundant.Error!.Kind);
        Assert.Equal("RemindersEnabled", redundant.Error.Field);
        Assert.Empty(store.Operations);
        Assert.Equal(4L, sessionRow.ConcurrencyVersion);

        // Valid toggle true -> false
        capturedLocks.Clear();
        var disabled = await service.SetSessionRemindersAsync(
            new SetSessionRemindersCommand("toggle-off-1", sessionId, 4L, false)
        );
        Assert.True(disabled.IsSuccess);
        Assert.False(disabled.Value!.RemindersEnabled);
        Assert.Equal(5L, disabled.Value.SessionConcurrencyVersion);
        Assert.Equal(boilStepId, disabled.Value.BoilStepId);
        Assert.False(disabled.Value.WasReplayed);
        Assert.Single(store.Operations);
        Assert.Single(store.Audits);
        Assert.Single(store.Events);
        Assert.Equal(2, capturedLocks.Count);

        // Mutate session afterwards to Completed (terminal) and verify replay still returns stored result
        sessionRow.Status = "Completed";
        sessionRow.CompletedAt = baseNow.AddHours(1);
        sessionRow.RemindersEnabled = true;

        var replayed = await service.SetSessionRemindersAsync(
            new SetSessionRemindersCommand("toggle-off-1", sessionId, 4L, false)
        );
        Assert.True(replayed.IsSuccess);
        Assert.True(replayed.Value!.WasReplayed);
        Assert.False(replayed.Value.RemindersEnabled);
        Assert.Equal(5L, replayed.Value.SessionConcurrencyVersion);
        Assert.Equal(disabled.Value.OperationId, replayed.Value.OperationId);
        Assert.Equal(disabled.Value.CommittedAt, replayed.Value.CommittedAt);

        // Mismatched intent on same key -> Conflict
        var mismatch = await service.SetSessionRemindersAsync(
            new SetSessionRemindersCommand("toggle-off-1", sessionId, 4L, true)
        );
        Assert.False(mismatch.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, mismatch.Error!.Kind);
        Assert.Equal("IdempotencyKey", mismatch.Error.Field);

        // New write on terminal (Completed) session -> Conflict
        var terminal = await service.SetSessionRemindersAsync(
            new SetSessionRemindersCommand("toggle-terminal", sessionId, 5L, false)
        );
        Assert.False(terminal.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, terminal.Error!.Kind);
        Assert.Equal("BrewSessionId", terminal.Error.Field);
    }

    [Fact]
    public async Task ChangeReminderStepAsync_sets_replaces_and_clears_all_three_roles_while_preserving_boil_and_allowing_disabled_session()
    {
        var store = new BrewSessionBoilStepTestSession();
        var sessionRow = CreateSession(
            status: "Fermenting",
            remindersEnabled: false,
            boilStepId: boilStepId
        );
        store.Sessions.Add(sessionRow);
        store.Steps.AddRange([
            CreateStep(step1Id, kind: "Action", status: "Pending", version: 2L),
            CreateStep(step2Id, kind: "Heating", status: "Active", version: 3L),
            CreateStep(step3Id, kind: "Measurement", status: "Completed", version: 4L),
        ]);

        var repo = CreateRepository(store);
        var service = CreateService(repo, ownerId);

        // Set MashIn (non-Timed Action step in Pending, while reminders disabled)
        var setMashIn = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "set-mashin",
                sessionId,
                4L,
                SessionReminderStepRole.MashIn,
                SessionReminderStepAction.Set,
                step1Id,
                2L
            )
        );
        Assert.True(setMashIn.IsSuccess);
        Assert.Equal(5L, setMashIn.Value!.SessionConcurrencyVersion);
        Assert.False(setMashIn.Value.RemindersEnabled);
        Assert.Equal(boilStepId, setMashIn.Value.BoilStepId);
        Assert.Equal(step1Id, setMashIn.Value.MashInStepId);
        Assert.Null(setMashIn.Value.MashOutStepId);
        Assert.Null(setMashIn.Value.GravityCheckStepId);

        // Redundant Set on same MashIn step -> Conflict
        var redundantSet = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "set-mashin-dup",
                sessionId,
                5L,
                SessionReminderStepRole.MashIn,
                SessionReminderStepAction.Set,
                step1Id,
                2L
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, redundantSet.Error!.Kind);
        Assert.Equal("StepId", redundantSet.Error.Field);

        // Set MashOut and GravityCheck
        var setMashOut = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "set-mashout",
                sessionId,
                5L,
                SessionReminderStepRole.MashOut,
                SessionReminderStepAction.Set,
                step2Id,
                3L
            )
        );
        Assert.True(setMashOut.IsSuccess);
        Assert.Equal(step2Id, setMashOut.Value!.MashOutStepId);

        var setGravity = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "set-gravity",
                sessionId,
                6L,
                SessionReminderStepRole.GravityCheck,
                SessionReminderStepAction.Set,
                step3Id,
                4L
            )
        );
        Assert.True(setGravity.IsSuccess);
        Assert.Equal(step3Id, setGravity.Value!.GravityCheckStepId);
        Assert.Equal(step1Id, setGravity.Value.MashInStepId);
        Assert.Equal(step2Id, setGravity.Value.MashOutStepId);
        Assert.Equal(boilStepId, setGravity.Value.BoilStepId);

        // Replace MashIn with step2
        var replaceMashIn = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "replace-mashin",
                sessionId,
                7L,
                SessionReminderStepRole.MashIn,
                SessionReminderStepAction.Set,
                step2Id,
                3L
            )
        );
        Assert.True(replaceMashIn.IsSuccess);
        Assert.Equal(step2Id, replaceMashIn.Value!.MashInStepId);

        // Mark step2 as Skipped -> Clear must STILL succeed with matching ID and version
        store.Steps.Single(s => s.Id == step2Id).Status = "Skipped";
        var clearMashIn = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "clear-mashin",
                sessionId,
                8L,
                SessionReminderStepRole.MashIn,
                SessionReminderStepAction.Clear,
                step2Id,
                3L
            )
        );
        Assert.True(clearMashIn.IsSuccess);
        Assert.Null(clearMashIn.Value!.MashInStepId);
        Assert.Equal(step2Id, clearMashIn.Value.MashOutStepId);
        Assert.Equal(step3Id, clearMashIn.Value.GravityCheckStepId);
        Assert.Equal(boilStepId, clearMashIn.Value.BoilStepId);

        // Clear when already null -> Conflict
        var redundantClear = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "clear-mashin-again",
                sessionId,
                9L,
                SessionReminderStepRole.MashIn,
                SessionReminderStepAction.Clear,
                step2Id,
                3L
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, redundantClear.Error!.Kind);
        Assert.Equal("StepId", redundantClear.Error.Field);
    }

    [Fact]
    public async Task ChangeReminderStepAsync_enforces_owner_step_isolation_status_and_version_and_fails_closed_on_corrupted_replay()
    {
        var store = new BrewSessionBoilStepTestSession();
        var sessionRow = CreateSession(status: "Packaging", remindersEnabled: true);
        store.Sessions.Add(sessionRow);
        store.Steps.AddRange([
            CreateStep(step1Id, status: "Skipped", version: 2L),
            CreateStep(step2Id, status: "Pending", version: 2L, brewSessionId: otherSessionId),
            CreateStep(step3Id, status: "Pending", version: 2L, userId: otherOwnerId),
        ]);

        var repo = CreateRepository(store);
        var service = CreateService(repo, ownerId);

        // Other owner's session -> NotFound
        var otherOwnerService = CreateService(repo, otherOwnerId);
        var foreignSession = await otherOwnerService.SetSessionRemindersAsync(
            new SetSessionRemindersCommand("foreign-sess", sessionId, 4L, false)
        );
        Assert.Equal(CommandFailureKind.NotFound, foreignSession.Error!.Kind);
        Assert.Equal("BrewSessionId", foreignSession.Error.Field);

        // Step from another session -> NotFound
        var otherSessStep = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "other-sess-step",
                sessionId,
                4L,
                SessionReminderStepRole.MashIn,
                SessionReminderStepAction.Set,
                step2Id,
                2L
            )
        );
        Assert.Equal(CommandFailureKind.NotFound, otherSessStep.Error!.Kind);
        Assert.Equal("StepId", otherSessStep.Error.Field);

        // Step from another owner -> NotFound
        var otherOwnerStep = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "other-owner-step",
                sessionId,
                4L,
                SessionReminderStepRole.MashIn,
                SessionReminderStepAction.Set,
                step3Id,
                2L
            )
        );
        Assert.Equal(CommandFailureKind.NotFound, otherOwnerStep.Error!.Kind);
        Assert.Equal("StepId", otherOwnerStep.Error.Field);

        // Skipped step on Set -> Conflict
        var skippedSet = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "skipped-set",
                sessionId,
                4L,
                SessionReminderStepRole.MashIn,
                SessionReminderStepAction.Set,
                step1Id,
                2L
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, skippedSet.Error!.Kind);
        Assert.Equal("StepId", skippedSet.Error.Field);

        // Wrong step version -> Conflict
        var wrongStepVer = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "wrong-step-ver",
                sessionId,
                4L,
                SessionReminderStepRole.MashIn,
                SessionReminderStepAction.Set,
                step1Id,
                99L
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, wrongStepVer.Error!.Kind);
        Assert.Equal("ExpectedStepConcurrencyVersion", wrongStepVer.Error.Field);

        // Corrupt audit details on replay -> InvalidData
        var validToggle = await service.SetSessionRemindersAsync(
            new SetSessionRemindersCommand("corrupt-replay-key", sessionId, 4L, false)
        );
        Assert.True(validToggle.IsSuccess);
        store.Audits[0].Details = JsonDocument.Parse("{\"schemaVersion\":999}");

        var corruptedReplay = await service.SetSessionRemindersAsync(
            new SetSessionRemindersCommand("corrupt-replay-key", sessionId, 4L, false)
        );
        Assert.False(corruptedReplay.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, corruptedReplay.Error!.Kind);
        Assert.Equal("IdempotencyKey", corruptedReplay.Error.Field);
    }

    [Fact]
    public void Projection_queries_translate_to_scoped_relational_sql_without_joins_or_tracking()
    {
        using var db = new BrewBotDbContext(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql("Host=localhost;Database=sql_only;Username=unused;Password=unused")
                .Options
        );

        var opSql = SessionReminderWriteRepository
            .BuildExistingOperationQueryable(db.Set<DomainOperationRow>(), ownerId, "k-sql")
            .ToQueryString();
        Assert.Contains("domain_operation", opSql, StringComparison.Ordinal);
        Assert.Contains("user_id", opSql, StringComparison.Ordinal);
        Assert.Contains("idempotency_key", opSql, StringComparison.Ordinal);
        Assert.DoesNotContain("JOIN", opSql, StringComparison.OrdinalIgnoreCase);

        var stepSql = SessionReminderWriteRepository
            .BuildOwnedStepQueryable(db.Set<BrewSessionStepRow>(), ownerId, sessionId, step1Id)
            .ToQueryString();
        Assert.Contains("brew_session_step", stepSql, StringComparison.Ordinal);
        Assert.Contains("user_id", stepSql, StringComparison.Ordinal);
        Assert.Contains("brew_session_id", stepSql, StringComparison.Ordinal);
        Assert.DoesNotContain("JOIN", stepSql, StringComparison.OrdinalIgnoreCase);

        var auditSql = SessionReminderWriteRepository
            .BuildOperationAuditsQueryable(db.Set<DomainAuditRow>(), ownerId, Guid.NewGuid())
            .ToQueryString();
        Assert.Contains("domain_audit", auditSql, StringComparison.Ordinal);
        Assert.Contains("operation_id", auditSql, StringComparison.Ordinal);
        Assert.DoesNotContain("JOIN", auditSql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ChangeReminderStepAsync_replays_stably_after_subsequent_mutations_and_rejects_archived_or_concurrent_conflict()
    {
        var store = new BrewSessionBoilStepTestSession();
        var sessionRow = CreateSession(
            status: "Brewing",
            remindersEnabled: true,
            boilStepId: boilStepId
        );
        store.Sessions.Add(sessionRow);
        store.Steps.Add(CreateStep(step1Id, kind: "Timed", status: "Active", version: 2L));

        var repo = CreateRepository(store);
        var service = CreateService(repo, ownerId);

        var setRes = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "step-replay-1",
                sessionId,
                4L,
                SessionReminderStepRole.GravityCheck,
                SessionReminderStepAction.Set,
                step1Id,
                2L
            )
        );
        Assert.True(setRes.IsSuccess);
        Assert.Equal(5L, setRes.Value!.SessionConcurrencyVersion);
        Assert.Equal(step1Id, setRes.Value.GravityCheckStepId);
        Assert.Equal(boilStepId, setRes.Value.BoilStepId);
        Assert.Single(store.Audits);
        Assert.Equal("SessionReminderStepChanged", Assert.Single(store.Events).Kind);

        // Archive session afterwards -> new write rejected, replay still succeeds!
        sessionRow.ArchivedAt = baseNow.AddMinutes(5);
        sessionRow.GravityCheckStepId = null;

        var archivedWrite = await service.SetSessionRemindersAsync(
            new SetSessionRemindersCommand("archived-toggle", sessionId, 5L, false)
        );
        Assert.Equal(CommandFailureKind.Conflict, archivedWrite.Error!.Kind);
        Assert.Equal("BrewSessionId", archivedWrite.Error.Field);

        var replayed = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "step-replay-1",
                sessionId,
                4L,
                SessionReminderStepRole.GravityCheck,
                SessionReminderStepAction.Set,
                step1Id,
                2L
            )
        );
        Assert.True(replayed.IsSuccess);
        Assert.True(replayed.Value!.WasReplayed);
        Assert.Equal(step1Id, replayed.Value.GravityCheckStepId);
        Assert.Equal(setRes.Value.OperationId, replayed.Value.OperationId);

        // Concurrent version conflict on flush -> Conflict and clean rollback
        sessionRow.ArchivedAt = null;
        store.OnFlush = _ => throw new DbUpdateConcurrencyException("simulated conflict");
        var concurrentFail = await service.SetSessionRemindersAsync(
            new SetSessionRemindersCommand("concurrent-toggle", sessionId, 5L, false)
        );
        Assert.False(concurrentFail.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, concurrentFail.Error!.Kind);
        Assert.Equal("ExpectedSessionConcurrencyVersion", concurrentFail.Error.Field);
        Assert.Single(store.Operations);
    }

    [Fact]
    public async Task SetSessionRemindersAsync_maps_clean_idempotency_unique_violation_to_Conflict()
    {
        var store = new BrewSessionBoilStepTestSession();
        store.Sessions.Add(CreateSession(status: "Brewing", remindersEnabled: true));
        var pg = new PostgresException(
            "duplicate idempotency key",
            "ERROR",
            "ERROR",
            PostgresErrorCodes.UniqueViolation,
            constraintName: "uq_domain_operation_idempotency"
        );
        store.FlushFailureAt = 1;
        store.FlushFailure = new DbUpdateException("simulated unique conflict", pg);

        var repo = CreateRepository(store);
        var service = CreateService(repo, ownerId);

        var result = await service.SetSessionRemindersAsync(
            new SetSessionRemindersCommand("unique-clean-key", sessionId, 4L, false)
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, result.Error!.Kind);
        Assert.Equal("IdempotencyKey", result.Error.Field);
        Assert.Equal(1, store.RollbackCount);
        Assert.Empty(store.Operations);
    }

    [Fact]
    public async Task SetSessionRemindersAsync_rethrows_concurrency_failure_with_attached_rollback_cleanup_cause()
    {
        var store = new BrewSessionBoilStepTestSession();
        store.Sessions.Add(CreateSession(status: "Brewing", remindersEnabled: true));
        var original = new DbUpdateConcurrencyException("simulated conflict");
        var cleanup = new InvalidOperationException("simulated rollback failure");
        store.FlushFailureAt = 1;
        store.FlushFailure = original;
        store.RollbackFailure = cleanup;

        var repo = CreateRepository(store);
        var service = CreateService(repo, ownerId);

        var thrown = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            service.SetSessionRemindersAsync(
                new SetSessionRemindersCommand("concurrency-cleanup-key", sessionId, 4L, false)
            )
        );

        Assert.Same(original, thrown);
        Assert.True(EfUnitOfWork.HasCleanupFailure(thrown));
        Assert.Same(cleanup, thrown.Data[EfUnitOfWork.PersistenceCleanupFailureDataKey]);
        Assert.Equal(1, store.RollbackCount);
    }

    [Fact]
    public async Task ChangeReminderStepAsync_rethrows_unique_violation_with_attached_disposal_cleanup_cause()
    {
        var store = new BrewSessionBoilStepTestSession();
        store.Sessions.Add(CreateSession(status: "Brewing", remindersEnabled: true));
        store.Steps.Add(CreateStep(step1Id, kind: "Action", status: "Pending", version: 2L));
        var pg = new PostgresException(
            "duplicate idempotency key",
            "ERROR",
            "ERROR",
            PostgresErrorCodes.UniqueViolation,
            constraintName: "uq_domain_operation_idempotency"
        );
        var original = new DbUpdateException("simulated unique conflict", pg);
        var cleanup = new IOException("simulated disposal failure");
        store.FlushFailureAt = 1;
        store.FlushFailure = original;
        store.DisposeTransactionFailure = cleanup;

        var repo = CreateRepository(store);
        var service = CreateService(repo, ownerId);

        var thrown = await Assert.ThrowsAsync<DbUpdateException>(() =>
            service.ChangeReminderStepAsync(
                new ChangeSessionReminderStepCommand(
                    "unique-cleanup-key",
                    sessionId,
                    4L,
                    SessionReminderStepRole.GravityCheck,
                    SessionReminderStepAction.Set,
                    step1Id,
                    2L
                )
            )
        );

        Assert.Same(original, thrown);
        Assert.True(EfUnitOfWork.HasCleanupFailure(thrown));
        Assert.Same(cleanup, thrown.Data[EfUnitOfWork.PersistenceCleanupFailureDataKey]);
        Assert.Equal(1, store.RollbackCount);
    }

    [Fact]
    public async Task ChangeReminderStepAsync_replaces_and_clears_mash_out_and_gravity_check_with_exact_audit_event_and_operation_linkage()
    {
        var store = new BrewSessionBoilStepTestSession();
        var sessionRow = CreateSession(
            status: "Brewing",
            remindersEnabled: false,
            boilStepId: boilStepId
        );
        sessionRow.MashInStepId = step1Id;
        sessionRow.MashOutStepId = step1Id;
        sessionRow.GravityCheckStepId = step2Id;
        store.Sessions.Add(sessionRow);
        store.Steps.AddRange([
            CreateStep(step1Id, kind: "Action", status: "Pending", version: 2L),
            CreateStep(step2Id, kind: "Heating", status: "Active", version: 3L),
            CreateStep(step3Id, kind: "Measurement", status: "Completed", version: 4L),
        ]);

        var repo = CreateRepository(store);
        var service = CreateService(repo, ownerId);

        // Replace MashOut: step1 -> step2
        var replaceMashOut = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "replace-mashout",
                sessionId,
                4L,
                SessionReminderStepRole.MashOut,
                SessionReminderStepAction.Set,
                step2Id,
                3L
            )
        );
        Assert.True(replaceMashOut.IsSuccess);
        Assert.Equal(5L, replaceMashOut.Value!.SessionConcurrencyVersion);
        Assert.False(replaceMashOut.Value.RemindersEnabled);
        Assert.Equal(boilStepId, replaceMashOut.Value.BoilStepId);
        Assert.Equal(step1Id, replaceMashOut.Value.MashInStepId);
        Assert.Equal(step2Id, replaceMashOut.Value.MashOutStepId);
        Assert.Equal(step2Id, replaceMashOut.Value.GravityCheckStepId);

        AssertStepMutationEvidence(
            store,
            replaceMashOut.Value.OperationId,
            "MashOut",
            "Set",
            step2Id,
            expectedBefore: (false, boilStepId, step1Id, step1Id, step2Id),
            expectedAfter: (false, boilStepId, step1Id, step2Id, step2Id)
        );

        // Replace GravityCheck: step2 -> step3
        var replaceGravity = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "replace-gravity",
                sessionId,
                5L,
                SessionReminderStepRole.GravityCheck,
                SessionReminderStepAction.Set,
                step3Id,
                4L
            )
        );
        Assert.True(replaceGravity.IsSuccess);
        Assert.Equal(6L, replaceGravity.Value!.SessionConcurrencyVersion);
        Assert.Equal(boilStepId, replaceGravity.Value.BoilStepId);
        Assert.Equal(step1Id, replaceGravity.Value.MashInStepId);
        Assert.Equal(step2Id, replaceGravity.Value.MashOutStepId);
        Assert.Equal(step3Id, replaceGravity.Value.GravityCheckStepId);

        AssertStepMutationEvidence(
            store,
            replaceGravity.Value.OperationId,
            "GravityCheck",
            "Set",
            step3Id,
            expectedBefore: (false, boilStepId, step1Id, step2Id, step2Id),
            expectedAfter: (false, boilStepId, step1Id, step2Id, step3Id)
        );

        // Clear MashOut: step2 -> null
        var clearMashOut = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "clear-mashout",
                sessionId,
                6L,
                SessionReminderStepRole.MashOut,
                SessionReminderStepAction.Clear,
                step2Id,
                3L
            )
        );
        Assert.True(clearMashOut.IsSuccess);
        Assert.Equal(7L, clearMashOut.Value!.SessionConcurrencyVersion);
        Assert.False(clearMashOut.Value.RemindersEnabled);
        Assert.Equal(boilStepId, clearMashOut.Value.BoilStepId);
        Assert.Equal(step1Id, clearMashOut.Value.MashInStepId);
        Assert.Null(clearMashOut.Value.MashOutStepId);
        Assert.Equal(step3Id, clearMashOut.Value.GravityCheckStepId);

        AssertStepMutationEvidence(
            store,
            clearMashOut.Value.OperationId,
            "MashOut",
            "Clear",
            step2Id,
            expectedBefore: (false, boilStepId, step1Id, step2Id, step3Id),
            expectedAfter: (false, boilStepId, step1Id, null, step3Id)
        );

        // Clear GravityCheck: step3 -> null
        var clearGravity = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "clear-gravity",
                sessionId,
                7L,
                SessionReminderStepRole.GravityCheck,
                SessionReminderStepAction.Clear,
                step3Id,
                4L
            )
        );
        Assert.True(clearGravity.IsSuccess);
        Assert.Equal(8L, clearGravity.Value!.SessionConcurrencyVersion);
        Assert.False(clearGravity.Value.RemindersEnabled);
        Assert.Equal(boilStepId, clearGravity.Value.BoilStepId);
        Assert.Equal(step1Id, clearGravity.Value.MashInStepId);
        Assert.Null(clearGravity.Value.MashOutStepId);
        Assert.Null(clearGravity.Value.GravityCheckStepId);

        AssertStepMutationEvidence(
            store,
            clearGravity.Value.OperationId,
            "GravityCheck",
            "Clear",
            step3Id,
            expectedBefore: (false, boilStepId, step1Id, null, step3Id),
            expectedAfter: (false, boilStepId, step1Id, null, null)
        );

        // Replay of Clear after subsequent state mutations
        sessionRow.RemindersEnabled = true;
        sessionRow.GravityCheckStepId = step1Id;
        var opsBeforeReplay = store.Operations.Count;
        var auditsBeforeReplay = store.Audits.Count;
        var eventsBeforeReplay = store.Events.Count;

        var replayedClear = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "clear-gravity",
                sessionId,
                7L,
                SessionReminderStepRole.GravityCheck,
                SessionReminderStepAction.Clear,
                step3Id,
                4L
            )
        );
        Assert.True(replayedClear.IsSuccess);
        Assert.True(replayedClear.Value!.WasReplayed);
        Assert.Equal(clearGravity.Value.OperationId, replayedClear.Value.OperationId);
        Assert.Equal(8L, replayedClear.Value.SessionConcurrencyVersion);
        Assert.False(replayedClear.Value.RemindersEnabled);
        Assert.Equal(boilStepId, replayedClear.Value.BoilStepId);
        Assert.Equal(step1Id, replayedClear.Value.MashInStepId);
        Assert.Null(replayedClear.Value.MashOutStepId);
        Assert.Null(replayedClear.Value.GravityCheckStepId);
        Assert.Equal(opsBeforeReplay, store.Operations.Count);
        Assert.Equal(auditsBeforeReplay, store.Audits.Count);
        Assert.Equal(eventsBeforeReplay, store.Events.Count);
    }

    [Fact]
    public async Task ChangeReminderStepAsync_rejects_wrong_current_clear_stale_session_version_and_cancelled_set_but_allows_cancelled_clear()
    {
        var store = new BrewSessionBoilStepTestSession();
        var sessionRow = CreateSession(
            status: "Brewing",
            remindersEnabled: true,
            boilStepId: boilStepId
        );
        sessionRow.MashOutStepId = step1Id;
        sessionRow.GravityCheckStepId = step3Id;
        store.Sessions.Add(sessionRow);
        store.Steps.AddRange([
            CreateStep(step1Id, kind: "Action", status: "Pending", version: 2L),
            CreateStep(step2Id, kind: "Heating", status: "Active", version: 3L),
            CreateStep(step3Id, kind: "Measurement", status: "Cancelled", version: 4L),
        ]);

        var repo = CreateRepository(store);
        var service = CreateService(repo, ownerId);

        // Wrong-current Clear (MashOut is step1Id, attempting Clear with step2Id) -> Conflict, no writes
        var wrongCurrentClear = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "wrong-current-clear",
                sessionId,
                4L,
                SessionReminderStepRole.MashOut,
                SessionReminderStepAction.Clear,
                step2Id,
                3L
            )
        );
        Assert.False(wrongCurrentClear.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, wrongCurrentClear.Error!.Kind);
        Assert.Equal("StepId", wrongCurrentClear.Error.Field);
        Assert.Empty(store.Operations);
        Assert.Equal(step1Id, sessionRow.MashOutStepId);

        // Stale session version on step change -> Conflict, no writes
        var staleStep = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "stale-session-step",
                sessionId,
                3L,
                SessionReminderStepRole.MashIn,
                SessionReminderStepAction.Set,
                step1Id,
                2L
            )
        );
        Assert.False(staleStep.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, staleStep.Error!.Kind);
        Assert.Equal("ExpectedSessionConcurrencyVersion", staleStep.Error.Field);
        Assert.Empty(store.Operations);

        // Stale session version on toggle -> Conflict, no writes
        var staleToggle = await service.SetSessionRemindersAsync(
            new SetSessionRemindersCommand("stale-session-toggle", sessionId, 3L, false)
        );
        Assert.False(staleToggle.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, staleToggle.Error!.Kind);
        Assert.Equal("ExpectedSessionConcurrencyVersion", staleToggle.Error.Field);
        Assert.Empty(store.Operations);

        // Cancelled step Set -> Conflict, no writes
        var cancelledSet = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "cancelled-set",
                sessionId,
                4L,
                SessionReminderStepRole.MashIn,
                SessionReminderStepAction.Set,
                step3Id,
                4L
            )
        );
        Assert.False(cancelledSet.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, cancelledSet.Error!.Kind);
        Assert.Equal("StepId", cancelledSet.Error.Field);
        Assert.Empty(store.Operations);
        Assert.Null(sessionRow.MashInStepId);

        // Cancelled step Clear -> Success
        var cancelledClear = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "cancelled-clear",
                sessionId,
                4L,
                SessionReminderStepRole.GravityCheck,
                SessionReminderStepAction.Clear,
                step3Id,
                4L
            )
        );
        Assert.True(cancelledClear.IsSuccess);
        Assert.Equal(5L, cancelledClear.Value!.SessionConcurrencyVersion);
        Assert.Null(cancelledClear.Value.GravityCheckStepId);
        Assert.Equal(step1Id, cancelledClear.Value.MashOutStepId);
        Assert.Equal(boilStepId, cancelledClear.Value.BoilStepId);
        Assert.Single(store.Operations);
    }

    [Fact]
    public async Task ChangeReminderStepAsync_rejects_key_reuse_with_changed_intent_and_corrupted_step_audit_after_snapshot_without_writes()
    {
        var store = new BrewSessionBoilStepTestSession();
        var sessionRow = CreateSession(
            status: "Brewing",
            remindersEnabled: true,
            boilStepId: boilStepId
        );
        store.Sessions.Add(sessionRow);
        store.Steps.AddRange([
            CreateStep(step1Id, kind: "Action", status: "Pending", version: 2L),
            CreateStep(step2Id, kind: "Heating", status: "Active", version: 3L),
        ]);

        var repo = CreateRepository(store);
        var service = CreateService(repo, ownerId);

        var initialSet = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "step-reuse-key",
                sessionId,
                4L,
                SessionReminderStepRole.MashIn,
                SessionReminderStepAction.Set,
                step1Id,
                2L
            )
        );
        Assert.True(initialSet.IsSuccess);
        Assert.Single(store.Operations);
        Assert.Single(store.Audits);
        Assert.Single(store.Events);
        Assert.Equal(5L, sessionRow.ConcurrencyVersion);

        // Reuse same key with changed intent (different role/step) -> Conflict, no writes
        var reusedWithChangedIntent = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "step-reuse-key",
                sessionId,
                4L,
                SessionReminderStepRole.MashOut,
                SessionReminderStepAction.Set,
                step2Id,
                3L
            )
        );
        Assert.False(reusedWithChangedIntent.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, reusedWithChangedIntent.Error!.Kind);
        Assert.Equal("IdempotencyKey", reusedWithChangedIntent.Error.Field);
        Assert.Single(store.Operations);
        Assert.Single(store.Audits);
        Assert.Single(store.Events);
        Assert.Equal(5L, sessionRow.ConcurrencyVersion);
        Assert.Null(sessionRow.MashOutStepId);

        // Corrupt only the step audit 'after' snapshot -> InvalidData on replay, no writes
        var corruptedAfterJson = $$"""
            {
              "schemaVersion": 1,
              "brewSessionId": "{{sessionId:D}}",
              "expectedSessionConcurrencyVersion": 4,
              "sessionConcurrencyVersion": 5,
              "role": "MashIn",
              "action": "Set",
              "stepId": "{{step1Id:D}}",
              "expectedStepConcurrencyVersion": 2,
              "committedAt": "{{initialSet.Value!.CommittedAt.ToUniversalTime():O}}",
              "before": {
                "remindersEnabled": true,
                "boilStepId": "{{boilStepId:D}}",
                "mashInStepId": null,
                "mashOutStepId": null,
                "gravityCheckStepId": null
              },
              "after": {
                "remindersEnabled": true,
                "boilStepId": "{{boilStepId:D}}",
                "mashInStepId": null,
                "mashOutStepId": null,
                "gravityCheckStepId": null
              }
            }
            """;
        store.Audits[0].Details = JsonDocument.Parse(corruptedAfterJson);

        var corruptedReplay = await service.ChangeReminderStepAsync(
            new ChangeSessionReminderStepCommand(
                "step-reuse-key",
                sessionId,
                4L,
                SessionReminderStepRole.MashIn,
                SessionReminderStepAction.Set,
                step1Id,
                2L
            )
        );
        Assert.False(corruptedReplay.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, corruptedReplay.Error!.Kind);
        Assert.Equal("IdempotencyKey", corruptedReplay.Error.Field);
        Assert.Single(store.Operations);
        Assert.Single(store.Audits);
        Assert.Single(store.Events);
        Assert.Equal(5L, sessionRow.ConcurrencyVersion);
    }

    private static void AssertStepMutationEvidence(
        BrewSessionBoilStepTestSession store,
        Guid operationId,
        string expectedRole,
        string expectedAction,
        Guid expectedStepId,
        (
            bool RemindersEnabled,
            Guid? BoilStepId,
            Guid? MashInStepId,
            Guid? MashOutStepId,
            Guid? GravityCheckStepId
        ) expectedBefore,
        (
            bool RemindersEnabled,
            Guid? BoilStepId,
            Guid? MashInStepId,
            Guid? MashOutStepId,
            Guid? GravityCheckStepId
        ) expectedAfter
    )
    {
        var op = Assert.Single(store.Operations, o => o.Id == operationId);
        Assert.Equal("SessionReminderStepChange", op.Kind);
        Assert.Equal(sessionId, op.TargetSessionId);
        Assert.Equal("Committed", op.Status);

        var ev = Assert.Single(store.Events, e => e.OperationId == operationId);
        Assert.Equal("SessionReminderStepChanged", ev.Kind);
        Assert.Equal(sessionId, ev.BrewSessionId);
        Assert.Equal(expectedStepId, ev.StepId);

        var audit = Assert.Single(store.Audits, a => a.OperationId == operationId);
        Assert.Equal("BrewSession", audit.EntityKind);
        Assert.Equal(sessionId, audit.EntityId);
        Assert.Equal("SessionReminderStepChange", audit.Action);
        Assert.NotNull(audit.Details);

        var root = audit.Details!.RootElement;
        Assert.Equal(expectedRole, root.GetProperty("role").GetString());
        Assert.Equal(expectedAction, root.GetProperty("action").GetString());
        Assert.Equal(expectedStepId.ToString("D"), root.GetProperty("stepId").GetString());

        AssertSnapshot(root.GetProperty("before"), expectedBefore);
        AssertSnapshot(root.GetProperty("after"), expectedAfter);
    }

    private static void AssertSnapshot(
        JsonElement snapshot,
        (
            bool RemindersEnabled,
            Guid? BoilStepId,
            Guid? MashInStepId,
            Guid? MashOutStepId,
            Guid? GravityCheckStepId
        ) expected
    )
    {
        Assert.Equal(
            expected.RemindersEnabled,
            snapshot.GetProperty("remindersEnabled").GetBoolean()
        );
        AssertNullableGuid(snapshot.GetProperty("boilStepId"), expected.BoilStepId);
        AssertNullableGuid(snapshot.GetProperty("mashInStepId"), expected.MashInStepId);
        AssertNullableGuid(snapshot.GetProperty("mashOutStepId"), expected.MashOutStepId);
        AssertNullableGuid(snapshot.GetProperty("gravityCheckStepId"), expected.GravityCheckStepId);
    }

    private static void AssertNullableGuid(JsonElement element, Guid? expected)
    {
        if (expected is null)
        {
            Assert.Equal(JsonValueKind.Null, element.ValueKind);
        }
        else
        {
            Assert.Equal(expected.Value.ToString("D"), element.GetString());
        }
    }

    private static SessionReminderWriteRepository CreateRepository(
        BrewSessionBoilStepTestSession store,
        List<long>? capturedLocks = null
    )
    {
        var tp = new FixedClock(baseNow);
        var uow = new EfUnitOfWork(store, tp);
        var db = BrewSessionBoilStepTestData.CreateDummyDbContext(baseNow, capturedLocks);
        return new SessionReminderWriteRepository(uow, db, tp);
    }

    private static SessionReminderCommands CreateService(
        ISessionReminderWriteRepository repo,
        Guid actorOwnerId
    ) => new(new FixedAccessService(actorOwnerId), repo);

    private static BrewSessionRow CreateSession(
        string status = "Brewing",
        bool remindersEnabled = true,
        Guid? boilStepId = null
    ) =>
        new()
        {
            Id = sessionId,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            Status = status,
            StartedAt = baseNow.AddHours(-2),
            RemindersEnabled = remindersEnabled,
            BoilStepId = boilStepId,
            CreatedAt = baseNow.AddHours(-2),
            UpdatedAt = baseNow.AddHours(-1),
            ConcurrencyVersion = 4L,
        };

    private static BrewSessionStepRow CreateStep(
        Guid id,
        string kind = "Timed",
        string status = "Pending",
        long version = 1L,
        Guid? brewSessionId = null,
        Guid? userId = null
    ) =>
        new()
        {
            Id = id,
            UserId = userId ?? ownerId,
            BrewSessionId = brewSessionId ?? sessionId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            Kind = kind,
            NameSnapshot = "Step " + id.ToString("N")[..6],
            Position = 1,
            Status = status,
            CreatedAt = baseNow.AddHours(-2),
            UpdatedAt = baseNow.AddHours(-1),
            ConcurrencyVersion = version,
        };

    private sealed class FixedClock(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class FixedActor(Guid userId, bool canMutate) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;
        public bool CanMutateDomain { get; } = canMutate;
    }

    private sealed class FixedAccessService(Guid actorOwnerId) : ICommandAccessService
    {
        public (Guid UserId, CommandError? Error) CheckMutationAccess(
            CancellationToken cancellationToken = default
        ) => (actorOwnerId, null);
    }
}
