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

        var parentRuId = Guid.NewGuid();
        var parentEnId = Guid.NewGuid();
        var decoyBoilId = Guid.NewGuid();
        var parentTempId = Guid.NewGuid();
        var foreignParentStepId = Guid.NewGuid();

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
            // Russian child offset 3000 s under Кипячение 3600 s => 600 s
            MakePlanStep(
                Guid.NewGuid(),
                ownerId,
                planId,
                revId,
                position: 10,
                kind: "Addition",
                name: "Хмель",
                parentId: parentRuId,
                ingId: piRuBoil,
                duration: null,
                offset: 3000,
                minT: null,
                maxT: null
            ),
            // English child offset 3000 s under Boil 3600 s => 600 s
            MakePlanStep(
                Guid.NewGuid(),
                ownerId,
                planId,
                revId,
                position: 11,
                kind: "Addition",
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
                kind: "Addition",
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
                kind: "Addition",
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
                kind: "Addition",
                name: "Excess",
                parentId: parentRuId,
                ingId: piExcessOnly,
                duration: null,
                offset: 4000,
                minT: null,
                maxT: null
            ),
            // Child pointing to parent in a FOREIGN plan/revision => parent ignored => null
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
                kind: "Addition",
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
                kind: "Addition",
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
                kind: "Addition",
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
        innerUow.RegisterTable(usages);
        innerUow.RegisterTable(revs);
        innerUow.RegisterTable(Array.Empty<IngredientReferenceRow>());
        innerUow.RegisterTable(Array.Empty<BrewMeasurementSelectionRow>());
        innerUow.RegisterTable(Array.Empty<BrewMeasurementRow>());
        innerUow.RegisterTable(Array.Empty<MeasurementRevisionRow>());

        var repo = new BrewSessionAnalysisReadRepository(uow);
        var res = await repo.LoadForecastSourceAsync(ownerId, sessionId, false);
        Assert.True(res.IsSuccess);
        var byId = res.Value!.Usages.ToDictionary(x => x.UsageId);

        // Russian and English parent names yield identical 600 s with NO double subtraction fields
        Assert.Equal(600, byId[uRu].PlannedDurationSeconds);
        Assert.Null(byId[uRu].PlannedRelativeOffsetSeconds);
        Assert.Null(byId[uRu].PlannedTotalBoilDurationSeconds);
        Assert.Equal(600, byId[uEn].PlannedDurationSeconds);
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

        var steps = innerUow.GetTable<BrewPlanStepRow>();
        steps.Single(step => step.Position == 14).RelativeOffsetSeconds = 3600;
        steps.Single(step => step.Position == 6).TemperatureMaxC = 81.5m;
        var boundary = await repo.LoadForecastSourceAsync(ownerId, sessionId, false);
        Assert.True(boundary.IsSuccess);
        var resolved = boundary.Value!.Usages.ToDictionary(x => x.UsageId);
        Assert.Equal(0, resolved[uNoOffset].PlannedDurationSeconds);
        Assert.Equal(81.5m, resolved[uFallback].PlannedWhirlpoolTemperatureC);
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
        public int ReferenceQueryCount { get; private set; }

        public void ResetMeasurementQueryCount() => this.MeasurementSelectionQueryCount = 0;

        public void ResetReferenceQueryCount() => this.ReferenceQueryCount = 0;

        public IRepository<T> GetRepository<T>()
            where T : class => inner.GetRepository<T>();

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (typeof(T) == typeof(BrewMeasurementSelectionRow))
            {
                this.MeasurementSelectionQueryCount++;
            }
            else if (typeof(T) == typeof(IngredientReferenceRow))
            {
                this.ReferenceQueryCount++;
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
