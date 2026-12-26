using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Persistence;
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
        Assert.Contains("LEFT JOIN", sqlPreBoilMeasurements, StringComparison.OrdinalIgnoreCase);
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

    [Fact]
    public async Task LoadForecastSourceAsync_projects_both_selected_preboil_roles_in_one_query_and_excludes_unselected_superseded_fg_and_foreign()
    {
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
                t0
            ),
            // Current revision on selected PreBoilGravity (MUST be chosen)
            MakeRev(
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
                t0.AddMinutes(5)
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
                t0.AddHours(2)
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
                "SightGlass",
                "BeforeAlcohol",
                isVoid: false,
                t0.AddMinutes(1)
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
                t0.AddDays(10)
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
                "SightGlass",
                "BeforeAlcohol",
                isVoid: false,
                t0.AddHours(1)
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
                "SightGlass",
                "BeforeAlcohol",
                isVoid: false,
                t0.AddMinutes(2)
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
        Assert.Equal(gravMeasId, src.Value.SelectedPreBoilGravity!.MeasurementId);
        Assert.Equal(gravCurRevId, src.Value.SelectedPreBoilGravity.RevisionId);
        Assert.Equal(1.046m, src.Value.SelectedPreBoilGravity.Input.RawValue);
        Assert.NotNull(src.Value.SelectedPreBoilVolume);
        Assert.Equal(volMeasId, src.Value.SelectedPreBoilVolume!.MeasurementId);
        Assert.Equal(volCurRevId, src.Value.SelectedPreBoilVolume.RevisionId);
        Assert.Equal(25m, src.Value.SelectedPreBoilVolume.Input.RawValue);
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
        DateTimeOffset observedAt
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
            ObservedOn = DateOnly.FromDateTime(observedAt.UtcDateTime),
            ObservedAt = observedAt,
            ObservedTimeZone = "UTC",
            TimePrecision = "Exact",
            IsVoid = isVoid,
            CreatedAt = observedAt,
        };

    private sealed class CountingUnitOfWork(RepositoryTestUnitOfWork inner) : IUnitOfWork
    {
        public int MeasurementSelectionQueryCount { get; private set; }

        public void ResetMeasurementQueryCount() => this.MeasurementSelectionQueryCount = 0;

        public IRepository<T> GetRepository<T>()
            where T : class => inner.GetRepository<T>();

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (typeof(T) == typeof(BrewMeasurementSelectionRow))
            {
                this.MeasurementSelectionQueryCount++;
            }

            return inner.GetTable<T>();
        }

        public void Add<T>(T entity)
            where T : class => inner.Add(entity);

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class => inner.AddRange(entities);

        public void Remove<T>(T entity)
            where T : class => inner.Remove(entity);

        public void RemoveRange<T>(IEnumerable<T> entities)
            where T : class => inner.RemoveRange(entities);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            inner.SaveChangesAsync(cancellationToken);

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        ) => inner.BeginTransactionAsync(cancellationToken);

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => inner.ExecuteAsync(action, cancellationToken);

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
