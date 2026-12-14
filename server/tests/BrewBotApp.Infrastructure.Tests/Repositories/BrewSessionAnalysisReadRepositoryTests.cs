using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.Common.Queries;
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
}
