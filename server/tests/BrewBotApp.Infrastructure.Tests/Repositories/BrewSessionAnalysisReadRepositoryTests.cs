using System.Text.Json;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Persistence;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionAnalysisReadRepositoryTests
{
    private static readonly Guid ownerId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid otherOwnerId = Guid.Parse("10000000-0000-0000-0000-000000000002");
    private static readonly Guid planId = Guid.Parse("20000000-0000-0000-0000-000000000001");
    private static readonly Guid revId = Guid.Parse("20000000-0000-0000-0000-000000000002");
    private static readonly Guid sessionId = Guid.Parse("20000000-0000-0000-0000-000000000003");
    private static readonly Guid archivedSessionId = Guid.Parse(
        "20000000-0000-0000-0000-000000000004"
    );
    private static readonly DateTimeOffset t0 = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Boundary_guards_and_sql_translation_succeed()
    {
        var uow = new RepositoryTestUnitOfWork();
        Assert.Throws<ArgumentNullException>(() => new BrewSessionAnalysisReadRepository(null!));

        var repo = new BrewSessionAnalysisReadRepository(uow);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.LoadForecastSourceAsync(ownerId, sessionId, false, cts.Token)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.LoadForecastSourceAsync(Guid.Empty, sessionId, false)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.LoadForecastSourceAsync(ownerId, Guid.Empty, false)
        );

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.ListSessionTimelineAsync(
                ownerId,
                new BrewSessionTimelineQuery(sessionId),
                cts.Token
            )
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.ListSessionTimelineAsync(Guid.Empty, new BrewSessionTimelineQuery(sessionId))
        );

        // Verify EF Core SQL translation with Npgsql against real BrewBotDbContext
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused_sql_test;Username=u")
            .Options;
        await using var db = new BrewBotDbContext(options);

        var sqlEvents = db.Set<BrewEventRow>()
            .AsNoTracking()
            .Where(e => e.UserId == ownerId && e.BrewSessionId == sessionId)
            .OrderBy(e => e.CreatedAt)
            .ThenBy(e => e.Id)
            .Select(e => new
            {
                e.Id,
                e.OperationId,
                e.Kind,
                e.OccurredAt,
                e.Description,
                e.StepId,
                e.UsageId,
                e.MeasurementId,
                e.Metadata,
                e.CreatedAt,
            })
            .ToQueryString();
        Assert.Contains("brew_event", sqlEvents, StringComparison.Ordinal);

        var sqlUsages = db.Set<BrewIngredientUsageRow>()
            .AsNoTracking()
            .Where(u => u.UserId == ownerId && u.BrewSessionId == sessionId)
            .OrderBy(u => u.CreatedAt)
            .ThenBy(u => u.Id)
            .Select(u => new
            {
                u.Id,
                Revs = u.BrewUsageRevisionItems.OrderBy(r => r.RevisionNumber).ToList(),
                Allocs = u.UsageLedgerAllocationItems.OrderBy(a => a.CreatedAt).ToList(),
            })
            .ToQueryString();
        Assert.Contains("brew_ingredient_usage", sqlUsages, StringComparison.Ordinal);
        Assert.Contains("usage_ledger_allocation", sqlUsages, StringComparison.Ordinal);

        var sqlPreBoilMeasurements = BrewSessionAnalysisReadRepository
            .BuildPreBoilMeasurementsQuery(
                db.Set<BrewMeasurementSelectionRow>(),
                db.Set<BrewMeasurementRow>(),
                db.Set<MeasurementRevisionRow>(),
                ownerId,
                sessionId
            )
            .ToQueryString();
        Assert.Contains(
            "brew_measurement_selection",
            sqlPreBoilMeasurements,
            StringComparison.Ordinal
        );
        Assert.Contains("brew_measurement", sqlPreBoilMeasurements, StringComparison.Ordinal);
        Assert.Contains("measurement_revision", sqlPreBoilMeasurements, StringComparison.Ordinal);
        Assert.Contains("PreBoilGravity", sqlPreBoilMeasurements, StringComparison.Ordinal);
        Assert.Contains("PreBoilVolume", sqlPreBoilMeasurements, StringComparison.Ordinal);
        Assert.Equal(
            2,
            System
                .Text.RegularExpressions.Regex.Matches(
                    sqlPreBoilMeasurements,
                    @"\bLEFT\s+JOIN\b",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase
                )
                .Count
        );

        var sqlSessionVersion = BrewSessionAnalysisReadRepository
            .BuildSessionConcurrencyVersionQuery(
                db.Set<BrewSessionRow>(),
                ownerId,
                sessionId,
                includeArchived: false
            )
            .ToQueryString();
        Assert.Contains("brew_session", sqlSessionVersion, StringComparison.Ordinal);
        Assert.Contains("concurrency_version", sqlSessionVersion, StringComparison.Ordinal);
        Assert.Contains("archived_at", sqlSessionVersion, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CountingUnitOfWork_counts_async_measurement_executions_not_table_access_and_preserves_cancellation()
    {
        var innerUow = new RepositoryTestUnitOfWork();
        innerUow.RegisterTable([
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "PreBoilGravity",
                MeasurementId = Guid.NewGuid(),
                OperationId = Guid.NewGuid(),
                ConcurrencyVersion = 1L,
            },
        ]);
        innerUow.RegisterTable([
            new BrewMeasurementRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Kind = "Density",
                ConcurrencyVersion = 1L,
            },
        ]);
        innerUow.RegisterTable([
            MakeRev(
                Guid.NewGuid(),
                ownerId,
                sessionId,
                Guid.NewGuid(),
                1,
                Guid.NewGuid(),
                1.045m,
                "SG",
                "PreBoil",
                "Hydrometer",
                "BeforeAlcohol",
                isVoid: false,
                t0,
                timePrecision: "Instant"
            ),
        ]);

        var uow = new CountingUnitOfWork(innerUow);

        // Obtaining and composing a measurement query must NOT count as execution.
        var projected = uow.GetTable<BrewMeasurementSelectionRow>()
            .Where(s => s.UserId == ownerId)
            .Select(s => s.Id);
        Assert.Equal(0, uow.MeasurementSelectionQueryCount);

        // Enumerating the same projected query twice via ToListAsync must count 2.
        var first = await projected.ToListAsync();
        var second = await projected.ToListAsync();
        Assert.Single(first);
        Assert.Single(second);
        Assert.Equal(2, uow.MeasurementSelectionQueryCount);

        // Non-generic CreateQuery must propagate the observer.
        var nonGenericProjected =
            (IQueryable<Guid>)projected.Provider.CreateQuery(projected.Expression);
        Assert.Equal(2, uow.MeasurementSelectionQueryCount);
        var viaNonGeneric = await nonGenericProjected.ToListAsync();
        Assert.Single(viaNonGeneric);
        Assert.Equal(3, uow.MeasurementSelectionQueryCount);

        // Independent async scalar and list queries on BrewMeasurementRow and MeasurementRevisionRow must count.
        var measQuery = uow.GetTable<BrewMeasurementRow>().Where(m => m.UserId == ownerId);
        var revQuery = uow.GetTable<MeasurementRevisionRow>().Where(r => r.UserId == ownerId);
        Assert.Equal(3, uow.MeasurementSelectionQueryCount);

        Assert.Equal(1, await measQuery.CountAsync());
        Assert.Equal(4, uow.MeasurementSelectionQueryCount);
        Assert.Single(await measQuery.ToListAsync());
        Assert.Equal(5, uow.MeasurementSelectionQueryCount);

        Assert.Equal(1, await revQuery.CountAsync());
        Assert.Equal(6, uow.MeasurementSelectionQueryCount);
        Assert.Single(await revQuery.ToListAsync());
        Assert.Equal(7, uow.MeasurementSelectionQueryCount);

        // Canceled executions must throw and not increment the counter.
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            projected.ToListAsync(cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() => measQuery.CountAsync(cts.Token));
        Assert.Equal(7, uow.MeasurementSelectionQueryCount);

        // Default unobserved TestAsyncQueryable remains usable and isolated.
        var unobserved = new[] { 1, 2, 3 }.AsTestAsyncQueryable().Where(x => x > 1);
        Assert.Equal(2, await unobserved.CountAsync());
        Assert.Equal(7, uow.MeasurementSelectionQueryCount);
    }

    [Fact]
    public async Task LoadForecastSourceAsync_resolves_shared_plan_ingredient_timing_consistently_and_reflects_step_changes_between_calls()
    {
        var uow = new RepositoryTestUnitOfWork();
        var piLateValid = Guid.NewGuid();
        var piAllInvalid = Guid.NewGuid();
        var piMissingSteps = Guid.NewGuid();
        var piUnused = Guid.NewGuid();
        var parentBoilId = Guid.NewGuid();

        var uLate1 = Guid.NewGuid();
        var uLate2 = Guid.NewGuid();
        var uLate3 = Guid.NewGuid();
        var uInv1 = Guid.NewGuid();
        var uInv2 = Guid.NewGuid();
        var uMiss1 = Guid.NewGuid();
        var uMiss2 = Guid.NewGuid();
        var revLate1 = Guid.NewGuid();
        var revLate2 = Guid.NewGuid();
        var revLate3 = Guid.NewGuid();
        var revInv1 = Guid.NewGuid();
        var revInv2 = Guid.NewGuid();
        var revMiss1 = Guid.NewGuid();
        var revMiss2 = Guid.NewGuid();

        uow.RegisterTable([
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Status = "Brewing",
                StartedAt = t0,
                ConcurrencyVersion = 1L,
            },
        ]);
        uow.RegisterTable([
            new BrewPlanRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                NameSnapshot = "Timing Index Plan",
                TargetVolumeMl = 20000m,
                TargetVolumeBasis = "IntoFermenter",
                EfficiencyPercent = 75m,
                EfficiencyBasis = "IntoFermenter",
            },
        ]);
        uow.RegisterTable([
            new BrewPlanIngredientRow
            {
                Id = piLateValid,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                IngredientKind = "Hop",
                OriginalName = "Late Valid Hop",
                Amount = 20m,
                Unit = "g",
                Stage = "Whirlpool",
            },
            new BrewPlanIngredientRow
            {
                Id = piAllInvalid,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                IngredientKind = "Hop",
                OriginalName = "All Invalid Hop",
                Amount = 15m,
                Unit = "g",
                Stage = "Boil",
            },
            new BrewPlanIngredientRow
            {
                Id = piMissingSteps,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                IngredientKind = "Hop",
                OriginalName = "No Steps Hop",
                Amount = 10m,
                Unit = "g",
                Stage = "Boil",
            },
            new BrewPlanIngredientRow
            {
                Id = piUnused,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                IngredientKind = "Hop",
                OriginalName = "Unused Hop",
                Amount = 5m,
                Unit = "g",
                Stage = "Boil",
            },
        ]);
        uow.RegisterTable([
            MakePlanStep(
                parentBoilId,
                ownerId,
                planId,
                revId,
                position: 1,
                kind: "Timed",
                name: "Boil",
                parentId: null,
                ingId: null,
                duration: 3600,
                offset: null,
                minT: 99m,
                maxT: 99m
            ),
            // piLateValid: invalid negative duration, invalid negative offset, invalid excess offset with bogus temp, then valid late step
            MakePlanStep(
                Guid.NewGuid(),
                ownerId,
                planId,
                revId,
                position: 10,
                kind: "Action",
                name: "NegDur",
                parentId: parentBoilId,
                ingId: piLateValid,
                duration: -10,
                offset: null,
                minT: 91m,
                maxT: 91m
            ),
            MakePlanStep(
                Guid.NewGuid(),
                ownerId,
                planId,
                revId,
                position: 11,
                kind: "Action",
                name: "NegOff",
                parentId: parentBoilId,
                ingId: piLateValid,
                duration: null,
                offset: -5,
                minT: 92m,
                maxT: 92m
            ),
            MakePlanStep(
                Guid.NewGuid(),
                ownerId,
                planId,
                revId,
                position: 12,
                kind: "Action",
                name: "ExcessOff",
                parentId: parentBoilId,
                ingId: piLateValid,
                duration: null,
                offset: 5000,
                minT: 93m,
                maxT: 93m
            ),
            MakePlanStep(
                Guid.NewGuid(),
                ownerId,
                planId,
                revId,
                position: 13,
                kind: "Action",
                name: "ValidLate",
                parentId: parentBoilId,
                ingId: piLateValid,
                duration: 900,
                offset: null,
                minT: 80m,
                maxT: 84m
            ),
            // piAllInvalid: repeated invalid steps only
            MakePlanStep(
                Guid.NewGuid(),
                ownerId,
                planId,
                revId,
                position: 20,
                kind: "Action",
                name: "InvNegDur",
                parentId: parentBoilId,
                ingId: piAllInvalid,
                duration: -30,
                offset: null,
                minT: 88m,
                maxT: 88m
            ),
            MakePlanStep(
                Guid.NewGuid(),
                ownerId,
                planId,
                revId,
                position: 21,
                kind: "Action",
                name: "InvExcessOff",
                parentId: parentBoilId,
                ingId: piAllInvalid,
                duration: null,
                offset: 4000,
                minT: 89m,
                maxT: 89m
            ),
            // Unused ingredient steps (must not be evaluated for any usage)
            MakePlanStep(
                Guid.NewGuid(),
                ownerId,
                planId,
                revId,
                position: 30,
                kind: "Action",
                name: "UnusedStep",
                parentId: parentBoilId,
                ingId: piUnused,
                duration: 1200,
                offset: null,
                minT: 95m,
                maxT: 95m
            ),
        ]);
        uow.RegisterTable([
            MakeUsage(uLate1, ownerId, sessionId, piLateValid, revLate1),
            MakeUsage(uLate2, ownerId, sessionId, piLateValid, revLate2),
            MakeUsage(uLate3, ownerId, sessionId, piLateValid, revLate3),
            MakeUsage(uInv1, ownerId, sessionId, piAllInvalid, revInv1),
            MakeUsage(uInv2, ownerId, sessionId, piAllInvalid, revInv2),
            MakeUsage(uMiss1, ownerId, sessionId, piMissingSteps, revMiss1),
            MakeUsage(uMiss2, ownerId, sessionId, piMissingSteps, revMiss2),
        ]);
        uow.RegisterTable([
            MakeUsageRev(revLate1, ownerId, sessionId, uLate1, "Late 1", 10m),
            MakeUsageRev(revLate2, ownerId, sessionId, uLate2, "Late 2", 10m),
            MakeUsageRev(revLate3, ownerId, sessionId, uLate3, "Late 3", 10m),
            MakeUsageRev(revInv1, ownerId, sessionId, uInv1, "Inv 1", 5m),
            MakeUsageRev(revInv2, ownerId, sessionId, uInv2, "Inv 2", 5m),
            MakeUsageRev(revMiss1, ownerId, sessionId, uMiss1, "Miss 1", 5m),
            MakeUsageRev(revMiss2, ownerId, sessionId, uMiss2, "Miss 2", 5m),
        ]);
        uow.RegisterTable(Array.Empty<IngredientReferenceRow>());
        uow.RegisterTable(Array.Empty<BrewMeasurementSelectionRow>());
        uow.RegisterTable(Array.Empty<BrewMeasurementRow>());
        uow.RegisterTable(Array.Empty<MeasurementRevisionRow>());

        var repo = new BrewSessionAnalysisReadRepository(uow);
        var first = await repo.LoadForecastSourceAsync(ownerId, sessionId, includeArchived: false);
        Assert.True(first.IsSuccess);
        var byUsage1 = first.Value!.Usages.ToDictionary(u => u.UsageId);

        foreach (var id in new[] { uLate1, uLate2, uLate3 })
        {
            Assert.Equal(900, byUsage1[id].PlannedDurationSeconds);
            Assert.Equal(82m, byUsage1[id].PlannedWhirlpoolTemperatureC);
        }

        foreach (var id in new[] { uInv1, uInv2, uMiss1, uMiss2 })
        {
            Assert.Null(byUsage1[id].PlannedDurationSeconds);
            Assert.Null(byUsage1[id].PlannedWhirlpoolTemperatureC);
        }

        // Changing steps between calls must affect all usages sharing each plan ingredient (no global cache).
        uow.RegisterTable([
            MakePlanStep(
                parentBoilId,
                ownerId,
                planId,
                revId,
                position: 1,
                kind: "Timed",
                name: "Boil",
                parentId: null,
                ingId: null,
                duration: 3600,
                offset: null,
                minT: 99m,
                maxT: 99m
            ),
            MakePlanStep(
                Guid.NewGuid(),
                ownerId,
                planId,
                revId,
                position: 2,
                kind: "Action",
                name: "UpdatedLate",
                parentId: parentBoilId,
                ingId: piLateValid,
                duration: 600,
                offset: null,
                minT: 76m,
                maxT: 78m
            ),
            MakePlanStep(
                Guid.NewGuid(),
                ownerId,
                planId,
                revId,
                position: 3,
                kind: "Action",
                name: "NowValid",
                parentId: parentBoilId,
                ingId: piAllInvalid,
                duration: 1800,
                offset: null,
                minT: 96m,
                maxT: 96m
            ),
        ]);

        var second = await repo.LoadForecastSourceAsync(ownerId, sessionId, includeArchived: false);
        Assert.True(second.IsSuccess);
        var byUsage2 = second.Value!.Usages.ToDictionary(u => u.UsageId);

        foreach (var id in new[] { uLate1, uLate2, uLate3 })
        {
            Assert.Equal(600, byUsage2[id].PlannedDurationSeconds);
            Assert.Equal(77m, byUsage2[id].PlannedWhirlpoolTemperatureC);
        }

        foreach (var id in new[] { uInv1, uInv2 })
        {
            Assert.Equal(1800, byUsage2[id].PlannedDurationSeconds);
            Assert.Equal(96m, byUsage2[id].PlannedWhirlpoolTemperatureC);
        }

        foreach (var id in new[] { uMiss1, uMiss2 })
        {
            Assert.Null(byUsage2[id].PlannedDurationSeconds);
            Assert.Null(byUsage2[id].PlannedWhirlpoolTemperatureC);
        }

        static BrewIngredientUsageRow MakeUsage(
            Guid usageId,
            Guid userId,
            Guid brewSessionId,
            Guid planIngredientId,
            Guid currentRevisionId
        ) =>
            new()
            {
                Id = usageId,
                UserId = userId,
                BrewSessionId = brewSessionId,
                PlanIngredientId = planIngredientId,
                CurrentRevisionId = currentRevisionId,
                ConcurrencyVersion = 1L,
            };

        static BrewUsageRevisionRow MakeUsageRev(
            Guid revisionId,
            Guid userId,
            Guid brewSessionId,
            Guid usageId,
            string name,
            decimal amountG
        ) =>
            new()
            {
                Id = revisionId,
                UserId = userId,
                BrewSessionId = brewSessionId,
                UsageId = usageId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                OriginalName = name,
                Amount = amountG,
                Unit = "g",
                IngredientKind = "Hop",
                Form = "Pellet",
                AlphaAcidPercent = 6m,
                IsVoid = false,
                OccurredAt = t0,
                CreatedAt = t0,
            };
    }

    [Fact]
    public async Task LoadForecastSourceAsync_and_ListSessionTimelineAsync_enforce_ownership_archival_and_void_filtering()
    {
        var uow = new RepositoryTestUnitOfWork();
        var usage1Id = Guid.NewGuid();
        var usage2VoidId = Guid.NewGuid();
        var rev1Id = Guid.NewGuid();
        var rev2Id = Guid.NewGuid();
        var opId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();

        uow.RegisterTable([
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Status = "Brewing",
                StartedAt = t0,
                ConcurrencyVersion = 1L,
            },
            new BrewSessionRow
            {
                Id = archivedSessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Status = "Completed",
                StartedAt = t0,
                CompletedAt = t0.AddHours(4),
                ArchivedAt = t0.AddDays(1),
                ConcurrencyVersion = 1L,
            },
        ]);

        uow.RegisterTable([
            new BrewPlanRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                NameSnapshot = "Pilsner Plan",
                TargetVolumeMl = 25000m,
                TargetVolumeBasis = "IntoFermenter",
                TargetOgBrix = 12.5m,
                EfficiencyPercent = 75m,
                EfficiencyBasis = "IntoFermenter",
            },
        ]);

        uow.RegisterTable(Array.Empty<BrewPlanIngredientRow>());
        uow.RegisterTable(Array.Empty<BrewPlanStepRow>());
        uow.RegisterTable(Array.Empty<BrewPlanEquipmentRow>());

        var u1Rev = new BrewUsageRevisionRow
        {
            Id = rev1Id,
            UserId = ownerId,
            UsageId = usage1Id,
            BrewSessionId = sessionId,
            RevisionNumber = 1,
            OperationId = opId,
            OriginalName = "Pilsner Malt",
            CanonicalAtUseId = canonicalId,
            Amount = 4500m,
            Unit = "g",
            IngredientKind = "Malt",
            IsVoid = false,
            CreatedAt = t0.AddMinutes(10),
        };
        var u2Rev = new BrewUsageRevisionRow
        {
            Id = rev2Id,
            UserId = ownerId,
            UsageId = usage2VoidId,
            BrewSessionId = sessionId,
            RevisionNumber = 1,
            OperationId = opId,
            OriginalName = "Voided Malt",
            Amount = 0m,
            Unit = "g",
            IngredientKind = "Malt",
            IsVoid = true,
            CreatedAt = t0.AddMinutes(15),
        };
        uow.RegisterTable([u1Rev, u2Rev]);

        var u1Alloc = new UsageLedgerAllocationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            UsageId = usage1Id,
            InventoryItemId = Guid.NewGuid(),
            TransactionId = Guid.NewGuid(),
            OperationId = opId,
            LineNumber = 0,
            ConsumedDelta = 4500m,
            Kind = "StockEffect",
            CreatedAt = t0.AddMinutes(10),
        };
        uow.RegisterTable([u1Alloc]);

        uow.RegisterTable([
            new BrewIngredientUsageRow
            {
                Id = usage1Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                StockMode = "Tracked",
                CurrentRevisionId = rev1Id,
                ConcurrencyVersion = 1L,
                CreatedAt = t0.AddMinutes(10),
                BrewUsageRevisionItems = [u1Rev],
                UsageLedgerAllocationItems = [u1Alloc],
            },
            new BrewIngredientUsageRow
            {
                Id = usage2VoidId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                StockMode = "Tracked",
                CurrentRevisionId = rev2Id,
                ConcurrencyVersion = 2L,
                CreatedAt = t0.AddMinutes(15),
                BrewUsageRevisionItems = [u2Rev],
                UsageLedgerAllocationItems = [],
            },
        ]);

        uow.RegisterTable([
            new IngredientReferenceRow
            {
                Id = Guid.NewGuid(),
                CanonicalIngredientId = canonicalId,
                ExtractPercent = 80m,
                ExtractBasis = "DryBasis",
                ColorEbc = 3.5m,
            },
        ]);

        uow.RegisterTable([
            new BrewEventRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                OperationId = opId,
                Kind = "SessionStarted",
                Description = "Started",
                CreatedAt = t0,
            },
            new BrewEventRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                OperationId = opId,
                Kind = "IngredientUsageRecorded",
                Description = "Added Pilsner",
                UsageId = usage1Id,
                CreatedAt = t0.AddMinutes(10),
            },
        ]);

        var repo = new BrewSessionAnalysisReadRepository(uow);

        // Cross-owner NotFound
        var foreignForecast = await repo.LoadForecastSourceAsync(otherOwnerId, sessionId, false);
        Assert.Equal(QueryFailureKind.NotFound, foreignForecast.Error!.Kind);

        // Archived hidden by default, visible with IncludeArchived = true
        var hiddenArchived = await repo.ListSessionTimelineAsync(
            ownerId,
            new BrewSessionTimelineQuery(archivedSessionId)
        );
        Assert.Equal(QueryFailureKind.NotFound, hiddenArchived.Error!.Kind);

        var visibleArchived = await repo.ListSessionTimelineAsync(
            ownerId,
            new BrewSessionTimelineQuery(archivedSessionId, IncludeArchived: true)
        );
        Assert.True(visibleArchived.IsSuccess);

        // Forecast excludes voided usage and enriches from IngredientReferenceRow
        var forecastSrc = await repo.LoadForecastSourceAsync(ownerId, sessionId, false);
        Assert.True(forecastSrc.IsSuccess);
        var singleUsage = Assert.Single(forecastSrc.Value!.Usages);
        Assert.Equal(usage1Id, singleUsage.UsageId);
        Assert.Equal(80m, singleUsage.ReferenceExtractPercent);

        // Timeline chronological events + IncludeVoidedUsages toggle
        var timelineAll = await repo.ListSessionTimelineAsync(
            ownerId,
            new BrewSessionTimelineQuery(sessionId, IncludeVoidedUsages: true)
        );
        Assert.True(timelineAll.IsSuccess);
        Assert.Equal(2, timelineAll.Value!.TotalEvents);
        Assert.Equal("SessionStarted", timelineAll.Value.Events[0].Kind);
        Assert.Equal(2, timelineAll.Value.UsageHistory.Count);

        var timelineNoVoid = await repo.ListSessionTimelineAsync(
            ownerId,
            new BrewSessionTimelineQuery(
                sessionId,
                EventKinds: ["IngredientUsageRecorded"],
                IncludeVoidedUsages: false
            )
        );
        Assert.True(timelineNoVoid.IsSuccess);
        Assert.Single(timelineNoVoid.Value!.Events);
        var nonVoidUsage = Assert.Single(timelineNoVoid.Value.UsageHistory);
        Assert.Equal(usage1Id, nonVoidUsage.UsageId);
        Assert.Single(nonVoidUsage.LedgerAllocations);
    }

    [Theory]
    [InlineData("Hydrometer")]
    [InlineData("Refractometer")]
    public async Task LoadForecastSourceAsync_projects_both_selected_preboil_roles_in_one_query_and_excludes_unselected_superseded_fg_and_foreign(
        string gravityMethod
    )
    {
        var isHydrometer = string.Equals(gravityMethod, "Hydrometer", StringComparison.Ordinal);
        var innerUow = new RepositoryTestUnitOfWork();
        var uow = new CountingUnitOfWork(innerUow);
        var otherSessionId = Guid.NewGuid();
        var opId = Guid.NewGuid();

        var gravMeasId = Guid.NewGuid();
        var gravOldRevId = Guid.NewGuid();
        var gravCurRevId = Guid.NewGuid();
        var volMeasId = Guid.NewGuid();
        var volCurRevId = Guid.NewGuid();
        var newerUnselectedGravId = Guid.NewGuid();
        var newerUnselectedGravRevId = Guid.NewGuid();
        var fgMeasId = Guid.NewGuid();
        var fgRevId = Guid.NewGuid();
        var postBoilVolMeasId = Guid.NewGuid();
        var postBoilVolRevId = Guid.NewGuid();
        var archivedVolMeasId = Guid.NewGuid();
        var archivedVolRevId = Guid.NewGuid();

        innerUow.RegisterTable([
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Status = "Brewing",
                StartedAt = t0,
                ConcurrencyVersion = 1L,
            },
            new BrewSessionRow
            {
                Id = archivedSessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Status = "Completed",
                StartedAt = t0,
                CompletedAt = t0.AddHours(4),
                ArchivedAt = t0.AddDays(1),
                ConcurrencyVersion = 1L,
            },
        ]);
        innerUow.RegisterTable([
            new BrewPlanRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                NameSnapshot = "Pilsner Plan",
                TargetVolumeMl = 20000m,
                TargetVolumeBasis = "IntoFermenter",
                TargetOgBrix = 12.0m,
                EfficiencyPercent = 75m,
                EfficiencyBasis = "IntoFermenter",
            },
        ]);
        innerUow.RegisterTable(Array.Empty<BrewPlanIngredientRow>());
        innerUow.RegisterTable(Array.Empty<BrewPlanStepRow>());
        innerUow.RegisterTable(Array.Empty<BrewIngredientUsageRow>());
        innerUow.RegisterTable(Array.Empty<BrewUsageRevisionRow>());
        innerUow.RegisterTable(Array.Empty<IngredientReferenceRow>());

        innerUow.RegisterTable([
            new BrewMeasurementRow
            {
                Id = gravMeasId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Kind = "Density",
                CurrentRevisionId = gravCurRevId,
                ConcurrencyVersion = 2L,
            },
            new BrewMeasurementRow
            {
                Id = volMeasId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Kind = "Volume",
                CurrentRevisionId = volCurRevId,
                ConcurrencyVersion = 1L,
            },
            new BrewMeasurementRow
            {
                Id = newerUnselectedGravId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Kind = "Density",
                CurrentRevisionId = newerUnselectedGravRevId,
                ConcurrencyVersion = 1L,
            },
            new BrewMeasurementRow
            {
                Id = fgMeasId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Kind = "Density",
                CurrentRevisionId = fgRevId,
                ConcurrencyVersion = 1L,
            },
            new BrewMeasurementRow
            {
                Id = postBoilVolMeasId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Kind = "Volume",
                CurrentRevisionId = postBoilVolRevId,
                ConcurrencyVersion = 1L,
            },
            new BrewMeasurementRow
            {
                Id = archivedVolMeasId,
                UserId = ownerId,
                BrewSessionId = archivedSessionId,
                Kind = "Volume",
                CurrentRevisionId = archivedVolRevId,
                ConcurrencyVersion = 1L,
            },
        ]);

        innerUow.RegisterTable([
            // Superseded revision on selected PreBoilGravity (must NOT be chosen)
            MakeRev(
                gravOldRevId,
                ownerId,
                sessionId,
                gravMeasId,
                1,
                opId,
                1.030m,
                "SG",
                "PreBoil",
                "Hydrometer",
                "BeforeAlcohol",
                isVoid: false,
                t0,
                timePrecision: "Instant"
            ),
            // Current revision on selected PreBoilGravity (MUST be chosen)
            isHydrometer
                ? MakeRev(
                    gravCurRevId,
                    ownerId,
                    sessionId,
                    gravMeasId,
                    2,
                    opId,
                    1.046m,
                    "SG",
                    "PreBoil",
                    "Hydrometer",
                    "BeforeAlcohol",
                    isVoid: false,
                    t0.AddMinutes(5),
                    timePrecision: "Instant",
                    temperatureC: 60m,
                    calibrationTemperatureC: 20m,
                    instrumentOffset: 0.002m,
                    instrumentOffsetUnit: "SG"
                )
                : MakeRev(
                    gravCurRevId,
                    ownerId,
                    sessionId,
                    gravMeasId,
                    2,
                    opId,
                    12.48m,
                    "Brix",
                    "PreBoil",
                    "Refractometer",
                    "BeforeAlcohol",
                    isVoid: false,
                    t0.AddMinutes(5),
                    timePrecision: "Instant",
                    wortCorrectionFactor: 1.04m
                ),
            // Newer unselected PreBoilGravity (must NOT be chosen)
            MakeRev(
                newerUnselectedGravRevId,
                ownerId,
                sessionId,
                newerUnselectedGravId,
                1,
                opId,
                1.099m,
                "SG",
                "PreBoil",
                "Hydrometer",
                "BeforeAlcohol",
                isVoid: false,
                t0.AddHours(2),
                timePrecision: "Instant"
            ),
            // Current revision on selected PreBoilVolume (MUST be chosen)
            MakeRev(
                volCurRevId,
                ownerId,
                sessionId,
                volMeasId,
                1,
                opId,
                25m,
                "L",
                "PreBoil",
                "Volumetric",
                "BeforeAlcohol",
                isVoid: false,
                t0.AddMinutes(1),
                timePrecision: "Instant"
            ),
            // FG and PostBoilVolume (must NOT be chosen)
            MakeRev(
                fgRevId,
                ownerId,
                sessionId,
                fgMeasId,
                1,
                opId,
                1.010m,
                "SG",
                "Fermentation",
                "Hydrometer",
                "AlcoholPresent",
                isVoid: false,
                t0.AddDays(10),
                timePrecision: "Instant"
            ),
            MakeRev(
                postBoilVolRevId,
                ownerId,
                sessionId,
                postBoilVolMeasId,
                1,
                opId,
                21m,
                "L",
                "PostBoil",
                "Volumetric",
                "BeforeAlcohol",
                isVoid: false,
                t0.AddHours(1),
                timePrecision: "Instant"
            ),
            // Archived session measurement
            MakeRev(
                archivedVolRevId,
                ownerId,
                archivedSessionId,
                archivedVolMeasId,
                1,
                opId,
                24m,
                "L",
                "PreBoil",
                "Volumetric",
                "BeforeAlcohol",
                isVoid: false,
                t0.AddMinutes(2),
                timePrecision: "Instant"
            ),
        ]);

        innerUow.RegisterTable([
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "PreBoilGravity",
                MeasurementId = gravMeasId,
                OperationId = opId,
                ConcurrencyVersion = 1L,
            },
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "PreBoilVolume",
                MeasurementId = volMeasId,
                OperationId = opId,
                ConcurrencyVersion = 1L,
            },
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "FG",
                MeasurementId = fgMeasId,
                OperationId = opId,
                ConcurrencyVersion = 1L,
            },
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "PostBoilVolume",
                MeasurementId = postBoilVolMeasId,
                OperationId = opId,
                ConcurrencyVersion = 1L,
            },
            // Foreign selection on same sessionId must be ignored
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = otherOwnerId,
                BrewSessionId = sessionId,
                Role = "PreBoilGravity",
                MeasurementId = newerUnselectedGravId,
                OperationId = opId,
                ConcurrencyVersion = 1L,
            },
            // Selection on another session must be ignored
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = otherSessionId,
                Role = "PreBoilGravity",
                MeasurementId = newerUnselectedGravId,
                OperationId = opId,
                ConcurrencyVersion = 1L,
            },
            // Archived session selection
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = archivedSessionId,
                Role = "PreBoilVolume",
                MeasurementId = archivedVolMeasId,
                OperationId = opId,
                ConcurrencyVersion = 1L,
            },
        ]);

        var repo = new BrewSessionAnalysisReadRepository(uow);
        uow.ResetMeasurementQueryCount();
        var src = await repo.LoadForecastSourceAsync(ownerId, sessionId, includeArchived: false);

        Assert.True(src.IsSuccess);
        Assert.Equal(1, uow.MeasurementSelectionQueryCount);
        Assert.NotNull(src.Value!.SelectedPreBoilGravity);
        var projectedGrav = src.Value.SelectedPreBoilGravity!;
        Assert.Equal(gravMeasId, projectedGrav.MeasurementId);
        Assert.Equal(gravCurRevId, projectedGrav.RevisionId);
        Assert.Equal(gravCurRevId, projectedGrav.Input.RevisionId);
        Assert.Equal("Density", projectedGrav.Input.Kind);
        Assert.Equal("PreBoil", projectedGrav.Input.Stage);
        Assert.Equal("BeforeAlcohol", projectedGrav.Input.FermentationContext);

        Assert.NotNull(src.Value.SelectedPreBoilVolume);
        var projectedVol = src.Value.SelectedPreBoilVolume!;
        Assert.Equal(volMeasId, projectedVol.MeasurementId);
        Assert.Equal(volCurRevId, projectedVol.RevisionId);
        Assert.Equal(volCurRevId, projectedVol.Input.RevisionId);
        Assert.Equal("Volume", projectedVol.Input.Kind);
        Assert.Equal(25m, projectedVol.Input.RawValue);
        Assert.Equal("L", projectedVol.Input.RawUnit);
        Assert.Equal("Volumetric", projectedVol.Input.Method);
        Assert.Equal("PreBoil", projectedVol.Input.Stage);
        Assert.Equal("BeforeAlcohol", projectedVol.Input.FermentationContext);
        Assert.Null(projectedVol.Input.TemperatureC);
        Assert.Null(projectedVol.Input.InstrumentOffset);
        Assert.Null(projectedVol.Input.InstrumentOffsetUnit);
        Assert.Null(projectedVol.Input.CalibrationTemperatureC);
        Assert.Null(projectedVol.Input.WortCorrectionFactor);

        var correctionService = new BrewMeasurementCorrectionService(
            new MeasurementCorrectionCalculator(),
            new UnitConversionCalculator()
        );

        var volOutcome = correctionService.ComputeCorrection(projectedVol.Input);
        Assert.Equal(volCurRevId, volOutcome.MeasurementRevisionId);
        Assert.Equal("Calculated", volOutcome.State);
        Assert.Equal("unit_conversion_volume", volOutcome.FormulaKey);
        Assert.Equal("1.0.0", volOutcome.FormulaVersion);
        Assert.Equal(25000m, volOutcome.CorrectedValue);
        Assert.Equal("ml", volOutcome.CorrectedUnit);
        Assert.Null(volOutcome.UnavailableReason);

        var gravOutcome = correctionService.ComputeCorrection(projectedGrav.Input);
        Assert.Equal(gravCurRevId, gravOutcome.MeasurementRevisionId);
        Assert.Equal("Calculated", gravOutcome.State);
        Assert.Null(gravOutcome.UnavailableReason);

        if (isHydrometer)
        {
            Assert.Equal(1.046m, projectedGrav.Input.RawValue);
            Assert.Equal("SG", projectedGrav.Input.RawUnit);
            Assert.Equal("Hydrometer", projectedGrav.Input.Method);
            Assert.Equal(60m, projectedGrav.Input.TemperatureC);
            Assert.Equal(20m, projectedGrav.Input.CalibrationTemperatureC);
            Assert.Equal(0.002m, projectedGrav.Input.InstrumentOffset);
            Assert.Equal("SG", projectedGrav.Input.InstrumentOffsetUnit);
            Assert.Null(projectedGrav.Input.WortCorrectionFactor);

            var literalInput = new BrewMeasurementCorrectionInput(
                gravCurRevId,
                "Density",
                RawValue: 1.046m,
                RawUnit: "SG",
                Method: "Hydrometer",
                Stage: "PreBoil",
                FermentationContext: "BeforeAlcohol",
                TemperatureC: 60m,
                InstrumentOffset: 0.002m,
                InstrumentOffsetUnit: "SG",
                CalibrationTemperatureC: 20m,
                WortCorrectionFactor: null
            );
            var literalOutcome = correctionService.ComputeCorrection(literalInput);
            Assert.Equal("hydrometer_temp_lyons", gravOutcome.FormulaKey);
            Assert.Equal("1.0.0", gravOutcome.FormulaVersion);
            Assert.Equal("SG", gravOutcome.CorrectedUnit);
            Assert.NotNull(gravOutcome.CorrectedValue);
            Assert.Equal(literalOutcome.CorrectedValue, gravOutcome.CorrectedValue);
            Assert.Equal(literalOutcome.CorrectedUnit, gravOutcome.CorrectedUnit);
            Assert.Equal(literalOutcome.DerivedExtractBrix, gravOutcome.DerivedExtractBrix);
            Assert.NotEqual(1.046m, gravOutcome.CorrectedValue);

            var swappedTempsOutcome = correctionService.ComputeCorrection(
                literalInput with
                {
                    TemperatureC = 20m,
                    CalibrationTemperatureC = 60m,
                }
            );
            Assert.NotEqual(swappedTempsOutcome.CorrectedValue, gravOutcome.CorrectedValue);

            var missingOffsetOutcome = correctionService.ComputeCorrection(
                literalInput with
                {
                    InstrumentOffset = null,
                    InstrumentOffsetUnit = null,
                }
            );
            Assert.NotEqual(missingOffsetOutcome.CorrectedValue, gravOutcome.CorrectedValue);
        }
        else
        {
            Assert.Equal(12.48m, projectedGrav.Input.RawValue);
            Assert.Equal("Brix", projectedGrav.Input.RawUnit);
            Assert.Equal("Refractometer", projectedGrav.Input.Method);
            Assert.Null(projectedGrav.Input.TemperatureC);
            Assert.Null(projectedGrav.Input.CalibrationTemperatureC);
            Assert.Null(projectedGrav.Input.InstrumentOffset);
            Assert.Null(projectedGrav.Input.InstrumentOffsetUnit);
            Assert.Equal(1.04m, projectedGrav.Input.WortCorrectionFactor);

            Assert.Equal("refractometer_wcf", gravOutcome.FormulaKey);
            Assert.Equal("1.0.0", gravOutcome.FormulaVersion);
            Assert.Equal("Brix", gravOutcome.CorrectedUnit);
            Assert.Equal(12m, gravOutcome.CorrectedValue);
            Assert.Equal(12m, gravOutcome.DerivedExtractBrix);
            Assert.NotEqual(12.48m, gravOutcome.CorrectedValue);

            var missingWcfOutcome = correctionService.ComputeCorrection(
                new BrewMeasurementCorrectionInput(
                    gravCurRevId,
                    "Density",
                    RawValue: 12.48m,
                    RawUnit: "Brix",
                    Method: "Refractometer",
                    Stage: "PreBoil",
                    FermentationContext: "BeforeAlcohol",
                    TemperatureC: null,
                    InstrumentOffset: null,
                    InstrumentOffsetUnit: null,
                    CalibrationTemperatureC: null,
                    WortCorrectionFactor: null
                )
            );
            Assert.NotEqual(missingWcfOutcome.CorrectedValue, gravOutcome.CorrectedValue);
        }
        Assert.True(
            src.Value.MeasurementDiagnostics is null || src.Value.MeasurementDiagnostics.Count == 0
        );
        Assert.Empty(innerUow.AddedEntities);
        Assert.Empty(innerUow.RemovedEntities);
        Assert.Equal(0, innerUow.SaveChangesCallCount);

        // Archived session hidden by default, loaded with IncludeArchived = true
        var hiddenArchived = await repo.LoadForecastSourceAsync(
            ownerId,
            archivedSessionId,
            includeArchived: false
        );
        Assert.Equal(QueryFailureKind.NotFound, hiddenArchived.Error!.Kind);
        var visibleArchived = await repo.LoadForecastSourceAsync(
            ownerId,
            archivedSessionId,
            includeArchived: true
        );
        Assert.True(visibleArchived.IsSuccess);
        Assert.Null(visibleArchived.Value!.SelectedPreBoilGravity);
        Assert.Equal(archivedVolMeasId, visibleArchived.Value.SelectedPreBoilVolume!.MeasurementId);

        // Cross-owner denied without reading measurements
        uow.ResetMeasurementQueryCount();
        var foreign = await repo.LoadForecastSourceAsync(
            otherOwnerId,
            sessionId,
            includeArchived: true
        );
        Assert.Equal(QueryFailureKind.NotFound, foreign.Error!.Kind);
        Assert.Equal(0, uow.MeasurementSelectionQueryCount);
    }

    [Fact]
    public async Task ListSessionTimelineAsync_projects_full_revision_snapshots_attaches_aa_correction_with_zero_stock_delta_and_isolates_history_from_event_filters()
    {
        var uow = new RepositoryTestUnitOfWork();
        var usageId = Guid.NewGuid();
        var pkgId = Guid.NewGuid();
        var planLineId = Guid.NewGuid();
        var rev1Id = Guid.NewGuid();
        var rev2Id = Guid.NewGuid();
        var opRec = Guid.NewGuid();
        var opCorr = Guid.NewGuid();
        var evCorrId = Guid.NewGuid();
        var stepId = Guid.NewGuid();

        RegisterTimelineSession(uow);
        var rev1 = new BrewUsageRevisionRow
        {
            Id = rev1Id,
            UserId = ownerId,
            UsageId = usageId,
            BrewSessionId = sessionId,
            RevisionNumber = 1,
            OperationId = opRec,
            OriginalName = "Cascade Hop",
            Amount = 20m,
            Unit = "g",
            IngredientKind = "Hop",
            ManufacturerName = "Yakima",
            CountryOfOrigin = "US",
            Form = "Pellet",
            CropYear = 2025,
            AlphaAcidPercent = 12m,
            ColorEbc = 0m,
            ExtractPercent = null,
            ExtractBasis = null,
            MoisturePercent = null,
            ConcentrationPercent = null,
            ConcentrationBasis = null,
            DensityGPerMl = null,
            GrainState = null,
            Notes = "Initial lot",
            IsVoid = false,
            CreatedAt = t0.AddMinutes(5),
        };
        var rev2 = new BrewUsageRevisionRow
        {
            Id = rev2Id,
            UserId = ownerId,
            UsageId = usageId,
            BrewSessionId = sessionId,
            RevisionNumber = 2,
            OperationId = opCorr,
            OriginalName = "Cascade Hop",
            Amount = 20m,
            Unit = "g",
            IngredientKind = "Hop",
            ManufacturerName = "Yakima",
            CountryOfOrigin = "US",
            Form = "Pellet",
            CropYear = 2025,
            AlphaAcidPercent = 14m,
            ColorEbc = 0m,
            Notes = "Lab sheet AA",
            IsVoid = false,
            CreatedAt = t0.AddMinutes(15),
        };
        var alloc = new UsageLedgerAllocationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            UsageId = usageId,
            InventoryItemId = pkgId,
            TransactionId = Guid.NewGuid(),
            OperationId = opRec,
            LineNumber = 0,
            ConsumedDelta = 20m,
            Kind = "StockEffect",
            CreatedAt = t0.AddMinutes(5),
        };
        uow.RegisterTable([MakePlanIngredient(planLineId, ownerId, planId, revId, "Boil")]);
        uow.RegisterTable([rev1, rev2]);
        uow.RegisterTable([alloc]);
        uow.RegisterTable([
            new BrewIngredientUsageRow
            {
                Id = usageId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                PlanIngredientId = planLineId,
                InventoryItemId = pkgId,
                StockMode = "Tracked",
                CurrentRevisionId = rev2Id,
                ConcurrencyVersion = 2L,
                CreatedAt = t0.AddMinutes(5),
                BrewUsageRevisionItems = [rev1, rev2],
                UsageLedgerAllocationItems = [alloc],
            },
        ]);
        var metadataJson = JsonSerializer.Serialize(
            new
            {
                schemaVersion = 1,
                action = "Correct",
                reason = "Adjusted AA from lab sheet",
                explicitPlanLineDetach = false,
                before = new
                {
                    usageId = usageId.ToString("D"),
                    revisionId = rev1Id.ToString("D"),
                    inventoryItemId = pkgId.ToString("D"),
                    planIngredientId = planLineId.ToString("D"),
                },
                after = new
                {
                    usageId = usageId.ToString("D"),
                    revisionId = rev2Id.ToString("D"),
                    inventoryItemId = pkgId.ToString("D"),
                    planIngredientId = planLineId.ToString("D"),
                },
                voidRevisionId = (string?)null,
                changes = new { alphaAcidPercent = new { old = 12m, @new = 14m } },
            }
        );
        uow.RegisterTable([
            new BrewEventRow
            {
                Id = evCorrId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                OperationId = opCorr,
                Kind = "IngredientUsageCorrected",
                Description = "Updated AA",
                UsageId = usageId,
                Metadata = JsonDocument.Parse(metadataJson),
                CreatedAt = t0.AddMinutes(15),
            },
            // Unrelated event sharing same OperationId must NOT interfere
            new BrewEventRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                OperationId = opCorr,
                Kind = "SessionNoteAdded",
                Description = "Unrelated note",
                UsageId = null,
                StepId = stepId,
                CreatedAt = t0.AddMinutes(16),
            },
        ]);

        var repo = new BrewSessionAnalysisReadRepository(uow);
        // Paginate past events AND filter to unrelated kind/step; history MUST still carry typed correction
        var page = await repo.ListSessionTimelineAsync(
            ownerId,
            new BrewSessionTimelineQuery(
                sessionId,
                EventKinds: ["SessionNoteAdded"],
                StepId: stepId,
                Offset: 10,
                Limit: 1
            )
        );
        Assert.True(page.IsSuccess);
        Assert.Equal(1, page.Value!.TotalEvents);
        Assert.Empty(page.Value.Events);
        var item = Assert.Single(page.Value.UsageHistory);
        Assert.Single(item.LedgerAllocations);
        Assert.Equal(2, item.Revisions.Count);

        var r1 = item.Revisions[0];
        var r2 = item.Revisions[1];
        Assert.Equal(12m, r1.AlphaAcidPercent);
        Assert.Equal(14m, r2.AlphaAcidPercent);
        Assert.Equal(0m, r1.ColorEbc);
        Assert.Null(r1.ExtractPercent);
        Assert.Equal("Yakima", r1.ManufacturerName);
        Assert.Equal("US", r1.CountryOfOrigin);
        Assert.Equal("Pellet", r1.Form);
        Assert.Equal(2025, r1.CropYear);
        Assert.Null(r1.Correction);

        Assert.NotNull(r2.Correction);
        var corr = r2.Correction!;
        Assert.Equal("Correct", corr.Action);
        Assert.Equal(opCorr, corr.OperationId);
        Assert.Equal(evCorrId, corr.EventId);
        Assert.Equal("Adjusted AA from lab sheet", corr.Reason);
        Assert.False(corr.ExplicitPlanLineDetach);
        Assert.Equal(usageId, corr.BeforeUsageId);
        Assert.Equal(rev1Id, corr.BeforeRevisionId);
        Assert.Equal(pkgId, corr.BeforeInventoryItemId);
        Assert.Equal(planLineId, corr.BeforePlanIngredientId);
        Assert.Equal(usageId, corr.AfterUsageId);
        Assert.Equal(rev2Id, corr.AfterRevisionId);
        Assert.Equal(pkgId, corr.AfterInventoryItemId);
        Assert.Equal(planLineId, corr.AfterPlanIngredientId);
        Assert.Null(corr.VoidRevisionId);
        Assert.Equal(metadataJson, corr.MetadataJson);
    }

    [Fact]
    public async Task ListSessionTimelineAsync_links_package_swap_on_both_sides_and_filters_old_usage_events_without_broad_operation_or()
    {
        var oldUsageId = Guid.NewGuid();
        var newUsageId = Guid.NewGuid();
        var oldPkgId = Guid.NewGuid();
        var newPkgId = Guid.NewGuid();
        var oldRev1Id = Guid.NewGuid();
        var oldVoidRevId = Guid.NewGuid();
        var newRev1Id = Guid.NewGuid();
        var opRec = Guid.NewGuid();
        var opSwap = Guid.NewGuid();
        var evSwapId = Guid.NewGuid();
        var evUnrelatedSameOp = Guid.NewGuid();

        var swapJson = JsonSerializer.Serialize(
            new
            {
                schemaVersion = 1,
                action = "PackageSwap",
                reason = "Switched lot",
                explicitPlanLineDetach = true,
                before = new
                {
                    usageId = oldUsageId.ToString("D"),
                    revisionId = oldRev1Id.ToString("D"),
                    inventoryItemId = oldPkgId.ToString("D"),
                    planIngredientId = (string?)null,
                },
                after = new
                {
                    usageId = newUsageId.ToString("D"),
                    revisionId = newRev1Id.ToString("D"),
                    inventoryItemId = newPkgId.ToString("D"),
                    planIngredientId = (string?)null,
                },
                voidRevisionId = oldVoidRevId.ToString("D"),
                changes = new { },
            }
        );

        RepositoryTestUnitOfWork BuildSwapUow()
        {
            var uow = new RepositoryTestUnitOfWork();
            RegisterTimelineSession(uow);
            var oldRev1 = new BrewUsageRevisionRow
            {
                Id = oldRev1Id,
                UserId = ownerId,
                UsageId = oldUsageId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = opRec,
                OriginalName = "Pilsner A",
                Amount = 1000m,
                Unit = "g",
                IngredientKind = "Malt",
                ExtractPercent = 79m,
                ExtractBasis = "AsIs",
                IsVoid = false,
                CreatedAt = t0.AddMinutes(5),
            };
            var oldVoidRev = new BrewUsageRevisionRow
            {
                Id = oldVoidRevId,
                UserId = ownerId,
                UsageId = oldUsageId,
                BrewSessionId = sessionId,
                RevisionNumber = 2,
                OperationId = opSwap,
                OriginalName = "Pilsner A",
                Amount = 0m,
                Unit = "g",
                IngredientKind = "Malt",
                IsVoid = true,
                CreatedAt = t0.AddMinutes(10),
            };
            var newRev1 = new BrewUsageRevisionRow
            {
                Id = newRev1Id,
                UserId = ownerId,
                UsageId = newUsageId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = opSwap,
                OriginalName = "Pilsner B",
                Amount = 1000m,
                Unit = "g",
                IngredientKind = "Malt",
                ExtractPercent = 81m,
                ExtractBasis = "DryBasis",
                MoisturePercent = 4m,
                IsVoid = false,
                CreatedAt = t0.AddMinutes(10),
            };
            uow.RegisterTable([oldRev1, oldVoidRev, newRev1]);
            uow.RegisterTable(Array.Empty<UsageLedgerAllocationRow>());
            uow.RegisterTable([
                new BrewIngredientUsageRow
                {
                    Id = oldUsageId,
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    BrewPlanId = planId,
                    PlanRevisionId = revId,
                    InventoryItemId = oldPkgId,
                    StockMode = "Tracked",
                    CurrentRevisionId = oldVoidRevId,
                    ConcurrencyVersion = 2L,
                    CreatedAt = t0.AddMinutes(5),
                    BrewUsageRevisionItems = [oldRev1, oldVoidRev],
                    UsageLedgerAllocationItems = [],
                },
                new BrewIngredientUsageRow
                {
                    Id = newUsageId,
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    BrewPlanId = planId,
                    PlanRevisionId = revId,
                    InventoryItemId = newPkgId,
                    StockMode = "Tracked",
                    CurrentRevisionId = newRev1Id,
                    ConcurrencyVersion = 1L,
                    CreatedAt = t0.AddMinutes(10),
                    BrewUsageRevisionItems = [newRev1],
                    UsageLedgerAllocationItems = [],
                },
            ]);
            uow.RegisterTable([
                new BrewEventRow
                {
                    Id = evSwapId,
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    OperationId = opSwap,
                    Kind = "IngredientUsagePackageReplaced",
                    Description = "Replaced package",
                    UsageId = newUsageId,
                    Metadata = JsonDocument.Parse(swapJson),
                    CreatedAt = t0.AddMinutes(10),
                },
                new BrewEventRow
                {
                    Id = evUnrelatedSameOp,
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    OperationId = opSwap,
                    Kind = "ActualResultRecalculated",
                    Description = "Unrelated event sharing opSwap",
                    UsageId = null,
                    CreatedAt = t0.AddMinutes(11),
                },
            ]);
            return uow;
        }

        // Old usage filter includes replacement event (retaining actual newUsageId!), excludes unrelated same-op event
        var oldPage = await new BrewSessionAnalysisReadRepository(
            BuildSwapUow()
        ).ListSessionTimelineAsync(
            ownerId,
            new BrewSessionTimelineQuery(sessionId, UsageId: oldUsageId, IncludeVoidedUsages: true)
        );
        Assert.True(oldPage.IsSuccess);
        Assert.Equal(1, oldPage.Value!.TotalEvents);
        var swapEvOnOld = Assert.Single(oldPage.Value.Events);
        Assert.Equal(evSwapId, swapEvOnOld.EventId);
        Assert.Equal(newUsageId, swapEvOnOld.UsageId);
        Assert.Equal(swapJson, swapEvOnOld.MetadataJson);
        var oldHistory = Assert.Single(oldPage.Value.UsageHistory);
        Assert.Equal(oldUsageId, oldHistory.UsageId);
        var oldVoidCorrection = oldHistory.Revisions[1].Correction;
        Assert.NotNull(oldVoidCorrection);
        Assert.Equal("PackageSwap", oldVoidCorrection!.Action);
        Assert.Equal("Switched lot", oldVoidCorrection.Reason);
        Assert.True(oldVoidCorrection.ExplicitPlanLineDetach);
        Assert.Equal(oldUsageId, oldVoidCorrection.BeforeUsageId);
        Assert.Equal(oldVoidRevId, oldVoidCorrection.VoidRevisionId);
        Assert.Equal(newUsageId, oldVoidCorrection.AfterUsageId);
        Assert.Equal(newRev1Id, oldVoidCorrection.AfterRevisionId);

        // New usage filter with IncludeVoidedUsages=false excludes old usage history but STILL attaches swap correction on new revision
        var newPage = await new BrewSessionAnalysisReadRepository(
            BuildSwapUow()
        ).ListSessionTimelineAsync(
            ownerId,
            new BrewSessionTimelineQuery(sessionId, UsageId: newUsageId, IncludeVoidedUsages: false)
        );
        Assert.True(newPage.IsSuccess);
        Assert.Equal(1, newPage.Value!.TotalEvents);
        Assert.Equal(evSwapId, Assert.Single(newPage.Value.Events).EventId);
        var newHistory = Assert.Single(newPage.Value.UsageHistory);
        Assert.Equal(newUsageId, newHistory.UsageId);
        var newRevCorrection = newHistory.Revisions[0].Correction;
        Assert.NotNull(newRevCorrection);
        Assert.Equal("PackageSwap", newRevCorrection!.Action);
        Assert.Equal(oldUsageId, newRevCorrection.BeforeUsageId);
        Assert.Equal(oldVoidRevId, newRevCorrection.VoidRevisionId);
        Assert.Equal(newUsageId, newRevCorrection.AfterUsageId);
        Assert.Equal(newRev1Id, newRevCorrection.AfterRevisionId);
    }

    [Fact]
    public async Task ListSessionTimelineAsync_handles_legacy_null_metadata_swap_and_rejects_ambiguous_or_malformed_metadata()
    {
        var oldUsageId = Guid.NewGuid();
        var newUsageId = Guid.NewGuid();
        var oldRev1Id = Guid.NewGuid();
        var oldVoidRevId = Guid.NewGuid();
        var newRev1Id = Guid.NewGuid();
        var opRec = Guid.NewGuid();
        var opSwap = Guid.NewGuid();
        var evSwapId = Guid.NewGuid();

        // 1. Unambiguous legacy swap (Metadata == null)
        var legacyUow = new RepositoryTestUnitOfWork();
        RegisterTimelineSession(legacyUow);
        var oldRev1 = new BrewUsageRevisionRow
        {
            Id = oldRev1Id,
            UserId = ownerId,
            UsageId = oldUsageId,
            BrewSessionId = sessionId,
            RevisionNumber = 1,
            OperationId = opRec,
            OriginalName = "Old",
            Amount = 500m,
            Unit = "g",
            IsVoid = false,
            CreatedAt = t0,
        };
        var oldVoidRev = new BrewUsageRevisionRow
        {
            Id = oldVoidRevId,
            UserId = ownerId,
            UsageId = oldUsageId,
            BrewSessionId = sessionId,
            RevisionNumber = 2,
            OperationId = opSwap,
            OriginalName = "Old",
            Amount = 0m,
            Unit = "g",
            IsVoid = true,
            CreatedAt = t0.AddMinutes(5),
        };
        var newRev1 = new BrewUsageRevisionRow
        {
            Id = newRev1Id,
            UserId = ownerId,
            UsageId = newUsageId,
            BrewSessionId = sessionId,
            RevisionNumber = 1,
            OperationId = opSwap,
            OriginalName = "New",
            Amount = 500m,
            Unit = "g",
            IsVoid = false,
            CreatedAt = t0.AddMinutes(5),
        };
        legacyUow.RegisterTable([oldRev1, oldVoidRev, newRev1]);
        legacyUow.RegisterTable(Array.Empty<UsageLedgerAllocationRow>());
        var legacyOldPkgId = Guid.NewGuid();
        var legacyNewPkgId = Guid.NewGuid();
        legacyUow.RegisterTable([
            new BrewIngredientUsageRow
            {
                Id = oldUsageId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                StockMode = "Tracked",
                InventoryItemId = legacyOldPkgId,
                CurrentRevisionId = oldVoidRevId,
                ConcurrencyVersion = 2L,
                CreatedAt = t0,
                BrewUsageRevisionItems = [oldRev1, oldVoidRev],
                UsageLedgerAllocationItems = [],
            },
            new BrewIngredientUsageRow
            {
                Id = newUsageId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                StockMode = "Tracked",
                InventoryItemId = legacyNewPkgId,
                CurrentRevisionId = newRev1Id,
                ConcurrencyVersion = 1L,
                CreatedAt = t0.AddMinutes(5),
                BrewUsageRevisionItems = [newRev1],
                UsageLedgerAllocationItems = [],
            },
        ]);
        legacyUow.RegisterTable([
            new BrewEventRow
            {
                Id = evSwapId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                OperationId = opSwap,
                Kind = "IngredientUsagePackageReplaced",
                Description = "Legacy swap reason must not be guessed",
                UsageId = newUsageId,
                Metadata = null,
                CreatedAt = t0.AddMinutes(5),
            },
        ]);

        var legacyPage = await new BrewSessionAnalysisReadRepository(
            legacyUow
        ).ListSessionTimelineAsync(
            ownerId,
            new BrewSessionTimelineQuery(sessionId, UsageId: oldUsageId, IncludeVoidedUsages: true)
        );
        Assert.True(legacyPage.IsSuccess);
        Assert.Equal(evSwapId, Assert.Single(legacyPage.Value!.Events).EventId);
        var legacyCorr = Assert.Single(legacyPage.Value.UsageHistory).Revisions[1].Correction;
        Assert.NotNull(legacyCorr);
        Assert.Equal("PackageSwap", legacyCorr!.Action);
        Assert.Null(legacyCorr.Reason);
        Assert.Null(legacyCorr.MetadataJson);
        Assert.Equal(oldUsageId, legacyCorr.BeforeUsageId);
        Assert.Equal(oldVoidRevId, legacyCorr.VoidRevisionId);
        Assert.Equal(newUsageId, legacyCorr.AfterUsageId);
        Assert.Equal(newRev1Id, legacyCorr.AfterRevisionId);

        // 2. Malformed/unknown schema/wrong action/foreign revision MUST not throw or attach correction
        var badUow = new RepositoryTestUnitOfWork();
        RegisterTimelineSession(badUow);
        var badU = Guid.NewGuid();
        var badR1 = Guid.NewGuid();
        var badR2 = Guid.NewGuid();
        var badR3 = Guid.NewGuid();
        var badR4 = Guid.NewGuid();
        var opV2 = Guid.NewGuid();
        var opWrongAction = Guid.NewGuid();
        var opForeignRev = Guid.NewGuid();
        var foreignRev = Guid.NewGuid();
        var revA = new BrewUsageRevisionRow
        {
            Id = badR1,
            UserId = ownerId,
            UsageId = badU,
            BrewSessionId = sessionId,
            RevisionNumber = 1,
            OperationId = opRec,
            OriginalName = "Malt",
            Amount = 100m,
            Unit = "g",
            IsVoid = false,
            CreatedAt = t0,
        };
        var revB = new BrewUsageRevisionRow
        {
            Id = badR2,
            UserId = ownerId,
            UsageId = badU,
            BrewSessionId = sessionId,
            RevisionNumber = 2,
            OperationId = opV2,
            OriginalName = "Malt",
            Amount = 110m,
            Unit = "g",
            IsVoid = false,
            CreatedAt = t0.AddMinutes(1),
        };
        var revC = new BrewUsageRevisionRow
        {
            Id = badR3,
            UserId = ownerId,
            UsageId = badU,
            BrewSessionId = sessionId,
            RevisionNumber = 3,
            OperationId = opWrongAction,
            OriginalName = "Malt",
            Amount = 120m,
            Unit = "g",
            IsVoid = false,
            CreatedAt = t0.AddMinutes(2),
        };
        var revD = new BrewUsageRevisionRow
        {
            Id = badR4,
            UserId = ownerId,
            UsageId = badU,
            BrewSessionId = sessionId,
            RevisionNumber = 4,
            OperationId = opForeignRev,
            OriginalName = "Malt",
            Amount = 130m,
            Unit = "g",
            IsVoid = false,
            CreatedAt = t0.AddMinutes(3),
        };
        badUow.RegisterTable([
            revA,
            revB,
            revC,
            revD,
            new BrewUsageRevisionRow
            {
                Id = foreignRev,
                UserId = otherOwnerId,
                UsageId = badU,
                BrewSessionId = sessionId,
                RevisionNumber = 99,
                OperationId = opForeignRev,
                OriginalName = "Foreign",
                Amount = 1m,
                Unit = "g",
                IsVoid = false,
                CreatedAt = t0.AddMinutes(4),
            },
        ]);
        badUow.RegisterTable(Array.Empty<UsageLedgerAllocationRow>());
        badUow.RegisterTable([
            new BrewIngredientUsageRow
            {
                Id = badU,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                StockMode = "Tracked",
                CurrentRevisionId = badR4,
                ConcurrencyVersion = 4L,
                CreatedAt = t0,
                BrewUsageRevisionItems = [revA, revB, revC, revD],
                UsageLedgerAllocationItems = [],
            },
        ]);
        badUow.RegisterTable([
            new BrewEventRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                OperationId = opV2,
                Kind = "IngredientUsageCorrected",
                Description = "Future schema",
                UsageId = badU,
                Metadata = JsonDocument.Parse("{\"schemaVersion\":2,\"action\":\"Correct\"}"),
                CreatedAt = t0.AddMinutes(1),
            },
            new BrewEventRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                OperationId = opWrongAction,
                Kind = "IngredientUsageCorrected",
                Description = "Mismatched action",
                UsageId = badU,
                Metadata = JsonDocument.Parse("{\"schemaVersion\":1,\"action\":\"Void\"}"),
                CreatedAt = t0.AddMinutes(2),
            },
            new BrewEventRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                OperationId = opForeignRev,
                Kind = "IngredientUsageCorrected",
                Description = "Foreign revision",
                UsageId = badU,
                Metadata = JsonDocument.Parse(
                    JsonSerializer.Serialize(
                        new
                        {
                            schemaVersion = 1,
                            action = "Correct",
                            reason = "Forged",
                            explicitPlanLineDetach = false,
                            before = new
                            {
                                usageId = badU.ToString("D"),
                                revisionId = badR3.ToString("D"),
                            },
                            after = new
                            {
                                usageId = badU.ToString("D"),
                                revisionId = foreignRev.ToString("D"),
                            },
                            voidRevisionId = (string?)null,
                        }
                    )
                ),
                CreatedAt = t0.AddMinutes(3),
            },
        ]);
        var badPage = await new BrewSessionAnalysisReadRepository(badUow).ListSessionTimelineAsync(
            ownerId,
            new BrewSessionTimelineQuery(sessionId)
        );
        Assert.True(badPage.IsSuccess);
        Assert.All(
            Assert.Single(badPage.Value!.UsageHistory).Revisions,
            r => Assert.Null(r.Correction)
        );

        // 3. SQL translation for timeline event UsageId filter and IncludeVoidedUsages=false pushdown
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused_sql_test;Username=u")
            .Options;
        await using var db = new BrewBotDbContext(options);
        var eventsSql = BrewSessionAnalysisReadRepository
            .BuildTimelineEventsQuery(
                db.Set<BrewEventRow>(),
                db.Set<BrewUsageRevisionRow>(),
                ownerId,
                sessionId,
                new BrewSessionTimelineQuery(sessionId, UsageId: oldUsageId)
            )
            .ToQueryString();
        Assert.Contains("IngredientUsagePackageReplaced", eventsSql, StringComparison.Ordinal);
        Assert.Contains("brew_usage_revision", eventsSql, StringComparison.Ordinal);

        var usagesSql = BrewSessionAnalysisReadRepository
            .BuildTimelineUsagesQuery(
                db.Set<BrewIngredientUsageRow>(),
                ownerId,
                sessionId,
                new BrewSessionTimelineQuery(sessionId, IncludeVoidedUsages: false)
            )
            .ToQueryString();
        Assert.Contains("brew_usage_revision", usagesSql, StringComparison.Ordinal);
        Assert.Contains("is_void", usagesSql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListSessionTimelineAsync_c1_enforces_strict_indirect_swap_filter_paging_and_ambiguous_exclusion()
    {
        var oldUsageId = Guid.NewGuid();
        var newUsageId = Guid.NewGuid();
        var unrelatedUsageId = Guid.NewGuid();
        var extraVoidUsageId = Guid.NewGuid();
        var extraNewUsageId = Guid.NewGuid();
        var oldRev1Id = Guid.NewGuid();
        var oldVoidId = Guid.NewGuid();
        var newRev1Id = Guid.NewGuid();
        var opRec = Guid.NewGuid();
        var opUnrelatedEv = Guid.NewGuid();
        var opTwoVoids = Guid.NewGuid();
        var opTwoReplaces = Guid.NewGuid();
        var opValidSwap = Guid.NewGuid();
        var evValidSwap = Guid.NewGuid();
        var evDirectOld = Guid.NewGuid();
        var evUnrelatedTarget = Guid.NewGuid();
        var evTwoVoids = Guid.NewGuid();
        var evTwoReplaces1 = Guid.NewGuid();
        var evTwoReplaces2 = Guid.NewGuid();

        var oldUsage2Id = Guid.NewGuid();
        var oldUsage3Id = Guid.NewGuid();

        var uow = new RepositoryTestUnitOfWork();
        RegisterTimelineSession(uow);
        var revs = new[]
        {
            MakeTimelineRev(oldRev1Id, oldUsageId, 1, opRec, false, t0),
            MakeTimelineRev(oldVoidId, oldUsageId, 2, opValidSwap, true, t0.AddMinutes(10)),
            MakeTimelineRev(newRev1Id, newUsageId, 1, opValidSwap, false, t0.AddMinutes(10)),
            // Unrelated event op: old usage voided, NO nonvoid rev 1 for unrelatedUsageId
            MakeTimelineRev(Guid.NewGuid(), oldUsage2Id, 1, opRec, false, t0),
            MakeTimelineRev(Guid.NewGuid(), oldUsage2Id, 2, opUnrelatedEv, true, t0.AddMinutes(2)),
            // Two voids op (ambiguous!)
            MakeTimelineRev(Guid.NewGuid(), oldUsage3Id, 1, opRec, false, t0),
            MakeTimelineRev(Guid.NewGuid(), oldUsage3Id, 2, opTwoVoids, true, t0.AddMinutes(3)),
            MakeTimelineRev(Guid.NewGuid(), extraVoidUsageId, 1, opRec, false, t0),
            MakeTimelineRev(
                Guid.NewGuid(),
                extraVoidUsageId,
                2,
                opTwoVoids,
                true,
                t0.AddMinutes(3)
            ),
            MakeTimelineRev(
                Guid.NewGuid(),
                extraNewUsageId,
                1,
                opTwoVoids,
                false,
                t0.AddMinutes(3)
            ),
            // Two replacement events op (ambiguous!)
            MakeTimelineRev(Guid.NewGuid(), oldUsageId, 3, opTwoReplaces, true, t0.AddMinutes(4)),
            MakeTimelineRev(
                Guid.NewGuid(),
                Guid.NewGuid(),
                1,
                opTwoReplaces,
                false,
                t0.AddMinutes(4)
            ),
        };
        uow.RegisterTable(revs);
        uow.RegisterTable(Array.Empty<UsageLedgerAllocationRow>());
        uow.RegisterTable([
            MakeTimelineUsage(oldUsageId, oldVoidId, null, [revs[0], revs[1]]),
            MakeTimelineUsage(newUsageId, newRev1Id, null, [revs[2]]),
            MakeTimelineUsage(oldUsage2Id, revs[4].Id, null, [revs[3], revs[4]]),
            MakeTimelineUsage(oldUsage3Id, revs[6].Id, null, [revs[5], revs[6]]),
            MakeTimelineUsage(extraVoidUsageId, revs[8].Id, null, [revs[7], revs[8]]),
            MakeTimelineUsage(extraNewUsageId, revs[9].Id, null, [revs[9]]),
        ]);
        uow.RegisterTable([
            new BrewEventRow
            {
                Id = evDirectOld,
                UserId = ownerId,
                BrewSessionId = sessionId,
                OperationId = opRec,
                Kind = "IngredientUsageRecorded",
                Description = "Direct old event",
                UsageId = oldUsageId,
                CreatedAt = t0,
            },
            new BrewEventRow
            {
                Id = evValidSwap,
                UserId = ownerId,
                BrewSessionId = sessionId,
                OperationId = opValidSwap,
                Kind = "IngredientUsagePackageReplaced",
                Description = "Valid swap",
                UsageId = newUsageId,
                CreatedAt = t0.AddMinutes(10),
            },
            new BrewEventRow
            {
                Id = evUnrelatedTarget,
                UserId = ownerId,
                BrewSessionId = sessionId,
                OperationId = opUnrelatedEv,
                Kind = "IngredientUsagePackageReplaced",
                Description = "Unrelated usageId without rev 1",
                UsageId = unrelatedUsageId,
                CreatedAt = t0.AddMinutes(2),
            },
            new BrewEventRow
            {
                Id = evTwoVoids,
                UserId = ownerId,
                BrewSessionId = sessionId,
                OperationId = opTwoVoids,
                Kind = "IngredientUsagePackageReplaced",
                Description = "Two voids in same op",
                UsageId = extraNewUsageId,
                CreatedAt = t0.AddMinutes(3),
            },
            new BrewEventRow
            {
                Id = evTwoReplaces1,
                UserId = ownerId,
                BrewSessionId = sessionId,
                OperationId = opTwoReplaces,
                Kind = "IngredientUsagePackageReplaced",
                Description = "Dup replace 1",
                UsageId = Guid.NewGuid(),
                CreatedAt = t0.AddMinutes(4),
            },
            new BrewEventRow
            {
                Id = evTwoReplaces2,
                UserId = ownerId,
                BrewSessionId = sessionId,
                OperationId = opTwoReplaces,
                Kind = "IngredientUsagePackageReplaced",
                Description = "Dup replace 2",
                UsageId = Guid.NewGuid(),
                CreatedAt = t0.AddMinutes(5),
            },
        ]);

        var repo = new BrewSessionAnalysisReadRepository(uow);

        // Indirect event with unrelated UsageId lacking initial rev 1 MUST be excluded
        var unrelatedRes = await repo.ListSessionTimelineAsync(
            ownerId,
            new BrewSessionTimelineQuery(sessionId, UsageId: oldUsage2Id)
        );
        Assert.True(unrelatedRes.IsSuccess);
        Assert.Equal(0, unrelatedRes.Value!.TotalEvents);
        Assert.Empty(unrelatedRes.Value.Events);

        // Ambiguous two-void swap MUST be excluded from indirect filter
        var twoVoidsRes = await repo.ListSessionTimelineAsync(
            ownerId,
            new BrewSessionTimelineQuery(sessionId, UsageId: oldUsage3Id)
        );
        Assert.True(twoVoidsRes.IsSuccess);
        Assert.Equal(0, twoVoidsRes.Value!.TotalEvents);
        Assert.Empty(twoVoidsRes.Value.Events);

        // Valid oldUsageId: direct event + valid swap only (excludes ambiguous 2-replace op), with Count/Offset/Limit & Kind filter
        var oldAll = await repo.ListSessionTimelineAsync(
            ownerId,
            new BrewSessionTimelineQuery(sessionId, UsageId: oldUsageId, Offset: 1, Limit: 1)
        );
        Assert.True(oldAll.IsSuccess);
        Assert.Equal(2, oldAll.Value!.TotalEvents);
        Assert.False(oldAll.Value.HasMoreEvents);
        Assert.Equal(evValidSwap, Assert.Single(oldAll.Value.Events).EventId);

        var oldFilteredKind = await repo.ListSessionTimelineAsync(
            ownerId,
            new BrewSessionTimelineQuery(
                sessionId,
                UsageId: oldUsageId,
                EventKinds: ["IngredientUsagePackageReplaced"]
            )
        );
        Assert.True(oldFilteredKind.IsSuccess);
        Assert.Equal(1, oldFilteredKind.Value!.TotalEvents);
        Assert.Equal(evValidSwap, Assert.Single(oldFilteredKind.Value.Events).EventId);

        // Old-only void exclusion when no UsageId filter is set
        var nonVoidOnly = await repo.ListSessionTimelineAsync(
            ownerId,
            new BrewSessionTimelineQuery(sessionId, IncludeVoidedUsages: false)
        );
        Assert.True(nonVoidOnly.IsSuccess);
        Assert.Equal(
            [newUsageId, extraNewUsageId],
            nonVoidOnly
                .Value!.UsageHistory.Select(u => u.UsageId)
                .OrderBy(id => id)
                .ToArray()
                .OrderBy(id => id == newUsageId ? 0 : 1)
                .ToArray()
        );
    }

    [Fact]
    public async Task ListSessionTimelineAsync_c1_legacy_swap_resolves_same_predecessor_from_new_only_filter_and_marks_detach_unknown_and_rejects_ambiguous()
    {
        var oldUsageId = Guid.NewGuid();
        var newUsageId = Guid.NewGuid();
        var oldRev1Id = Guid.NewGuid();
        var oldRev2Id = Guid.NewGuid();
        var oldVoidId = Guid.NewGuid();
        var newRev1Id = Guid.NewGuid();
        var opRec = Guid.NewGuid();
        var opCorr = Guid.NewGuid();
        var opSwap = Guid.NewGuid();
        var evSwapId = Guid.NewGuid();

        RepositoryTestUnitOfWork BuildUow(bool includeSecondVoidInOp)
        {
            var uow = new RepositoryTestUnitOfWork();
            RegisterTimelineSession(uow);
            var oldRev1 = MakeTimelineRev(oldRev1Id, oldUsageId, 1, opRec, false, t0);
            var oldRev2 = MakeTimelineRev(
                oldRev2Id,
                oldUsageId,
                2,
                opCorr,
                false,
                t0.AddMinutes(2)
            );
            var oldVoid = MakeTimelineRev(oldVoidId, oldUsageId, 3, opSwap, true, t0.AddMinutes(5));
            var newRev1 = MakeTimelineRev(
                newRev1Id,
                newUsageId,
                1,
                opSwap,
                false,
                t0.AddMinutes(5)
            );
            var revList = new List<BrewUsageRevisionRow> { oldRev1, oldRev2, oldVoid, newRev1 };
            var oldPkgId = Guid.NewGuid();
            var newPkgId = Guid.NewGuid();
            var usageList = new List<BrewIngredientUsageRow>
            {
                MakeTimelineUsage(oldUsageId, oldVoidId, oldPkgId, [oldRev1, oldRev2, oldVoid]),
                MakeTimelineUsage(newUsageId, newRev1Id, newPkgId, [newRev1]),
            };
            if (includeSecondVoidInOp)
            {
                var otherOldId = Guid.NewGuid();
                var otherVoid = MakeTimelineRev(
                    Guid.NewGuid(),
                    otherOldId,
                    1,
                    opSwap,
                    true,
                    t0.AddMinutes(5)
                );
                revList.Add(otherVoid);
                usageList.Add(MakeTimelineUsage(otherOldId, otherVoid.Id, null, [otherVoid]));
            }

            uow.RegisterTable(revList);
            uow.RegisterTable(Array.Empty<UsageLedgerAllocationRow>());
            uow.RegisterTable(usageList);
            uow.RegisterTable([
                new BrewEventRow
                {
                    Id = evSwapId,
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    OperationId = opSwap,
                    Kind = "IngredientUsagePackageReplaced",
                    Description = "Legacy swap",
                    UsageId = newUsageId,
                    Metadata = null,
                    CreatedAt = t0.AddMinutes(5),
                },
            ]);
            return uow;
        }

        var oldSide = await new BrewSessionAnalysisReadRepository(
            BuildUow(false)
        ).ListSessionTimelineAsync(
            ownerId,
            new BrewSessionTimelineQuery(sessionId, UsageId: oldUsageId, IncludeVoidedUsages: true)
        );
        var newOnly = await new BrewSessionAnalysisReadRepository(
            BuildUow(false)
        ).ListSessionTimelineAsync(
            ownerId,
            new BrewSessionTimelineQuery(sessionId, UsageId: newUsageId, IncludeVoidedUsages: false)
        );

        var oldCorr = Assert.Single(oldSide.Value!.UsageHistory).Revisions[2].Correction!;
        var newCorr = Assert.Single(newOnly.Value!.UsageHistory).Revisions[0].Correction!;
        Assert.Equal(oldRev2Id, oldCorr.BeforeRevisionId);
        Assert.Equal(oldCorr.BeforeRevisionId, newCorr.BeforeRevisionId);
        Assert.Null(oldCorr.ExplicitPlanLineDetach);
        Assert.Null(newCorr.ExplicitPlanLineDetach);

        // Truly ambiguous legacy swap (2 void revisions in same op) MUST NOT link on either side
        var ambigNew = await new BrewSessionAnalysisReadRepository(
            BuildUow(true)
        ).ListSessionTimelineAsync(
            ownerId,
            new BrewSessionTimelineQuery(sessionId, UsageId: newUsageId, IncludeVoidedUsages: false)
        );
        Assert.Null(Assert.Single(ambigNew.Value!.UsageHistory).Revisions[0].Correction);
    }

    [Fact]
    public async Task ListSessionTimelineAsync_c1_validates_standalone_void_immediate_successor_immutable_package_contradictory_detach_and_swap_vs_void_conflict()
    {
        var pkgA = Guid.NewGuid();
        var pkgB = Guid.NewGuid();
        var planOld = Guid.NewGuid();
        var planNew = Guid.NewGuid();
        var opRec = Guid.NewGuid();

        // 1. Standalone valid Void + mutable plan link NOT validated against historical metadata
        var voidUsageId = Guid.NewGuid();
        var vr1 = Guid.NewGuid();
        var vr2 = Guid.NewGuid();
        var opVoid = Guid.NewGuid();
        var evVoidId = Guid.NewGuid();

        // 2. Non-immediate successor (rev 1 -> rev 3) MUST be rejected
        var skipUsageId = Guid.NewGuid();
        var sr1 = Guid.NewGuid();
        var sr3 = Guid.NewGuid();
        var opSkip = Guid.NewGuid();

        // 3. Conflicting immutable InventoryItemId MUST be rejected
        var badPkgUsageId = Guid.NewGuid();
        var pr1 = Guid.NewGuid();
        var pr2 = Guid.NewGuid();
        var opBadPkg = Guid.NewGuid();

        // 4. Contradictory explicitPlanLineDetach=true + non-null after.planIngredientId MUST be rejected
        var badDetachUsageId = Guid.NewGuid();
        var dr1 = Guid.NewGuid();
        var dr2 = Guid.NewGuid();
        var opBadDetach = Guid.NewGuid();

        // 5. Conflicting PackageSwap + standalone Void on same voidRevId MUST be skipped regardless of event order
        var conflictOldId = Guid.NewGuid();
        var conflictNewId = Guid.NewGuid();
        var cr1 = Guid.NewGuid();
        var crVoid = Guid.NewGuid();
        var crNew1 = Guid.NewGuid();
        var opConflict = Guid.NewGuid();

        RepositoryTestUnitOfWork BuildValidationUow(bool voidEventFirst)
        {
            var uow = new RepositoryTestUnitOfWork();
            RegisterTimelineSession(uow);
            uow.RegisterTable([
                MakePlanIngredient(planOld, ownerId, planId, revId, "Boil"),
                MakePlanIngredient(planNew, ownerId, planId, revId, "Boil"),
            ]);
            var revs = new[]
            {
                MakeTimelineRev(vr1, voidUsageId, 1, opRec, false, t0),
                MakeTimelineRev(vr2, voidUsageId, 2, opVoid, true, t0.AddMinutes(1)),
                MakeTimelineRev(sr1, skipUsageId, 1, opRec, false, t0),
                MakeTimelineRev(sr3, skipUsageId, 3, opSkip, false, t0.AddMinutes(2)),
                MakeTimelineRev(pr1, badPkgUsageId, 1, opRec, false, t0),
                MakeTimelineRev(pr2, badPkgUsageId, 2, opBadPkg, false, t0.AddMinutes(3)),
                MakeTimelineRev(dr1, badDetachUsageId, 1, opRec, false, t0),
                MakeTimelineRev(dr2, badDetachUsageId, 2, opBadDetach, false, t0.AddMinutes(4)),
                MakeTimelineRev(cr1, conflictOldId, 1, opRec, false, t0),
                MakeTimelineRev(crVoid, conflictOldId, 2, opConflict, true, t0.AddMinutes(5)),
                MakeTimelineRev(crNew1, conflictNewId, 1, opConflict, false, t0.AddMinutes(5)),
            };
            uow.RegisterTable(revs);
            uow.RegisterTable(Array.Empty<UsageLedgerAllocationRow>());
            uow.RegisterTable([
                // Current mutable plan line intentionally changed to planNew (historical before.planIngredientId=planOld still valid!)
                MakeTimelineUsage(voidUsageId, vr2, pkgA, [revs[0], revs[1]], planNew),
                MakeTimelineUsage(skipUsageId, sr3, pkgA, [revs[2], revs[3]]),
                MakeTimelineUsage(badPkgUsageId, pr2, pkgA, [revs[4], revs[5]]),
                MakeTimelineUsage(badDetachUsageId, dr2, pkgA, [revs[6], revs[7]]),
                MakeTimelineUsage(conflictOldId, crVoid, pkgA, [revs[8], revs[9]]),
                MakeTimelineUsage(conflictNewId, crNew1, pkgB, [revs[10]]),
            ]);
            var conflictVoidTime = voidEventFirst ? t0.AddMinutes(5) : t0.AddMinutes(6);
            var conflictSwapTime = voidEventFirst ? t0.AddMinutes(6) : t0.AddMinutes(5);
            uow.RegisterTable([
                new BrewEventRow
                {
                    Id = evVoidId,
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    OperationId = opVoid,
                    Kind = "IngredientUsageVoided",
                    Description = "Standalone void",
                    UsageId = voidUsageId,
                    Metadata = JsonDocument.Parse(
                        JsonSerializer.Serialize(
                            new
                            {
                                schemaVersion = 1,
                                action = "Void",
                                reason = "Spilled",
                                explicitPlanLineDetach = false,
                                before = new
                                {
                                    usageId = voidUsageId.ToString("D"),
                                    revisionId = vr1.ToString("D"),
                                    inventoryItemId = pkgA.ToString("D"),
                                    planIngredientId = planOld.ToString("D"),
                                },
                                after = (object?)null,
                                voidRevisionId = vr2.ToString("D"),
                                changes = new { },
                            }
                        )
                    ),
                    CreatedAt = t0.AddMinutes(1),
                },
                new BrewEventRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    OperationId = opSkip,
                    Kind = "IngredientUsageCorrected",
                    Description = "Skipped rev",
                    UsageId = skipUsageId,
                    Metadata = JsonDocument.Parse(
                        JsonSerializer.Serialize(
                            new
                            {
                                schemaVersion = 1,
                                action = "Correct",
                                reason = "Jump",
                                explicitPlanLineDetach = false,
                                before = new
                                {
                                    usageId = skipUsageId.ToString("D"),
                                    revisionId = sr1.ToString("D"),
                                    inventoryItemId = pkgA.ToString("D"),
                                    planIngredientId = (string?)null,
                                },
                                after = new
                                {
                                    usageId = skipUsageId.ToString("D"),
                                    revisionId = sr3.ToString("D"),
                                    inventoryItemId = pkgA.ToString("D"),
                                    planIngredientId = (string?)null,
                                },
                                voidRevisionId = (string?)null,
                                changes = new { },
                            }
                        )
                    ),
                    CreatedAt = t0.AddMinutes(2),
                },
                new BrewEventRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    OperationId = opBadPkg,
                    Kind = "IngredientUsageCorrected",
                    Description = "Wrong pkg",
                    UsageId = badPkgUsageId,
                    Metadata = JsonDocument.Parse(
                        JsonSerializer.Serialize(
                            new
                            {
                                schemaVersion = 1,
                                action = "Correct",
                                reason = "Forged pkg",
                                explicitPlanLineDetach = false,
                                before = new
                                {
                                    usageId = badPkgUsageId.ToString("D"),
                                    revisionId = pr1.ToString("D"),
                                    inventoryItemId = pkgB.ToString("D"),
                                    planIngredientId = (string?)null,
                                },
                                after = new
                                {
                                    usageId = badPkgUsageId.ToString("D"),
                                    revisionId = pr2.ToString("D"),
                                    inventoryItemId = pkgB.ToString("D"),
                                    planIngredientId = (string?)null,
                                },
                                voidRevisionId = (string?)null,
                                changes = new { },
                            }
                        )
                    ),
                    CreatedAt = t0.AddMinutes(3),
                },
                new BrewEventRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    OperationId = opBadDetach,
                    Kind = "IngredientUsageCorrected",
                    Description = "Contradictory detach",
                    UsageId = badDetachUsageId,
                    Metadata = JsonDocument.Parse(
                        JsonSerializer.Serialize(
                            new
                            {
                                schemaVersion = 1,
                                action = "Correct",
                                reason = "Bad detach",
                                explicitPlanLineDetach = true,
                                before = new
                                {
                                    usageId = badDetachUsageId.ToString("D"),
                                    revisionId = dr1.ToString("D"),
                                    inventoryItemId = pkgA.ToString("D"),
                                    planIngredientId = planOld.ToString("D"),
                                },
                                after = new
                                {
                                    usageId = badDetachUsageId.ToString("D"),
                                    revisionId = dr2.ToString("D"),
                                    inventoryItemId = pkgA.ToString("D"),
                                    planIngredientId = planNew.ToString("D"),
                                },
                                voidRevisionId = (string?)null,
                                changes = new { },
                            }
                        )
                    ),
                    CreatedAt = t0.AddMinutes(4),
                },
                new BrewEventRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    OperationId = opConflict,
                    Kind = "IngredientUsageVoided",
                    Description = "Conflicting void",
                    UsageId = conflictOldId,
                    Metadata = JsonDocument.Parse(
                        JsonSerializer.Serialize(
                            new
                            {
                                schemaVersion = 1,
                                action = "Void",
                                reason = "Void claim",
                                explicitPlanLineDetach = false,
                                before = new
                                {
                                    usageId = conflictOldId.ToString("D"),
                                    revisionId = cr1.ToString("D"),
                                    inventoryItemId = pkgA.ToString("D"),
                                    planIngredientId = (string?)null,
                                },
                                after = (object?)null,
                                voidRevisionId = crVoid.ToString("D"),
                                changes = new { },
                            }
                        )
                    ),
                    CreatedAt = conflictVoidTime,
                },
                new BrewEventRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    OperationId = opConflict,
                    Kind = "IngredientUsagePackageReplaced",
                    Description = "Conflicting swap",
                    UsageId = conflictNewId,
                    Metadata = JsonDocument.Parse(
                        JsonSerializer.Serialize(
                            new
                            {
                                schemaVersion = 1,
                                action = "PackageSwap",
                                reason = "Swap claim",
                                explicitPlanLineDetach = false,
                                before = new
                                {
                                    usageId = conflictOldId.ToString("D"),
                                    revisionId = cr1.ToString("D"),
                                    inventoryItemId = pkgA.ToString("D"),
                                    planIngredientId = (string?)null,
                                },
                                after = new
                                {
                                    usageId = conflictNewId.ToString("D"),
                                    revisionId = crNew1.ToString("D"),
                                    inventoryItemId = pkgB.ToString("D"),
                                    planIngredientId = (string?)null,
                                },
                                voidRevisionId = crVoid.ToString("D"),
                                changes = new { },
                            }
                        )
                    ),
                    CreatedAt = conflictSwapTime,
                },
            ]);
            return uow;
        }

        foreach (var voidFirst in new[] { true, false })
        {
            var page = await new BrewSessionAnalysisReadRepository(
                BuildValidationUow(voidFirst)
            ).ListSessionTimelineAsync(ownerId, new BrewSessionTimelineQuery(sessionId));
            Assert.True(page.IsSuccess);
            var byUsage = page.Value!.UsageHistory.ToDictionary(u => u.UsageId);

            // Standalone Void accepted even though current mutable plan line changed to planNew
            var validVoid = byUsage[voidUsageId].Revisions[1].Correction;
            Assert.NotNull(validVoid);
            Assert.Equal("Void", validVoid!.Action);
            Assert.Equal("Spilled", validVoid.Reason);
            Assert.Equal(planOld, validVoid.BeforePlanIngredientId);
            Assert.Equal(vr2, validVoid.VoidRevisionId);

            // Invalid links MUST be skipped (raw events preserved)
            Assert.Null(byUsage[skipUsageId].Revisions[1].Correction);
            Assert.Null(byUsage[badPkgUsageId].Revisions[1].Correction);
            Assert.Null(byUsage[badDetachUsageId].Revisions[1].Correction);

            // Conflicting Void + PackageSwap MUST be skipped deterministically in BOTH orders
            Assert.Null(byUsage[conflictOldId].Revisions[1].Correction);
            Assert.Null(byUsage[conflictNewId].Revisions[0].Correction);
            Assert.Contains(
                page.Value.Events,
                e => e.Kind == "IngredientUsageVoided" && e.UsageId == conflictOldId
            );
            Assert.Contains(
                page.Value.Events,
                e => e.Kind == "IngredientUsagePackageReplaced" && e.UsageId == conflictNewId
            );
        }

        // SQL translation for strict indirect swap filter and IncludeVoidedUsages=false pushdown
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused_sql_test;Username=u")
            .Options;
        await using var db = new BrewBotDbContext(options);
        var eventsSql = BrewSessionAnalysisReadRepository
            .BuildTimelineEventsQuery(
                db.Set<BrewEventRow>(),
                db.Set<BrewUsageRevisionRow>(),
                ownerId,
                sessionId,
                new BrewSessionTimelineQuery(sessionId, UsageId: conflictOldId)
            )
            .ToQueryString();
        Assert.Contains("IngredientUsagePackageReplaced", eventsSql, StringComparison.Ordinal);
        Assert.Contains("brew_usage_revision", eventsSql, StringComparison.Ordinal);
        Assert.Contains("count", eventsSql, StringComparison.OrdinalIgnoreCase);

        var usagesSql = BrewSessionAnalysisReadRepository
            .BuildTimelineUsagesQuery(
                db.Set<BrewIngredientUsageRow>(),
                ownerId,
                sessionId,
                new BrewSessionTimelineQuery(sessionId, IncludeVoidedUsages: false)
            )
            .ToQueryString();
        Assert.Contains("brew_usage_revision", usagesSql, StringComparison.Ordinal);
        Assert.Contains("is_void", usagesSql, StringComparison.Ordinal);
    }

    private static BrewUsageRevisionRow MakeTimelineRev(
        Guid id,
        Guid usageId,
        int revNumber,
        Guid opId,
        bool isVoid,
        DateTimeOffset createdAt
    ) =>
        new()
        {
            Id = id,
            UserId = ownerId,
            UsageId = usageId,
            BrewSessionId = sessionId,
            RevisionNumber = revNumber,
            OperationId = opId,
            OriginalName = "Item",
            Amount = isVoid ? 0m : 100m,
            Unit = "g",
            IsVoid = isVoid,
            CreatedAt = createdAt,
        };

    private static BrewIngredientUsageRow MakeTimelineUsage(
        Guid id,
        Guid currentRevId,
        Guid? inventoryItemId,
        ICollection<BrewUsageRevisionRow> revisions,
        Guid? planIngredientId = null
    ) =>
        new()
        {
            Id = id,
            UserId = ownerId,
            BrewSessionId = sessionId,
            BrewPlanId = planId,
            PlanRevisionId = revId,
            InventoryItemId = inventoryItemId,
            PlanIngredientId = planIngredientId,
            StockMode = inventoryItemId.HasValue ? "Tracked" : "AssumedAvailable",
            CurrentRevisionId = currentRevId,
            ConcurrencyVersion = revisions.Count,
            CreatedAt = t0,
            BrewUsageRevisionItems = revisions,
            UsageLedgerAllocationItems = [],
        };

    private static void RegisterTimelineSession(RepositoryTestUnitOfWork uow)
    {
        uow.RegisterTable([
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Status = "Brewing",
                StartedAt = t0,
                ConcurrencyVersion = 1L,
            },
        ]);
        uow.RegisterTable(Array.Empty<BrewPlanRevisionRow>());
    }

    [Fact]
    public async Task LoadForecastSourceAsync_selects_latest_reference_for_current_mapping_without_stale_historical_fallback_and_batches_once()
    {
        var canonicalA = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
        var canonicalB = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");
        var canonicalNoRef = Guid.Parse("cccccccc-0000-0000-0000-000000000003");
        var canonicalTie = Guid.Parse("dddddddd-0000-0000-0000-000000000004");
        var opId = Guid.NewGuid();

        var innerUow = new RepositoryTestUnitOfWork();
        var uow = new CountingUnitOfWork(innerUow);

        innerUow.RegisterTable([
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Status = "Brewing",
                StartedAt = t0,
                ConcurrencyVersion = 1L,
            },
        ]);
        innerUow.RegisterTable([
            new BrewPlanRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                NameSnapshot = "Reference Plan",
                TargetVolumeMl = 25000m,
                TargetVolumeBasis = "IntoFermenter",
                TargetOgBrix = 12.0m,
                EfficiencyPercent = 75m,
                EfficiencyBasis = "IntoFermenter",
            },
        ]);
        innerUow.RegisterTable(Array.Empty<BrewPlanIngredientRow>());
        innerUow.RegisterTable(Array.Empty<BrewPlanStepRow>());
        innerUow.RegisterTable(Array.Empty<BrewMeasurementSelectionRow>());
        innerUow.RegisterTable(Array.Empty<BrewMeasurementRow>());
        innerUow.RegisterTable(Array.Empty<MeasurementRevisionRow>());

        var uRemappedB = Guid.NewGuid();
        var rRemappedB = Guid.NewGuid();
        var uRemappedNoRef = Guid.NewGuid();
        var rRemappedNoRef = Guid.NewGuid();
        var uLateMapped = Guid.NewGuid();
        var rLateMapped = Guid.NewGuid();
        var uOriginalOnly = Guid.NewGuid();
        var rOriginalOnly = Guid.NewGuid();
        var uUnmapped = Guid.NewGuid();
        var rUnmapped = Guid.NewGuid();
        var uDryMissingMoisture = Guid.NewGuid();
        var rDryMissingMoisture = Guid.NewGuid();
        var uVoid = Guid.NewGuid();
        var rVoid = Guid.NewGuid();
        var uHop = Guid.NewGuid();
        var rHop = Guid.NewGuid();

        innerUow.RegisterTable([
            MakeUsageRow(uRemappedB, rRemappedB, canonicalB, t0.AddMinutes(1)),
            MakeUsageRow(uRemappedNoRef, rRemappedNoRef, canonicalNoRef, t0.AddMinutes(2)),
            MakeUsageRow(uLateMapped, rLateMapped, canonicalB, t0.AddMinutes(3)),
            MakeUsageRow(uOriginalOnly, rOriginalOnly, null, t0.AddMinutes(4)),
            MakeUsageRow(uUnmapped, rUnmapped, null, t0.AddMinutes(5)),
            MakeUsageRow(uDryMissingMoisture, rDryMissingMoisture, canonicalTie, t0.AddMinutes(6)),
            MakeUsageRow(uVoid, rVoid, canonicalB, t0.AddMinutes(7)),
            MakeUsageRow(uHop, rHop, canonicalB, t0.AddMinutes(8)),
        ]);

        innerUow.RegisterTable([
            MakeUsageRev(
                rRemappedB,
                uRemappedB,
                canonicalA,
                opId,
                "Remapped A->B",
                t0.AddMinutes(1)
            ),
            MakeUsageRev(
                rRemappedNoRef,
                uRemappedNoRef,
                canonicalA,
                opId,
                "Remapped A->NoRef",
                t0.AddMinutes(2)
            ),
            MakeUsageRev(
                rLateMapped,
                uLateMapped,
                null,
                opId,
                "Late mapped null->B",
                t0.AddMinutes(3)
            ),
            MakeUsageRev(
                rOriginalOnly,
                uOriginalOnly,
                canonicalA,
                opId,
                "Original-only A",
                t0.AddMinutes(4)
            ),
            MakeUsageRev(rUnmapped, uUnmapped, null, opId, "Unmapped", t0.AddMinutes(5)),
            MakeUsageRev(
                rDryMissingMoisture,
                uDryMissingMoisture,
                canonicalTie,
                opId,
                "Dry lot missing moisture",
                t0.AddMinutes(6),
                extract: 80m,
                extractBasis: "DryBasis",
                moisture: null,
                color: 4m
            ),
            MakeUsageRev(rVoid, uVoid, canonicalA, opId, "Voided", t0.AddMinutes(7), isVoid: true),
            MakeUsageRev(rHop, uHop, canonicalA, opId, "Hop", t0.AddMinutes(8), kind: "Hop"),
        ]);

        var refA = Guid.Parse("00000001-0000-0000-0000-00000000000a");
        var refBRev1 = Guid.Parse("00000001-0000-0000-0000-0000000000b1");
        var refBRev2Older = Guid.Parse("00000001-0000-0000-0000-0000000000b2");
        var refBRev2Winner = Guid.Parse("00000001-0000-0000-0000-0000000000b3");
        var refTieLowId = Guid.Parse("00000001-0000-0000-0000-0000000000d1");
        var refTieHighId = Guid.Parse("00000001-0000-0000-0000-0000000000d2");

        // Shuffled order to prove deterministic RevisionNumber DESC, EffectiveFrom DESC, Id ASC
        innerUow.RegisterTable([
            new IngredientReferenceRow
            {
                Id = refBRev2Older,
                CanonicalIngredientId = canonicalB,
                RevisionNumber = 2,
                EffectiveFrom = t0.AddDays(1),
                ExtractPercent = 79m,
                ExtractBasis = "AsIs",
                MoisturePercent = 3m,
                ColorEbc = 5m,
            },
            new IngredientReferenceRow
            {
                Id = refTieHighId,
                CanonicalIngredientId = canonicalTie,
                RevisionNumber = 3,
                EffectiveFrom = t0.AddDays(5),
                ExtractPercent = 77m,
                ExtractBasis = "DryBasis",
                MoisturePercent = 9m,
                ColorEbc = 7m,
            },
            new IngredientReferenceRow
            {
                Id = refBRev1,
                CanonicalIngredientId = canonicalB,
                RevisionNumber = 1,
                EffectiveFrom = t0.AddDays(10),
                ExtractPercent = 78.5m,
                ExtractBasis = "AsIs",
                MoisturePercent = 4m,
                ColorEbc = 4.2m,
            },
            new IngredientReferenceRow
            {
                Id = refA,
                CanonicalIngredientId = canonicalA,
                RevisionNumber = 1,
                EffectiveFrom = t0,
                ExtractPercent = 70m,
                ExtractBasis = "AsIs",
                MoisturePercent = 6m,
                ColorEbc = 10m,
            },
            new IngredientReferenceRow
            {
                Id = refTieLowId,
                CanonicalIngredientId = canonicalTie,
                RevisionNumber = 3,
                EffectiveFrom = t0.AddDays(5),
                ExtractPercent = 82m,
                ExtractBasis = "DryBasis",
                MoisturePercent = 4.5m,
                ColorEbc = 3m,
            },
            new IngredientReferenceRow
            {
                Id = refBRev2Winner,
                CanonicalIngredientId = canonicalB,
                RevisionNumber = 2,
                EffectiveFrom = t0.AddDays(2),
                ExtractPercent = 81.25m,
                ExtractBasis = "DryBasis",
                MoisturePercent = 4.5m,
                ColorEbc = 3.4m,
            },
        ]);

        var repo = new BrewSessionAnalysisReadRepository(uow);
        uow.ResetReferenceQueryCount();
        var res = await repo.LoadForecastSourceAsync(ownerId, sessionId, false);
        Assert.True(res.IsSuccess);
        Assert.Equal(1, uow.ReferenceQueryCount);

        var byId = res.Value!.Usages.ToDictionary(u => u.UsageId);
        Assert.False(byId.ContainsKey(uVoid));

        // Current B beats historical A, historical A preserved
        var remappedB = byId[uRemappedB];
        Assert.Equal(canonicalA, remappedB.CanonicalAtUseId);
        Assert.Equal(canonicalB, remappedB.CurrentCanonicalIngredientId);
        Assert.Equal(refBRev2Winner, remappedB.ReferenceId);
        Assert.Equal(2, remappedB.ReferenceRevisionNumber);
        Assert.Equal(81.25m, remappedB.ReferenceExtractPercent);
        Assert.Equal("DryBasis", remappedB.ReferenceExtractBasis);
        Assert.Equal(4.5m, remappedB.ReferenceMoisturePercent);
        Assert.Equal(3.4m, remappedB.ReferenceColorEbc);

        // Current B with NO reference MUST NOT fall back to stale A reference
        var remappedNoRef = byId[uRemappedNoRef];
        Assert.Equal(canonicalA, remappedNoRef.CanonicalAtUseId);
        Assert.Equal(canonicalNoRef, remappedNoRef.CurrentCanonicalIngredientId);
        Assert.Null(remappedNoRef.ReferenceId);
        Assert.Null(remappedNoRef.ReferenceRevisionNumber);
        Assert.Null(remappedNoRef.ReferenceExtractPercent);
        Assert.Null(remappedNoRef.ReferenceMoisturePercent);
        Assert.Null(remappedNoRef.ReferenceColorEbc);

        // Late-mapped null->B resolves B
        var late = byId[uLateMapped];
        Assert.Null(late.CanonicalAtUseId);
        Assert.Equal(canonicalB, late.CurrentCanonicalIngredientId);
        Assert.Equal(refBRev2Winner, late.ReferenceId);

        // Original-only (current null, atUse A) resolves A
        var origOnly = byId[uOriginalOnly];
        Assert.Equal(canonicalA, origOnly.CanonicalAtUseId);
        Assert.Null(origOnly.CurrentCanonicalIngredientId);
        Assert.Equal(refA, origOnly.ReferenceId);
        Assert.Equal(70m, origOnly.ReferenceExtractPercent);

        // Unmapped resolves nothing
        var unmapped = byId[uUnmapped];
        Assert.Null(unmapped.CanonicalAtUseId);
        Assert.Null(unmapped.CurrentCanonicalIngredientId);
        Assert.Null(unmapped.ReferenceId);

        // DryBasis lot missing moisture triggers reference lookup; tie on rev+effectiveFrom broken by Id ASC
        var dryMissing = byId[uDryMissingMoisture];
        Assert.Equal(refTieLowId, dryMissing.ReferenceId);
        Assert.Equal(3, dryMissing.ReferenceRevisionNumber);
        Assert.Equal(4.5m, dryMissing.ReferenceMoisturePercent);

        // Hop never receives malt reference enrichment
        var hop = byId[uHop];
        Assert.Null(hop.ReferenceId);
        Assert.Null(hop.ReferenceExtractPercent);
        Assert.Null(hop.ReferenceMoisturePercent);
        Assert.Null(hop.ReferenceColorEbc);

        // Verify EF SQL translation of batched latest-reference query
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused_sql_test;Username=u")
            .Options;
        await using var db = new BrewBotDbContext(options);
        var sqlRefs = BrewSessionAnalysisReadRepository
            .BuildLatestReferencesQuery(
                db.Set<IngredientReferenceRow>(),
                [canonicalA, canonicalB, canonicalTie]
            )
            .ToQueryString();
        Assert.Contains("ingredient_reference", sqlRefs, StringComparison.Ordinal);
        Assert.Contains("revision_number", sqlRefs, StringComparison.Ordinal);
        Assert.Contains("effective_from", sqlRefs, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LoadForecastSourceAsync_recovers_missing_fermentable_kind_from_current_canonical_mapping_through_real_calculator()
    {
        var canonicalBMalt = Guid.Parse("bbbbbbbb-6810-0000-0000-000000000001");
        var refBMalt = Guid.Parse("bbbbbbbb-6810-0000-0000-000000000002");
        var controlSessionId = Guid.Parse("20000000-6810-0000-0000-000000000001");
        var ownLotSessionId = Guid.Parse("20000000-6810-0000-0000-000000000002");
        var opId = Guid.NewGuid();
        var uMissingKind = Guid.NewGuid();
        var rMissingKind = Guid.NewGuid();
        var uControlMalt = Guid.NewGuid();
        var rControlMalt = Guid.NewGuid();
        var uOwnLot = Guid.NewGuid();
        var rOwnLot = Guid.NewGuid();

        var innerUow = new RepositoryTestUnitOfWork();
        var uow = new CountingUnitOfWork(innerUow);

        innerUow.RegisterTable([
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Status = "Brewing",
                StartedAt = t0,
                ConcurrencyVersion = 1L,
            },
            new BrewSessionRow
            {
                Id = controlSessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Status = "Brewing",
                StartedAt = t0,
                ConcurrencyVersion = 1L,
            },
            new BrewSessionRow
            {
                Id = ownLotSessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Status = "Brewing",
                StartedAt = t0,
                ConcurrencyVersion = 1L,
            },
        ]);
        innerUow.RegisterTable([
            new BrewPlanRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                NameSnapshot = "20L Missing Kind Plan",
                TargetVolumeMl = 20000m,
                TargetVolumeBasis = "IntoFermenter",
                TargetOgBrix = 12.0m,
                EfficiencyPercent = 75m,
                EfficiencyBasis = "IntoFermenter",
            },
        ]);
        innerUow.RegisterTable(Array.Empty<BrewPlanIngredientRow>());
        innerUow.RegisterTable(Array.Empty<BrewPlanStepRow>());
        innerUow.RegisterTable(Array.Empty<BrewMeasurementSelectionRow>());
        innerUow.RegisterTable(Array.Empty<BrewMeasurementRow>());
        innerUow.RegisterTable(Array.Empty<MeasurementRevisionRow>());
        innerUow.RegisterTable([
            new CanonicalIngredientRow
            {
                Id = canonicalBMalt,
                CanonicalKey = "pilsner-malt-b",
                Kind = "Malt",
                Name = "Pilsner Malt B",
                Aliases = [],
                IsActive = true,
                DefaultStockMode = "Tracked",
            },
        ]);
        innerUow.RegisterTable([
            new IngredientReferenceRow
            {
                Id = refBMalt,
                CanonicalIngredientId = canonicalBMalt,
                RevisionNumber = 2,
                EffectiveFrom = t0,
                ExtractPercent = 80m,
                ExtractBasis = "AsIs",
                ColorEbc = 4.0m,
            },
        ]);
        innerUow.RegisterTable([
            new BrewIngredientUsageRow
            {
                Id = uMissingKind,
                UserId = ownerId,
                BrewSessionId = sessionId,
                CurrentRevisionId = rMissingKind,
                CanonicalIngredientId = canonicalBMalt,
                StockMode = "Tracked",
                CreatedAt = t0,
                UpdatedAt = t0,
            },
            new BrewIngredientUsageRow
            {
                Id = uControlMalt,
                UserId = ownerId,
                BrewSessionId = controlSessionId,
                CurrentRevisionId = rControlMalt,
                CanonicalIngredientId = canonicalBMalt,
                StockMode = "Tracked",
                CreatedAt = t0,
                UpdatedAt = t0,
            },
            new BrewIngredientUsageRow
            {
                Id = uOwnLot,
                UserId = ownerId,
                BrewSessionId = ownLotSessionId,
                CurrentRevisionId = rOwnLot,
                CanonicalIngredientId = canonicalBMalt,
                StockMode = "Tracked",
                CreatedAt = t0,
                UpdatedAt = t0,
            },
        ]);
        innerUow.RegisterTable([
            new BrewUsageRevisionRow
            {
                Id = rMissingKind,
                UserId = ownerId,
                BrewSessionId = sessionId,
                UsageId = uMissingKind,
                RevisionNumber = 1,
                OperationId = opId,
                OriginalName = "Late Mapped Unknown Kind Grain",
                CanonicalAtUseId = null,
                IngredientKind = null,
                Amount = 4000m,
                Unit = "g",
                OccurredAt = t0.AddMinutes(1),
                CreatedAt = t0.AddMinutes(1),
            },
            new BrewUsageRevisionRow
            {
                Id = rControlMalt,
                UserId = ownerId,
                BrewSessionId = controlSessionId,
                UsageId = uControlMalt,
                RevisionNumber = 1,
                OperationId = opId,
                OriginalName = "Known Malt Control",
                CanonicalAtUseId = null,
                IngredientKind = "Malt",
                Amount = 4000m,
                Unit = "g",
                OccurredAt = t0.AddMinutes(1),
                CreatedAt = t0.AddMinutes(1),
            },
            new BrewUsageRevisionRow
            {
                Id = rOwnLot,
                UserId = ownerId,
                BrewSessionId = ownLotSessionId,
                UsageId = uOwnLot,
                RevisionNumber = 1,
                OperationId = opId,
                OriginalName = "Late Mapped Own Lot Grain",
                CanonicalAtUseId = null,
                IngredientKind = null,
                Amount = 4000m,
                Unit = "g",
                ExtractPercent = 80m,
                ExtractBasis = "AsIs",
                ColorEbc = 0m,
                OccurredAt = t0.AddMinutes(1),
                CreatedAt = t0.AddMinutes(1),
            },
        ]);

        var repo = new BrewSessionAnalysisReadRepository(uow);
        var calc = new BrewRecipeAndBatchCalculator();

        var recoveredRes = await repo.LoadForecastSourceAsync(ownerId, sessionId, false);
        Assert.True(recoveredRes.IsSuccess);
        Assert.Equal(0, uow.WriteCount);

        var recoveredUsage = Assert.Single(recoveredRes.Value!.Usages);
        Assert.Null(recoveredUsage.IngredientKind);
        Assert.Null(recoveredUsage.CanonicalAtUseId);
        Assert.Equal(canonicalBMalt, recoveredUsage.CurrentCanonicalIngredientId);
        Assert.Equal("Malt", recoveredUsage.CurrentCanonicalIngredientKind);
        Assert.Equal(1, uow.CanonicalIngredientQueryCount);
        Assert.Equal(refBMalt, recoveredUsage.ReferenceId);
        Assert.Equal(2, recoveredUsage.ReferenceRevisionNumber);
        Assert.Equal(80m, recoveredUsage.ReferenceExtractPercent);
        Assert.Equal("AsIs", recoveredUsage.ReferenceExtractBasis);
        Assert.Equal(4.0m, recoveredUsage.ReferenceColorEbc);

        var recoveredForecast = BrewSessionActualForecastCalculator.Compute(
            recoveredRes.Value,
            new BrewSessionActualForecastQuery(sessionId),
            calc
        );

        uow.ResetCanonicalIngredientQueryCount();
        var controlRes = await repo.LoadForecastSourceAsync(ownerId, controlSessionId, false);
        Assert.True(controlRes.IsSuccess);
        Assert.Equal(0, uow.CanonicalIngredientQueryCount);
        Assert.Null(Assert.Single(controlRes.Value!.Usages).CurrentCanonicalIngredientKind);
        var controlForecast = BrewSessionActualForecastCalculator.Compute(
            controlRes.Value!,
            new BrewSessionActualForecastQuery(controlSessionId),
            calc
        );

        // Independent numeric oracle: 4000g @ 80% AsIs, 75% IntoFermenter eff, 20000ml -> 1.04616 SG / 11.472 Brix
        Assert.Equal(1, recoveredForecast.FermentableUsageCount);
        Assert.Equal(1.04616m, recoveredForecast.OgAtOriginalVolumeSg);
        Assert.Equal(11.472m, recoveredForecast.OgAtOriginalVolumeBrix);
        Assert.Equal(controlForecast.OgAtOriginalVolumeSg, recoveredForecast.OgAtOriginalVolumeSg);
        Assert.Equal(
            controlForecast.OgAtOriginalVolumeBrix,
            recoveredForecast.OgAtOriginalVolumeBrix
        );
        Assert.Equal(
            controlForecast.PredictedIntoFermenterMl,
            recoveredForecast.PredictedIntoFermenterMl
        );
        Assert.Equal(controlForecast.PredictedColorEbc, recoveredForecast.PredictedColorEbc);

        var extractAssumption = Assert.Single(
            recoveredForecast.Assumptions,
            a => a.Key == $"Extract:{uMissingKind}"
        );
        Assert.Equal("CanonicalReference", extractAssumption.Source);
        Assert.Contains($"CanonicalIngredientId={canonicalBMalt:D}", extractAssumption.Notes);
        Assert.Contains($"ReferenceId={refBMalt:D}", extractAssumption.Notes);
        Assert.Contains("ReferenceRevision=2", extractAssumption.Notes);

        // Own lot extract + zero color preserved without reference query or fabricated provenance
        uow.ResetReferenceQueryCount();
        var ownLotRes = await repo.LoadForecastSourceAsync(ownerId, ownLotSessionId, false);
        Assert.True(ownLotRes.IsSuccess);
        Assert.Equal(0, uow.ReferenceQueryCount);
        var ownLotForecast = BrewSessionActualForecastCalculator.Compute(
            ownLotRes.Value!,
            new BrewSessionActualForecastQuery(ownLotSessionId),
            calc
        );
        Assert.Equal(1, ownLotForecast.FermentableUsageCount);
        Assert.Equal(1.04616m, ownLotForecast.OgAtOriginalVolumeSg);
        Assert.Equal(11.472m, ownLotForecast.OgAtOriginalVolumeBrix);
        Assert.Equal(0m, ownLotForecast.PredictedColorEbc);
        Assert.DoesNotContain(ownLotForecast.Assumptions, a => a.Source == "CanonicalReference");

        // Verify EF SQL translation of batched canonical-kind projection query
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused_sql_test;Username=u")
            .Options;
        await using var db = new BrewBotDbContext(options);
        var sqlKinds = BrewSessionAnalysisReadRepository
            .BuildCanonicalKindsQuery(db.Set<CanonicalIngredientRow>(), [canonicalBMalt])
            .ToQueryString();
        Assert.Contains("canonical_ingredient", sqlKinds, StringComparison.Ordinal);
        Assert.Contains("kind", sqlKinds, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LoadForecastSourceAsync_missing_kind_fallback_rejects_unmapped_nonfermentable_missing_canonical_conflict_and_foreign_leakage()
    {
        var canonicalAMalt = Guid.Parse("aaaaaaaa-6811-0000-0000-000000000001");
        var canonicalBMalt = Guid.Parse("bbbbbbbb-6811-0000-0000-000000000002");
        var canonicalBAdjunct = Guid.Parse("bbbbbbbb-6811-0000-0000-000000000003");
        var canonicalHop = Guid.Parse("cccccccc-6811-0000-0000-000000000004");
        var canonicalYeast = Guid.Parse("dddddddd-6811-0000-0000-000000000005");
        var missingCanonicalB = Guid.Parse("eeeeeeee-6811-0000-0000-000000000006");
        var adjunctSessionId = Guid.Parse("20000000-6811-0000-0000-000000000009");
        var opId = Guid.NewGuid();

        var uUnmappedWithAtUse = Guid.NewGuid();
        var rUnmappedWithAtUse = Guid.NewGuid();
        var uHopCanonical = Guid.NewGuid();
        var rHopCanonical = Guid.NewGuid();
        var uYeastCanonical = Guid.NewGuid();
        var rYeastCanonical = Guid.NewGuid();
        var uMissingB = Guid.NewGuid();
        var rMissingB = Guid.NewGuid();
        var uConflictingKind = Guid.NewGuid();
        var rConflictingKind = Guid.NewGuid();
        var uVoidMapped = Guid.NewGuid();
        var rVoidMapped = Guid.NewGuid();
        var uForeignOwner = Guid.NewGuid();
        var rForeignOwner = Guid.NewGuid();
        var uAdjunct = Guid.NewGuid();
        var rAdjunct = Guid.NewGuid();

        var innerUow = new RepositoryTestUnitOfWork();
        var uow = new CountingUnitOfWork(innerUow);

        innerUow.RegisterTable([
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Status = "Brewing",
                StartedAt = t0,
                ConcurrencyVersion = 1L,
            },
            new BrewSessionRow
            {
                Id = adjunctSessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Status = "Brewing",
                StartedAt = t0,
                ConcurrencyVersion = 1L,
            },
        ]);
        innerUow.RegisterTable([
            new BrewPlanRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                NameSnapshot = "Negative Controls Plan",
                TargetVolumeMl = 20000m,
                TargetVolumeBasis = "IntoFermenter",
                TargetOgBrix = 12.0m,
                EfficiencyPercent = 75m,
                EfficiencyBasis = "IntoFermenter",
            },
        ]);
        innerUow.RegisterTable(Array.Empty<BrewPlanIngredientRow>());
        innerUow.RegisterTable(Array.Empty<BrewPlanStepRow>());
        innerUow.RegisterTable(Array.Empty<BrewMeasurementSelectionRow>());
        innerUow.RegisterTable(Array.Empty<BrewMeasurementRow>());
        innerUow.RegisterTable(Array.Empty<MeasurementRevisionRow>());
        innerUow.RegisterTable([
            new CanonicalIngredientRow
            {
                Id = canonicalAMalt,
                CanonicalKey = "malt-a",
                Kind = "Malt",
                Name = "Malt A",
                Aliases = [],
                IsActive = true,
                DefaultStockMode = "Tracked",
            },
            new CanonicalIngredientRow
            {
                Id = canonicalBMalt,
                CanonicalKey = "malt-b",
                Kind = "Malt",
                Name = "Malt B",
                Aliases = [],
                IsActive = true,
                DefaultStockMode = "Tracked",
            },
            new CanonicalIngredientRow
            {
                Id = canonicalBAdjunct,
                CanonicalKey = "sugar-b",
                Kind = "Adjunct",
                Name = "Brewing Sugar B",
                Aliases = [],
                IsActive = true,
                DefaultStockMode = "Tracked",
            },
            new CanonicalIngredientRow
            {
                Id = canonicalHop,
                CanonicalKey = "cascade-hop",
                Kind = "Hop",
                Name = "Cascade",
                Aliases = [],
                IsActive = true,
                DefaultStockMode = "Tracked",
            },
            new CanonicalIngredientRow
            {
                Id = canonicalYeast,
                CanonicalKey = "us-05",
                Kind = "Yeast",
                Name = "US-05",
                Aliases = [],
                IsActive = true,
                DefaultStockMode = "Tracked",
            },
        ]);
        innerUow.RegisterTable([
            new IngredientReferenceRow
            {
                Id = Guid.NewGuid(),
                CanonicalIngredientId = canonicalAMalt,
                RevisionNumber = 1,
                EffectiveFrom = t0,
                ExtractPercent = 78m,
                ExtractBasis = "AsIs",
            },
            new IngredientReferenceRow
            {
                Id = Guid.NewGuid(),
                CanonicalIngredientId = canonicalBMalt,
                RevisionNumber = 1,
                EffectiveFrom = t0,
                ExtractPercent = 80m,
                ExtractBasis = "AsIs",
            },
            new IngredientReferenceRow
            {
                Id = Guid.NewGuid(),
                CanonicalIngredientId = canonicalBAdjunct,
                RevisionNumber = 1,
                EffectiveFrom = t0,
                ExtractPercent = 80m,
                ExtractBasis = "AsIs",
            },
            new IngredientReferenceRow
            {
                Id = Guid.NewGuid(),
                CanonicalIngredientId = missingCanonicalB,
                RevisionNumber = 1,
                EffectiveFrom = t0,
                ExtractPercent = 82m,
                ExtractBasis = "AsIs",
            },
        ]);
        innerUow.RegisterTable([
            new BrewIngredientUsageRow
            {
                Id = uUnmappedWithAtUse,
                UserId = ownerId,
                BrewSessionId = sessionId,
                CurrentRevisionId = rUnmappedWithAtUse,
                CanonicalIngredientId = null,
                StockMode = "Tracked",
                CreatedAt = t0,
                UpdatedAt = t0,
            },
            new BrewIngredientUsageRow
            {
                Id = uHopCanonical,
                UserId = ownerId,
                BrewSessionId = sessionId,
                CurrentRevisionId = rHopCanonical,
                CanonicalIngredientId = canonicalHop,
                StockMode = "Tracked",
                CreatedAt = t0,
                UpdatedAt = t0,
            },
            new BrewIngredientUsageRow
            {
                Id = uYeastCanonical,
                UserId = ownerId,
                BrewSessionId = sessionId,
                CurrentRevisionId = rYeastCanonical,
                CanonicalIngredientId = canonicalYeast,
                StockMode = "Tracked",
                CreatedAt = t0,
                UpdatedAt = t0,
            },
            new BrewIngredientUsageRow
            {
                Id = uMissingB,
                UserId = ownerId,
                BrewSessionId = sessionId,
                CurrentRevisionId = rMissingB,
                CanonicalIngredientId = missingCanonicalB,
                StockMode = "Tracked",
                CreatedAt = t0,
                UpdatedAt = t0,
            },
            new BrewIngredientUsageRow
            {
                Id = uConflictingKind,
                UserId = ownerId,
                BrewSessionId = sessionId,
                CurrentRevisionId = rConflictingKind,
                CanonicalIngredientId = canonicalBMalt,
                StockMode = "Tracked",
                CreatedAt = t0,
                UpdatedAt = t0,
            },
            new BrewIngredientUsageRow
            {
                Id = uVoidMapped,
                UserId = ownerId,
                BrewSessionId = sessionId,
                CurrentRevisionId = rVoidMapped,
                CanonicalIngredientId = canonicalBMalt,
                StockMode = "Tracked",
                CreatedAt = t0,
                UpdatedAt = t0,
            },
            new BrewIngredientUsageRow
            {
                Id = uForeignOwner,
                UserId = otherOwnerId,
                BrewSessionId = sessionId,
                CurrentRevisionId = rForeignOwner,
                CanonicalIngredientId = canonicalBMalt,
                StockMode = "Tracked",
                CreatedAt = t0,
                UpdatedAt = t0,
            },
            new BrewIngredientUsageRow
            {
                Id = uAdjunct,
                UserId = ownerId,
                BrewSessionId = adjunctSessionId,
                CurrentRevisionId = rAdjunct,
                CanonicalIngredientId = canonicalBAdjunct,
                StockMode = "Tracked",
                CreatedAt = t0,
                UpdatedAt = t0,
            },
        ]);
        innerUow.RegisterTable([
            new BrewUsageRevisionRow
            {
                Id = rUnmappedWithAtUse,
                UserId = ownerId,
                BrewSessionId = sessionId,
                UsageId = uUnmappedWithAtUse,
                RevisionNumber = 1,
                OperationId = opId,
                OriginalName = "Pilsner Malt",
                CanonicalAtUseId = canonicalAMalt,
                IngredientKind = null,
                Amount = 4000m,
                Unit = "g",
                OccurredAt = t0.AddMinutes(1),
                CreatedAt = t0.AddMinutes(1),
            },
            new BrewUsageRevisionRow
            {
                Id = rHopCanonical,
                UserId = ownerId,
                BrewSessionId = sessionId,
                UsageId = uHopCanonical,
                RevisionNumber = 1,
                OperationId = opId,
                OriginalName = "Late Mapped Hop",
                CanonicalAtUseId = null,
                IngredientKind = null,
                Amount = 50m,
                Unit = "g",
                AlphaAcidPercent = 6.5m,
                OccurredAt = t0.AddMinutes(2),
                CreatedAt = t0.AddMinutes(2),
            },
            new BrewUsageRevisionRow
            {
                Id = rYeastCanonical,
                UserId = ownerId,
                BrewSessionId = sessionId,
                UsageId = uYeastCanonical,
                RevisionNumber = 1,
                OperationId = opId,
                OriginalName = "Late Mapped Yeast",
                CanonicalAtUseId = null,
                IngredientKind = null,
                Amount = 11m,
                Unit = "g",
                OccurredAt = t0.AddMinutes(3),
                CreatedAt = t0.AddMinutes(3),
            },
            new BrewUsageRevisionRow
            {
                Id = rMissingB,
                UserId = ownerId,
                BrewSessionId = sessionId,
                UsageId = uMissingB,
                RevisionNumber = 1,
                OperationId = opId,
                OriginalName = "Missing B",
                CanonicalAtUseId = canonicalAMalt,
                IngredientKind = null,
                Amount = 4000m,
                Unit = "g",
                OccurredAt = t0.AddMinutes(4),
                CreatedAt = t0.AddMinutes(4),
            },
            new BrewUsageRevisionRow
            {
                Id = rConflictingKind,
                UserId = ownerId,
                BrewSessionId = sessionId,
                UsageId = uConflictingKind,
                RevisionNumber = 1,
                OperationId = opId,
                OriginalName = "Recorded Other Mapped To Malt",
                CanonicalAtUseId = null,
                IngredientKind = "Other",
                Amount = 4000m,
                Unit = "g",
                OccurredAt = t0.AddMinutes(5),
                CreatedAt = t0.AddMinutes(5),
            },
            new BrewUsageRevisionRow
            {
                Id = rVoidMapped,
                UserId = ownerId,
                BrewSessionId = sessionId,
                UsageId = uVoidMapped,
                RevisionNumber = 1,
                OperationId = opId,
                OriginalName = "Voided Malt",
                CanonicalAtUseId = null,
                IngredientKind = null,
                Amount = 4000m,
                Unit = "g",
                IsVoid = true,
                OccurredAt = t0.AddMinutes(6),
                CreatedAt = t0.AddMinutes(6),
            },
            new BrewUsageRevisionRow
            {
                Id = rForeignOwner,
                UserId = otherOwnerId,
                BrewSessionId = sessionId,
                UsageId = uForeignOwner,
                RevisionNumber = 1,
                OperationId = opId,
                OriginalName = "Foreign Malt",
                CanonicalAtUseId = null,
                IngredientKind = null,
                Amount = 4000m,
                Unit = "g",
                OccurredAt = t0.AddMinutes(7),
                CreatedAt = t0.AddMinutes(7),
            },
            new BrewUsageRevisionRow
            {
                Id = rAdjunct,
                UserId = ownerId,
                BrewSessionId = adjunctSessionId,
                UsageId = uAdjunct,
                RevisionNumber = 1,
                OperationId = opId,
                OriginalName = "Late Mapped Sugar",
                CanonicalAtUseId = null,
                IngredientKind = null,
                Amount = 4000m,
                Unit = "g",
                OccurredAt = t0.AddMinutes(1),
                CreatedAt = t0.AddMinutes(1),
            },
        ]);

        var repo = new BrewSessionAnalysisReadRepository(uow);
        var calc = new BrewRecipeAndBatchCalculator();

        var negRes = await repo.LoadForecastSourceAsync(ownerId, sessionId, false);
        Assert.True(negRes.IsSuccess);
        Assert.Equal(0, uow.ReferenceQueryCount);
        Assert.Equal(0, uow.WriteCount);

        var byId = negRes.Value!.Usages.ToDictionary(u => u.UsageId);
        Assert.Equal(5, byId.Count);
        Assert.False(byId.ContainsKey(uVoidMapped));
        Assert.False(byId.ContainsKey(uForeignOwner));
        Assert.All(byId.Values, u => Assert.Null(u.ReferenceId));
        Assert.Equal("Other", byId[uConflictingKind].IngredientKind);

        var negForecast = BrewSessionActualForecastCalculator.Compute(
            negRes.Value,
            new BrewSessionActualForecastQuery(sessionId),
            calc
        );
        Assert.Equal(0, negForecast.FermentableUsageCount);
        Assert.Equal(0, negForecast.HopUsageCount);
        Assert.Null(negForecast.OgAtOriginalVolumeSg);

        // Adjunct recovery without Mash stage is NOT scaled by 75% mash efficiency -> 1.06144 SG / 15.076 Brix
        var adjunctRes = await repo.LoadForecastSourceAsync(ownerId, adjunctSessionId, false);
        Assert.True(adjunctRes.IsSuccess);
        var adjunctForecast = BrewSessionActualForecastCalculator.Compute(
            adjunctRes.Value!,
            new BrewSessionActualForecastQuery(adjunctSessionId),
            calc
        );
        Assert.Equal(1, adjunctForecast.FermentableUsageCount);
        Assert.Equal(1.06144m, adjunctForecast.OgAtOriginalVolumeSg);
        Assert.Equal(15.076m, adjunctForecast.OgAtOriginalVolumeBrix);
    }

    private sealed class CapturingForecastRecipeCalculator(IBrewRecipeAndBatchCalculator inner)
        : IBrewRecipeAndBatchCalculator
    {
        public IReadOnlyList<HopAdditionInput> LastHopInputs { get; private set; } = [];

        public CalculationResult<OriginalGravityData> CalculateOriginalGravity(
            OriginalGravityRequest request
        ) => inner.CalculateOriginalGravity(request);

        public CalculationResult<BatchRecalculationData> RecalculateBatchForGrainBillChange(
            BatchRecalculationRequest request
        ) => inner.RecalculateBatchForGrainBillChange(request);

        public CalculationResult<BitternessData> CalculateBitterness(BitternessRequest request)
        {
            this.LastHopInputs = request.HopAdditions;
            return inner.CalculateBitterness(request);
        }

        public CalculationResult<ColorData> CalculateColor(ColorRequest request) =>
            inner.CalculateColor(request);

        public CalculationResult<FermentationAndAlcoholData> CalculateFermentationAndAlcohol(
            FermentationAndAlcoholRequest request
        ) => inner.CalculateFermentationAndAlcohol(request);

        public CalculationResult<HopSubstitutionData> SubstituteHop(
            HopSubstitutionRequest request
        ) => inner.SubstituteHop(request);

        public CalculationResult<FermentableSubstitutionData> SubstituteFermentable(
            FermentableSubstitutionRequest request
        ) => inner.SubstituteFermentable(request);

        public CalculationResult<HopAgingData> CalculateAgedHopAlphaAcid(HopAgingRequest request) =>
            inner.CalculateAgedHopAlphaAcid(request);

        public CalculationResult<RecipeScalingData> ScaleRecipe(RecipeScalingRequest request) =>
            inner.ScaleRecipe(request);

        public CalculationResult<RecipeSummaryData> CalculateRecipeSummary(
            RecipeSummaryRequest request
        )
        {
            this.LastHopInputs = request.HopAdditions;
            return inner.CalculateRecipeSummary(request);
        }
    }

    private static BrewIngredientUsageRow MakeUsageRow(
        Guid usageId,
        Guid currentRevId,
        Guid? currentCanonicalId,
        DateTimeOffset createdAt
    ) =>
        new()
        {
            Id = usageId,
            UserId = ownerId,
            BrewSessionId = sessionId,
            BrewPlanId = planId,
            PlanRevisionId = revId,
            StockMode = "Tracked",
            CanonicalIngredientId = currentCanonicalId,
            CurrentRevisionId = currentRevId,
            ConcurrencyVersion = 1L,
            CreatedAt = createdAt,
        };

    private static BrewUsageRevisionRow MakeUsageRev(
        Guid revId,
        Guid usageId,
        Guid? canonicalAtUseId,
        Guid opId,
        string name,
        DateTimeOffset createdAt,
        string kind = "Malt",
        decimal? extract = null,
        string? extractBasis = null,
        decimal? moisture = null,
        decimal? color = null,
        bool isVoid = false
    ) =>
        new()
        {
            Id = revId,
            UserId = ownerId,
            UsageId = usageId,
            BrewSessionId = sessionId,
            RevisionNumber = 1,
            OperationId = opId,
            OriginalName = name,
            CanonicalAtUseId = canonicalAtUseId,
            Amount = isVoid ? 0m : 1000m,
            Unit = "g",
            IngredientKind = kind,
            ExtractPercent = extract,
            ExtractBasis = extractBasis,
            MoisturePercent = moisture,
            ColorEbc = color,
            IsVoid = isVoid,
            CreatedAt = createdAt,
        };

    [Fact]
    public async Task LoadForecastSourceAsync_rejects_void_incompatible_foreign_revision_and_duplicate_selections_with_diagnostics()
    {
        var innerUow = new RepositoryTestUnitOfWork();
        var opId = Guid.NewGuid();
        var voidGravId = Guid.NewGuid();
        var voidGravRevId = Guid.NewGuid();
        var incompatVolId = Guid.NewGuid();
        var incompatVolRevId = Guid.NewGuid();

        innerUow.RegisterTable([
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Status = "Brewing",
                StartedAt = t0,
                ConcurrencyVersion = 1L,
            },
        ]);
        innerUow.RegisterTable([
            new BrewPlanRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                NameSnapshot = "Bad Measurements Plan",
                TargetVolumeMl = 20000m,
                TargetVolumeBasis = "IntoFermenter",
                TargetOgBrix = 12.0m,
                EfficiencyPercent = 75m,
                EfficiencyBasis = "IntoFermenter",
            },
        ]);
        innerUow.RegisterTable(Array.Empty<BrewPlanIngredientRow>());
        innerUow.RegisterTable(Array.Empty<BrewPlanStepRow>());
        innerUow.RegisterTable(Array.Empty<BrewIngredientUsageRow>());
        innerUow.RegisterTable(Array.Empty<BrewUsageRevisionRow>());
        innerUow.RegisterTable(Array.Empty<IngredientReferenceRow>());

        innerUow.RegisterTable([
            new BrewMeasurementRow
            {
                Id = voidGravId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Kind = "Density",
                CurrentRevisionId = voidGravRevId,
                ConcurrencyVersion = 1L,
            },
            new BrewMeasurementRow
            {
                Id = incompatVolId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Kind = "Volume",
                CurrentRevisionId = incompatVolRevId,
                ConcurrencyVersion = 1L,
            },
        ]);
        innerUow.RegisterTable([
            MakeRev(
                voidGravRevId,
                ownerId,
                sessionId,
                voidGravId,
                1,
                opId,
                1.045m,
                "SG",
                "PreBoil",
                "Hydrometer",
                "BeforeAlcohol",
                isVoid: true,
                t0
            ),
            MakeRev(
                incompatVolRevId,
                ownerId,
                sessionId,
                incompatVolId,
                1,
                opId,
                20m,
                "L",
                "PostBoil",
                "SightGlass",
                "BeforeAlcohol",
                isVoid: false,
                t0
            ),
        ]);
        innerUow.RegisterTable([
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "PreBoilGravity",
                MeasurementId = voidGravId,
                OperationId = opId,
                ConcurrencyVersion = 1L,
            },
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "PreBoilVolume",
                MeasurementId = incompatVolId,
                OperationId = opId,
                ConcurrencyVersion = 1L,
            },
        ]);

        var repo = new BrewSessionAnalysisReadRepository(innerUow);
        var res = await repo.LoadForecastSourceAsync(ownerId, sessionId, includeArchived: false);
        Assert.True(res.IsSuccess);
        Assert.Null(res.Value!.SelectedPreBoilGravity);
        Assert.Null(res.Value.SelectedPreBoilVolume);
        Assert.NotNull(res.Value.MeasurementDiagnostics);
        Assert.Contains("SelectedMeasurementVoid:PreBoilGravity", res.Value.MeasurementDiagnostics);
        Assert.Contains(
            "SelectedMeasurementIncompatible:PreBoilVolume",
            res.Value.MeasurementDiagnostics
        );

        // Foreign revision referenced by current pointer must be rejected
        var foreignRevId = Guid.NewGuid();
        var foreignGravId = Guid.NewGuid();
        innerUow.RegisterTable([
            new BrewMeasurementRow
            {
                Id = foreignGravId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Kind = "Density",
                CurrentRevisionId = foreignRevId,
                ConcurrencyVersion = 1L,
            },
        ]);
        innerUow.RegisterTable([
            MakeRev(
                foreignRevId,
                otherOwnerId,
                sessionId,
                foreignGravId,
                1,
                opId,
                1.045m,
                "SG",
                "PreBoil",
                "Hydrometer",
                "BeforeAlcohol",
                isVoid: false,
                t0
            ),
        ]);
        innerUow.RegisterTable([
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "PreBoilGravity",
                MeasurementId = foreignGravId,
                OperationId = opId,
                ConcurrencyVersion = 1L,
            },
        ]);
        var foreignRevRes = await repo.LoadForecastSourceAsync(ownerId, sessionId, false);
        Assert.Null(foreignRevRes.Value!.SelectedPreBoilGravity);
        Assert.Contains(
            "SelectedMeasurementRevisionUnavailable:PreBoilGravity",
            foreignRevRes.Value.MeasurementDiagnostics!
        );

        // Verify duplicate role selections emit diagnostic and withhold selection
        innerUow.RegisterTable([
            MakeRev(
                voidGravRevId,
                ownerId,
                sessionId,
                voidGravId,
                1,
                opId,
                1.045m,
                "SG",
                "PreBoil",
                "Hydrometer",
                "BeforeAlcohol",
                isVoid: false,
                t0
            ),
        ]);
        innerUow.RegisterTable([
            new BrewMeasurementRow
            {
                Id = voidGravId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Kind = "Density",
                CurrentRevisionId = voidGravRevId,
                ConcurrencyVersion = 1L,
            },
        ]);
        innerUow.RegisterTable([
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "PreBoilGravity",
                MeasurementId = voidGravId,
                OperationId = opId,
                ConcurrencyVersion = 1L,
            },
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "PreBoilGravity",
                MeasurementId = voidGravId,
                OperationId = opId,
                ConcurrencyVersion = 1L,
            },
        ]);
        var dupRes = await repo.LoadForecastSourceAsync(ownerId, sessionId, false);
        Assert.Null(dupRes.Value!.SelectedPreBoilGravity);
        Assert.Contains(
            "SelectedMeasurementDuplicate:PreBoilGravity",
            dupRes.Value.MeasurementDiagnostics!
        );
    }

    [Fact]
    public async Task LoadForecastSourceAsync_resolves_hop_timing_and_temp_by_ordered_candidates_and_own_parent_without_name_guessing()
    {
        var innerUow = new RepositoryTestUnitOfWork();
        var uow = new CountingUnitOfWork(innerUow);
        var opId = Guid.NewGuid();
        var foreignPlanId = Guid.NewGuid();
        var foreignRevId = Guid.NewGuid();

        var piRuBoil = Guid.NewGuid();
        var piEnBoil = Guid.NewGuid();
        var piFallback = Guid.NewGuid();
        var piExcessOnly = Guid.NewGuid();
        var piForeignParent = Guid.NewGuid();
        var piNoOffset = Guid.NewGuid();
        var piExplicitZero = Guid.NewGuid();

        var uRu = Guid.NewGuid();
        var uEn = Guid.NewGuid();
        var uFallback = Guid.NewGuid();
        var uExcess = Guid.NewGuid();
        var uForeignParent = Guid.NewGuid();
        var uNoOffset = Guid.NewGuid();
        var uExplicitZero = Guid.NewGuid();
        var uMalt = Guid.NewGuid();

        var parentRuId = Guid.NewGuid();
        var parentEnId = Guid.NewGuid();
        var decoyBoilId = Guid.NewGuid();
        var parentTempId = Guid.NewGuid();
        var foreignParentStepId = Guid.NewGuid();
        // Lower ID assigned to the later Position (20) so ordering proves Position wins over ID and insertion order.
        var ruLaterPosStepId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var ruFirstPosStepId = Guid.Parse("00000000-0000-0000-0000-000000000002");

        innerUow.RegisterTable([
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Status = "Brewing",
                StartedAt = t0,
                ConcurrencyVersion = 1L,
            },
        ]);
        innerUow.RegisterTable([
            new BrewPlanRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                NameSnapshot = "Timing Plan",
                TargetVolumeMl = 20000m,
                TargetVolumeBasis = "IntoFermenter",
                TargetOgBrix = 12.0m,
                EfficiencyPercent = 75m,
                EfficiencyBasis = "IntoFermenter",
            },
        ]);
        innerUow.RegisterTable([
            MakePlanIngredient(piRuBoil, ownerId, planId, revId, "Boil"),
            MakePlanIngredient(piEnBoil, ownerId, planId, revId, "Boil"),
            MakePlanIngredient(piFallback, ownerId, planId, revId, "Whirlpool"),
            MakePlanIngredient(piExcessOnly, ownerId, planId, revId, "Boil"),
            MakePlanIngredient(piForeignParent, ownerId, planId, revId, "Boil"),
            MakePlanIngredient(piNoOffset, ownerId, planId, revId, "Boil"),
            MakePlanIngredient(piExplicitZero, ownerId, planId, revId, "Boil"),
        ]);
        innerUow.RegisterTable([
            // Decoy global Timed step named "Boil" with 5400 s must NEVER be picked
            MakePlanStep(
                decoyBoilId,
                ownerId,
                planId,
                revId,
                position: 0,
                kind: "Timed",
                name: "Boil",
                parentId: null,
                ingId: null,
                duration: 5400,
                offset: null,
                minT: 99m,
                maxT: 99m
            ),
            // Russian parent "Кипячение" 3600 s
            MakePlanStep(
                parentRuId,
                ownerId,
                planId,
                revId,
                position: 1,
                kind: "Timed",
                name: "Кипячение",
                parentId: null,
                ingId: null,
                duration: 3600,
                offset: null,
                minT: null,
                maxT: null
            ),
            // Second same-name "Boil" parent 3600 s
            MakePlanStep(
                parentEnId,
                ownerId,
                planId,
                revId,
                position: 2,
                kind: "Timed",
                name: "Boil",
                parentId: null,
                ingId: null,
                duration: 3600,
                offset: null,
                minT: null,
                maxT: null
            ),
            // Whirlpool parent with range 76..80 (mean 78 C)
            MakePlanStep(
                parentTempId,
                ownerId,
                planId,
                revId,
                position: 3,
                kind: "Timed",
                name: "Вирпул",
                parentId: null,
                ingId: null,
                duration: 1800,
                offset: null,
                minT: 76m,
                maxT: 80m
            ),
            // Russian later-position usable candidate (Position 20, lower ID, inserted FIRST) offset 2700 s => 900 s, temp 94 C
            MakePlanStep(
                ruLaterPosStepId,
                ownerId,
                planId,
                revId,
                position: 20,
                kind: "Action",
                name: "Хмель-поздний",
                parentId: parentRuId,
                ingId: piRuBoil,
                duration: null,
                offset: 2700,
                minT: 94m,
                maxT: 94m
            ),
            // Russian child offset 3000 s under Кипячение 3600 s => 600 s, temp 98 C (Position 10 wins over Position 20)
            MakePlanStep(
                ruFirstPosStepId,
                ownerId,
                planId,
                revId,
                position: 10,
                kind: "Action",
                name: "Хмель",
                parentId: parentRuId,
                ingId: piRuBoil,
                duration: null,
                offset: 3000,
                minT: 98m,
                maxT: 98m
            ),
            // English child offset 3000 s under Boil 3600 s => 600 s
            MakePlanStep(
                Guid.NewGuid(),
                ownerId,
                planId,
                revId,
                position: 11,
                kind: "Action",
                name: "Hop",
                parentId: parentEnId,
                ingId: piEnBoil,
                duration: null,
                offset: 3000,
                minT: null,
                maxT: null
            ),
            // First candidate (Position 5) unusable (offset > parent) WITH temp 90 C -> MUST skip without leaking 90 C
            MakePlanStep(
                Guid.NewGuid(),
                ownerId,
                planId,
                revId,
                position: 5,
                kind: "Action",
                name: "BadFirst",
                parentId: parentRuId,
                ingId: piFallback,
                duration: null,
                offset: 4000,
                minT: 90m,
                maxT: 90m
            ),
            // Second candidate (Position 6) valid duration 900 s, no own temp -> inherits own parent mean 78 C
            MakePlanStep(
                Guid.NewGuid(),
                ownerId,
                planId,
                revId,
                position: 6,
                kind: "Action",
                name: "GoodSecond",
                parentId: parentTempId,
                ingId: piFallback,
                duration: 900,
                offset: null,
                minT: null,
                maxT: null
            ),
            // Excess offset only => unresolved (null)
            MakePlanStep(
                Guid.NewGuid(),
                ownerId,
                planId,
                revId,
                position: 12,
                kind: "Action",
                name: "Excess",
                parentId: parentRuId,
                ingId: piExcessOnly,
                duration: null,
                offset: 4000,
                minT: null,
                maxT: null
            ),
            // Defensive negative test only (NOT a valid persisted database fixture):
            // child pointing to parent in a FOREIGN plan/revision => parent ignored => null
            MakePlanStep(
                foreignParentStepId,
                ownerId,
                foreignPlanId,
                foreignRevId,
                position: 1,
                kind: "Timed",
                name: "Boil",
                parentId: null,
                ingId: null,
                duration: 3600,
                offset: null,
                minT: 85m,
                maxT: 85m
            ),
            MakePlanStep(
                Guid.NewGuid(),
                ownerId,
                planId,
                revId,
                position: 13,
                kind: "Action",
                name: "ForeignParent",
                parentId: foreignParentStepId,
                ingId: piForeignParent,
                duration: null,
                offset: 600,
                minT: null,
                maxT: null
            ),
            // No offset => inherits parent duration 3600 s
            MakePlanStep(
                Guid.NewGuid(),
                ownerId,
                planId,
                revId,
                position: 14,
                kind: "Action",
                name: "FullBoil",
                parentId: parentRuId,
                ingId: piNoOffset,
                duration: null,
                offset: null,
                minT: null,
                maxT: null
            ),
            // Explicit 0 duration wins over parent - offset
            MakePlanStep(
                Guid.NewGuid(),
                ownerId,
                planId,
                revId,
                position: 15,
                kind: "Action",
                name: "Flameout",
                parentId: parentRuId,
                ingId: piExplicitZero,
                duration: 0,
                offset: 600,
                minT: null,
                maxT: null
            ),
        ]);

        var usages = new List<BrewIngredientUsageRow>();
        var revs = new List<BrewUsageRevisionRow>();
        foreach (
            var (uid, piid) in new[]
            {
                (uRu, piRuBoil),
                (uEn, piEnBoil),
                (uFallback, piFallback),
                (uExcess, piExcessOnly),
                (uForeignParent, piForeignParent),
                (uNoOffset, piNoOffset),
                (uExplicitZero, piExplicitZero),
            }
        )
        {
            var rId = Guid.NewGuid();
            revs.Add(
                new BrewUsageRevisionRow
                {
                    Id = rId,
                    UserId = ownerId,
                    UsageId = uid,
                    BrewSessionId = sessionId,
                    RevisionNumber = 1,
                    OperationId = opId,
                    OriginalName = "Cascade",
                    Amount = 25m,
                    Unit = "g",
                    IngredientKind = "Hop",
                    Form = "Pellet",
                    AlphaAcidPercent = 7m,
                    IsVoid = false,
                    CreatedAt = t0,
                }
            );
            usages.Add(
                new BrewIngredientUsageRow
                {
                    Id = uid,
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    BrewPlanId = planId,
                    PlanRevisionId = revId,
                    PlanIngredientId = piid,
                    StockMode = "Tracked",
                    CurrentRevisionId = rId,
                    ConcurrencyVersion = 1L,
                    CreatedAt = t0,
                }
            );
        }
        var maltRevId = Guid.NewGuid();
        revs.Add(
            new BrewUsageRevisionRow
            {
                Id = maltRevId,
                UserId = ownerId,
                UsageId = uMalt,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = opId,
                OriginalName = "Pilsner Malt",
                Amount = 4500m,
                Unit = "g",
                IngredientKind = "Malt",
                ExtractPercent = 80m,
                ExtractBasis = "AsIs",
                ColorEbc = 4m,
                IsVoid = false,
                CreatedAt = t0,
            }
        );
        usages.Add(
            new BrewIngredientUsageRow
            {
                Id = uMalt,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                PlanIngredientId = null,
                StockMode = "Tracked",
                CurrentRevisionId = maltRevId,
                ConcurrencyVersion = 1L,
                CreatedAt = t0,
            }
        );
        innerUow.RegisterTable(usages);
        innerUow.RegisterTable(revs);
        innerUow.RegisterTable(Array.Empty<IngredientReferenceRow>());
        innerUow.RegisterTable(Array.Empty<BrewMeasurementSelectionRow>());
        innerUow.RegisterTable(Array.Empty<BrewMeasurementRow>());
        innerUow.RegisterTable(Array.Empty<MeasurementRevisionRow>());

        var steps = innerUow.GetTable<BrewPlanStepRow>();
        Assert.All(
            steps.Where(step => step.IngredientId.HasValue),
            step => Assert.Equal("Action", step.Kind)
        );

        var repo = new BrewSessionAnalysisReadRepository(uow);
        var res = await repo.LoadForecastSourceAsync(ownerId, sessionId, false);
        Assert.True(res.IsSuccess);
        var byId = res.Value!.Usages.ToDictionary(x => x.UsageId);

        // Russian and English parent names yield identical 600 s with NO double subtraction fields;
        // for piRuBoil, Position 10 (600 s, 98 C) wins over Position 20 (900 s, 94 C, lower ID, inserted first).
        Assert.Equal(600, byId[uRu].PlannedDurationSeconds);
        Assert.Equal(98m, byId[uRu].PlannedWhirlpoolTemperatureC);
        Assert.Null(byId[uRu].PlannedRelativeOffsetSeconds);
        Assert.Null(byId[uRu].PlannedTotalBoilDurationSeconds);
        Assert.Equal(600, byId[uEn].PlannedDurationSeconds);
        Assert.Null(byId[uEn].PlannedWhirlpoolTemperatureC);
        Assert.Null(byId[uEn].PlannedRelativeOffsetSeconds);
        Assert.Null(byId[uEn].PlannedTotalBoilDurationSeconds);

        // Unusable first candidate skipped; second candidate wins with its OWN parent mean 78 C (not 90 C)
        Assert.Equal(900, byId[uFallback].PlannedDurationSeconds);
        Assert.Equal(78m, byId[uFallback].PlannedWhirlpoolTemperatureC);

        // Excess offset unresolved (null)
        Assert.Null(byId[uExcess].PlannedDurationSeconds);
        Assert.Null(byId[uExcess].PlannedTotalBoilDurationSeconds);

        // Foreign plan/revision parent strictly excluded
        Assert.Null(byId[uForeignParent].PlannedDurationSeconds);
        Assert.Null(byId[uForeignParent].PlannedWhirlpoolTemperatureC);

        // No offset uses own parent duration
        Assert.Equal(3600, byId[uNoOffset].PlannedDurationSeconds);

        // Explicit 0 wins over parent - offset
        Assert.Equal(0, byId[uExplicitZero].PlannedDurationSeconds);

        // Swap positions only (without changing registration order) and require 900 s / 94 C for uRu.
        var firstRuStep = steps.Single(step => step.Id == ruFirstPosStepId);
        var laterRuStep = steps.Single(step => step.Id == ruLaterPosStepId);
        (firstRuStep.Position, laterRuStep.Position) = (laterRuStep.Position, firstRuStep.Position);
        var swapped = await repo.LoadForecastSourceAsync(ownerId, sessionId, false);
        Assert.True(swapped.IsSuccess);
        var swappedById = swapped.Value!.Usages.ToDictionary(x => x.UsageId);
        Assert.Equal(900, swappedById[uRu].PlannedDurationSeconds);
        Assert.Equal(94m, swappedById[uRu].PlannedWhirlpoolTemperatureC);
        Assert.Null(swappedById[uRu].PlannedRelativeOffsetSeconds);
        Assert.Null(swappedById[uRu].PlannedTotalBoilDurationSeconds);
        Assert.Equal(600, swappedById[uEn].PlannedDurationSeconds);
        Assert.Null(swappedById[uEn].PlannedWhirlpoolTemperatureC);
        Assert.Null(swappedById[uEn].PlannedRelativeOffsetSeconds);
        Assert.Null(swappedById[uEn].PlannedTotalBoilDurationSeconds);

        // End-to-end repository-to-IBU verification: feed actual uRu unchanged from each load
        // with minimal complete malt/volume/gravity (no unrelated negative controls) into the real forecast calculator.
        var capturingCalc = new CapturingForecastRecipeCalculator(
            new BrewRecipeAndBatchCalculator()
        );
        var forecastQuery = new BrewSessionActualForecastQuery(sessionId, PreBoilVolumeMl: 23000m);

        var forecast600 = BrewSessionActualForecastCalculator.Compute(
            res.Value! with
            {
                Usages = [byId[uMalt], byId[uRu]],
            },
            forecastQuery,
            capturingCalc
        );
        var hop600 = Assert.Single(capturingCalc.LastHopInputs);
        Assert.Equal(uRu.ToString("D"), hop600.Id);
        Assert.Equal("Cascade", hop600.Name);
        Assert.Equal(TimeSpan.FromSeconds(600), hop600.BoilTime);
        Assert.False(forecast600.IsBitternessIncomplete);
        Assert.DoesNotContain(uRu, forecast600.ExcludedUsageIds);
        Assert.NotNull(forecast600.PredictedIbu);
        Assert.True(forecast600.PredictedIbu > 0m);

        var forecast900 = BrewSessionActualForecastCalculator.Compute(
            swapped.Value! with
            {
                Usages = [swappedById[uMalt], swappedById[uRu]],
            },
            forecastQuery,
            capturingCalc
        );
        var hop900 = Assert.Single(capturingCalc.LastHopInputs);
        Assert.Equal(uRu.ToString("D"), hop900.Id);
        Assert.Equal("Cascade", hop900.Name);
        Assert.Equal(TimeSpan.FromSeconds(900), hop900.BoilTime);
        Assert.False(forecast900.IsBitternessIncomplete);
        Assert.DoesNotContain(uRu, forecast900.ExcludedUsageIds);
        Assert.NotNull(forecast900.PredictedIbu);
        Assert.True(forecast900.PredictedIbu > forecast600.PredictedIbu);

        steps.Single(step => step.Position == 14).RelativeOffsetSeconds = 3600;
        steps.Single(step => step.Position == 6).TemperatureMaxC = 81.5m;
        var boundary = await repo.LoadForecastSourceAsync(ownerId, sessionId, false);
        Assert.True(boundary.IsSuccess);
        var resolved = boundary.Value!.Usages.ToDictionary(x => x.UsageId);
        Assert.Equal(0, resolved[uNoOffset].PlannedDurationSeconds);
        Assert.Equal(81.5m, resolved[uFallback].PlannedWhirlpoolTemperatureC);
    }

    [Fact]
    public async Task LoadForecastSourceAsync_retries_once_when_usage_and_measurement_commit_mid_read_and_never_mixes_u1_g2()
    {
        var op1 = Guid.NewGuid();
        var op2 = Guid.NewGuid();
        var op3 = Guid.NewGuid();
        var u1Id = Guid.NewGuid();
        var u1RevId = Guid.NewGuid();
        var u2RevId = Guid.NewGuid();
        var m1Id = Guid.NewGuid();
        var g1RevId = Guid.NewGuid();
        var m2Id = Guid.NewGuid();
        var g2RevId = Guid.NewGuid();

        var session = new BrewSessionRow
        {
            Id = sessionId,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = revId,
            Status = "Brewing",
            StartedAt = t0,
            ConcurrencyVersion = 1L,
        };
        var sessions = new List<BrewSessionRow> { session };
        var usages = new List<BrewIngredientUsageRow>
        {
            new()
            {
                Id = u1Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                CurrentRevisionId = u1RevId,
                ConcurrencyVersion = 1L,
            },
        };
        var usageRevs = new List<BrewUsageRevisionRow>
        {
            new()
            {
                Id = u1RevId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                UsageId = u1Id,
                RevisionNumber = 1,
                OperationId = op1,
                OriginalName = "Pilsner Malt",
                Amount = 4.0m,
                Unit = "kg",
                IngredientKind = "Malt",
                ExtractPercent = 80m,
                ExtractBasis = "AsIs",
                ColorEbc = 4m,
                IsVoid = false,
                OccurredAt = t0,
                CreatedAt = t0,
            },
        };
        var measurements = new List<BrewMeasurementRow>
        {
            new()
            {
                Id = m1Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Kind = "Density",
                CurrentRevisionId = g1RevId,
                ConcurrencyVersion = 1L,
            },
        };
        var measurementRevs = new List<MeasurementRevisionRow>
        {
            MakeRev(
                g1RevId,
                ownerId,
                sessionId,
                m1Id,
                1,
                op1,
                1.040m,
                "SG",
                "PreBoil",
                "Hydrometer",
                "BeforeAlcohol",
                isVoid: false,
                t0,
                timePrecision: "Instant"
            ),
        };
        var selection = new BrewMeasurementSelectionRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewSessionId = sessionId,
            Role = "PreBoilGravity",
            MeasurementId = m1Id,
            OperationId = op1,
            ConcurrencyVersion = 1L,
        };
        var selections = new List<BrewMeasurementSelectionRow> { selection };

        var innerUow = CreateConsistencyInnerUow(
            sessions,
            usages,
            usageRevs,
            measurements,
            measurementRevs,
            selections
        );

        var simulated = false;
        var uow = new CountingUnitOfWork(
            innerUow,
            onMeasurementQuery: () =>
            {
                if (simulated)
                {
                    return;
                }

                simulated = true;
                // Simulate committed U2 (usage revision + session version bump 1 -> 2)
                usageRevs.Add(
                    new BrewUsageRevisionRow
                    {
                        Id = u2RevId,
                        UserId = ownerId,
                        BrewSessionId = sessionId,
                        UsageId = u1Id,
                        RevisionNumber = 2,
                        OperationId = op2,
                        OriginalName = "Pilsner Malt",
                        Amount = 5.5m,
                        Unit = "kg",
                        IngredientKind = "Malt",
                        ExtractPercent = 80m,
                        ExtractBasis = "AsIs",
                        ColorEbc = 4m,
                        IsVoid = false,
                        OccurredAt = t0.AddMinutes(1),
                        CreatedAt = t0.AddMinutes(1),
                    }
                );
                usages[0].CurrentRevisionId = u2RevId;
                usages[0].ConcurrencyVersion = 2L;
                session.ConcurrencyVersion = 2L;
                innerUow.RegisterTable(usageRevs);

                // Simulate committed G2 (new measurement + selection + session version bump 2 -> 3)
                measurements.Add(
                    new BrewMeasurementRow
                    {
                        Id = m2Id,
                        UserId = ownerId,
                        BrewSessionId = sessionId,
                        Kind = "Density",
                        CurrentRevisionId = g2RevId,
                        ConcurrencyVersion = 1L,
                    }
                );
                measurementRevs.Add(
                    MakeRev(
                        g2RevId,
                        ownerId,
                        sessionId,
                        m2Id,
                        1,
                        op3,
                        1.052m,
                        "SG",
                        "PreBoil",
                        "Hydrometer",
                        "BeforeAlcohol",
                        isVoid: false,
                        t0.AddMinutes(2),
                        timePrecision: "Instant"
                    )
                );
                selection.MeasurementId = m2Id;
                selection.OperationId = op3;
                selection.ConcurrencyVersion = 2L;
                session.ConcurrencyVersion = 3L;
                innerUow.RegisterTable(measurements);
                innerUow.RegisterTable(measurementRevs);
            }
        );

        var repo = new BrewSessionAnalysisReadRepository(uow);
        var res = await repo.LoadForecastSourceAsync(ownerId, sessionId, includeArchived: false);

        Assert.True(res.IsSuccess);
        Assert.Equal(2, uow.MeasurementSelectionQueryCount);
        Assert.Equal(0, uow.WriteCount);

        var usage = Assert.Single(res.Value!.Usages);
        Assert.Equal(u1Id, usage.UsageId);
        Assert.Equal(u2RevId, usage.RevisionId);
        Assert.Equal(5.5m, usage.Amount);

        var grav = res.Value.SelectedPreBoilGravity;
        Assert.NotNull(grav);
        Assert.Equal(m2Id, grav!.MeasurementId);
        Assert.Equal(g2RevId, grav.RevisionId);
        Assert.Equal(1.052m, grav.Input.RawValue);
        Assert.Equal("SG", grav.Input.RawUnit);
    }

    [Fact]
    public async Task LoadForecastSourceAsync_fails_invalid_data_after_two_attempts_when_session_keeps_changing()
    {
        var op1 = Guid.NewGuid();
        var u1Id = Guid.NewGuid();
        var u1RevId = Guid.NewGuid();
        var m1Id = Guid.NewGuid();
        var g1RevId = Guid.NewGuid();

        var session = new BrewSessionRow
        {
            Id = sessionId,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = revId,
            Status = "Brewing",
            StartedAt = t0,
            ConcurrencyVersion = 1L,
        };
        var innerUow = CreateConsistencyInnerUow(
            [session],
            [
                new BrewIngredientUsageRow
                {
                    Id = u1Id,
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    CurrentRevisionId = u1RevId,
                    ConcurrencyVersion = 1L,
                },
            ],
            [
                new BrewUsageRevisionRow
                {
                    Id = u1RevId,
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    UsageId = u1Id,
                    RevisionNumber = 1,
                    OperationId = op1,
                    OriginalName = "Pilsner Malt",
                    Amount = 4.0m,
                    Unit = "kg",
                    IngredientKind = "Malt",
                    IsVoid = false,
                    OccurredAt = t0,
                    CreatedAt = t0,
                },
            ],
            [
                new BrewMeasurementRow
                {
                    Id = m1Id,
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    Kind = "Density",
                    CurrentRevisionId = g1RevId,
                    ConcurrencyVersion = 1L,
                },
            ],
            [
                MakeRev(
                    g1RevId,
                    ownerId,
                    sessionId,
                    m1Id,
                    1,
                    op1,
                    1.040m,
                    "SG",
                    "PreBoil",
                    "Hydrometer",
                    "BeforeAlcohol",
                    isVoid: false,
                    t0,
                    timePrecision: "Instant"
                ),
            ],
            [
                new BrewMeasurementSelectionRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    Role = "PreBoilGravity",
                    MeasurementId = m1Id,
                    OperationId = op1,
                    ConcurrencyVersion = 1L,
                },
            ]
        );

        var uow = new CountingUnitOfWork(
            innerUow,
            onMeasurementQuery: () => session.ConcurrencyVersion++
        );

        var repo = new BrewSessionAnalysisReadRepository(uow);
        var res = await repo.LoadForecastSourceAsync(ownerId, sessionId, includeArchived: false);

        Assert.False(res.IsSuccess);
        Assert.Equal(new QueryError(QueryFailureKind.InvalidData, "BrewSessionId"), res.Error);
        Assert.Null(res.Value);
        Assert.Equal(2, uow.MeasurementSelectionQueryCount);
        Assert.Equal(0, uow.WriteCount);
    }

    [Fact]
    public async Task LoadForecastSourceAsync_returns_not_found_when_session_archived_or_deleted_mid_read()
    {
        // Case 1: Session archived mid-read with includeArchived = false (even with version bump).
        var archiveSession = new BrewSessionRow
        {
            Id = sessionId,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = revId,
            Status = "Brewing",
            StartedAt = t0,
            ConcurrencyVersion = 1L,
        };
        var archiveInner = CreateConsistencyInnerUow([archiveSession], [], [], [], [], []);
        var archiveUow = new CountingUnitOfWork(
            archiveInner,
            onMeasurementQuery: () =>
            {
                archiveSession.ArchivedAt = t0.AddMinutes(5);
                archiveSession.ConcurrencyVersion = 2L;
            }
        );

        var archiveRes = await new BrewSessionAnalysisReadRepository(
            archiveUow
        ).LoadForecastSourceAsync(ownerId, sessionId, includeArchived: false);
        Assert.False(archiveRes.IsSuccess);
        Assert.Equal(new QueryError(QueryFailureKind.NotFound, "BrewSessionId"), archiveRes.Error);
        Assert.Null(archiveRes.Value);
        Assert.Equal(1, archiveUow.MeasurementSelectionQueryCount);
        Assert.Equal(0, archiveUow.WriteCount);

        // Case 2: Session deleted mid-read.
        var deleteSessions = new List<BrewSessionRow>
        {
            new()
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Status = "Brewing",
                StartedAt = t0,
                ConcurrencyVersion = 1L,
            },
        };
        var deleteInner = CreateConsistencyInnerUow(deleteSessions, [], [], [], [], []);
        var deleteUow = new CountingUnitOfWork(
            deleteInner,
            onMeasurementQuery: () =>
            {
                deleteSessions.Clear();
                deleteInner.RegisterTable(deleteSessions);
            }
        );

        var deleteRes = await new BrewSessionAnalysisReadRepository(
            deleteUow
        ).LoadForecastSourceAsync(ownerId, sessionId, includeArchived: true);
        Assert.False(deleteRes.IsSuccess);
        Assert.Equal(new QueryError(QueryFailureKind.NotFound, "BrewSessionId"), deleteRes.Error);
        Assert.Null(deleteRes.Value);
        Assert.Equal(1, deleteUow.MeasurementSelectionQueryCount);
        Assert.Equal(0, deleteUow.WriteCount);
    }

    [Fact]
    public async Task LoadForecastSourceAsync_stable_path_executes_measurements_once_and_ignores_foreign_session_changes()
    {
        var op1 = Guid.NewGuid();
        var u1Id = Guid.NewGuid();
        var u1RevId = Guid.NewGuid();
        var m1Id = Guid.NewGuid();
        var g1RevId = Guid.NewGuid();
        var foreignSessionId = Guid.NewGuid();
        var foreignSession = new BrewSessionRow
        {
            Id = foreignSessionId,
            UserId = otherOwnerId,
            BrewPlanId = planId,
            PlanRevisionId = revId,
            Status = "Brewing",
            StartedAt = t0,
            ConcurrencyVersion = 1L,
        };
        var foreignUsageId = Guid.NewGuid();
        var foreignRevId = Guid.NewGuid();
        var usages = new List<BrewIngredientUsageRow>
        {
            new()
            {
                Id = u1Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                CurrentRevisionId = u1RevId,
                ConcurrencyVersion = 1L,
            },
        };
        var usageRevs = new List<BrewUsageRevisionRow>
        {
            new()
            {
                Id = u1RevId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                UsageId = u1Id,
                RevisionNumber = 1,
                OperationId = op1,
                OriginalName = "Pilsner Malt",
                Amount = 4.0m,
                Unit = "kg",
                IngredientKind = "Malt",
                IsVoid = false,
                OccurredAt = t0,
                CreatedAt = t0,
            },
        };
        var innerUow = CreateConsistencyInnerUow(
            [
                new BrewSessionRow
                {
                    Id = sessionId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = revId,
                    Status = "Brewing",
                    StartedAt = t0,
                    ConcurrencyVersion = 1L,
                },
                foreignSession,
            ],
            usages,
            usageRevs,
            [
                new BrewMeasurementRow
                {
                    Id = m1Id,
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    Kind = "Density",
                    CurrentRevisionId = g1RevId,
                    ConcurrencyVersion = 1L,
                },
            ],
            [
                MakeRev(
                    g1RevId,
                    ownerId,
                    sessionId,
                    m1Id,
                    1,
                    op1,
                    1.040m,
                    "SG",
                    "PreBoil",
                    "Hydrometer",
                    "BeforeAlcohol",
                    isVoid: false,
                    t0,
                    timePrecision: "Instant"
                ),
            ],
            [
                new BrewMeasurementSelectionRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    Role = "PreBoilGravity",
                    MeasurementId = m1Id,
                    OperationId = op1,
                    ConcurrencyVersion = 1L,
                },
            ]
        );

        var foreignUow = new CountingUnitOfWork(innerUow);
        var foreignRes = await new BrewSessionAnalysisReadRepository(
            foreignUow
        ).LoadForecastSourceAsync(otherOwnerId, sessionId, includeArchived: true);
        Assert.False(foreignRes.IsSuccess);
        Assert.Equal(new QueryError(QueryFailureKind.NotFound, "BrewSessionId"), foreignRes.Error);
        Assert.Equal(0, foreignUow.MeasurementSelectionQueryCount);
        Assert.Equal(0, foreignUow.WriteCount);

        var uow = new CountingUnitOfWork(
            innerUow,
            onMeasurementQuery: () =>
            {
                foreignSession.ConcurrencyVersion++;
                usages.Add(
                    new BrewIngredientUsageRow
                    {
                        Id = foreignUsageId,
                        UserId = otherOwnerId,
                        BrewSessionId = sessionId,
                        CurrentRevisionId = foreignRevId,
                        ConcurrencyVersion = 1L,
                    }
                );
                usageRevs.Add(
                    new BrewUsageRevisionRow
                    {
                        Id = foreignRevId,
                        UserId = otherOwnerId,
                        BrewSessionId = sessionId,
                        UsageId = foreignUsageId,
                        RevisionNumber = 1,
                        OperationId = Guid.NewGuid(),
                        OriginalName = "Foreign Malt",
                        Amount = 99m,
                        Unit = "kg",
                        IngredientKind = "Malt",
                        IsVoid = false,
                        OccurredAt = t0,
                        CreatedAt = t0,
                    }
                );
                innerUow.RegisterTable(usages);
                innerUow.RegisterTable(usageRevs);
            }
        );

        var res = await new BrewSessionAnalysisReadRepository(uow).LoadForecastSourceAsync(
            ownerId,
            sessionId,
            includeArchived: false
        );
        Assert.True(res.IsSuccess);
        Assert.Equal(1, uow.MeasurementSelectionQueryCount);
        Assert.Equal(0, uow.WriteCount);
        var usage = Assert.Single(res.Value!.Usages);
        Assert.Equal(u1Id, usage.UsageId);
        Assert.Equal(4.0m, usage.Amount);
        Assert.Equal(m1Id, res.Value.SelectedPreBoilGravity!.MeasurementId);
        Assert.Equal(g1RevId, res.Value.SelectedPreBoilGravity.RevisionId);
        Assert.Equal(1.040m, res.Value.SelectedPreBoilGravity.Input.RawValue);
    }

    [Fact]
    public async Task LoadForecastSourceAsync_preserves_cancellation_when_version_changes_mid_read()
    {
        var session = new BrewSessionRow
        {
            Id = sessionId,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = revId,
            Status = "Brewing",
            StartedAt = t0,
            ConcurrencyVersion = 1L,
        };
        var innerUow = CreateConsistencyInnerUow([session], [], [], [], [], []);
        using var cts = new CancellationTokenSource();
        var uow = new CountingUnitOfWork(
            innerUow,
            onMeasurementQuery: () =>
            {
                session.ConcurrencyVersion = 2L;
                cts.Cancel();
            }
        );

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            new BrewSessionAnalysisReadRepository(uow).LoadForecastSourceAsync(
                ownerId,
                sessionId,
                includeArchived: false,
                cts.Token
            )
        );
        Assert.Equal(1, uow.MeasurementSelectionQueryCount);
        Assert.Equal(0, uow.WriteCount);
    }

    private static RepositoryTestUnitOfWork CreateConsistencyInnerUow(
        List<BrewSessionRow> sessions,
        List<BrewIngredientUsageRow> usages,
        List<BrewUsageRevisionRow> usageRevs,
        List<BrewMeasurementRow> measurements,
        List<MeasurementRevisionRow> measurementRevs,
        List<BrewMeasurementSelectionRow> selections
    )
    {
        var innerUow = new RepositoryTestUnitOfWork();
        innerUow.RegisterTable(sessions);
        innerUow.RegisterTable([
            new BrewPlanRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                NameSnapshot = "Consistency Plan",
                TargetVolumeMl = 20000m,
                TargetVolumeBasis = "IntoFermenter",
                EfficiencyPercent = 75m,
                EfficiencyBasis = "IntoFermenter",
            },
        ]);
        innerUow.RegisterTable(Array.Empty<BrewPlanIngredientRow>());
        innerUow.RegisterTable(Array.Empty<BrewPlanStepRow>());
        innerUow.RegisterTable(usages);
        innerUow.RegisterTable(usageRevs);
        innerUow.RegisterTable(Array.Empty<IngredientReferenceRow>());
        innerUow.RegisterTable(measurements);
        innerUow.RegisterTable(measurementRevs);
        innerUow.RegisterTable(selections);
        return innerUow;
    }

    private static BrewPlanIngredientRow MakePlanIngredient(
        Guid id,
        Guid userId,
        Guid brewPlanId,
        Guid planRevisionId,
        string stage
    ) =>
        new()
        {
            Id = id,
            UserId = userId,
            BrewPlanId = brewPlanId,
            PlanRevisionId = planRevisionId,
            OriginalName = "Cascade",
            Stage = stage,
            Amount = 25m,
            Unit = "g",
        };

    private static BrewPlanStepRow MakePlanStep(
        Guid id,
        Guid userId,
        Guid brewPlanId,
        Guid planRevisionId,
        int position,
        string kind,
        string name,
        Guid? parentId,
        Guid? ingId,
        int? duration,
        int? offset,
        decimal? minT,
        decimal? maxT
    ) =>
        new()
        {
            Id = id,
            UserId = userId,
            BrewPlanId = brewPlanId,
            PlanRevisionId = planRevisionId,
            Position = position,
            Kind = kind,
            Name = name,
            ParentStepId = parentId,
            IngredientId = ingId,
            DurationSeconds = duration,
            RelativeOffsetSeconds = offset,
            TemperatureMinC = minT,
            TemperatureMaxC = maxT,
        };

    private static MeasurementRevisionRow MakeRev(
        Guid id,
        Guid userId,
        Guid brewSessionId,
        Guid measurementId,
        int revisionNumber,
        Guid operationId,
        decimal rawValue,
        string rawUnit,
        string stage,
        string method,
        string fermentationContext,
        bool isVoid,
        DateTimeOffset observedAt,
        string timePrecision = "Exact",
        decimal? temperatureC = null,
        decimal? calibrationTemperatureC = null,
        decimal? instrumentOffset = null,
        string? instrumentOffsetUnit = null,
        decimal? wortCorrectionFactor = null
    ) =>
        new()
        {
            Id = id,
            UserId = userId,
            BrewSessionId = brewSessionId,
            MeasurementId = measurementId,
            RevisionNumber = revisionNumber,
            OperationId = operationId,
            RawValue = rawValue,
            RawUnit = rawUnit,
            Stage = stage,
            Method = method,
            FermentationContext = fermentationContext,
            TemperatureC = temperatureC,
            CalibrationTemperatureC = calibrationTemperatureC,
            InstrumentOffset = instrumentOffset,
            InstrumentOffsetUnit = instrumentOffsetUnit,
            WortCorrectionFactor = wortCorrectionFactor,
            ObservedOn = DateOnly.FromDateTime(observedAt.UtcDateTime),
            ObservedAt = observedAt,
            ObservedTimeZone = "UTC",
            TimePrecision = timePrecision,
            IsVoid = isVoid,
            CreatedAt = observedAt,
        };

    private sealed class CountingUnitOfWork(
        RepositoryTestUnitOfWork inner,
        Action? onMeasurementQuery = null
    ) : IUnitOfWork
    {
        public int MeasurementSelectionQueryCount { get; private set; }
        public int ReferenceQueryCount { get; private set; }
        public int CanonicalIngredientQueryCount { get; private set; }
        public int PlanIngredientQueryCount { get; private set; }
        public int WriteCount { get; private set; }

        public void ResetMeasurementQueryCount() => this.MeasurementSelectionQueryCount = 0;

        public void ResetReferenceQueryCount() => this.ReferenceQueryCount = 0;

        public void ResetCanonicalIngredientQueryCount() => this.CanonicalIngredientQueryCount = 0;

        public IRepository<T> GetRepository<T>()
            where T : class => inner.GetRepository<T>();

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (
                typeof(T) == typeof(BrewMeasurementSelectionRow)
                || typeof(T) == typeof(BrewMeasurementRow)
                || typeof(T) == typeof(MeasurementRevisionRow)
            )
            {
                return inner
                    .GetTable<T>()
                    .AsTestAsyncQueryable(() =>
                    {
                        this.MeasurementSelectionQueryCount++;
                        onMeasurementQuery?.Invoke();
                    });
            }

            if (typeof(T) == typeof(IngredientReferenceRow))
            {
                this.ReferenceQueryCount++;
            }

            if (typeof(T) == typeof(CanonicalIngredientRow))
            {
                this.CanonicalIngredientQueryCount++;
            }

            if (typeof(T) == typeof(BrewPlanIngredientRow))
            {
                this.PlanIngredientQueryCount++;
            }

            return inner.GetTable<T>();
        }

        public void Add<T>(T entity)
            where T : class
        {
            this.WriteCount++;
            inner.Add(entity);
        }

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class
        {
            this.WriteCount++;
            inner.AddRange(entities);
        }

        public void Remove<T>(T entity)
            where T : class
        {
            this.WriteCount++;
            inner.Remove(entity);
        }

        public void RemoveRange<T>(IEnumerable<T> entities)
            where T : class
        {
            this.WriteCount++;
            inner.RemoveRange(entities);
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            this.WriteCount++;
            return inner.SaveChangesAsync(cancellationToken);
        }

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        )
        {
            this.WriteCount++;
            return inner.BeginTransactionAsync(cancellationToken);
        }

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => inner.ExecuteAsync(action, cancellationToken);

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    [Fact]
    public async Task ListSessionTimelineAsync_validates_v1_correction_plan_ingredient_membership_against_frozen_plan_without_poisoning_valid_claims()
    {
        var lineA = Guid.NewGuid();
        var lineB = Guid.NewGuid();
        var foreignRevLine = Guid.NewGuid();
        var foreignPlanLine = Guid.NewGuid();
        var foreignOwnerLine = Guid.NewGuid();
        var missingLine = Guid.NewGuid();
        var otherRevId = Guid.NewGuid();
        var otherPlanId = Guid.NewGuid();
        var otherPlanRevId = Guid.NewGuid();
        var otherOwnerId = Guid.NewGuid();
        var pkgA = Guid.NewGuid();
        var opRec = Guid.NewGuid();

        var uForeignRevAfter = Guid.NewGuid();
        var uForeignPlanAfter = Guid.NewGuid();
        var uForeignOwnerAfter = Guid.NewGuid();
        var uMissingAfter = Guid.NewGuid();
        var uForeignRevBefore = Guid.NewGuid();
        var uForeignRevBeforeVoid = Guid.NewGuid();
        var uPoisonTarget = Guid.NewGuid();
        var uHistTransition = Guid.NewGuid();
        var uValidDetach = Guid.NewGuid();

        var opForeignRevAfter = Guid.NewGuid();
        var opForeignPlanAfter = Guid.NewGuid();
        var opForeignOwnerAfter = Guid.NewGuid();
        var opMissingAfter = Guid.NewGuid();
        var opForeignRevBefore = Guid.NewGuid();
        var opForeignRevBeforeVoid = Guid.NewGuid();
        var opPoisonTarget = Guid.NewGuid();
        var opHistTransition = Guid.NewGuid();
        var opValidDetach = Guid.NewGuid();

        var r1ForeignRevAfter = Guid.NewGuid();
        var r2ForeignRevAfter = Guid.NewGuid();
        var r1ForeignPlanAfter = Guid.NewGuid();
        var r2ForeignPlanAfter = Guid.NewGuid();
        var r1ForeignOwnerAfter = Guid.NewGuid();
        var r2ForeignOwnerAfter = Guid.NewGuid();
        var r1MissingAfter = Guid.NewGuid();
        var r2MissingAfter = Guid.NewGuid();
        var r1ForeignRevBefore = Guid.NewGuid();
        var r2ForeignRevBefore = Guid.NewGuid();
        var r1ForeignRevBeforeVoid = Guid.NewGuid();
        var r2ForeignRevBeforeVoid = Guid.NewGuid();
        var r1PoisonTarget = Guid.NewGuid();
        var r2PoisonTarget = Guid.NewGuid();
        var r1HistTransition = Guid.NewGuid();
        var r2HistTransition = Guid.NewGuid();
        var r1ValidDetach = Guid.NewGuid();
        var r2ValidDetach = Guid.NewGuid();

        var evValidPoisonId = Guid.NewGuid();
        var evInvalidPoisonId = Guid.NewGuid();
        var evForeignRevAfterId = Guid.NewGuid();

        static string BuildCorrectJson(
            Guid usageId,
            Guid beforeRevId,
            Guid afterRevId,
            Guid invId,
            Guid? beforePlanId,
            Guid? afterPlanId,
            bool explicitDetach = false
        ) =>
            JsonSerializer.Serialize(
                new
                {
                    schemaVersion = 1,
                    action = "Correct",
                    reason = "Plan line check",
                    explicitPlanLineDetach = explicitDetach,
                    before = new
                    {
                        usageId = usageId.ToString("D"),
                        revisionId = beforeRevId.ToString("D"),
                        inventoryItemId = invId.ToString("D"),
                        planIngredientId = beforePlanId?.ToString("D"),
                    },
                    after = new
                    {
                        usageId = usageId.ToString("D"),
                        revisionId = afterRevId.ToString("D"),
                        inventoryItemId = invId.ToString("D"),
                        planIngredientId = afterPlanId?.ToString("D"),
                    },
                    voidRevisionId = (string?)null,
                    changes = new { },
                }
            );

        foreach (var invalidEventFirst in new[] { true, false })
        {
            var innerUow = new RepositoryTestUnitOfWork();
            RegisterTimelineSession(innerUow);
            innerUow.RegisterTable([
                MakePlanIngredient(lineA, ownerId, planId, revId, "Boil"),
                MakePlanIngredient(lineB, ownerId, planId, revId, "Boil"),
                MakePlanIngredient(foreignRevLine, ownerId, planId, otherRevId, "Boil"),
                MakePlanIngredient(foreignPlanLine, ownerId, otherPlanId, otherPlanRevId, "Boil"),
                MakePlanIngredient(foreignOwnerLine, otherOwnerId, planId, revId, "Boil"),
            ]);

            var revs = new[]
            {
                MakeTimelineRev(r1ForeignRevAfter, uForeignRevAfter, 1, opRec, false, t0),
                MakeTimelineRev(
                    r2ForeignRevAfter,
                    uForeignRevAfter,
                    2,
                    opForeignRevAfter,
                    false,
                    t0.AddMinutes(1)
                ),
                MakeTimelineRev(r1ForeignPlanAfter, uForeignPlanAfter, 1, opRec, false, t0),
                MakeTimelineRev(
                    r2ForeignPlanAfter,
                    uForeignPlanAfter,
                    2,
                    opForeignPlanAfter,
                    false,
                    t0.AddMinutes(2)
                ),
                MakeTimelineRev(r1ForeignOwnerAfter, uForeignOwnerAfter, 1, opRec, false, t0),
                MakeTimelineRev(
                    r2ForeignOwnerAfter,
                    uForeignOwnerAfter,
                    2,
                    opForeignOwnerAfter,
                    false,
                    t0.AddMinutes(3)
                ),
                MakeTimelineRev(r1MissingAfter, uMissingAfter, 1, opRec, false, t0),
                MakeTimelineRev(
                    r2MissingAfter,
                    uMissingAfter,
                    2,
                    opMissingAfter,
                    false,
                    t0.AddMinutes(4)
                ),
                MakeTimelineRev(r1ForeignRevBefore, uForeignRevBefore, 1, opRec, false, t0),
                MakeTimelineRev(
                    r2ForeignRevBefore,
                    uForeignRevBefore,
                    2,
                    opForeignRevBefore,
                    false,
                    t0.AddMinutes(5)
                ),
                MakeTimelineRev(r1ForeignRevBeforeVoid, uForeignRevBeforeVoid, 1, opRec, false, t0),
                MakeTimelineRev(
                    r2ForeignRevBeforeVoid,
                    uForeignRevBeforeVoid,
                    2,
                    opForeignRevBeforeVoid,
                    true,
                    t0.AddMinutes(6)
                ),
                MakeTimelineRev(r1PoisonTarget, uPoisonTarget, 1, opRec, false, t0),
                MakeTimelineRev(
                    r2PoisonTarget,
                    uPoisonTarget,
                    2,
                    opPoisonTarget,
                    false,
                    t0.AddMinutes(7)
                ),
                MakeTimelineRev(r1HistTransition, uHistTransition, 1, opRec, false, t0),
                MakeTimelineRev(
                    r2HistTransition,
                    uHistTransition,
                    2,
                    opHistTransition,
                    false,
                    t0.AddMinutes(8)
                ),
                MakeTimelineRev(r1ValidDetach, uValidDetach, 1, opRec, false, t0),
                MakeTimelineRev(
                    r2ValidDetach,
                    uValidDetach,
                    2,
                    opValidDetach,
                    false,
                    t0.AddMinutes(9)
                ),
            };
            innerUow.RegisterTable(revs);
            innerUow.RegisterTable(Array.Empty<UsageLedgerAllocationRow>());
            innerUow.RegisterTable([
                MakeTimelineUsage(
                    uForeignRevAfter,
                    r2ForeignRevAfter,
                    pkgA,
                    [revs[0], revs[1]],
                    lineA
                ),
                MakeTimelineUsage(
                    uForeignPlanAfter,
                    r2ForeignPlanAfter,
                    pkgA,
                    [revs[2], revs[3]],
                    lineA
                ),
                MakeTimelineUsage(
                    uForeignOwnerAfter,
                    r2ForeignOwnerAfter,
                    pkgA,
                    [revs[4], revs[5]],
                    lineA
                ),
                MakeTimelineUsage(uMissingAfter, r2MissingAfter, pkgA, [revs[6], revs[7]], lineA),
                MakeTimelineUsage(
                    uForeignRevBefore,
                    r2ForeignRevBefore,
                    pkgA,
                    [revs[8], revs[9]],
                    lineB
                ),
                MakeTimelineUsage(
                    uForeignRevBeforeVoid,
                    r2ForeignRevBeforeVoid,
                    pkgA,
                    [revs[10], revs[11]],
                    null
                ),
                MakeTimelineUsage(uPoisonTarget, r2PoisonTarget, pkgA, [revs[12], revs[13]], lineB),
                // Current usage line intentionally null (detached later) while historical transition lineA -> lineB must remain visible
                MakeTimelineUsage(
                    uHistTransition,
                    r2HistTransition,
                    pkgA,
                    [revs[14], revs[15]],
                    null
                ),
                MakeTimelineUsage(uValidDetach, r2ValidDetach, pkgA, [revs[16], revs[17]], null),
            ]);

            var poisonInvalidAt = invalidEventFirst
                ? t0.AddMinutes(7)
                : t0.AddMinutes(7).AddSeconds(1);
            var poisonValidAt = invalidEventFirst
                ? t0.AddMinutes(7).AddSeconds(1)
                : t0.AddMinutes(7);

            innerUow.RegisterTable([
                new BrewEventRow
                {
                    Id = evForeignRevAfterId,
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    OperationId = opForeignRevAfter,
                    Kind = "IngredientUsageCorrected",
                    Description = "Foreign revision after line",
                    UsageId = uForeignRevAfter,
                    Metadata = JsonDocument.Parse(
                        BuildCorrectJson(
                            uForeignRevAfter,
                            r1ForeignRevAfter,
                            r2ForeignRevAfter,
                            pkgA,
                            lineA,
                            foreignRevLine
                        )
                    ),
                    CreatedAt = t0.AddMinutes(1),
                },
                new BrewEventRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    OperationId = opForeignPlanAfter,
                    Kind = "IngredientUsageCorrected",
                    Description = "Foreign plan after line",
                    UsageId = uForeignPlanAfter,
                    Metadata = JsonDocument.Parse(
                        BuildCorrectJson(
                            uForeignPlanAfter,
                            r1ForeignPlanAfter,
                            r2ForeignPlanAfter,
                            pkgA,
                            lineA,
                            foreignPlanLine
                        )
                    ),
                    CreatedAt = t0.AddMinutes(2),
                },
                new BrewEventRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    OperationId = opForeignOwnerAfter,
                    Kind = "IngredientUsageCorrected",
                    Description = "Foreign owner after line",
                    UsageId = uForeignOwnerAfter,
                    Metadata = JsonDocument.Parse(
                        BuildCorrectJson(
                            uForeignOwnerAfter,
                            r1ForeignOwnerAfter,
                            r2ForeignOwnerAfter,
                            pkgA,
                            lineA,
                            foreignOwnerLine
                        )
                    ),
                    CreatedAt = t0.AddMinutes(3),
                },
                new BrewEventRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    OperationId = opMissingAfter,
                    Kind = "IngredientUsageCorrected",
                    Description = "Missing after line",
                    UsageId = uMissingAfter,
                    Metadata = JsonDocument.Parse(
                        BuildCorrectJson(
                            uMissingAfter,
                            r1MissingAfter,
                            r2MissingAfter,
                            pkgA,
                            lineA,
                            missingLine
                        )
                    ),
                    CreatedAt = t0.AddMinutes(4),
                },
                new BrewEventRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    OperationId = opForeignRevBefore,
                    Kind = "IngredientUsageCorrected",
                    Description = "Foreign revision before line",
                    UsageId = uForeignRevBefore,
                    Metadata = JsonDocument.Parse(
                        BuildCorrectJson(
                            uForeignRevBefore,
                            r1ForeignRevBefore,
                            r2ForeignRevBefore,
                            pkgA,
                            foreignRevLine,
                            lineB
                        )
                    ),
                    CreatedAt = t0.AddMinutes(5),
                },
                new BrewEventRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    OperationId = opForeignRevBeforeVoid,
                    Kind = "IngredientUsageVoided",
                    Description = "Foreign revision before line on Void",
                    UsageId = uForeignRevBeforeVoid,
                    Metadata = JsonDocument.Parse(
                        JsonSerializer.Serialize(
                            new
                            {
                                schemaVersion = 1,
                                action = "Void",
                                reason = "Bad before line",
                                explicitPlanLineDetach = false,
                                before = new
                                {
                                    usageId = uForeignRevBeforeVoid.ToString("D"),
                                    revisionId = r1ForeignRevBeforeVoid.ToString("D"),
                                    inventoryItemId = pkgA.ToString("D"),
                                    planIngredientId = foreignRevLine.ToString("D"),
                                },
                                after = (object?)null,
                                voidRevisionId = r2ForeignRevBeforeVoid.ToString("D"),
                                changes = new { },
                            }
                        )
                    ),
                    CreatedAt = t0.AddMinutes(6),
                },
                new BrewEventRow
                {
                    Id = evInvalidPoisonId,
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    OperationId = opPoisonTarget,
                    Kind = "IngredientUsageCorrected",
                    Description = "Invalid sibling event must not poison valid claim",
                    UsageId = uPoisonTarget,
                    Metadata = JsonDocument.Parse(
                        BuildCorrectJson(
                            uPoisonTarget,
                            r1PoisonTarget,
                            r2PoisonTarget,
                            pkgA,
                            lineA,
                            foreignRevLine
                        )
                    ),
                    CreatedAt = poisonInvalidAt,
                },
                new BrewEventRow
                {
                    Id = evValidPoisonId,
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    OperationId = opPoisonTarget,
                    Kind = "IngredientUsageCorrected",
                    Description = "Valid event on same revision",
                    UsageId = uPoisonTarget,
                    Metadata = JsonDocument.Parse(
                        BuildCorrectJson(
                            uPoisonTarget,
                            r1PoisonTarget,
                            r2PoisonTarget,
                            pkgA,
                            lineA,
                            lineB
                        )
                    ),
                    CreatedAt = poisonValidAt,
                },
                new BrewEventRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    OperationId = opHistTransition,
                    Kind = "IngredientUsageCorrected",
                    Description =
                        "Valid historical transition between two lines of same frozen plan",
                    UsageId = uHistTransition,
                    Metadata = JsonDocument.Parse(
                        BuildCorrectJson(
                            uHistTransition,
                            r1HistTransition,
                            r2HistTransition,
                            pkgA,
                            lineA,
                            lineB
                        )
                    ),
                    CreatedAt = t0.AddMinutes(8),
                },
                new BrewEventRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    OperationId = opValidDetach,
                    Kind = "IngredientUsageCorrected",
                    Description = "Valid explicit detach",
                    UsageId = uValidDetach,
                    Metadata = JsonDocument.Parse(
                        BuildCorrectJson(
                            uValidDetach,
                            r1ValidDetach,
                            r2ValidDetach,
                            pkgA,
                            lineA,
                            null,
                            explicitDetach: true
                        )
                    ),
                    CreatedAt = t0.AddMinutes(9),
                },
            ]);

            var countingUow = new CountingUnitOfWork(innerUow);
            var repo = new BrewSessionAnalysisReadRepository(countingUow);
            var page = await repo.ListSessionTimelineAsync(
                ownerId,
                new BrewSessionTimelineQuery(sessionId, Limit: 50)
            );
            Assert.True(page.IsSuccess);
            Assert.Equal(10, page.Value!.TotalEvents);
            Assert.Equal(10, page.Value.Events.Count);
            Assert.Contains(page.Value.Events, e => e.EventId == evForeignRevAfterId);
            Assert.Contains(page.Value.Events, e => e.EventId == evInvalidPoisonId);

            var byUsage = page.Value.UsageHistory.ToDictionary(u => u.UsageId);
            // All invalid plan-line references suppress the entire typed correction
            Assert.Null(byUsage[uForeignRevAfter].Revisions[1].Correction);
            Assert.Null(byUsage[uForeignPlanAfter].Revisions[1].Correction);
            Assert.Null(byUsage[uForeignOwnerAfter].Revisions[1].Correction);
            Assert.Null(byUsage[uMissingAfter].Revisions[1].Correction);
            Assert.Null(byUsage[uForeignRevBefore].Revisions[1].Correction);
            Assert.Null(byUsage[uForeignRevBeforeVoid].Revisions[1].Correction);

            // Invalid sibling did NOT poison valid claim regardless of event order
            var poisonCorr = byUsage[uPoisonTarget].Revisions[1].Correction;
            Assert.NotNull(poisonCorr);
            Assert.Equal(evValidPoisonId, poisonCorr!.EventId);
            Assert.Equal(lineA, poisonCorr.BeforePlanIngredientId);
            Assert.Equal(lineB, poisonCorr.AfterPlanIngredientId);

            // Historical transition between two genuine lines of same frozen plan remains visible despite current usage PlanIngredientId == null
            var histCorr = byUsage[uHistTransition].Revisions[1].Correction;
            Assert.NotNull(histCorr);
            Assert.Equal(lineA, histCorr!.BeforePlanIngredientId);
            Assert.Equal(lineB, histCorr.AfterPlanIngredientId);

            // Valid explicit detach remains visible
            var detachCorr = byUsage[uValidDetach].Revisions[1].Correction;
            Assert.NotNull(detachCorr);
            Assert.Equal(lineA, detachCorr!.BeforePlanIngredientId);
            Assert.Null(detachCorr.AfterPlanIngredientId);
            Assert.True(detachCorr.ExplicitPlanLineDetach);

            // At most one batched query for BrewPlanIngredientRow, zero writes
            Assert.Equal(1, countingUow.PlanIngredientQueryCount);
            Assert.Equal(0, countingUow.WriteCount);
        }
    }

    [Fact]
    public async Task ListSessionTimelineAsync_skips_plan_ingredient_query_when_correction_metadata_has_no_plan_lines()
    {
        var usageId = Guid.NewGuid();
        var pkgA = Guid.NewGuid();
        var opRec = Guid.NewGuid();
        var opCorr = Guid.NewGuid();
        var r1Id = Guid.NewGuid();
        var r2Id = Guid.NewGuid();

        var innerUow = new RepositoryTestUnitOfWork();
        RegisterTimelineSession(innerUow);
        innerUow.RegisterTable(Array.Empty<BrewPlanIngredientRow>());
        var revs = new[]
        {
            MakeTimelineRev(r1Id, usageId, 1, opRec, false, t0),
            MakeTimelineRev(r2Id, usageId, 2, opCorr, false, t0.AddMinutes(1)),
        };
        innerUow.RegisterTable(revs);
        innerUow.RegisterTable(Array.Empty<UsageLedgerAllocationRow>());
        innerUow.RegisterTable([MakeTimelineUsage(usageId, r2Id, pkgA, revs, null)]);
        innerUow.RegisterTable([
            new BrewEventRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                OperationId = opCorr,
                Kind = "IngredientUsageCorrected",
                Description = "Null plan lines",
                UsageId = usageId,
                Metadata = JsonDocument.Parse(
                    JsonSerializer.Serialize(
                        new
                        {
                            schemaVersion = 1,
                            action = "Correct",
                            reason = "Amount adjustment",
                            explicitPlanLineDetach = false,
                            before = new
                            {
                                usageId = usageId.ToString("D"),
                                revisionId = r1Id.ToString("D"),
                                inventoryItemId = pkgA.ToString("D"),
                                planIngredientId = (string?)null,
                            },
                            after = new
                            {
                                usageId = usageId.ToString("D"),
                                revisionId = r2Id.ToString("D"),
                                inventoryItemId = pkgA.ToString("D"),
                                planIngredientId = (string?)null,
                            },
                            voidRevisionId = (string?)null,
                            changes = new { },
                        }
                    )
                ),
                CreatedAt = t0.AddMinutes(1),
            },
        ]);

        var countingUow = new CountingUnitOfWork(innerUow);
        var page = await new BrewSessionAnalysisReadRepository(
            countingUow
        ).ListSessionTimelineAsync(ownerId, new BrewSessionTimelineQuery(sessionId));
        Assert.True(page.IsSuccess);
        Assert.NotNull(page.Value!.UsageHistory.Single().Revisions[1].Correction);
        Assert.Equal(0, countingUow.PlanIngredientQueryCount);
        Assert.Equal(0, countingUow.WriteCount);
    }

    [Fact]
    public void BuildValidPlanIngredientIdsQuery_translates_to_Npgsql_sql_offline()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=brewbot_offline_translation_only")
            .Options;
        using var db = new BrewBotDbContext(options);

        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        var sql = BrewSessionAnalysisReadRepository
            .BuildValidPlanIngredientIdsQuery(
                db.Set<BrewPlanIngredientRow>(),
                ownerId,
                planId,
                revId,
                [id1, id2]
            )
            .ToQueryString();

        Assert.Contains("brew_plan_ingredient", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_plan_id", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("plan_revision_id", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ANY", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LoadForecastSourceAsync_selects_highest_revision_number_from_adversarial_session_analysis_fixture_variant_in_both_input_orders(
        bool reverseInputOrder
    )
    {
        var baseRefs =
            BrewBotApp.TestSupport.Fixtures.Reads.SessionAnalysisFixtureData.CreateIngredientReferences();
        var baseR1 = Assert.Single(baseRefs, r => r.RevisionNumber == 1);
        var baseR2 = Assert.Single(baseRefs, r => r.RevisionNumber == 2);
        Assert.Equal(baseR1.CanonicalIngredientId, baseR2.CanonicalIngredientId);
        Assert.Equal(81.25m, baseR2.ExtractPercent);
        Assert.Equal("DryBasis", baseR2.ExtractBasis);

        // Adversarial isolated variant: R2 has LOWER Id and EARLIER EffectiveFrom/CreatedAt than R1,
        // so only RevisionNumber DESC selects R2 regardless of input order.
        var lowerIdForR2 = Guid.Parse("00000001-0000-0000-0000-000000000001");
        var higherIdForR1 = Guid.Parse("00000001-0000-0000-0000-000000000002");
        Assert.True(lowerIdForR2.CompareTo(higherIdForR1) < 0);

        var adversarialR1 = new IngredientReferenceRow
        {
            Id = higherIdForR1,
            CanonicalIngredientId = baseR1.CanonicalIngredientId,
            RevisionNumber = baseR1.RevisionNumber,
            IngredientKind = baseR1.IngredientKind,
            ManufacturerName = baseR1.ManufacturerName,
            CountryOfOrigin = baseR1.CountryOfOrigin,
            Form = baseR1.Form,
            CropYear = baseR1.CropYear,
            AlphaAcidPercent = baseR1.AlphaAcidPercent,
            ColorEbc = baseR1.ColorEbc,
            ExtractPercent = baseR1.ExtractPercent,
            ExtractBasis = baseR1.ExtractBasis,
            MoisturePercent = baseR1.MoisturePercent,
            ConcentrationPercent = baseR1.ConcentrationPercent,
            ConcentrationBasis = baseR1.ConcentrationBasis,
            DensityGPerMl = baseR1.DensityGPerMl,
            GrainState = baseR1.GrainState,
            SourceDocumentVersionId = baseR1.SourceDocumentVersionId,
            SourceLocator = baseR1.SourceLocator,
            EffectiveFrom = baseR1.EffectiveFrom,
            CreatedAt = baseR1.CreatedAt,
        };
        var adversarialR2 = new IngredientReferenceRow
        {
            Id = lowerIdForR2,
            CanonicalIngredientId = baseR2.CanonicalIngredientId,
            RevisionNumber = baseR2.RevisionNumber,
            IngredientKind = baseR2.IngredientKind,
            ManufacturerName = baseR2.ManufacturerName,
            CountryOfOrigin = baseR2.CountryOfOrigin,
            Form = baseR2.Form,
            CropYear = baseR2.CropYear,
            AlphaAcidPercent = baseR2.AlphaAcidPercent,
            ColorEbc = baseR2.ColorEbc,
            ExtractPercent = baseR2.ExtractPercent,
            ExtractBasis = baseR2.ExtractBasis,
            MoisturePercent = baseR2.MoisturePercent,
            ConcentrationPercent = baseR2.ConcentrationPercent,
            ConcentrationBasis = baseR2.ConcentrationBasis,
            DensityGPerMl = baseR2.DensityGPerMl,
            GrainState = baseR2.GrainState,
            SourceDocumentVersionId = baseR2.SourceDocumentVersionId,
            SourceLocator = baseR2.SourceLocator,
            EffectiveFrom = baseR1.EffectiveFrom.AddDays(-5),
            CreatedAt = baseR1.CreatedAt.AddDays(-5),
        };
        Assert.True(adversarialR2.EffectiveFrom < adversarialR1.EffectiveFrom);
        Assert.True(adversarialR2.CreatedAt < adversarialR1.CreatedAt);

        var innerUow = new RepositoryTestUnitOfWork();
        var uow = new CountingUnitOfWork(innerUow);
        var opId = Guid.NewGuid();
        var usageId = Guid.NewGuid();
        var usageRevId = Guid.NewGuid();

        innerUow.RegisterTable([
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Status = "Brewing",
                StartedAt = t0,
                ConcurrencyVersion = 1L,
            },
        ]);
        innerUow.RegisterTable([
            new BrewPlanRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                NameSnapshot = "Adversarial Ref Plan",
                TargetVolumeMl = 25000m,
                TargetVolumeBasis = "IntoFermenter",
                TargetOgBrix = 12.0m,
                EfficiencyPercent = 75m,
                EfficiencyBasis = "IntoFermenter",
            },
        ]);
        innerUow.RegisterTable(Array.Empty<BrewPlanIngredientRow>());
        innerUow.RegisterTable(Array.Empty<BrewPlanStepRow>());
        innerUow.RegisterTable(Array.Empty<BrewMeasurementSelectionRow>());
        innerUow.RegisterTable(Array.Empty<BrewMeasurementRow>());
        innerUow.RegisterTable(Array.Empty<MeasurementRevisionRow>());
        innerUow.RegisterTable([
            MakeUsageRow(usageId, usageRevId, baseR2.CanonicalIngredientId, t0.AddMinutes(1)),
        ]);
        innerUow.RegisterTable([
            MakeUsageRev(
                usageRevId,
                usageId,
                null,
                opId,
                "Late-mapped Pilsner malt",
                t0.AddMinutes(1)
            ),
        ]);
        innerUow.RegisterTable<IngredientReferenceRow>(
            reverseInputOrder ? [adversarialR2, adversarialR1] : [adversarialR1, adversarialR2]
        );

        var repo = new BrewSessionAnalysisReadRepository(uow);
        var result = await repo.LoadForecastSourceAsync(ownerId, sessionId, false);

        Assert.True(result.IsSuccess);
        var usage = Assert.Single(result.Value!.Usages);
        Assert.Equal(lowerIdForR2, usage.ReferenceId);
        Assert.Equal(2, usage.ReferenceRevisionNumber);
        Assert.Equal(81.25m, usage.ReferenceExtractPercent);
        Assert.Equal("DryBasis", usage.ReferenceExtractBasis);
        Assert.Equal(4.5m, usage.ReferenceMoisturePercent);
        Assert.Equal(3.4m, usage.ReferenceColorEbc);
    }
}
