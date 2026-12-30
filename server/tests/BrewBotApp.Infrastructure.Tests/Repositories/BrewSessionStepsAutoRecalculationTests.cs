using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using BrewBotApp.BrewingCalculations.Volumes;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionStepsAutoRecalculationTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly Guid planId = Guid.Parse("77777777-7777-7777-7777-777777777701");
    private static readonly Guid planRevisionId = Guid.Parse(
        "66666666-6666-6666-6666-666666666601"
    );
    private static readonly Guid mashStepId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid heatStepId = Guid.Parse("10000000-0000-0000-0000-000000000002");
    private static readonly Guid boilStepId = Guid.Parse("10000000-0000-0000-0000-000000000003");
    private static readonly Guid planMashStepId = Guid.Parse(
        "20000000-0000-0000-0000-000000000001"
    );
    private static readonly Guid planHeatStepId = Guid.Parse(
        "20000000-0000-0000-0000-000000000002"
    );
    private static readonly Guid planBoilStepId = Guid.Parse(
        "20000000-0000-0000-0000-000000000003"
    );
    private static readonly DateTimeOffset baseNow = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly string validHash = new('a', 64);

    [Fact]
    public async Task StartStepAsync_skips_non_boil_step_and_atomically_recalculates_selected_boil_step_with_replay()
    {
        var session = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 4L,
            boilStepId: boilStepId
        );
        var forecastId = Guid.NewGuid();
        session.Calculations.Add(MakeForecastCalc(forecastId, 4L));
        session.Sessions[0].CurrentCalculationId = forecastId;

        session.Steps.Add(
            CreateStep(
                mashStepId,
                planMashStepId,
                "Mash 65C",
                position: 0,
                status: "Pending",
                concurrencyVersion: 1L
            )
        );
        session.Steps.Add(
            CreateStep(
                boilStepId,
                planBoilStepId,
                "Boil",
                position: 1,
                status: "Pending",
                concurrencyVersion: 1L
            )
        );

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        // 1. Non-boil step -> 0 new calcs, CurrentCalculationId unchanged
        var startMash = await repo.StartStepAsync(
            ownerId,
            new PreparedStartBrewSessionStep(
                "steps-start-mash",
                validHash,
                sessionId,
                mashStepId,
                4L,
                1L,
                baseNow.AddHours(-2),
                null
            )
        );
        Assert.True(startMash.IsSuccess, $"Unexpected error: {startMash.Error}");
        Assert.Equal(5L, startMash.Value!.SessionConcurrencyVersion);
        Assert.Equal(5L, session.Sessions[0].ConcurrencyVersion);
        Assert.Single(session.Calculations);
        Assert.Equal(forecastId, session.Sessions[0].CurrentCalculationId);

        // 2. Selected BoilStep -> new ActualResult (BoilStepStatus="Active", BoilStartedAt set, BoilEndedAt=null, Ibu=null), single ConcurrencyVersion+1, 0 extra audit rows
        var boilStart = baseNow.AddHours(-1);
        var boilStepVersionAfterMashCascade = session
            .Steps.Single(s => s.Id == boilStepId)
            .ConcurrencyVersion;
        Assert.Equal(2L, boilStepVersionAfterMashCascade);
        var startBoilCmd = new PreparedStartBrewSessionStep(
            "steps-start-boil",
            validHash,
            sessionId,
            boilStepId,
            5L,
            boilStepVersionAfterMashCascade,
            boilStart,
            null
        );
        var startBoil = await repo.StartStepAsync(ownerId, startBoilCmd);

        Assert.True(startBoil.IsSuccess, $"Unexpected error: {startBoil.Error}");
        Assert.Equal(6L, startBoil.Value!.SessionConcurrencyVersion);
        Assert.Equal(6L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(2, session.Calculations.Count);
        var calcId = session.Sessions[0].CurrentCalculationId!.Value;
        Assert.NotEqual(forecastId, calcId);
        var calc = session.Calculations.Single(c => c.Id == calcId);
        Assert.Equal("ActualResult", calc.Scope);
        Assert.Equal(6L, calc.SessionVersion);
        Assert.Equal(boilStepId, calc.BoilStepId);
        Assert.Equal(3L, calc.BoilStepVersion);
        Assert.Equal("Active", calc.BoilStepStatus);
        Assert.Equal(boilStart, calc.BoilStartedAt);
        Assert.Null(calc.BoilEndedAt);
        Assert.Null(calc.Ibu);
        Assert.Contains("BOIL_STEP_NOT_COMPLETED", calc.MissingInputCodes);
        var opAudits = session
            .Audits.Where(a => a.OperationId == startBoil.Value.OperationId)
            .ToList();
        Assert.Single(opAudits);

        // 3. Replay works without extra calculations or writes
        Assert.Equal(2, session.CommitCount);
        var commitsBeforeReplay = session.CommitCount;
        var flushesBeforeReplay = session.FlushCount;
        var rollbacksBeforeReplay = session.RollbackCount;
        var opsBeforeReplay = session.Operations.Count;
        var eventsBeforeReplay = session.Events.Count;
        var auditsBeforeReplay = session.Audits.Count;
        var replay = await repo.StartStepAsync(ownerId, startBoilCmd);
        Assert.True(replay.IsSuccess && replay.Value!.WasReplayed);
        Assert.Equal(startBoil.Value.OperationId, replay.Value.OperationId);
        Assert.Equal(2, session.Calculations.Count);
        Assert.Equal(opsBeforeReplay, session.Operations.Count);
        Assert.Equal(eventsBeforeReplay, session.Events.Count);
        Assert.Equal(auditsBeforeReplay, session.Audits.Count);
        Assert.Equal(flushesBeforeReplay, session.FlushCount);
        Assert.Equal(commitsBeforeReplay, session.CommitCount);
        Assert.Equal(rollbacksBeforeReplay + 1, session.RollbackCount);
        Assert.False(db.ChangeTracker.HasChanges());
        Assert.Equal(6L, session.Sessions[0].ConcurrencyVersion);
    }

    [Fact]
    public async Task CompleteStepAsync_recalculates_exact_Tinseth_IBU_for_selected_boil_step_and_clears_IBU_on_equal_timestamps()
    {
        var boilStart = baseNow.AddHours(-1);
        var boilEnd = baseNow;

        var session = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 4L,
            boilStepId: boilStepId,
            hopOccurredAt: boilStart
        );
        var forecastId = Guid.NewGuid();
        session.Calculations.Add(MakeForecastCalc(forecastId, 4L));
        session.Sessions[0].CurrentCalculationId = forecastId;

        session.Steps.Add(
            CreateStep(
                mashStepId,
                planMashStepId,
                "Mash 65C",
                position: 0,
                status: "Active",
                concurrencyVersion: 2L,
                actualStartAt: baseNow.AddHours(-2)
            )
        );
        session.Steps.Add(
            CreateStep(
                boilStepId,
                planBoilStepId,
                "Boil",
                position: 1,
                status: "Active",
                concurrencyVersion: 2L,
                actualStartAt: boilStart
            )
        );

        var repo = CreateRealRepo(session);

        // 1. Non-boil step -> 0 new calcs
        var compMash = await repo.CompleteStepAsync(
            ownerId,
            new PreparedCompleteBrewSessionStep(
                "steps-comp-mash",
                validHash,
                sessionId,
                mashStepId,
                4L,
                2L,
                boilStart,
                null,
                null
            )
        );
        Assert.True(compMash.IsSuccess, $"Unexpected error: {compMash.Error}");
        Assert.Single(session.Calculations);
        Assert.Equal(forecastId, session.Sessions[0].CurrentCalculationId);

        // 2. Selected BoilStep (ActualStartAt < ActualEndAt, 60m) -> exact Tinseth IBU = 41.52m, updated BoilStepVersion
        var compBoil = await repo.CompleteStepAsync(
            ownerId,
            new PreparedCompleteBrewSessionStep(
                "steps-comp-boil",
                validHash,
                sessionId,
                boilStepId,
                5L,
                2L,
                boilEnd,
                null,
                null
            )
        );
        Assert.True(compBoil.IsSuccess, $"Unexpected error: {compBoil.Error}");
        Assert.Equal(6L, compBoil.Value!.SessionConcurrencyVersion);
        Assert.Equal(6L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(2, session.Calculations.Count);
        var calc = session.Calculations.Single(c =>
            c.Id == session.Sessions[0].CurrentCalculationId
        );
        Assert.Equal("ActualResult", calc.Scope);
        Assert.Equal(41.52m, calc.Ibu);
        Assert.Equal(5.32m, calc.AbvPercent);
        Assert.Equal(boilStepId, calc.BoilStepId);
        Assert.Equal(3L, calc.BoilStepVersion);
        Assert.Equal("Completed", calc.BoilStepStatus);
        Assert.Equal(boilStart, calc.BoilStartedAt);
        Assert.Equal(boilEnd, calc.BoilEndedAt);
        Assert.Single(session.Audits, a => a.OperationId == compBoil.Value.OperationId);

        // 3. Equal-timestamp completion (ActualStartAt == ActualEndAt) -> new ActualResult with Ibu = null and BOIL_STEP_DURATION_NOT_POSITIVE
        var equalSession = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 1L,
            boilStepId: boilStepId,
            hopOccurredAt: baseNow
        );
        equalSession.Steps.Add(
            CreateStep(
                boilStepId,
                planBoilStepId,
                "Boil",
                position: 0,
                status: "Pending",
                concurrencyVersion: 1L
            )
        );
        var equalRepo = CreateRealRepo(equalSession);
        var compEqual = await equalRepo.CompleteStepAsync(
            ownerId,
            new PreparedCompleteBrewSessionStep(
                "steps-comp-equal",
                validHash,
                sessionId,
                boilStepId,
                1L,
                1L,
                baseNow,
                baseNow,
                null
            )
        );
        Assert.True(compEqual.IsSuccess, $"Unexpected error: {compEqual.Error}");
        var eqCalc = Assert.Single(equalSession.Calculations);
        Assert.Equal(equalSession.Sessions[0].CurrentCalculationId, eqCalc.Id);
        Assert.Null(eqCalc.Ibu);
        Assert.Contains("BOIL_STEP_DURATION_NOT_POSITIVE", eqCalc.MissingInputCodes);
    }

    [Fact]
    public async Task CompleteStep_command_uses_saved_active_start_replays_and_validates_effective_start_for_pending()
    {
        var savedStart = baseNow;
        var suppliedRedundantStart = baseNow.AddMinutes(30);
        var endAt = baseNow.AddMinutes(20);
        var activeSession = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 1L,
            boilStepId: null
        );
        activeSession.Steps.Add(
            CreateStep(
                mashStepId,
                planMashStepId,
                "Mash",
                position: 0,
                status: "Active",
                concurrencyVersion: 1L,
                actualStartAt: savedStart
            )
        );
        var activeRepo = CreateRealRepo(activeSession);
        var activeCommands = CreateStepCommands(activeRepo);
        var activeCommand = new CompleteBrewSessionStepCommand(
            "steps-active-ignored-start",
            sessionId,
            mashStepId,
            1L,
            1L,
            endAt,
            suppliedRedundantStart
        );

        var activeResult = await activeCommands.CompleteStepAsync(activeCommand);
        Assert.True(activeResult.IsSuccess, $"Active completion failed: {activeResult.Error}");
        Assert.False(activeResult.Value!.WasReplayed);
        Assert.Equal(savedStart, activeResult.Value.UpdatedStep.ActualStartAt);
        Assert.Equal(endAt, activeResult.Value.UpdatedStep.ActualEndAt);
        Assert.Equal(2L, activeSession.Sessions[0].ConcurrencyVersion);
        Assert.Equal(2L, activeSession.Steps.Single(s => s.Id == mashStepId).ConcurrencyVersion);

        var replay = await activeCommands.CompleteStepAsync(activeCommand);
        Assert.True(replay.IsSuccess, $"Active replay failed: {replay.Error}");
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(activeResult.Value.OperationId, replay.Value.OperationId);
        Assert.Equal(2L, activeSession.Sessions[0].ConcurrencyVersion);
        Assert.Single(activeSession.Audits, a => a.OperationId == activeResult.Value.OperationId);

        var pendingSession = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 1L,
            boilStepId: null
        );
        pendingSession.Steps.Add(
            CreateStep(
                mashStepId,
                planMashStepId,
                "Mash",
                position: 0,
                status: "Pending",
                concurrencyVersion: 1L
            )
        );
        var pendingRepo = CreateRealRepo(pendingSession);
        var pendingCommands = CreateStepCommands(pendingRepo);
        var pendingConflict = await pendingCommands.CompleteStepAsync(
            new CompleteBrewSessionStepCommand(
                "steps-pending-invalid-order",
                sessionId,
                mashStepId,
                1L,
                1L,
                endAt,
                suppliedRedundantStart
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, pendingConflict.Error?.Kind);
        Assert.Equal("OccurredAt", pendingConflict.Error?.Field);
        Assert.Equal(1L, pendingSession.Sessions[0].ConcurrencyVersion);
        Assert.Equal("Pending", pendingSession.Steps.Single(s => s.Id == mashStepId).Status);
        Assert.Empty(pendingSession.Audits);

        var pendingFutureSession = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 1L,
            boilStepId: null
        );
        pendingFutureSession.Steps.Add(
            CreateStep(
                mashStepId,
                planMashStepId,
                "Mash",
                position: 0,
                status: "Pending",
                concurrencyVersion: 1L
            )
        );
        var pendingFutureCommands = CreateStepCommands(CreateRealRepo(pendingFutureSession));
        var pendingFutureStart = await pendingFutureCommands.CompleteStepAsync(
            new CompleteBrewSessionStepCommand(
                "steps-pending-future-start",
                sessionId,
                mashStepId,
                1L,
                1L,
                ActualStartAt: suppliedRedundantStart
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, pendingFutureStart.Error?.Kind);
        Assert.Equal("ActualStartAt", pendingFutureStart.Error?.Field);
        Assert.Equal(1L, pendingFutureSession.Sessions[0].ConcurrencyVersion);
        Assert.Empty(pendingFutureSession.Audits);

        var endBeforeSavedStartSession = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 1L,
            boilStepId: null
        );
        endBeforeSavedStartSession.Steps.Add(
            CreateStep(
                mashStepId,
                planMashStepId,
                "Mash",
                position: 0,
                status: "Active",
                concurrencyVersion: 1L,
                actualStartAt: savedStart
            )
        );
        var endBeforeSavedStartCommands = CreateStepCommands(
            CreateRealRepo(endBeforeSavedStartSession)
        );
        var endBeforeSavedStart = await endBeforeSavedStartCommands.CompleteStepAsync(
            new CompleteBrewSessionStepCommand(
                "steps-end-before-saved-start",
                sessionId,
                mashStepId,
                1L,
                1L,
                savedStart.AddMinutes(-1),
                savedStart.AddMinutes(-30)
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, endBeforeSavedStart.Error?.Kind);
        Assert.Equal("OccurredAt", endBeforeSavedStart.Error?.Field);
        Assert.Equal(1L, endBeforeSavedStartSession.Sessions[0].ConcurrencyVersion);
        Assert.Empty(endBeforeSavedStartSession.Audits);
    }

    [Fact]
    public async Task CompleteStep_rejects_only_a_newly_inverted_estimated_interval_and_allows_equality()
    {
        var effectiveStart = baseNow.AddHours(-1);
        var invertedSession = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 1L,
            boilStepId: null
        );
        var invertedStep = CreateStep(
            mashStepId,
            planMashStepId,
            "Mash",
            position: 0,
            status: "Active",
            concurrencyVersion: 1L,
            actualStartAt: effectiveStart
        );
        invertedStep.EstimatedStartAt = null;
        invertedStep.EstimatedEndAt = effectiveStart.AddMinutes(-10);
        invertedSession.Steps.Add(invertedStep);

        var invertedRepo = CreateRealRepo(invertedSession);
        var invertedCommands = CreateStepCommands(invertedRepo);
        var invalid = await invertedCommands.CompleteStepAsync(
            new CompleteBrewSessionStepCommand(
                "steps-new-inverted-estimate",
                sessionId,
                mashStepId,
                1L,
                1L,
                effectiveStart.AddMinutes(10)
            )
        );

        Assert.Equal(CommandFailureKind.InvalidData, invalid.Error?.Kind);
        Assert.Equal("EstimatedEndAt", invalid.Error?.Field);
        Assert.Equal(0, invertedSession.FlushCount);
        Assert.Equal(0, invertedSession.CommitCount);
        Assert.Equal(1, invertedSession.RollbackCount);
        Assert.Equal(1L, invertedSession.Sessions[0].ConcurrencyVersion);
        Assert.Equal("Active", invertedStep.Status);
        Assert.Equal(effectiveStart, invertedStep.ActualStartAt);
        Assert.Null(invertedStep.ActualEndAt);
        Assert.Null(invertedStep.EstimatedStartAt);
        Assert.Equal(effectiveStart.AddMinutes(-10), invertedStep.EstimatedEndAt);
        Assert.Empty(invertedSession.Operations);
        Assert.Empty(invertedSession.Audits);

        var equalSession = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 1L,
            boilStepId: null
        );
        var equalStep = CreateStep(
            mashStepId,
            planMashStepId,
            "Mash",
            position: 0,
            status: "Active",
            concurrencyVersion: 1L,
            actualStartAt: effectiveStart
        );
        equalStep.EstimatedStartAt = null;
        equalStep.EstimatedEndAt = effectiveStart;
        equalSession.Steps.Add(equalStep);
        var equalResult = await CreateStepCommands(CreateRealRepo(equalSession))
            .CompleteStepAsync(
                new CompleteBrewSessionStepCommand(
                    "steps-equal-estimate",
                    sessionId,
                    mashStepId,
                    1L,
                    1L,
                    effectiveStart
                )
            );

        Assert.True(equalResult.IsSuccess, $"Equality should remain valid: {equalResult.Error}");
        Assert.Equal(effectiveStart, equalResult.Value!.UpdatedStep.EstimatedStartAt);
        Assert.Equal(effectiveStart, equalResult.Value.UpdatedStep.EstimatedEndAt);
    }

    [Fact]
    public async Task ReportTemperatureReached_rejects_newly_inverted_estimated_interval_but_allows_equality()
    {
        var effectiveStart = baseNow.AddHours(-1);
        var invalidSession = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 1L,
            boilStepId: null
        );
        var invalidStep = CreateStep(
            mashStepId,
            planMashStepId,
            "Mash",
            position: 0,
            status: "Active",
            concurrencyVersion: 1L,
            actualStartAt: effectiveStart
        );
        invalidStep.EstimatedStartAt = null;
        invalidStep.EstimatedEndAt = effectiveStart.AddMinutes(-10);
        invalidSession.Steps.Add(invalidStep);
        var invalidCommands = CreateStepCommands(CreateRealRepo(invalidSession));
        var rejected = await invalidCommands.ReportTemperatureReachedAsync(
            new ReportBrewTemperatureReachedCommand(
                "steps-temp-new-inverted-estimate",
                sessionId,
                mashStepId,
                1L,
                1L,
                effectiveStart,
                ReportedTemperatureC: 100m,
                AutoStartNextStep: false
            )
        );

        Assert.Equal(CommandFailureKind.InvalidData, rejected.Error?.Kind);
        Assert.Equal("EstimatedEndAt", rejected.Error?.Field);
        Assert.Equal(0, invalidSession.FlushCount);
        Assert.Equal(0, invalidSession.CommitCount);
        Assert.Equal(1, invalidSession.RollbackCount);
        Assert.Equal(1L, invalidSession.Sessions[0].ConcurrencyVersion);
        Assert.Equal("Active", invalidStep.Status);
        Assert.Equal(effectiveStart, invalidStep.ActualStartAt);
        Assert.Null(invalidStep.ActualEndAt);
        Assert.Null(invalidStep.EstimatedStartAt);
        Assert.Equal(effectiveStart.AddMinutes(-10), invalidStep.EstimatedEndAt);
        Assert.Empty(invalidSession.Operations);
        Assert.Empty(invalidSession.Audits);
        Assert.Empty(invalidSession.Events);

        var equalSession = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 1L,
            boilStepId: null
        );
        var equalStep = CreateStep(
            mashStepId,
            planMashStepId,
            "Mash",
            position: 0,
            status: "Active",
            concurrencyVersion: 1L,
            actualStartAt: effectiveStart
        );
        equalStep.EstimatedStartAt = null;
        equalStep.EstimatedEndAt = effectiveStart;
        equalSession.Steps.Add(equalStep);
        var accepted = await CreateStepCommands(CreateRealRepo(equalSession))
            .ReportTemperatureReachedAsync(
                new ReportBrewTemperatureReachedCommand(
                    "steps-temp-equal-estimate",
                    sessionId,
                    mashStepId,
                    1L,
                    1L,
                    effectiveStart,
                    ReportedTemperatureC: 100m,
                    AutoStartNextStep: false
                )
            );

        Assert.True(accepted.IsSuccess, $"Equality should remain valid: {accepted.Error}");
        Assert.Equal(mashStepId, accepted.Value!.UpdatedStep.StepId);
        Assert.Equal("Completed", accepted.Value.UpdatedStep.Status);
        Assert.Equal(effectiveStart, accepted.Value.UpdatedStep.EstimatedStartAt);
        Assert.Equal(effectiveStart, accepted.Value.UpdatedStep.EstimatedEndAt);
    }

    [Fact]
    public async Task ReportTemperatureReachedAsync_only_recalculates_when_AutoStartNextStep_starts_selected_boil_step()
    {
        // 1. AutoStartNextStep = false (even when next sibling is BoilStep) -> 0 new calcs
        var s1 = CreateStandardSession("Brewing", 1L, boilStepId: boilStepId);
        var forecast1 = Guid.NewGuid();
        s1.Calculations.Add(MakeForecastCalc(forecast1, 1L));
        s1.Sessions[0].CurrentCalculationId = forecast1;
        s1.Steps.Add(
            CreateStep(
                heatStepId,
                planHeatStepId,
                "Heat to Boil",
                position: 0,
                status: "Active",
                concurrencyVersion: 1L,
                actualStartAt: baseNow.AddMinutes(-20)
            )
        );
        s1.Steps.Add(
            CreateStep(
                boilStepId,
                planBoilStepId,
                "Boil",
                position: 1,
                status: "Pending",
                concurrencyVersion: 1L
            )
        );
        var repo1 = CreateRealRepo(s1);
        var noAuto = await repo1.ReportTemperatureReachedAsync(
            ownerId,
            new PreparedReportBrewTemperatureReached(
                "temp-no-auto",
                validHash,
                sessionId,
                heatStepId,
                1L,
                1L,
                baseNow.AddMinutes(-5),
                100m,
                AutoStartNextStep: false,
                Notes: null
            )
        );
        Assert.True(noAuto.IsSuccess);
        Assert.Single(s1.Calculations);
        Assert.Equal(forecast1, s1.Sessions[0].CurrentCalculationId);

        // 2. AutoStartNextStep = true starting non-boil next sibling -> 0 new calcs
        var s2 = CreateStandardSession("Brewing", 1L, boilStepId: boilStepId);
        var forecast2 = Guid.NewGuid();
        s2.Calculations.Add(MakeForecastCalc(forecast2, 1L));
        s2.Sessions[0].CurrentCalculationId = forecast2;
        s2.Steps.Add(
            CreateStep(
                heatStepId,
                planHeatStepId,
                "Heat to Mash",
                position: 0,
                status: "Active",
                concurrencyVersion: 1L,
                actualStartAt: baseNow.AddMinutes(-20)
            )
        );
        s2.Steps.Add(
            CreateStep(
                mashStepId,
                planMashStepId,
                "Mash 65C",
                position: 1,
                status: "Pending",
                concurrencyVersion: 1L
            )
        );
        s2.Steps.Add(
            CreateStep(
                boilStepId,
                planBoilStepId,
                "Boil",
                position: 2,
                status: "Pending",
                concurrencyVersion: 1L
            )
        );
        var repo2 = CreateRealRepo(s2);
        var autoNonBoil = await repo2.ReportTemperatureReachedAsync(
            ownerId,
            new PreparedReportBrewTemperatureReached(
                "temp-auto-nonboil",
                validHash,
                sessionId,
                heatStepId,
                1L,
                1L,
                baseNow.AddMinutes(-5),
                65m,
                AutoStartNextStep: true,
                Notes: null
            )
        );
        Assert.True(autoNonBoil.IsSuccess);
        Assert.Single(s2.Calculations);
        Assert.Equal(forecast2, s2.Sessions[0].CurrentCalculationId);

        // 3. AutoStartNextStep = true starting session.BoilStepId -> triggers auto-recalculation
        var reachedAt = baseNow.AddMinutes(-2);
        var s3 = CreateStandardSession("Brewing", 1L, boilStepId: boilStepId);
        s3.Steps.Add(
            CreateStep(
                heatStepId,
                planHeatStepId,
                "Heat to Boil",
                position: 0,
                status: "Active",
                concurrencyVersion: 1L,
                actualStartAt: baseNow.AddMinutes(-20)
            )
        );
        s3.Steps.Add(
            CreateStep(
                boilStepId,
                planBoilStepId,
                "Boil",
                position: 1,
                status: "Pending",
                concurrencyVersion: 1L
            )
        );
        var repo3 = CreateRealRepo(s3);
        var autoBoil = await repo3.ReportTemperatureReachedAsync(
            ownerId,
            new PreparedReportBrewTemperatureReached(
                "temp-auto-boil",
                validHash,
                sessionId,
                heatStepId,
                1L,
                1L,
                reachedAt,
                100m,
                AutoStartNextStep: true,
                Notes: null
            )
        );
        Assert.True(autoBoil.IsSuccess, $"Unexpected error: {autoBoil.Error}");
        Assert.Equal(2L, s3.Sessions[0].ConcurrencyVersion);
        var calc3 = Assert.Single(s3.Calculations);
        Assert.Equal(s3.Sessions[0].CurrentCalculationId, calc3.Id);
        Assert.Equal("ActualResult", calc3.Scope);
        Assert.Equal(boilStepId, calc3.BoilStepId);
        Assert.Equal("Active", calc3.BoilStepStatus);
        Assert.Equal(reachedAt, calc3.BoilStartedAt);
        Assert.Null(calc3.BoilEndedAt);
    }

    [Fact]
    public async Task CorrectStepTimingAsync_recalculates_on_Brewing_and_Completed_preserving_history_and_clears_pointer_on_Cancelled()
    {
        var boilStart = new DateTimeOffset(2026, 12, 21, 11, 0, 0, TimeSpan.Zero);
        var hopAt = new DateTimeOffset(2026, 12, 21, 11, 10, 0, TimeSpan.Zero);
        var initialEnd = new DateTimeOffset(2026, 12, 21, 11, 30, 0, TimeSpan.Zero);
        var extendedEnd = new DateTimeOffset(2026, 12, 21, 11, 40, 0, TimeSpan.Zero);
        var completedExtendedEnd = new DateTimeOffset(2026, 12, 21, 12, 10, 0, TimeSpan.Zero);

        var session = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 4L,
            boilStepId: boilStepId,
            hopOccurredAt: hopAt
        );
        session.Steps.Add(
            CreateStep(
                mashStepId,
                planMashStepId,
                "Mash 65C",
                position: 0,
                status: "Completed",
                concurrencyVersion: 2L,
                actualStartAt: boilStart.AddHours(-1),
                actualEndAt: boilStart
            )
        );
        session.Steps.Add(
            CreateStep(
                boilStepId,
                planBoilStepId,
                "Boil",
                position: 1,
                status: "Active",
                concurrencyVersion: 2L,
                actualStartAt: boilStart
            )
        );
        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        // Complete boil at 11:30 -> 20 min boil for hop added at 11:10
        var compBoil = await repo.CompleteStepAsync(
            ownerId,
            new PreparedCompleteBrewSessionStep(
                "corr-comp-boil",
                validHash,
                sessionId,
                boilStepId,
                4L,
                2L,
                initialEnd,
                null,
                null
            )
        );
        Assert.True(compBoil.IsSuccess);
        var calc1Id = session.Sessions[0].CurrentCalculationId!.Value;
        var calc1 = session.Calculations.Single(c => c.Id == calc1Id);
        var calc1UsageInputs = session
            .CalculationUsageInputs.Where(u => u.CalculationId == calc1Id)
            .ToList();
        Assert.Single(calc1UsageInputs);
        var calc1InitialIbu = calc1.Ibu!.Value;

        // 1. Non-boil step timing correction -> 0 new calcs
        var corrMash = await repo.CorrectStepTimingAsync(
            ownerId,
            new PreparedCorrectBrewSessionStepTiming(
                "corr-mash",
                validHash,
                sessionId,
                mashStepId,
                5L,
                2L,
                BrewSessionFieldPatch<DateTimeOffset>.Of(boilStart.AddMinutes(-55)),
                default,
                "Slight mash shift"
            )
        );
        Assert.True(corrMash.IsSuccess);
        Assert.Single(session.Calculations);
        Assert.Equal(calc1Id, session.Sessions[0].CurrentCalculationId);

        // 2. Selected BoilStep on Brewing session: extend ActualEndAt 11:30 -> 11:40 (20m -> 30m boil) -> higher IBU, prior calc & inputs preserved
        var corrBrewing = await repo.CorrectStepTimingAsync(
            ownerId,
            new PreparedCorrectBrewSessionStepTiming(
                "corr-boil-brewing",
                validHash,
                sessionId,
                boilStepId,
                6L,
                3L,
                default,
                BrewSessionFieldPatch<DateTimeOffset>.Of(extendedEnd),
                "Boil ended 11:40"
            )
        );
        Assert.True(corrBrewing.IsSuccess, $"Unexpected error: {corrBrewing.Error}");
        Assert.Equal(7L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(2, session.Calculations.Count);
        var calc2Id = session.Sessions[0].CurrentCalculationId!.Value;
        Assert.NotEqual(calc1Id, calc2Id);
        var calc2 = session.Calculations.Single(c => c.Id == calc2Id);
        Assert.True(calc2.Ibu > calc1InitialIbu);
        Assert.Equal(calc1InitialIbu, calc1.Ibu);
        Assert.Single(session.CalculationUsageInputs, u => u.CalculationId == calc1Id);
        Assert.Single(session.CalculationUsageInputs, u => u.CalculationId == calc2Id);

        // 3. Selected BoilStep on Completed session: extend ActualEndAt 11:40 -> 12:10 (60m boil -> 41.52 IBU), status stays Completed
        session.Sessions[0].Status = "Completed";
        session.Sessions[0].CompletedAt = baseNow;
        var corrCompleted = await repo.CorrectStepTimingAsync(
            ownerId,
            new PreparedCorrectBrewSessionStepTiming(
                "corr-boil-completed",
                validHash,
                sessionId,
                boilStepId,
                7L,
                4L,
                default,
                BrewSessionFieldPatch<DateTimeOffset>.Of(completedExtendedEnd),
                "Boil ended 12:10"
            )
        );
        Assert.True(corrCompleted.IsSuccess, $"Unexpected error: {corrCompleted.Error}");
        Assert.Equal("Completed", session.Sessions[0].Status);
        Assert.Equal(8L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(3, session.Calculations.Count);
        var calc3 = session.Calculations.Single(c =>
            c.Id == session.Sessions[0].CurrentCalculationId
        );
        Assert.Equal(41.52m, calc3.Ibu);

        // 4. Selected BoilStep on Cancelled session: saves timing fix, clears CurrentCalculationId = null, 0 new ActualResult rows, single ConcurrencyVersion+1, replay works
        session.Sessions[0].Status = "Cancelled";
        session.Sessions[0].CancelledAt = baseNow;
        var cancelCmd = new PreparedCorrectBrewSessionStepTiming(
            "corr-boil-cancelled",
            validHash,
            sessionId,
            boilStepId,
            8L,
            5L,
            default,
            BrewSessionFieldPatch<DateTimeOffset>.Of(extendedEnd),
            "Fix cancelled boil record"
        );
        var corrCancelled = await repo.CorrectStepTimingAsync(ownerId, cancelCmd);
        Assert.True(corrCancelled.IsSuccess, $"Unexpected error: {corrCancelled.Error}");
        Assert.Equal("Cancelled", session.Sessions[0].Status);
        Assert.Equal(9L, session.Sessions[0].ConcurrencyVersion);
        Assert.Null(session.Sessions[0].CurrentCalculationId);
        Assert.Equal(3, session.Calculations.Count);

        Assert.Equal(5, session.CommitCount);
        var commitsBeforeReplay = session.CommitCount;
        var flushesBeforeReplay = session.FlushCount;
        var rollbacksBeforeReplay = session.RollbackCount;
        var opsBeforeReplay = session.Operations.Count;
        var eventsBeforeReplay = session.Events.Count;
        var auditsBeforeReplay = session.Audits.Count;
        var replayCancelled = await repo.CorrectStepTimingAsync(ownerId, cancelCmd);
        Assert.True(replayCancelled.IsSuccess && replayCancelled.Value!.WasReplayed);
        Assert.Equal(corrCancelled.Value!.OperationId, replayCancelled.Value.OperationId);
        Assert.Equal(3, session.Calculations.Count);
        Assert.Equal(opsBeforeReplay, session.Operations.Count);
        Assert.Equal(eventsBeforeReplay, session.Events.Count);
        Assert.Equal(auditsBeforeReplay, session.Audits.Count);
        Assert.Equal(flushesBeforeReplay, session.FlushCount);
        Assert.Equal(commitsBeforeReplay, session.CommitCount);
        Assert.Equal(rollbacksBeforeReplay + 1, session.RollbackCount);
        Assert.False(db.ChangeTracker.HasChanges());
        Assert.Null(session.Sessions[0].CurrentCalculationId);
        Assert.Equal(9L, session.Sessions[0].ConcurrencyVersion);
    }

    [Fact]
    public async Task StageAsync_failure_on_selected_boil_step_rolls_back_cleanly_without_commit()
    {
        var boilStart = baseNow.AddHours(-1);
        var failure = new CommandError(CommandFailureKind.InvalidData, "BrewPlanId");

        // 1. Writer failure path — shared real UoW, DbContext, and AutoRecalculator
        {
            var session = CreateStandardSession(
                status: "Brewing",
                concurrencyVersion: 4L,
                boilStepId: boilStepId
            );
            session.Steps.Add(
                CreateStep(
                    boilStepId,
                    planBoilStepId,
                    "Boil",
                    position: 0,
                    status: "Active",
                    concurrencyVersion: 2L,
                    actualStartAt: boilStart
                )
            );
            var baseline = session.ReadDurableSnapshot();
            using var db = CreateDummyDbContext(baseNow);
            var clock = new FixedTimeProvider(baseNow);
            var uow = new EfUnitOfWork(session, clock);
            session.TrackedContext = db;
            var spy = new StepRecalculationSpyWriter(
                inner: null,
                failWith: failure,
                () => session.FlushCount,
                () => session.Store.TentativeSnapshot
            );
            var recalc = new BrewActualResultAutoRecalculator(uow, db, spy);
            var repo = new BrewSessionWriteRepository(
                uow,
                db,
                new BrewPlanReservationReadRepository(uow),
                new BrewVolumeAndEquipmentCalculator(),
                recalc,
                clock
            );

            var res = await repo.CompleteStepAsync(
                ownerId,
                new PreparedCompleteBrewSessionStep(
                    "steps-fail-boil",
                    validHash,
                    sessionId,
                    boilStepId,
                    4L,
                    2L,
                    baseNow,
                    null,
                    null
                )
            );

            Assert.False(res.IsSuccess);
            Assert.Equal(failure, res.Error);
            Assert.Equal(1, spy.CallCount);
            Assert.Equal(1, spy.FlushCountAtEntry.Single());
            Assert.Equal(1, session.FlushCount);
            Assert.Equal(0, session.CommitCount);
            Assert.Equal(1, session.RollbackCount);
            Assert.Null(session.Store.TentativeSnapshot);

            // Actual tentative changes reached flush BEFORE writer failure.
            var tentative = spy.TentativeAtEntry.Single();
            var tSession = tentative.Sessions.Single(s => s.Id == sessionId);
            Assert.Equal("Brewing", tSession.Status);
            Assert.Equal(5L, tSession.ConcurrencyVersion);
            var tStep = tentative.Steps.Single(s => s.Id == boilStepId);
            Assert.Equal("Completed", tStep.Status);
            Assert.Equal(boilStart, tStep.ActualStartAt);
            Assert.Equal(baseNow, tStep.ActualEndAt);
            Assert.Single(tentative.Operations);
            Assert.Single(tentative.Audits);
            Assert.Single(tentative.Events);

            // Fresh reader confirms durable state matches baseline (zero leaked rows or mutations).
            StepRecalculationTestStore.AssertSnapshotsEqual(
                baseline,
                session.ReadDurableSnapshot()
            );
        }

        // 2. Durable success control — same shared UoW/DbContext/AutoRecalculator with real writer
        {
            var session = CreateStandardSession(
                status: "Brewing",
                concurrencyVersion: 4L,
                boilStepId: boilStepId
            );
            session.Steps.Add(
                CreateStep(
                    boilStepId,
                    planBoilStepId,
                    "Boil",
                    position: 0,
                    status: "Active",
                    concurrencyVersion: 2L,
                    actualStartAt: boilStart
                )
            );
            using var db = CreateDummyDbContext(baseNow);
            var clock = new FixedTimeProvider(baseNow);
            var uow = new EfUnitOfWork(session, clock);
            session.TrackedContext = db;
            var realWriter = new BrewActualResultWriter(
                uow,
                new BrewActualResultCalculator(
                    new BrewMeasurementCorrectionService(
                        new MeasurementCorrectionCalculator(),
                        new UnitConversionCalculator()
                    ),
                    new MeasurementCorrectionCalculator(),
                    new BrewRecipeAndBatchCalculator()
                )
            );
            var spy = new StepRecalculationSpyWriter(
                realWriter,
                failWith: null,
                () => session.FlushCount,
                () => session.Store.TentativeSnapshot
            );
            var recalc = new BrewActualResultAutoRecalculator(uow, db, spy);
            var repo = new BrewSessionWriteRepository(
                uow,
                db,
                new BrewPlanReservationReadRepository(uow),
                new BrewVolumeAndEquipmentCalculator(),
                recalc,
                clock
            );

            var frozenExpectations = StepRecalculationTestStore.FreezeSeededExpectations(
                userId: ownerId,
                brewSessionId: sessionId,
                brewPlanId: planId,
                planRevisionId: planRevisionId,
                session.Selections,
                session.Measurements,
                session.UsageRevisions,
                _ => true
            );

            var ok = await repo.CompleteStepAsync(
                ownerId,
                new PreparedCompleteBrewSessionStep(
                    "steps-ok-boil",
                    validHash,
                    sessionId,
                    boilStepId,
                    4L,
                    2L,
                    baseNow,
                    null,
                    null
                )
            );

            Assert.True(ok.IsSuccess, $"Unexpected error: {ok.Error}");
            Assert.Equal(1, spy.CallCount);
            Assert.Equal(1, session.CommitCount);
            Assert.Equal(0, session.RollbackCount);
            Assert.Null(session.Store.TentativeSnapshot);

            var durable = session.ReadDurableSnapshot();
            var dSession = durable.Sessions.Single(s => s.Id == sessionId);
            Assert.Equal("Brewing", dSession.Status);
            Assert.Equal(5L, dSession.ConcurrencyVersion);
            Assert.NotNull(dSession.CurrentCalculationId);
            var dStep = durable.Steps.Single(s => s.Id == boilStepId);
            Assert.Equal("Completed", dStep.Status);
            Assert.Equal(boilStart, dStep.ActualStartAt);
            Assert.Equal(baseNow, dStep.ActualEndAt);
            Assert.Single(durable.Operations);
            Assert.Single(durable.Audits);
            Assert.Single(durable.Events);
            var dCalc = Assert.Single(durable.Calculations);
            Assert.Equal(dSession.CurrentCalculationId.Value, dCalc.Id);
            Assert.Equal("ActualResult", dCalc.Scope);
            Assert.Equal(5L, dCalc.SessionVersion);
            StepRecalculationTestStore.AssertDurableCalculationInputs(
                durable,
                dCalc.Id,
                frozenExpectations
            );

            // Negative control: dropping a required CorrectionId link with all other inputs intact must fail.
            var droppedLinkInputs = durable
                .CalculationMeasurementInputs.Select(
                    (input, index) => index == 0 ? input with { CorrectionId = null } : input
                )
                .ToArray();
            var droppedLinkSnapshot = durable with
            {
                CalculationMeasurementInputs = droppedLinkInputs,
            };
            Assert.ThrowsAny<Xunit.Sdk.XunitException>(() =>
                StepRecalculationTestStore.AssertDurableCalculationInputs(
                    droppedLinkSnapshot,
                    dCalc.Id,
                    frozenExpectations
                )
            );

            var otherOwnerId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb2");
            var wrongOwnerSnapshot = durable with
            {
                CalculationMeasurementInputs = durable
                    .CalculationMeasurementInputs.Select(
                        (input, index) => index == 0 ? input with { UserId = otherOwnerId } : input
                    )
                    .ToArray(),
            };
            Assert.Throws<Xunit.Sdk.EqualException>(() =>
                StepRecalculationTestStore.AssertDurableCalculationInputs(
                    wrongOwnerSnapshot,
                    dCalc.Id,
                    frozenExpectations
                )
            );
        }
    }

    [Fact]
    public async Task Dirty_DbContext_tracker_with_AutoDetectChanges_disabled_rejects_all_entry_points_without_saving_or_clearing_tracker()
    {
        var session = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 4L,
            boilStepId: boilStepId
        );
        using var db = CreateDummyDbContext(baseNow);
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        var foreignSession = new BrewSessionRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = Guid.NewGuid(),
            PlanRevisionId = Guid.NewGuid(),
            Name = "Foreign",
            Status = "Brewing",
            CreatedAt = baseNow,
            UpdatedAt = baseNow,
            ConcurrencyVersion = 1L,
        };
        db.Attach(foreignSession);
        foreignSession.Name = "Dirty foreign change";

        var repo = CreateRealRepo(session, dbOverride: db);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.StartSessionAsync(
                ownerId,
                new PreparedStartBrewSession(
                    "dirty-start-session",
                    validHash,
                    planId,
                    1L,
                    ConfirmStartWithShortfalls: true,
                    Name: "Batch",
                    StartedAt: baseNow,
                    InternalNotes: null,
                    PublicNotes: null
                )
            )
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.UpdateSessionMetadataAsync(
                ownerId,
                new PreparedUpdateBrewSessionMetadata(
                    "dirty-meta",
                    validHash,
                    sessionId,
                    4L,
                    BrewSessionFieldPatch<string?>.Of("New Name"),
                    default,
                    default
                )
            )
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.StartStepAsync(
                ownerId,
                new PreparedStartBrewSessionStep(
                    "dirty-start-step",
                    validHash,
                    sessionId,
                    boilStepId,
                    4L,
                    1L,
                    baseNow,
                    null
                )
            )
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.CompleteStepAsync(
                ownerId,
                new PreparedCompleteBrewSessionStep(
                    "dirty-complete-step",
                    validHash,
                    sessionId,
                    boilStepId,
                    4L,
                    1L,
                    baseNow,
                    null,
                    null
                )
            )
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.ReportTemperatureReachedAsync(
                ownerId,
                new PreparedReportBrewTemperatureReached(
                    "dirty-temp-step",
                    validHash,
                    sessionId,
                    boilStepId,
                    4L,
                    1L,
                    baseNow,
                    100m,
                    AutoStartNextStep: false,
                    Notes: null
                )
            )
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.CorrectStepTimingAsync(
                ownerId,
                new PreparedCorrectBrewSessionStepTiming(
                    "dirty-correct-step",
                    validHash,
                    sessionId,
                    boilStepId,
                    4L,
                    1L,
                    BrewSessionFieldPatch<DateTimeOffset>.Of(baseNow),
                    default,
                    "Fix"
                )
            )
        );

        Assert.Equal(0, session.BeginCount);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Single(db.ChangeTracker.Entries());
        Assert.True(db.ChangeTracker.HasChanges());
        Assert.Equal("Dirty foreign change", foreignSession.Name);
    }

    [Theory]
    [InlineData("Brewing")]
    [InlineData("Cancelled")]
    public async Task CorrectStepTimingAsync_with_disabled_AutoDetectChanges_rejects_clean_tracker_before_transaction_and_succeeds_after_reenable(
        string sessionStatus
    )
    {
        var boilStart = new DateTimeOffset(2026, 12, 21, 11, 0, 0, TimeSpan.Zero);
        var hopAt = new DateTimeOffset(2026, 12, 21, 11, 10, 0, TimeSpan.Zero);
        var initialEnd = new DateTimeOffset(2026, 12, 21, 11, 30, 0, TimeSpan.Zero);
        var extendedEnd = new DateTimeOffset(2026, 12, 21, 11, 40, 0, TimeSpan.Zero);

        var session = CreateStandardSession(
            status: "Brewing",
            concurrencyVersion: 4L,
            boilStepId: boilStepId,
            hopOccurredAt: hopAt
        );
        session.Steps.Add(
            CreateStep(
                boilStepId,
                planBoilStepId,
                "Boil",
                position: 0,
                status: "Active",
                concurrencyVersion: 2L,
                actualStartAt: boilStart
            )
        );
        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        // Seed valid prior ActualResult and CurrentCalculationId with default AutoDetectChangesEnabled = true.
        var compBoil = await repo.CompleteStepAsync(
            ownerId,
            new PreparedCompleteBrewSessionStep(
                $"autodetect-seed-{sessionStatus}",
                validHash,
                sessionId,
                boilStepId,
                4L,
                2L,
                initialEnd,
                null,
                null
            )
        );
        Assert.True(compBoil.IsSuccess, $"Unexpected seed error: {compBoil.Error}");
        var priorCalcId = session.Sessions[0].CurrentCalculationId!.Value;
        var priorCalc = Assert.Single(session.Calculations);
        Assert.Equal(priorCalcId, priorCalc.Id);
        Assert.Equal("ActualResult", priorCalc.Scope);
        var priorIbu = priorCalc.Ibu!.Value;

        if (string.Equals(sessionStatus, "Cancelled", StringComparison.Ordinal))
        {
            session.Sessions[0].Status = "Cancelled";
            session.Sessions[0].CancelledAt = baseNow;
        }

        // Attach an unrelated clean entity; tracker must remain clean and unchanged on rejection.
        var unrelatedSession = new BrewSessionRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = Guid.NewGuid(),
            PlanRevisionId = Guid.NewGuid(),
            Name = "Unrelated Clean",
            Status = "Brewing",
            CreatedAt = baseNow,
            UpdatedAt = baseNow,
            ConcurrencyVersion = 1L,
        };
        db.Attach(unrelatedSession);
        Assert.False(db.ChangeTracker.HasChanges());
        Assert.Single(db.ChangeTracker.Entries());

        var beforeWorking = session.CaptureSnapshot();
        var beforeDurable = session.ReadDurableSnapshot();
        var beginsBefore = session.BeginCount;
        var flushesBefore = session.FlushCount;
        var commitsBefore = session.CommitCount;
        var rollbacksBefore = session.RollbackCount;
        var priorSessionVersion = session.Sessions[0].ConcurrencyVersion;
        var priorStepVersion = session.Steps.Single(s => s.Id == boilStepId).ConcurrencyVersion;

        var correctCmd = new PreparedCorrectBrewSessionStepTiming(
            $"autodetect-correct-{sessionStatus}",
            validHash,
            sessionId,
            boilStepId,
            priorSessionVersion,
            priorStepVersion,
            default,
            BrewSessionFieldPatch<DateTimeOffset>.Of(extendedEnd),
            "Extend boil end"
        );

        db.ChangeTracker.AutoDetectChangesEnabled = false;
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.CorrectStepTimingAsync(ownerId, correctCmd)
        );
        Assert.Contains("AutoDetectChangesEnabled", ex.Message, StringComparison.Ordinal);
        Assert.False(db.ChangeTracker.AutoDetectChangesEnabled);
        Assert.Equal(beginsBefore, session.BeginCount);
        Assert.Equal(flushesBefore, session.FlushCount);
        Assert.Equal(commitsBefore, session.CommitCount);
        Assert.Equal(rollbacksBefore, session.RollbackCount);
        StepRecalculationTestStore.AssertSnapshotsEqual(beforeWorking, session.CaptureSnapshot());
        StepRecalculationTestStore.AssertSnapshotsEqual(
            beforeDurable,
            session.ReadDurableSnapshot()
        );
        Assert.Equal(priorCalcId, session.Sessions[0].CurrentCalculationId);
        Assert.Equal(priorSessionVersion, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(
            priorStepVersion,
            session.Steps.Single(s => s.Id == boilStepId).ConcurrencyVersion
        );
        Assert.Equal(initialEnd, session.Steps.Single(s => s.Id == boilStepId).ActualEndAt);

        var entryAfterReject = Assert.Single(db.ChangeTracker.Entries());
        Assert.Same(unrelatedSession, entryAfterReject.Entity);
        Assert.Equal(EntityState.Unchanged, entryAfterReject.State);
        Assert.False(db.ChangeTracker.HasChanges());

        // Re-enable explicitly and retry the exact same valid command on the same UoW.
        db.ChangeTracker.AutoDetectChangesEnabled = true;
        var retry = await repo.CorrectStepTimingAsync(ownerId, correctCmd);
        Assert.True(retry.IsSuccess, $"Unexpected retry error: {retry.Error}");
        Assert.Equal(commitsBefore + 1, session.CommitCount);
        Assert.Equal(priorSessionVersion + 1L, session.Sessions[0].ConcurrencyVersion);

        var updatedStep = session.Steps.Single(s => s.Id == boilStepId);
        Assert.Equal(priorStepVersion + 1L, updatedStep.ConcurrencyVersion);
        Assert.Equal(boilStart, updatedStep.ActualStartAt);
        Assert.Equal(extendedEnd, updatedStep.ActualEndAt);

        if (string.Equals(sessionStatus, "Brewing", StringComparison.Ordinal))
        {
            Assert.Equal(beforeWorking.Calculations.Length + 1, session.Calculations.Count);
            var newCalcId = session.Sessions[0].CurrentCalculationId;
            Assert.NotNull(newCalcId);
            Assert.NotEqual(priorCalcId, newCalcId.Value);
            var newCalc = session.Calculations.Single(c => c.Id == newCalcId.Value);
            Assert.Equal("ActualResult", newCalc.Scope);
            Assert.Equal(priorSessionVersion + 1L, newCalc.SessionVersion);
            Assert.True(newCalc.Ibu > priorIbu);
        }
        else
        {
            Assert.Equal(beforeWorking.Calculations.Length, session.Calculations.Count);
            Assert.Null(session.Sessions[0].CurrentCalculationId);
        }

        var durableAfterRetry = session.ReadDurableSnapshot();
        var durableSession = durableAfterRetry.Sessions.Single(s => s.Id == sessionId);
        Assert.Equal(priorSessionVersion + 1L, durableSession.ConcurrencyVersion);
        Assert.Equal(session.Sessions[0].CurrentCalculationId, durableSession.CurrentCalculationId);

        var entryAfterRetry = Assert.Single(db.ChangeTracker.Entries());
        Assert.Same(unrelatedSession, entryAfterRetry.Entity);
        Assert.Equal(EntityState.Unchanged, entryAfterRetry.State);
    }

    [Fact]
    public async Task StartSessionAsync_shortfall_preview_rolls_back_cleanly_without_flush_or_commit()
    {
        var session = new StepsAutoRecalcTestSession();
        session.Plans.Add(
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                Name = "Shortfall Plan",
                Status = "Planned",
                CurrentRevisionId = planRevisionId,
                SchedulePrecision = "Date",
                CreatedAt = baseNow.AddDays(-1),
                UpdatedAt = baseNow.AddDays(-1),
                ConcurrencyVersion = 1L,
            }
        );
        session.PlanRevisions.Add(
            new BrewPlanRevisionRow
            {
                Id = planRevisionId,
                UserId = ownerId,
                BrewPlanId = planId,
                SourceRecipeVersionId = Guid.NewGuid(),
                RevisionNumber = 1,
                NameSnapshot = "Shortfall Plan",
                TargetVolumeMl = 20_000m,
                CreatedAt = baseNow.AddDays(-1),
            }
        );
        session.PlanIngredients.Add(
            new BrewPlanIngredientRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                OriginalName = "Missing Malt",
                Amount = 5000m,
                Unit = "g",
                StockMode = "Tracked",
                Stage = "Mash",
            }
        );

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        var res = await repo.StartSessionAsync(
            ownerId,
            new PreparedStartBrewSession(
                "preview-shortfall",
                validHash,
                planId,
                1L,
                ConfirmStartWithShortfalls: false,
                Name: "Batch 1",
                StartedAt: baseNow,
                InternalNotes: null,
                PublicNotes: null
            )
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.False(res.Value!.Started);
        Assert.True(res.Value.RequiresShortfallConfirmation);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.False(db.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task StartSessionAsync_and_UpdateSessionMetadataAsync_do_not_invoke_auto_recalculator()
    {
        var tracker = new TrackingAutoRecalculator();
        var session = new StepsAutoRecalcTestSession();
        session.Plans.Add(
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                SourceRecipeVersionId = Guid.NewGuid(),
                SourceRecipeName = "Steps Test Recipe",
                SchedulePrecision = "Unscheduled",
                CurrentRevisionId = planRevisionId,
                Name = "Steps Test Plan",
                Status = "Planned",
                CreatedAt = baseNow.AddDays(-2),
                UpdatedAt = baseNow.AddDays(-2),
                ConcurrencyVersion = 1L,
            }
        );
        session.PlanRevisions.Add(
            new BrewPlanRevisionRow
            {
                Id = planRevisionId,
                UserId = ownerId,
                BrewPlanId = planId,
                SourceRecipeVersionId = Guid.NewGuid(),
                RevisionNumber = 1,
                NameSnapshot = "Steps Test Plan",
                TargetVolumeMl = 20_000m,
                CreatedAt = baseNow.AddDays(-2),
            }
        );

        var repo = CreateRealRepo(session, tracker);

        var started = await repo.StartSessionAsync(
            ownerId,
            new PreparedStartBrewSession(
                "steps-start-session",
                validHash,
                planId,
                1L,
                ConfirmStartWithShortfalls: true,
                Name: "Batch 1",
                StartedAt: baseNow.AddHours(-1),
                InternalNotes: null,
                PublicNotes: null
            )
        );
        Assert.True(started.IsSuccess && started.Value!.Started);
        Assert.Equal(0, tracker.CallCount);

        var createdSessionId = started.Value.SessionDetails!.Metadata.BrewSessionId;
        var updatedMeta = await repo.UpdateSessionMetadataAsync(
            ownerId,
            new PreparedUpdateBrewSessionMetadata(
                "steps-update-meta",
                validHash,
                createdSessionId,
                1L,
                BrewSessionFieldPatch<string?>.Of("Renamed Batch"),
                default,
                default
            )
        );
        Assert.True(updatedMeta.IsSuccess);
        Assert.Equal(0, tracker.CallCount);
        Assert.Null(session.Sessions[0].CurrentCalculationId);
    }

    [Fact]
    public async Task StepCommands_preflight_max_version_cascade_and_auto_start_without_mutating_or_poisoning_uow()
    {
        var tStart = baseNow.AddHours(-2);
        var tOccur = baseNow.AddMinutes(-30);
        var oldUpdated = baseNow.AddHours(-1);
        var oldEstStart = baseNow.AddHours(-3);
        var oldDepStart = baseNow.AddHours(-4);
        var oldDepEnd = oldDepStart.AddSeconds(1200);

        static void AssertUntouchedAndClean(
            StepsAutoRecalcTestSession session,
            BrewBotDbContext db,
            TrackingAutoRecalculator tracker,
            BrewSessionStepRow target,
            string expectedTargetStatus,
            DateTimeOffset? expectedTargetActStart,
            DateTimeOffset? expectedTargetActEnd,
            DateTimeOffset? expectedTargetEstStart,
            DateTimeOffset? expectedTargetEstEnd,
            string? expectedTargetNotes,
            long expectedTargetVersion,
            BrewSessionStepRow maxStep,
            DateTimeOffset expectedMaxEstStart,
            DateTimeOffset expectedMaxEstEnd,
            DateTimeOffset origUpdated,
            string origSessionStatus,
            DateTimeOffset origSessionUpdated,
            long origSessionVersion,
            int expectedRollbacks
        )
        {
            Assert.False(db.ChangeTracker.HasChanges());
            Assert.Equal(EntityState.Unchanged, db.Entry(session.Sessions[0]).State);
            Assert.Equal(EntityState.Unchanged, db.Entry(target).State);
            Assert.Equal(EntityState.Unchanged, db.Entry(maxStep).State);
            Assert.Equal(origSessionStatus, session.Sessions[0].Status);
            Assert.Equal(origSessionUpdated, session.Sessions[0].UpdatedAt);
            Assert.Equal(origSessionVersion, session.Sessions[0].ConcurrencyVersion);

            Assert.Equal(expectedTargetStatus, target.Status);
            Assert.Equal(expectedTargetActStart, target.ActualStartAt);
            Assert.Equal(expectedTargetActEnd, target.ActualEndAt);
            Assert.Equal(expectedTargetEstStart, target.EstimatedStartAt);
            Assert.Equal(expectedTargetEstEnd, target.EstimatedEndAt);
            Assert.Equal(expectedTargetNotes, target.Notes);
            Assert.Null(target.ConfirmedAt);
            Assert.Equal(origUpdated, target.UpdatedAt);
            Assert.Equal(expectedTargetVersion, target.ConcurrencyVersion);

            Assert.Equal("Pending", maxStep.Status);
            Assert.Null(maxStep.ActualStartAt);
            Assert.Null(maxStep.ActualEndAt);
            Assert.Equal(expectedMaxEstStart, maxStep.EstimatedStartAt);
            Assert.Equal(expectedMaxEstEnd, maxStep.EstimatedEndAt);
            Assert.Null(maxStep.ConfirmedAt);
            Assert.Equal(origUpdated, maxStep.UpdatedAt);
            Assert.Equal(long.MaxValue, maxStep.ConcurrencyVersion);

            Assert.Empty(session.Operations);
            Assert.Empty(session.Audits);
            Assert.Empty(session.Events);
            Assert.Empty(session.Calculations);
            Assert.Equal(0, tracker.CallCount);
            Assert.Equal(0, session.FlushCount);
            Assert.Equal(0, session.CommitCount);
            Assert.Equal(expectedRollbacks, session.RollbackCount);
        }

        // 1. StartStepAsync: changing pending dependent at long.MaxValue fails cleanly, then same UoW succeeds after matching estimate.
        {
            var session = CreateStandardSession("Brewing", 4L, boilStepId: null);
            var step0 = CreateStep(mashStepId, planMashStepId, "Mash", 0, "Pending", 1L);
            step0.EstimatedStartAt = oldEstStart;
            step0.EstimatedEndAt = oldEstStart.AddSeconds(3600);
            step0.UpdatedAt = oldUpdated;
            var step1 = CreateStep(heatStepId, planHeatStepId, "Heat", 1, "Pending", long.MaxValue);
            step1.EstimatedStartAt = oldDepStart;
            step1.EstimatedEndAt = oldDepEnd;
            step1.UpdatedAt = oldUpdated;
            session.Steps.AddRange([step0, step1]);
            session.TrackQueriedRows = true;
            var origSessionUpdated = session.Sessions[0].UpdatedAt;
            var tracker = new TrackingAutoRecalculator();

            using var db = CreateDummyDbContext(baseNow);
            db.Attach(session.Sessions[0]);
            db.AttachRange(step0, step1);
            var repo = CreateRealRepo(session, tracker, db);

            var fail = await repo.StartStepAsync(
                ownerId,
                new PreparedStartBrewSessionStep(
                    "pf-start-max",
                    validHash,
                    sessionId,
                    step0.Id,
                    4L,
                    1L,
                    tStart,
                    "note"
                )
            );
            Assert.False(fail.IsSuccess);
            Assert.Equal(CommandFailureKind.Conflict, fail.Error!.Kind);
            Assert.Equal("ExpectedSessionConcurrencyVersion", fail.Error.Field);
            AssertUntouchedAndClean(
                session,
                db,
                tracker,
                step0,
                "Pending",
                null,
                null,
                oldEstStart,
                oldEstStart.AddSeconds(3600),
                null,
                1L,
                step1,
                oldDepStart,
                oldDepEnd,
                oldUpdated,
                "Brewing",
                origSessionUpdated,
                4L,
                expectedRollbacks: 1
            );

            // Reuse exact same UoW/repo: unchanged max dependent succeeds.
            step1.EstimatedStartAt = tStart.AddSeconds(3600);
            step1.EstimatedEndAt = tStart.AddSeconds(4800);
            db.ChangeTracker.DetectChanges();
            db.ChangeTracker.AcceptAllChanges();
            var retry = await repo.StartStepAsync(
                ownerId,
                new PreparedStartBrewSessionStep(
                    "pf-start-retry",
                    validHash,
                    sessionId,
                    step0.Id,
                    4L,
                    1L,
                    tStart,
                    "note"
                )
            );
            Assert.True(retry.IsSuccess, $"Unexpected error: {retry.Error}");
            Assert.Equal(2L, retry.Value!.UpdatedStep.ConcurrencyVersion);
            Assert.Equal(
                long.MaxValue,
                retry.Value.Steps.Single(s => s.StepId == step1.Id).ConcurrencyVersion
            );
            Assert.Equal(long.MaxValue, step1.ConcurrencyVersion);
            Assert.Equal(oldUpdated, step1.UpdatedAt);
        }

        // 2. CompleteStepAsync: changing pending dependent at long.MaxValue fails cleanly, then same UoW succeeds on unchanged retry.
        {
            var session = CreateStandardSession("Brewing", 4L, boilStepId: null);
            var step0 = CreateStep(
                mashStepId,
                planMashStepId,
                "Mash",
                0,
                "Active",
                2L,
                actualStartAt: tStart
            );
            step0.EstimatedStartAt = oldEstStart;
            step0.EstimatedEndAt = oldEstStart.AddSeconds(3600);
            step0.UpdatedAt = oldUpdated;
            var step1 = CreateStep(heatStepId, planHeatStepId, "Heat", 1, "Pending", long.MaxValue);
            step1.EstimatedStartAt = oldDepStart;
            step1.EstimatedEndAt = oldDepEnd;
            step1.UpdatedAt = oldUpdated;
            session.Steps.AddRange([step0, step1]);
            session.TrackQueriedRows = true;
            var origSessionUpdated = session.Sessions[0].UpdatedAt;
            var tracker = new TrackingAutoRecalculator();

            using var db = CreateDummyDbContext(baseNow);
            db.Attach(session.Sessions[0]);
            db.AttachRange(step0, step1);
            var repo = CreateRealRepo(session, tracker, db);

            var fail = await repo.CompleteStepAsync(
                ownerId,
                new PreparedCompleteBrewSessionStep(
                    "pf-complete-max",
                    validHash,
                    sessionId,
                    step0.Id,
                    4L,
                    2L,
                    tOccur,
                    null,
                    "done"
                )
            );
            Assert.False(fail.IsSuccess);
            Assert.Equal(CommandFailureKind.Conflict, fail.Error!.Kind);
            Assert.Equal("ExpectedSessionConcurrencyVersion", fail.Error.Field);
            AssertUntouchedAndClean(
                session,
                db,
                tracker,
                step0,
                "Active",
                tStart,
                null,
                oldEstStart,
                oldEstStart.AddSeconds(3600),
                null,
                2L,
                step1,
                oldDepStart,
                oldDepEnd,
                oldUpdated,
                "Brewing",
                origSessionUpdated,
                4L,
                expectedRollbacks: 1
            );

            // Reuse exact same UoW/repo with unchanged max dependent.
            step1.EstimatedStartAt = tOccur;
            step1.EstimatedEndAt = tOccur.AddSeconds(1200);
            db.ChangeTracker.DetectChanges();
            db.ChangeTracker.AcceptAllChanges();
            var retry = await repo.CompleteStepAsync(
                ownerId,
                new PreparedCompleteBrewSessionStep(
                    "pf-complete-retry",
                    validHash,
                    sessionId,
                    step0.Id,
                    4L,
                    2L,
                    tOccur,
                    null,
                    "done"
                )
            );
            Assert.True(retry.IsSuccess, $"Unexpected error: {retry.Error}");
            Assert.Equal(3L, retry.Value!.UpdatedStep.ConcurrencyVersion);
            Assert.Equal(
                long.MaxValue,
                retry.Value.Steps.Single(s => s.StepId == step1.Id).ConcurrencyVersion
            );
            Assert.Equal(long.MaxValue, step1.ConcurrencyVersion);
        }

        // 3. ReportTemperatureReachedAsync: both auto-start max sibling and changing pending cascade fail cleanly, then retry succeeds.
        {
            var session = CreateStandardSession("Brewing", 4L, boilStepId: null);
            var step0 = CreateStep(
                mashStepId,
                planMashStepId,
                "Mash",
                0,
                "Active",
                2L,
                actualStartAt: tStart
            );
            step0.EstimatedStartAt = oldEstStart;
            step0.EstimatedEndAt = oldEstStart.AddSeconds(3600);
            step0.UpdatedAt = oldUpdated;
            var step1 = CreateStep(heatStepId, planHeatStepId, "Heat", 1, "Pending", long.MaxValue);
            step1.EstimatedStartAt = tOccur;
            step1.EstimatedEndAt = tOccur.AddSeconds(1200);
            step1.UpdatedAt = oldUpdated;
            session.Steps.AddRange([step0, step1]);
            session.TrackQueriedRows = true;
            var origSessionUpdated = session.Sessions[0].UpdatedAt;
            var tracker = new TrackingAutoRecalculator();

            using var db = CreateDummyDbContext(baseNow);
            db.Attach(session.Sessions[0]);
            db.AttachRange(step0, step1);
            var repo = CreateRealRepo(session, tracker, db);

            // 3a. AutoStartNextStep = true fails because nextSibling is long.MaxValue even though its estimates match.
            var failAuto = await repo.ReportTemperatureReachedAsync(
                ownerId,
                new PreparedReportBrewTemperatureReached(
                    "pf-temp-autostart-max",
                    validHash,
                    sessionId,
                    step0.Id,
                    4L,
                    2L,
                    tOccur,
                    65m,
                    AutoStartNextStep: true,
                    Notes: "reached"
                )
            );
            Assert.False(failAuto.IsSuccess);
            Assert.Equal(CommandFailureKind.Conflict, failAuto.Error!.Kind);
            Assert.Equal("ExpectedSessionConcurrencyVersion", failAuto.Error.Field);
            AssertUntouchedAndClean(
                session,
                db,
                tracker,
                step0,
                "Active",
                tStart,
                null,
                oldEstStart,
                oldEstStart.AddSeconds(3600),
                null,
                2L,
                step1,
                tOccur,
                tOccur.AddSeconds(1200),
                oldUpdated,
                "Brewing",
                origSessionUpdated,
                4L,
                expectedRollbacks: 1
            );

            // 3b. AutoStartNextStep = false with different reachedAt causes pending cascade change -> still fails cleanly.
            var earlierReach = tOccur.AddMinutes(-5);
            var failCascade = await repo.ReportTemperatureReachedAsync(
                ownerId,
                new PreparedReportBrewTemperatureReached(
                    "pf-temp-cascade-max",
                    validHash,
                    sessionId,
                    step0.Id,
                    4L,
                    2L,
                    earlierReach,
                    65m,
                    AutoStartNextStep: false,
                    Notes: "reached"
                )
            );
            Assert.False(failCascade.IsSuccess);
            Assert.Equal(CommandFailureKind.Conflict, failCascade.Error!.Kind);
            Assert.Equal("ExpectedSessionConcurrencyVersion", failCascade.Error.Field);
            AssertUntouchedAndClean(
                session,
                db,
                tracker,
                step0,
                "Active",
                tStart,
                null,
                oldEstStart,
                oldEstStart.AddSeconds(3600),
                null,
                2L,
                step1,
                tOccur,
                tOccur.AddSeconds(1200),
                oldUpdated,
                "Brewing",
                origSessionUpdated,
                4L,
                expectedRollbacks: 2
            );

            // 3c. Same UoW retry with AutoStartNextStep = false and unchanged max sibling succeeds.
            var retry = await repo.ReportTemperatureReachedAsync(
                ownerId,
                new PreparedReportBrewTemperatureReached(
                    "pf-temp-retry",
                    validHash,
                    sessionId,
                    step0.Id,
                    4L,
                    2L,
                    tOccur,
                    65m,
                    AutoStartNextStep: false,
                    Notes: "reached"
                )
            );
            Assert.True(retry.IsSuccess, $"Unexpected error: {retry.Error}");
            Assert.Equal(3L, retry.Value!.UpdatedStep.ConcurrencyVersion);
            Assert.Equal(
                long.MaxValue,
                retry.Value.Steps.Single(s => s.StepId == step1.Id).ConcurrencyVersion
            );
            Assert.Equal(long.MaxValue, step1.ConcurrencyVersion);
            Assert.Equal(oldUpdated, step1.UpdatedAt);
        }

        // 4. CorrectStepTimingAsync: changing pending dependent at long.MaxValue fails cleanly, then same UoW retry succeeds.
        {
            var session = CreateStandardSession("Brewing", 4L, boilStepId: null);
            var step0 = CreateStep(
                mashStepId,
                planMashStepId,
                "Mash",
                0,
                "Active",
                2L,
                actualStartAt: tStart
            );
            step0.EstimatedStartAt = oldEstStart;
            step0.EstimatedEndAt = oldEstStart.AddSeconds(3600);
            step0.UpdatedAt = oldUpdated;
            var step1 = CreateStep(heatStepId, planHeatStepId, "Heat", 1, "Pending", long.MaxValue);
            step1.EstimatedStartAt = oldDepStart;
            step1.EstimatedEndAt = oldDepEnd;
            step1.UpdatedAt = oldUpdated;
            session.Steps.AddRange([step0, step1]);
            session.TrackQueriedRows = true;
            var origSessionUpdated = session.Sessions[0].UpdatedAt;
            var tracker = new TrackingAutoRecalculator();

            using var db = CreateDummyDbContext(baseNow);
            db.Attach(session.Sessions[0]);
            db.AttachRange(step0, step1);
            var repo = CreateRealRepo(session, tracker, db);

            var correctedStart = tStart.AddMinutes(10);
            var fail = await repo.CorrectStepTimingAsync(
                ownerId,
                new PreparedCorrectBrewSessionStepTiming(
                    "pf-correct-max",
                    validHash,
                    sessionId,
                    step0.Id,
                    4L,
                    2L,
                    BrewSessionFieldPatch<DateTimeOffset>.Of(correctedStart),
                    default,
                    "Fix start"
                )
            );
            Assert.False(fail.IsSuccess);
            Assert.Equal(CommandFailureKind.Conflict, fail.Error!.Kind);
            Assert.Equal("ExpectedSessionConcurrencyVersion", fail.Error.Field);
            AssertUntouchedAndClean(
                session,
                db,
                tracker,
                step0,
                "Active",
                tStart,
                null,
                oldEstStart,
                oldEstStart.AddSeconds(3600),
                null,
                2L,
                step1,
                oldDepStart,
                oldDepEnd,
                oldUpdated,
                "Brewing",
                origSessionUpdated,
                4L,
                expectedRollbacks: 1
            );

            // Reuse exact same UoW/repo with matching dependent estimate.
            step1.EstimatedStartAt = correctedStart.AddSeconds(3600);
            step1.EstimatedEndAt = correctedStart.AddSeconds(4800);
            db.ChangeTracker.DetectChanges();
            db.ChangeTracker.AcceptAllChanges();
            var retry = await repo.CorrectStepTimingAsync(
                ownerId,
                new PreparedCorrectBrewSessionStepTiming(
                    "pf-correct-retry",
                    validHash,
                    sessionId,
                    step0.Id,
                    4L,
                    2L,
                    BrewSessionFieldPatch<DateTimeOffset>.Of(correctedStart),
                    default,
                    "Fix start"
                )
            );
            Assert.True(retry.IsSuccess, $"Unexpected error: {retry.Error}");
            Assert.Equal(correctedStart, step0.ActualStartAt);
            Assert.Equal(3L, retry.Value!.UpdatedStep.ConcurrencyVersion);
            Assert.Equal(
                long.MaxValue,
                retry.Value.Steps.Single(s => s.StepId == step1.Id).ConcurrencyVersion
            );
            Assert.Equal(long.MaxValue, step1.ConcurrencyVersion);
        }
    }

    [Fact]
    public async Task SessionAndSteps_refresh_unchanged_tracked_rows_after_external_update_without_touching_unrelated_entries()
    {
        var extStart = baseNow.AddHours(-2);
        var extEstStart = baseNow.AddHours(-3);
        var extDepStart = baseNow.AddHours(-5);
        var extDepEnd = extDepStart.AddSeconds(1200);
        var otherOwnerId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb2");
        var otherSessionId = Guid.Parse("88888888-8888-8888-8888-888888888899");
        var otherStepId = Guid.Parse("10000000-0000-0000-0000-000000000099");
        var otherPlanId = Guid.Parse("77777777-7777-7777-7777-777777777799");

        var session = CreateStandardSession("Brewing", 4L, boilStepId: null);
        session.Sessions[0].Name = "Initial Batch";
        var initialStep0 = CreateStep(mashStepId, planMashStepId, "Mash", 0, "Pending", 1L);
        var initialStep1 = CreateStep(heatStepId, planHeatStepId, "Heat", 1, "Pending", 1L);
        session.Steps.AddRange([initialStep0, initialStep1]);
        session.EmulateIdentityResolution = true;

        var otherSession = new BrewSessionRow
        {
            Id = otherSessionId,
            UserId = otherOwnerId,
            BrewPlanId = otherPlanId,
            PlanRevisionId = planRevisionId,
            Name = "Unrelated Batch",
            Status = "Brewing",
            StartedAt = baseNow.AddHours(-4),
            CreatedAt = baseNow.AddHours(-4),
            UpdatedAt = baseNow.AddHours(-1),
            ConcurrencyVersion = 7L,
        };
        var otherStep = new BrewSessionStepRow
        {
            Id = otherStepId,
            UserId = ownerId,
            BrewSessionId = otherSessionId,
            BrewPlanId = otherPlanId,
            PlanRevisionId = planRevisionId,
            Kind = "Timed",
            NameSnapshot = "Unrelated Step",
            Position = 0,
            Status = "Pending",
            CreatedAt = baseNow.AddHours(-3),
            UpdatedAt = baseNow.AddHours(-1),
            ConcurrencyVersion = 3L,
        };
        var otherPlan = new BrewPlanRow
        {
            Id = otherPlanId,
            UserId = otherOwnerId,
            SourceRecipeVersionId = Guid.NewGuid(),
            SourceRecipeName = "Unrelated Recipe",
            SchedulePrecision = "Date",
            CurrentRevisionId = planRevisionId,
            Name = "Unrelated Plan",
            Status = "Started",
            CreatedAt = baseNow.AddDays(-2),
            UpdatedAt = baseNow.AddDays(-2),
            ConcurrencyVersion = 2L,
        };

        using var db = CreateDummyDbContext(baseNow);
        db.Attach(otherSession);
        db.Attach(otherStep);
        db.Attach(otherPlan);
        var repo = CreateRealRepo(session, new TrackingAutoRecalculator(), db);

        // 1. Clean conflict populates identity-resolved Unchanged snapshots for session + steps.
        var initialConflict = await repo.StartStepAsync(
            ownerId,
            new PreparedStartBrewSessionStep(
                "sr-seed-conflict",
                validHash,
                sessionId,
                mashStepId,
                4L,
                99L,
                extStart,
                null
            )
        );
        Assert.False(initialConflict.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, initialConflict.Error!.Kind);
        Assert.Equal("ExpectedStepConcurrencyVersion", initialConflict.Error.Field);
        Assert.Equal(1, session.RollbackCount);

        var staleSessionTracked = db
            .ChangeTracker.Entries<BrewSessionRow>()
            .Single(e => e.Entity.Id == sessionId)
            .Entity;
        var staleStep0Tracked = db
            .ChangeTracker.Entries<BrewSessionStepRow>()
            .Single(e => e.Entity.Id == mashStepId)
            .Entity;
        var staleStep1Tracked = db
            .ChangeTracker.Entries<BrewSessionStepRow>()
            .Single(e => e.Entity.Id == heatStepId)
            .Entity;

        // 2. Simulate another scope advancing session & steps in backing store.
        session.Sessions[0].ConcurrencyVersion = 5L;
        session.Sessions[0].Name = "External Batch";
        session.Sessions[0].RemindersEnabled = false;
        session.Steps[0].ConcurrencyVersion = 2L;
        session.Steps[0].EstimatedStartAt = extEstStart;
        session.Steps[0].Notes = "ext-note";
        session.Steps[1].ConcurrencyVersion = 2L;
        session.Steps[1].EstimatedStartAt = extDepStart;
        session.Steps[1].EstimatedEndAt = extDepEnd;

        var sessionQueriesBeforeMetaStale = session.SessionQueryCount;
        var stepQueriesBeforeMetaStale = session.StepQueryCount;
        var flushesBeforeMetaStale = session.FlushCount;

        // 3. Metadata with stale expected version (4) must reject with ExpectedConcurrencyVersion without touching steps.
        var staleMeta = await repo.UpdateSessionMetadataAsync(
            ownerId,
            new PreparedUpdateBrewSessionMetadata(
                "sr-meta-stale",
                validHash,
                sessionId,
                4L,
                BrewSessionFieldPatch<string?>.Of("Should Fail"),
                default,
                default
            )
        );
        Assert.False(staleMeta.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, staleMeta.Error!.Kind);
        Assert.Equal("ExpectedConcurrencyVersion", staleMeta.Error.Field);
        Assert.Equal(flushesBeforeMetaStale, session.FlushCount);
        Assert.Equal(sessionQueriesBeforeMetaStale + 1, session.SessionQueryCount);
        Assert.Equal(stepQueriesBeforeMetaStale, session.StepQueryCount);
        Assert.Same(
            staleStep0Tracked,
            db.ChangeTracker.Entries<BrewSessionStepRow>()
                .Single(e => e.Entity.Id == mashStepId)
                .Entity
        );
        Assert.Same(
            staleStep1Tracked,
            db.ChangeTracker.Entries<BrewSessionStepRow>()
                .Single(e => e.Entity.Id == heatStepId)
                .Entity
        );
        Assert.Equal(EntityState.Unchanged, db.Entry(staleStep0Tracked).State);
        Assert.Equal(EntityState.Unchanged, db.Entry(staleStep1Tracked).State);

        // 4. Metadata with fresh version (5) succeeds, tracks fresh session, leaves unchanged steps & unrelated rows intact.
        var freshMeta = await repo.UpdateSessionMetadataAsync(
            ownerId,
            new PreparedUpdateBrewSessionMetadata(
                "sr-meta-fresh",
                validHash,
                sessionId,
                5L,
                BrewSessionFieldPatch<string?>.Of("Renamed After External"),
                default,
                default
            )
        );
        Assert.True(freshMeta.IsSuccess, $"Unexpected error: {freshMeta.Error}");
        Assert.Equal(6L, freshMeta.Value!.SessionConcurrencyVersion);
        Assert.False(freshMeta.Value.SessionDetails.RemindersEnabled);
        var metaMashStep = freshMeta.Value.SessionDetails.ActualSteps.Single(s =>
            s.StepId == mashStepId
        );
        Assert.Equal("ext-note", metaMashStep.Notes);
        Assert.Equal(extEstStart, metaMashStep.EstimatedStartAt);
        Assert.Equal(
            6L,
            session.ReadDurableSnapshot().Sessions.Single(s => s.Id == sessionId).ConcurrencyVersion
        );
        Assert.Equal("Renamed After External", session.Sessions[0].Name);
        Assert.Equal(6L, session.Sessions[0].ConcurrencyVersion);
        var freshSessionTracked = db
            .ChangeTracker.Entries<BrewSessionRow>()
            .Single(e => e.Entity.Id == sessionId)
            .Entity;
        Assert.Equal(6L, freshSessionTracked.ConcurrencyVersion);
        Assert.NotSame(staleSessionTracked, freshSessionTracked);
        Assert.Same(
            staleStep0Tracked,
            db.ChangeTracker.Entries<BrewSessionStepRow>()
                .Single(e => e.Entity.Id == mashStepId)
                .Entity
        );
        Assert.Same(
            otherSession,
            db.ChangeTracker.Entries<BrewSessionRow>()
                .Single(e => e.Entity.Id == otherSessionId)
                .Entity
        );
        Assert.Same(
            otherStep,
            db.ChangeTracker.Entries<BrewSessionStepRow>()
                .Single(e => e.Entity.Id == otherStepId)
                .Entity
        );
        Assert.Same(
            otherPlan,
            db.ChangeTracker.Entries<BrewPlanRow>().Single(e => e.Entity.Id == otherPlanId).Entity
        );

        // 5a. StartStep with stale session version (5) must reject with ExpectedSessionConcurrencyVersion.
        var flushesBeforeStaleSession = session.FlushCount;
        var staleStepSession = await repo.StartStepAsync(
            ownerId,
            new PreparedStartBrewSessionStep(
                "sr-step-stale-session",
                validHash,
                sessionId,
                mashStepId,
                5L,
                2L,
                extStart,
                null
            )
        );
        Assert.False(staleStepSession.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, staleStepSession.Error!.Kind);
        Assert.Equal("ExpectedSessionConcurrencyVersion", staleStepSession.Error.Field);
        Assert.Equal(flushesBeforeStaleSession, session.FlushCount);

        // 5b. StartStep with stale step version (1) must reject with ExpectedStepConcurrencyVersion.
        var stepQueriesBeforeStale = session.StepQueryCount;
        var flushesBeforeStaleStep = session.FlushCount;
        var staleStep = await repo.StartStepAsync(
            ownerId,
            new PreparedStartBrewSessionStep(
                "sr-step-stale",
                validHash,
                sessionId,
                mashStepId,
                6L,
                1L,
                extStart,
                null
            )
        );
        Assert.False(staleStep.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, staleStep.Error!.Kind);
        Assert.Equal("ExpectedStepConcurrencyVersion", staleStep.Error.Field);
        Assert.Equal(stepQueriesBeforeStale + 1, session.StepQueryCount);
        Assert.Equal(flushesBeforeStaleStep, session.FlushCount);

        // 6. StartStep with fresh versions (session 6, step 2) succeeds with fresh notes, versions & cascade.
        var freshStep = await repo.StartStepAsync(
            ownerId,
            new PreparedStartBrewSessionStep(
                "sr-step-fresh",
                validHash,
                sessionId,
                mashStepId,
                6L,
                2L,
                extStart,
                null
            )
        );
        Assert.True(freshStep.IsSuccess, $"Unexpected error: {freshStep.Error}");
        Assert.Equal(7L, freshStep.Value!.SessionConcurrencyVersion);
        Assert.Equal(3L, freshStep.Value.UpdatedStep.ConcurrencyVersion);
        Assert.Equal("ext-note", freshStep.Value.UpdatedStep.Notes);
        Assert.Equal(extEstStart, freshStep.Value.UpdatedStep.EstimatedStartAt);
        var cascaded = freshStep.Value.Steps.Single(s => s.StepId == heatStepId);
        Assert.Equal(3L, cascaded.ConcurrencyVersion);
        Assert.Equal(extStart.AddSeconds(3600), cascaded.EstimatedStartAt);
        Assert.Equal(extStart.AddSeconds(4800), cascaded.EstimatedEndAt);

        var durableAfterStart = session.ReadDurableSnapshot();
        Assert.Equal(
            7L,
            durableAfterStart.Sessions.Single(s => s.Id == sessionId).ConcurrencyVersion
        );
        var durableStep0 = durableAfterStart.Steps.Single(s => s.Id == mashStepId);
        Assert.Equal("Active", durableStep0.Status);
        Assert.Equal(3L, durableStep0.ConcurrencyVersion);

        var freshStep0Tracked = db
            .ChangeTracker.Entries<BrewSessionStepRow>()
            .Single(e => e.Entity.Id == mashStepId)
            .Entity;
        var freshStep1Tracked = db
            .ChangeTracker.Entries<BrewSessionStepRow>()
            .Single(e => e.Entity.Id == heatStepId)
            .Entity;
        Assert.Equal(3L, freshStep0Tracked.ConcurrencyVersion);
        Assert.Equal(3L, freshStep1Tracked.ConcurrencyVersion);
        Assert.NotSame(staleStep0Tracked, freshStep0Tracked);
        Assert.Same(otherSession, db.Entry(otherSession).Entity);
        Assert.Same(otherStep, db.Entry(otherStep).Entity);
        Assert.Same(otherPlan, db.Entry(otherPlan).Entity);
        Assert.Equal(EntityState.Unchanged, db.Entry(otherSession).State);
        Assert.Equal(EntityState.Unchanged, db.Entry(otherStep).State);
        Assert.Equal(EntityState.Unchanged, db.Entry(otherPlan).State);

        // 7. Dirty context guard remains intact and does not detach modified rows.
        otherSession.Name = "Dirty Unrelated";
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.UpdateSessionMetadataAsync(
                ownerId,
                new PreparedUpdateBrewSessionMetadata(
                    "sr-dirty-meta",
                    validHash,
                    sessionId,
                    7L,
                    BrewSessionFieldPatch<string?>.Of("Blocked"),
                    default,
                    default
                )
            )
        );
        Assert.Equal(EntityState.Modified, db.Entry(otherSession).State);
        Assert.Equal("Dirty Unrelated", otherSession.Name);
    }

    [Fact]
    public async Task Step_only_flush_preserves_role_pointers_on_unchanged_session()
    {
        var session = CreateStandardSession("Brewing", 5L, boilStepId: null);
        session.EmulateIdentityResolution = true;
        session.Steps.AddRange([
            CreateStep(mashStepId, planMashStepId, "Mash", 0, "Pending", 1L),
            CreateStep(heatStepId, planHeatStepId, "Heat", 1, "Pending", 1L),
            CreateStep(boilStepId, planBoilStepId, "Boil", 2, "Pending", 1L),
        ]);
        var source = Assert.Single(session.Sessions);
        source.MashInStepId = mashStepId;
        source.MashOutStepId = heatStepId;
        source.GravityCheckStepId = boilStepId;
        using var db = CreateDummyDbContext(baseNow);
        session.TrackedContext = db;
        await session.BeginAsync(CancellationToken.None);
        var edited = await session
            .GetTable<BrewSessionStepRow>()
            .SingleAsync(s => s.Id == heatStepId);
        edited.Notes = "step only";
        await session.FlushAsync(CancellationToken.None);
        await session.CommitAsync(CancellationToken.None);

        var stored = Assert.Single(session.Sessions);
        Assert.Equal(mashStepId, stored.MashInStepId);
        Assert.Equal(heatStepId, stored.MashOutStepId);
        Assert.Equal(boilStepId, stored.GravityCheckStepId);
        Assert.Equal(5L, stored.ConcurrencyVersion);
        Assert.Equal("step only", session.Steps.Single(s => s.Id == heatStepId).Notes);
    }

    [Fact]
    public async Task Identity_mode_flush_rejects_stale_concurrent_updates_atomically_without_version_regression()
    {
        // Both-stale control and isolated step-stale control; a valid earlier session must not be published.
        foreach (var sessionStale in new[] { true, false })
        {
            var session = CreateStandardSession("Brewing", 5L, boilStepId: null);
            session.Sessions[0].Name = "Initial Name";
            session.Sessions[0].RemindersEnabled = false;
            var step = CreateStep(mashStepId, planMashStepId, "Mash", 0, "Pending", 5L);
            step.Notes = "initial-note";
            session.Steps.Add(step);
            session.EmulateIdentityResolution = true;

            using var db = CreateDummyDbContext(baseNow);
            session.TrackedContext = db;
            var trackedSession = await session
                .GetTable<BrewSessionRow>()
                .SingleAsync(s => s.Id == sessionId);
            var trackedStep = await session
                .GetTable<BrewSessionStepRow>()
                .SingleAsync(s => s.Id == mashStepId);

            trackedSession.Name = "Local Stale Name";
            trackedStep.Notes = "local-stale-note";

            // Only the step is stale in the second pass.
            if (sessionStale)
            {
                session.Sessions[0].ConcurrencyVersion = 8L;
                session.Sessions[0].Name = "External Winner Name";
            }

            session.Steps[0].ConcurrencyVersion = 8L;
            session.Steps[0].Notes = "external-winner-note";

            await session.BeginAsync(CancellationToken.None);
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
                session.FlushAsync(CancellationToken.None)
            );
            await session.RollbackAsync(CancellationToken.None);

            Assert.Equal(sessionStale ? 8L : 5L, session.Sessions[0].ConcurrencyVersion);
            Assert.Equal(
                sessionStale ? "External Winner Name" : "Initial Name",
                session.Sessions[0].Name
            );
            Assert.False(session.Sessions[0].RemindersEnabled);
            Assert.Equal(8L, session.Steps[0].ConcurrencyVersion);
            Assert.Equal("external-winner-note", session.Steps[0].Notes);
        }

        // Case B: session still at v5, step externally removed -> conflict is atomic (session not updated either).
        {
            var session = CreateStandardSession("Brewing", 5L, boilStepId: null);
            session.Sessions[0].Name = "Initial Name";
            var step = CreateStep(mashStepId, planMashStepId, "Mash", 0, "Pending", 5L);
            session.Steps.Add(step);
            session.EmulateIdentityResolution = true;

            using var db = CreateDummyDbContext(baseNow);
            session.TrackedContext = db;
            var trackedSession = await session
                .GetTable<BrewSessionRow>()
                .SingleAsync(s => s.Id == sessionId);
            var trackedStep = await session
                .GetTable<BrewSessionStepRow>()
                .SingleAsync(s => s.Id == mashStepId);

            trackedSession.Name = "Should Not Apply";
            trackedStep.Notes = "ghost-note";

            session.Steps.Clear();

            await session.BeginAsync(CancellationToken.None);
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
                session.FlushAsync(CancellationToken.None)
            );
            await session.RollbackAsync(CancellationToken.None);

            Assert.Equal(5L, session.Sessions[0].ConcurrencyVersion);
            Assert.Equal("Initial Name", session.Sessions[0].Name);
        }
    }

    [Fact]
    public async Task StepRecalculationTestStore_commit_publishes_last_flush_and_ignores_post_flush_mutations()
    {
        var session = CreateStandardSession("Brewing", 4L, boilStepId: null);
        session.Steps.Add(CreateStep(mashStepId, planMashStepId, "Mash", 0, "Pending", 1L));
        var baseline = session.ReadDurableSnapshot();

        // Write A, flush, mutate to B without flush, commit => durable is A.
        await session.BeginAsync(CancellationToken.None);
        session.Steps[0].Status = "Active";
        session.Steps[0].ConcurrencyVersion = 2L;
        await session.FlushAsync(CancellationToken.None);

        session.Steps[0].Status = "Completed";
        session.Steps[0].ConcurrencyVersion = 3L;
        await session.CommitAsync(CancellationToken.None);

        var durableAfterCommit = session.ReadDurableSnapshot();
        var committedStep = durableAfterCommit.Steps.Single(s => s.Id == mashStepId);
        Assert.Equal("Active", committedStep.Status);
        Assert.Equal(2L, committedStep.ConcurrencyVersion);

        // Commit again without flush does not publish un-flushed B.
        await session.CommitAsync(CancellationToken.None);
        StepRecalculationTestStore.AssertSnapshotsEqual(
            durableAfterCommit,
            session.ReadDurableSnapshot()
        );

        // Rollback after flush discards tentative and preserves committed durable snapshot.
        await session.BeginAsync(CancellationToken.None);
        session.Steps[0].Status = "Skipped";
        session.Steps[0].ConcurrencyVersion = 4L;
        await session.FlushAsync(CancellationToken.None);
        await session.RollbackAsync(CancellationToken.None);

        Assert.Null(session.Store.TentativeSnapshot);
        StepRecalculationTestStore.AssertSnapshotsEqual(
            durableAfterCommit,
            session.ReadDurableSnapshot()
        );
        Assert.NotEqual(
            baseline.Steps.Single(s => s.Id == mashStepId).Status,
            session.ReadDurableSnapshot().Steps.Single(s => s.Id == mashStepId).Status
        );
    }

    private static StepsAutoRecalcTestSession CreateStandardSession(
        string status,
        long concurrencyVersion,
        Guid? boilStepId,
        DateTimeOffset? hopOccurredAt = null
    )
    {
        var session = new StepsAutoRecalcTestSession();
        session.Plans.Add(
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                SourceRecipeVersionId = Guid.NewGuid(),
                SourceRecipeName = "Steps Recalc Recipe",
                SchedulePrecision = "Date",
                CurrentRevisionId = planRevisionId,
                FrozenRevisionId = planRevisionId,
                Name = "Steps Recalc Plan",
                Status = "Started",
                CreatedAt = baseNow.AddDays(-5),
                UpdatedAt = baseNow.AddDays(-5),
                ConcurrencyVersion = 2L,
            }
        );
        session.PlanRevisions.Add(
            new BrewPlanRevisionRow
            {
                Id = planRevisionId,
                UserId = ownerId,
                BrewPlanId = planId,
                SourceRecipeVersionId = Guid.NewGuid(),
                RevisionNumber = 1,
                NameSnapshot = "Steps Recalc Plan",
                TargetVolumeMl = 20_000m,
                CreatedAt = baseNow.AddDays(-5),
            }
        );
        session.PlanSteps.AddRange([
            new BrewPlanStepRow
            {
                Id = planMashStepId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                Kind = "Timed",
                Name = "Mash 65C",
                Position = 0,
                DurationSeconds = 3600,
            },
            new BrewPlanStepRow
            {
                Id = planHeatStepId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                Kind = "Heating",
                Name = "Heat to Boil",
                Position = 1,
                DurationSeconds = 1200,
            },
            new BrewPlanStepRow
            {
                Id = planBoilStepId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                Kind = "Timed",
                Name = "Boil",
                Position = 2,
                DurationSeconds = 3600,
            },
        ]);
        session.Sessions.Add(
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                Name = "Steps Recalc Session",
                Status = status,
                StartedAt = baseNow.AddHours(-4),
                BoilStepId = boilStepId,
                CreatedAt = baseNow.AddHours(-4),
                UpdatedAt = baseNow.AddHours(-1),
                ConcurrencyVersion = concurrencyVersion,
            }
        );

        SeedSelectedDensity(session, "OG", "PostBoil", "BeforeAlcohol", 1.050m);
        SeedSelectedDensity(session, "FG", "Fermentation", "AlcoholPresent", 1.010m);
        SeedSelectedDensity(session, "PreBoilGravity", "PreBoil", "BeforeAlcohol", 1.050m);
        SeedSelectedPostBoilVolume(session, 20m);

        var usageId = Guid.NewGuid();
        var usageRevId = Guid.NewGuid();
        session.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = usageId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                CurrentRevisionId = usageRevId,
                CreatedAt = baseNow.AddHours(-3),
                UpdatedAt = baseNow.AddHours(-3),
                ConcurrencyVersion = 1L,
            }
        );
        session.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = usageRevId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                UsageId = usageId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                IsVoid = false,
                IngredientKind = "Hop",
                OriginalName = "Cascade",
                Amount = 30m,
                Unit = "g",
                Form = "WholeLeaf",
                AlphaAcidPercent = 12m,
                OccurredAt = hopOccurredAt ?? baseNow.AddHours(-1),
                CreatedAt = baseNow.AddHours(-3),
            }
        );

        return session;
    }

    private static BrewSessionStepRow CreateStep(
        Guid stepId,
        Guid planStepId,
        string name,
        int position,
        string status,
        long concurrencyVersion,
        DateTimeOffset? actualStartAt = null,
        DateTimeOffset? actualEndAt = null
    ) =>
        new()
        {
            Id = stepId,
            UserId = ownerId,
            BrewSessionId = sessionId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanStepId = planStepId,
            Kind = "Timed",
            NameSnapshot = name,
            Position = position,
            Status = status,
            EstimatedStartAt = baseNow.AddHours(-2),
            EstimatedEndAt = baseNow.AddHours(-1),
            ActualStartAt = actualStartAt,
            ActualEndAt = actualEndAt,
            CreatedAt = baseNow.AddHours(-3),
            UpdatedAt = baseNow.AddHours(-1),
            ConcurrencyVersion = concurrencyVersion,
        };

    private static BrewCalculationRow MakeForecastCalc(Guid id, long sessionVersion) =>
        new()
        {
            Id = id,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            BrewSessionId = sessionId,
            Scope = "ActualForecast",
            PlanVersion = 2L,
            SessionVersion = sessionVersion,
            EngineVersion = "1.0.0",
            EfficiencySource = "Unknown",
            MissingInputCodes = [],
            CreatedAt = baseNow.AddMinutes(-30),
        };

    private static void SeedSelectedDensity(
        StepsAutoRecalcTestSession session,
        string role,
        string stage,
        string context,
        decimal sg
    )
    {
        var mId = Guid.NewGuid();
        var rId = Guid.NewGuid();
        session.Measurements.Add(
            new BrewMeasurementRow
            {
                Id = mId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Kind = "Density",
                CurrentRevisionId = rId,
                CreatedAt = baseNow.AddHours(-2),
                UpdatedAt = baseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
        session.MeasurementRevisions.Add(
            new MeasurementRevisionRow
            {
                Id = rId,
                UserId = ownerId,
                MeasurementId = mId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                RawValue = sg,
                RawUnit = "SG",
                Stage = stage,
                Method = "Hydrometer",
                TemperatureC = 20m,
                CalibrationTemperatureC = 20m,
                ObservedOn = DateOnly.FromDateTime(baseNow.UtcDateTime),
                ObservedTimeZone = "UTC",
                TimePrecision = "Date",
                FermentationContext = context,
                IsVoid = false,
                CreatedAt = baseNow.AddHours(-2),
            }
        );
        session.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = role,
                MeasurementId = mId,
                OperationId = Guid.NewGuid(),
                CreatedAt = baseNow.AddHours(-2),
                UpdatedAt = baseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
    }

    private static void SeedSelectedPostBoilVolume(
        StepsAutoRecalcTestSession session,
        decimal liters
    )
    {
        var mId = Guid.NewGuid();
        var rId = Guid.NewGuid();
        session.Measurements.Add(
            new BrewMeasurementRow
            {
                Id = mId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Kind = "Volume",
                CurrentRevisionId = rId,
                CreatedAt = baseNow.AddHours(-2),
                UpdatedAt = baseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
        session.MeasurementRevisions.Add(
            new MeasurementRevisionRow
            {
                Id = rId,
                UserId = ownerId,
                MeasurementId = mId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                RawValue = liters,
                RawUnit = "L",
                Stage = "PostBoil",
                Method = "Volumetric",
                ObservedOn = DateOnly.FromDateTime(baseNow.UtcDateTime),
                ObservedTimeZone = "UTC",
                TimePrecision = "Date",
                FermentationContext = "Unknown",
                IsVoid = false,
                CreatedAt = baseNow.AddHours(-2),
            }
        );
        session.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "PostBoilVolume",
                MeasurementId = mId,
                OperationId = Guid.NewGuid(),
                CreatedAt = baseNow.AddHours(-2),
                UpdatedAt = baseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
    }

    private static IBrewSessionStepCommands CreateStepCommands(
        BrewSessionWriteRepository repository
    ) => new BrewSessionStepCommands(new FixedCommandAccessService(ownerId), repository);

    private sealed class FixedCommandAccessService(Guid userId) : ICommandAccessService
    {
        public (Guid UserId, CommandError? Error) CheckMutationAccess(
            CancellationToken cancellationToken = default
        ) => (userId, null);
    }

    private static BrewSessionWriteRepository CreateRealRepo(
        StepsAutoRecalcTestSession session,
        IBrewActualResultAutoRecalculator? recalcOverride = null,
        BrewBotDbContext? dbOverride = null
    )
    {
        var clock = new FixedTimeProvider(baseNow);
        var uow = new EfUnitOfWork(session, clock);
        var db = dbOverride ?? BrewSessionBoilStepTestData.CreateDummyDbContext(baseNow);
        session.TrackedContext = db;
        var writer = new BrewActualResultWriter(
            uow,
            new BrewActualResultCalculator(
                new BrewMeasurementCorrectionService(
                    new MeasurementCorrectionCalculator(),
                    new UnitConversionCalculator()
                ),
                new MeasurementCorrectionCalculator(),
                new BrewRecipeAndBatchCalculator()
            )
        );
        var recalc = recalcOverride ?? new BrewActualResultAutoRecalculator(uow, db, writer);
        return new BrewSessionWriteRepository(
            uow,
            db,
            new BrewPlanReservationReadRepository(uow),
            new BrewVolumeAndEquipmentCalculator(),
            recalc,
            clock
        );
    }

    private static BrewBotDbContext CreateDummyDbContext(DateTimeOffset now) =>
        BrewSessionBoilStepTestData.CreateDummyDbContext(now);

    private sealed class StepsAutoRecalcTestSession : IUnitOfWorkSession
    {
        private readonly Dictionary<Guid, string> capturedAuditJson = [];
        private List<BrewSessionRow>? stagedSessions;
        private List<BrewSessionStepRow>? stagedSteps;

        public List<DomainOperationRow> Operations { get; } = [];
        public List<DomainAuditRow> Audits { get; } = [];
        public List<BrewSessionRow> Sessions { get; } = [];
        public List<BrewSessionStepRow> Steps { get; } = [];
        public List<BrewPlanRow> Plans { get; } = [];
        public List<BrewPlanRevisionRow> PlanRevisions { get; } = [];
        public List<BrewPlanStepRow> PlanSteps { get; } = [];
        public List<BrewPlanIngredientRow> PlanIngredients { get; } = [];
        public List<BrewPlanEquipmentRow> PlanEquipment { get; } = [];
        public List<EquipmentRow> Equipment { get; } = [];
        public List<InventoryItemRow> InventoryItems { get; } = [];
        public List<InventoryReservationRow> Reservations { get; } = [];
        public List<BrewMeasurementSelectionRow> Selections { get; } = [];
        public List<BrewMeasurementRow> Measurements { get; } = [];
        public List<MeasurementRevisionRow> MeasurementRevisions { get; } = [];
        public List<MeasurementCorrectionRow> MeasurementCorrections { get; } = [];
        public List<BrewIngredientUsageRow> Usages { get; } = [];
        public List<BrewUsageRevisionRow> UsageRevisions { get; } = [];
        public List<BrewEventRow> Events { get; } = [];
        public List<BrewCalculationRow> Calculations { get; } = [];
        public List<CalculationMeasurementInputRow> CalculationMeasurementInputs { get; } = [];
        public List<CalculationUsageInputRow> CalculationUsageInputs { get; } = [];
        public List<ConversationMessageRow> Messages { get; } = [];

        public bool HasQueryFault => false;
        public bool EmulateIdentityResolution { get; set; }
        public bool TrackQueriedRows { get; set; }
        public BrewBotDbContext? TrackedContext { get; set; }
        public bool HasPendingChanges => this.TrackedContext?.ChangeTracker.HasChanges() == true;
        public int BeginCount { get; private set; }
        public int FlushCount { get; private set; }
        public int CommitCount { get; private set; }
        public int RollbackCount { get; private set; }
        public StepRecalculationTestStore Store { get; } = new();

        public StepRecalcSnapshot CaptureSnapshot() =>
            this.CaptureSnapshotFrom(this.Sessions, this.Steps);

        private StepRecalcSnapshot CaptureSnapshotFrom(
            IReadOnlyList<BrewSessionRow> sessions,
            IReadOnlyList<BrewSessionStepRow> steps
        ) =>
            StepRecalculationTestStore.Capture(
                sessions,
                steps,
                this.Operations,
                this.Audits,
                this.Events,
                this.Calculations,
                this.CalculationMeasurementInputs,
                this.CalculationUsageInputs,
                equipmentUses: null,
                this.MeasurementCorrections
            );

        public StepRecalcSnapshot ReadDurableSnapshot() =>
            this.Store.ReadDurable(this.CaptureSnapshot);

        public int SessionQueryCount { get; private set; }
        public int StepQueryCount { get; private set; }

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (typeof(T) == typeof(DomainOperationRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<DomainOperationRow>(this.Operations);
            }

            if (typeof(T) == typeof(DomainAuditRow))
            {
                foreach (var audit in this.Audits)
                {
                    if (this.capturedAuditJson.TryGetValue(audit.Id, out var json))
                    {
                        audit.Details = JsonDocument.Parse(json);
                    }
                }

                return (IQueryable<T>)new TestAsyncEnumerable<DomainAuditRow>(this.Audits);
            }

            if (typeof(T) == typeof(BrewSessionRow))
            {
                this.SessionQueryCount++;
                if (this.EmulateIdentityResolution)
                {
                    return (IQueryable<T>)
                        (object)
                            new StepRecalculationIdentityQuery<BrewSessionRow, BrewSessionRow>(
                                this.Sessions,
                                this.ResolveOrAttachSession
                            );
                }

                if (this.TrackQueriedRows)
                {
                    return (IQueryable<T>)
                        (object)
                            new StepRecalculationIdentityQuery<BrewSessionRow, BrewSessionRow>(
                                this.Sessions,
                                this.AttachIfDetachedSession
                            );
                }

                return (IQueryable<T>)new TestAsyncEnumerable<BrewSessionRow>(this.Sessions);
            }

            if (typeof(T) == typeof(BrewSessionStepRow))
            {
                this.StepQueryCount++;
                if (this.EmulateIdentityResolution)
                {
                    return (IQueryable<T>)
                        (object)
                            new StepRecalculationIdentityQuery<
                                BrewSessionStepRow,
                                BrewSessionStepRow
                            >(this.Steps, this.ResolveOrAttachStep);
                }

                if (this.TrackQueriedRows)
                {
                    return (IQueryable<T>)
                        (object)
                            new StepRecalculationIdentityQuery<
                                BrewSessionStepRow,
                                BrewSessionStepRow
                            >(this.Steps, this.AttachIfDetachedStep);
                }

                return (IQueryable<T>)new TestAsyncEnumerable<BrewSessionStepRow>(this.Steps);
            }

            if (typeof(T) == typeof(BrewPlanRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewPlanRow>(this.Plans);
            }

            if (typeof(T) == typeof(BrewPlanRevisionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewPlanRevisionRow>(this.PlanRevisions);
            }

            if (typeof(T) == typeof(BrewPlanStepRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewPlanStepRow>(this.PlanSteps);
            }

            if (typeof(T) == typeof(BrewPlanIngredientRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewPlanIngredientRow>(this.PlanIngredients);
            }

            if (typeof(T) == typeof(BrewPlanEquipmentRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewPlanEquipmentRow>(this.PlanEquipment);
            }

            if (typeof(T) == typeof(EquipmentRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<EquipmentRow>(this.Equipment);
            }

            if (typeof(T) == typeof(InventoryItemRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<InventoryItemRow>(this.InventoryItems);
            }

            if (typeof(T) == typeof(InventoryReservationRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<InventoryReservationRow>(this.Reservations);
            }

            if (typeof(T) == typeof(BrewMeasurementSelectionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewMeasurementSelectionRow>(this.Selections);
            }

            if (typeof(T) == typeof(BrewMeasurementRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewMeasurementRow>(this.Measurements);
            }

            if (typeof(T) == typeof(MeasurementRevisionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<MeasurementRevisionRow>(this.MeasurementRevisions);
            }

            if (typeof(T) == typeof(MeasurementCorrectionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<MeasurementCorrectionRow>(this.MeasurementCorrections);
            }

            if (typeof(T) == typeof(BrewIngredientUsageRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewIngredientUsageRow>(this.Usages);
            }

            if (typeof(T) == typeof(BrewUsageRevisionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewUsageRevisionRow>(this.UsageRevisions);
            }

            if (typeof(T) == typeof(BrewEventRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewEventRow>(this.Events);
            }

            if (typeof(T) == typeof(BrewCalculationRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewCalculationRow>(this.Calculations);
            }

            if (typeof(T) == typeof(CalculationMeasurementInputRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<CalculationMeasurementInputRow>(
                        this.CalculationMeasurementInputs
                    );
            }

            if (typeof(T) == typeof(CalculationUsageInputRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<CalculationUsageInputRow>(this.CalculationUsageInputs);
            }

            if (typeof(T) == typeof(ConversationMessageRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<ConversationMessageRow>(this.Messages);
            }

            throw new NotSupportedException($"Unexpected table {typeof(T).Name}");
        }

        public void Add<T>(T entity)
            where T : class
        {
            switch (entity)
            {
                case DomainOperationRow op:
                    this.Operations.Add(op);
                    break;
                case DomainAuditRow audit:
                    this.Audits.Add(audit);
                    break;
                case BrewSessionRow session:
                    this.Sessions.Add(session);
                    break;
                case BrewSessionStepRow step:
                    this.Steps.Add(step);
                    break;
                case BrewEventRow ev:
                    this.Events.Add(ev);
                    break;
                case MeasurementCorrectionRow corr:
                    this.MeasurementCorrections.Add(corr);
                    break;
                case BrewCalculationRow calc:
                    this.Calculations.Add(calc);
                    break;
                case CalculationMeasurementInputRow mi:
                    this.CalculationMeasurementInputs.Add(mi);
                    break;
                case CalculationUsageInputRow ui:
                    this.CalculationUsageInputs.Add(ui);
                    break;
                default:
                    throw new NotSupportedException($"Unexpected Add {typeof(T).Name}");
            }
        }

        public void AddRange<T>(IReadOnlyCollection<T> entities)
            where T : class
        {
            foreach (var entity in entities)
            {
                this.Add(entity);
            }
        }

        public void Remove<T>(T entity)
            where T : class => throw new NotSupportedException();

        public void RemoveRange<T>(IReadOnlyCollection<T> entities)
            where T : class => throw new NotSupportedException();

        public Task BeginAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.BeginCount++;
            this.stagedSessions = null;
            this.stagedSteps = null;
            this.Store.Begin(this.CaptureSnapshot);
            return Task.CompletedTask;
        }

        public Task FlushAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.FlushCount++;
            foreach (var audit in this.Audits)
            {
                if (!this.capturedAuditJson.ContainsKey(audit.Id) && audit.Details is not null)
                {
                    this.capturedAuditJson[audit.Id] = JsonSerializer.Serialize(
                        audit.Details.RootElement
                    );
                }
            }

            if (this.EmulateIdentityResolution && this.TrackedContext is not null)
            {
                this.TrackedContext.ChangeTracker.DetectChanges();
                var modifiedSessions = this
                    .TrackedContext.ChangeTracker.Entries<BrewSessionRow>()
                    .Where(e => e.State == EntityState.Modified)
                    .ToList();
                var modifiedSteps = this
                    .TrackedContext.ChangeTracker.Entries<BrewSessionStepRow>()
                    .Where(e => e.State == EntityState.Modified)
                    .ToList();

                var baseSessions = this.stagedSessions ?? this.Sessions;
                var baseSteps = this.stagedSteps ?? this.Steps;

                // Validate concurrency for all modified rows before applying any changes.
                foreach (var entry in modifiedSessions)
                {
                    var target = baseSessions.SingleOrDefault(s => s.Id == entry.Entity.Id);
                    var originalVersion = (long)
                        entry.Property(nameof(BrewSessionRow.ConcurrencyVersion)).OriginalValue!;
                    if (target is null || target.ConcurrencyVersion != originalVersion)
                    {
                        throw new DbUpdateConcurrencyException(
                            $"Session {entry.Entity.Id} concurrency conflict (expected {originalVersion}, actual {target?.ConcurrencyVersion})."
                        );
                    }
                }

                foreach (var entry in modifiedSteps)
                {
                    var target = baseSteps.SingleOrDefault(s => s.Id == entry.Entity.Id);
                    var originalVersion = (long)
                        entry
                            .Property(nameof(BrewSessionStepRow.ConcurrencyVersion))
                            .OriginalValue!;
                    if (target is null || target.ConcurrencyVersion != originalVersion)
                    {
                        throw new DbUpdateConcurrencyException(
                            $"Step {entry.Entity.Id} concurrency conflict (expected {originalVersion}, actual {target?.ConcurrencyVersion})."
                        );
                    }
                }

                var tentativeSessions = baseSessions.Select(CloneSession).ToList();
                var tentativeSteps = baseSteps.Select(CloneStep).ToList();

                foreach (var entry in modifiedSessions)
                {
                    var target = tentativeSessions.Single(s => s.Id == entry.Entity.Id);
                    var originalVersion = (long)
                        entry.Property(nameof(BrewSessionRow.ConcurrencyVersion)).OriginalValue!;
                    ApplyModifiedProperties(entry, target);
                    target.ConcurrencyVersion = checked(originalVersion + 1L);
                    entry.Entity.ConcurrencyVersion = target.ConcurrencyVersion;
                }

                foreach (var entry in modifiedSteps)
                {
                    var target = tentativeSteps.Single(s => s.Id == entry.Entity.Id);
                    var originalVersion = (long)
                        entry
                            .Property(nameof(BrewSessionStepRow.ConcurrencyVersion))
                            .OriginalValue!;
                    ApplyModifiedProperties(entry, target);
                    target.ConcurrencyVersion = checked(originalVersion + 1L);
                    entry.Entity.ConcurrencyVersion = target.ConcurrencyVersion;
                }

                this.TrackedContext.ChangeTracker.AcceptAllChanges();
                this.stagedSessions = tentativeSessions;
                this.stagedSteps = tentativeSteps;
                this.Store.Flush(() => this.CaptureSnapshotFrom(tentativeSessions, tentativeSteps));
                return Task.CompletedTask;
            }

            this.Store.Flush(this.CaptureSnapshot);
            return Task.CompletedTask;
        }

        public Task CommitAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.CommitCount++;
            this.Store.Commit();
            if (
                this.EmulateIdentityResolution
                && this.stagedSessions is not null
                && this.stagedSteps is not null
            )
            {
                this.Sessions.Clear();
                this.Sessions.AddRange(this.stagedSessions);
                this.Steps.Clear();
                this.Steps.AddRange(this.stagedSteps);
                this.stagedSessions = null;
                this.stagedSteps = null;
            }

            return Task.CompletedTask;
        }

        private BrewSessionRow AttachIfDetachedSession(BrewSessionRow row)
        {
            if (
                this.TrackedContext is not null
                && this.TrackedContext.Entry(row).State == EntityState.Detached
            )
            {
                this.TrackedContext.Attach(row);
            }

            return row;
        }

        private BrewSessionStepRow AttachIfDetachedStep(BrewSessionStepRow row)
        {
            if (
                this.TrackedContext is not null
                && this.TrackedContext.Entry(row).State == EntityState.Detached
            )
            {
                this.TrackedContext.Attach(row);
            }

            return row;
        }

        private BrewSessionRow ResolveOrAttachSession(BrewSessionRow backing)
        {
            if (this.TrackedContext is null)
            {
                return backing;
            }

            var tracked = this
                .TrackedContext.ChangeTracker.Entries<BrewSessionRow>()
                .FirstOrDefault(e => e.State != EntityState.Detached && e.Entity.Id == backing.Id);
            if (tracked is not null)
            {
                return tracked.Entity;
            }

            var clone = CloneSession(backing);
            this.TrackedContext.Attach(clone);
            return clone;
        }

        private BrewSessionStepRow ResolveOrAttachStep(BrewSessionStepRow backing)
        {
            if (this.TrackedContext is null)
            {
                return backing;
            }

            var tracked = this
                .TrackedContext.ChangeTracker.Entries<BrewSessionStepRow>()
                .FirstOrDefault(e => e.State != EntityState.Detached && e.Entity.Id == backing.Id);
            if (tracked is not null)
            {
                return tracked.Entity;
            }

            var clone = CloneStep(backing);
            this.TrackedContext.Attach(clone);
            return clone;
        }

        private static BrewSessionRow CloneSession(BrewSessionRow backing) =>
            new()
            {
                Id = backing.Id,
                UserId = backing.UserId,
                BrewPlanId = backing.BrewPlanId,
                PlanRevisionId = backing.PlanRevisionId,
                Name = backing.Name,
                Status = backing.Status,
                StartedAt = backing.StartedAt,
                CompletedAt = backing.CompletedAt,
                CancelledAt = backing.CancelledAt,
                RemindersEnabled = backing.RemindersEnabled,
                InternalNotes = backing.InternalNotes,
                PublicNotes = backing.PublicNotes,
                BoilStepId = backing.BoilStepId,
                MashInStepId = backing.MashInStepId,
                MashOutStepId = backing.MashOutStepId,
                GravityCheckStepId = backing.GravityCheckStepId,
                CurrentCalculationId = backing.CurrentCalculationId,
                ArchivedAt = backing.ArchivedAt,
                CreatedAt = backing.CreatedAt,
                UpdatedAt = backing.UpdatedAt,
                ConcurrencyVersion = backing.ConcurrencyVersion,
            };

        private static BrewSessionStepRow CloneStep(BrewSessionStepRow backing) =>
            new()
            {
                Id = backing.Id,
                UserId = backing.UserId,
                BrewSessionId = backing.BrewSessionId,
                BrewPlanId = backing.BrewPlanId,
                PlanRevisionId = backing.PlanRevisionId,
                PlanStepId = backing.PlanStepId,
                ParentStepId = backing.ParentStepId,
                Kind = backing.Kind,
                NameSnapshot = backing.NameSnapshot,
                Position = backing.Position,
                Status = backing.Status,
                EstimatedStartAt = backing.EstimatedStartAt,
                EstimatedEndAt = backing.EstimatedEndAt,
                ActualStartAt = backing.ActualStartAt,
                ActualEndAt = backing.ActualEndAt,
                ConfirmedAt = backing.ConfirmedAt,
                Notes = backing.Notes,
                CreatedAt = backing.CreatedAt,
                UpdatedAt = backing.UpdatedAt,
                ConcurrencyVersion = backing.ConcurrencyVersion,
            };

        private static void ApplyModifiedProperties<T>(
            Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<T> entry,
            T target
        )
            where T : class
        {
            foreach (var prop in entry.Properties)
            {
                if (
                    !prop.IsModified
                    || string.Equals(
                        prop.Metadata.Name,
                        "ConcurrencyVersion",
                        StringComparison.Ordinal
                    )
                )
                {
                    continue;
                }

                prop.Metadata.PropertyInfo?.SetValue(target, prop.CurrentValue);
            }
        }

        public Task RollbackAsync(CancellationToken cancellationToken)
        {
            this.RollbackCount++;
            this.stagedSessions = null;
            this.stagedSteps = null;
            this.Store.Rollback();
            return Task.CompletedTask;
        }

        public Task DisposeTransactionAsync(CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class TrackingAutoRecalculator : IBrewActualResultAutoRecalculator
    {
        public int CallCount { get; private set; }

        public Task<
            CommandResult<BrewActualResultAutoRecalculationResult>
        > ApplyAfterDomainFlushAsync(
            BrewSessionRow session,
            BrewActualResultWriteContext context,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            return Task.FromResult(
                CommandResult<BrewActualResultAutoRecalculationResult>.Success(
                    new BrewActualResultAutoRecalculationResult(null)
                )
            );
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class NoOpDbInterceptor : DbCommandInterceptor
    {
        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result
        ) => InterceptionResult<int>.SuppressWithResult(0);

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));

        public override InterceptionResult<object> ScalarExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result
        ) => InterceptionResult<object>.SuppressWithResult(0);

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromResult(InterceptionResult<object>.SuppressWithResult(0));

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result
        ) => InterceptionResult<DbDataReader>.SuppressWithResult(new EmptyReader());

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        ) =>
            ValueTask.FromResult(
                InterceptionResult<DbDataReader>.SuppressWithResult(new EmptyReader())
            );
    }

    private sealed class EmptyReader : DbDataReader
    {
        public override int FieldCount => 0;
        public override int RecordsAffected => 0;
        public override bool HasRows => false;
        public override bool IsClosed => false;
        public override int Depth => 0;
        public override object this[int ordinal] => throw new NotSupportedException();
        public override object this[string name] => throw new NotSupportedException();

        public override bool GetBoolean(int ordinal) => throw new NotSupportedException();

        public override byte GetByte(int ordinal) => throw new NotSupportedException();

        public override long GetBytes(
            int ordinal,
            long dataOffset,
            byte[]? buffer,
            int bufferOffset,
            int length
        ) => 0;

        public override char GetChar(int ordinal) => throw new NotSupportedException();

        public override long GetChars(
            int ordinal,
            long dataOffset,
            char[]? buffer,
            int bufferOffset,
            int length
        ) => 0;

        public override string GetDataTypeName(int ordinal) => string.Empty;

        public override DateTime GetDateTime(int ordinal) => throw new NotSupportedException();

        public override decimal GetDecimal(int ordinal) => throw new NotSupportedException();

        public override double GetDouble(int ordinal) => throw new NotSupportedException();

        public override System.Collections.IEnumerator GetEnumerator() =>
            Array.Empty<object>().GetEnumerator();

        [return: DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicFields
                | DynamicallyAccessedMemberTypes.PublicProperties
        )]
        public override Type GetFieldType(int ordinal) => typeof(object);

        public override float GetFloat(int ordinal) => throw new NotSupportedException();

        public override Guid GetGuid(int ordinal) => throw new NotSupportedException();

        public override short GetInt16(int ordinal) => throw new NotSupportedException();

        public override int GetInt32(int ordinal) => throw new NotSupportedException();

        public override long GetInt64(int ordinal) => throw new NotSupportedException();

        public override string GetName(int ordinal) => string.Empty;

        public override int GetOrdinal(string name) => -1;

        public override string GetString(int ordinal) => string.Empty;

        public override object GetValue(int ordinal) => DBNull.Value;

        public override int GetValues(object[] values) => 0;

        public override bool IsDBNull(int ordinal) => true;

        public override bool NextResult() => false;

        public override bool Read() => false;
    }
}
