using BrewBotApp.Application.BrewMeasurements.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionReadSnapshotTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111101");
    private static readonly Guid otherOwnerId = Guid.Parse("11111111-1111-1111-1111-111111111102");
    private static readonly Guid planId = Guid.Parse("22222222-2222-2222-2222-222222222201");
    private static readonly Guid otherPlanId = Guid.Parse("22222222-2222-2222-2222-222222222202");
    private static readonly Guid planRevId = Guid.Parse("33333333-3333-3333-3333-333333333301");
    private static readonly Guid otherPlanRevId = Guid.Parse(
        "33333333-3333-3333-3333-333333333302"
    );
    private static readonly Guid sessionId = Guid.Parse("44444444-4444-4444-4444-444444444401");
    private static readonly DateTimeOffset t0 = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ListPackagingEntriesAsync_executes_single_snapshot_query_and_prevents_torn_header_and_entries()
    {
        var session = CreateSession(sessionId, ownerId, "Fermenting", version: 4);
        var entries = new List<PackagingEntryRow>();
        var uow = new SnapshotInterceptingUnitOfWork(
            onQueryNumber: 2,
            () =>
            {
                // Simulate concurrent packaging commit between header read and entries read
                session.Status = "Packaging";
                session.ConcurrencyVersion = 5;
                entries.Add(
                    new PackagingEntryRow
                    {
                        Id = Guid.Parse("55555555-5555-5555-5555-555555555501"),
                        UserId = ownerId,
                        BrewSessionId = sessionId,
                        ContainerKind = "Bottle",
                        FilledCount = 20,
                        NominalVolumeMl = 500m,
                        PackagedOn = new DateOnly(2026, 12, 21),
                        OperationId = Guid.NewGuid(),
                        CreatedAt = t0.AddHours(2),
                    }
                );
            }
        );
        uow.RegisterTable([session]);
        uow.RegisterTable(entries);

        var repo = new BrewSessionPostBrewReadRepository(uow);
        var result = await repo.ListPackagingEntriesAsync(
            ownerId,
            new BrewSessionPackagingQuery(sessionId)
        );

        Assert.True(result.IsSuccess);
        Assert.Equal(1, uow.ExecutionCount);
        var summary = result.Value!;
        var isOldSnapshot =
            summary.SessionStatus == "Fermenting"
            && summary.SessionConcurrencyVersion == 4
            && summary.Entries.Count == 0
            && summary.TotalPackagedVolumeMl == 0m
            && summary.TotalFilledContainers == 0;
        var isNewSnapshot =
            summary.SessionStatus == "Packaging"
            && summary.SessionConcurrencyVersion == 5
            && summary.Entries.Count == 1
            && summary.TotalPackagedVolumeMl == 10_000m
            && summary.TotalFilledContainers == 20;
        Assert.True(
            isOldSnapshot || isNewSnapshot,
            $"Torn packaging snapshot: status={summary.SessionStatus}, v={summary.SessionConcurrencyVersion}, entries={summary.Entries.Count}"
        );
    }

    [Fact]
    public async Task ListPackagingEntriesAsync_returns_long_total_for_int_sized_entry_counts()
    {
        var session = CreateSession(sessionId, ownerId, "Packaging", version: 5);
        var entries = new List<PackagingEntryRow>
        {
            new()
            {
                Id = Guid.Parse("55555555-5555-5555-5555-555555555511"),
                UserId = ownerId,
                BrewSessionId = sessionId,
                ContainerKind = "Bottle",
                FilledCount = int.MaxValue,
                NominalVolumeMl = 500m,
                PackagedOn = new DateOnly(2026, 12, 21),
                OperationId = Guid.NewGuid(),
                CreatedAt = t0,
            },
            new()
            {
                Id = Guid.Parse("55555555-5555-5555-5555-555555555512"),
                UserId = ownerId,
                BrewSessionId = sessionId,
                ContainerKind = "Can",
                FilledCount = 1,
                NominalVolumeMl = 330m,
                PackagedOn = new DateOnly(2026, 12, 21),
                OperationId = Guid.NewGuid(),
                CreatedAt = t0.AddMinutes(1),
            },
        };
        var uow = new SnapshotInterceptingUnitOfWork(
            onQueryNumber: int.MaxValue,
            mutateBeforeQuery: static () => { }
        );
        uow.RegisterTable([session]);
        uow.RegisterTable(entries);

        var repo = new BrewSessionPostBrewReadRepository(uow);
        var result = await repo.ListPackagingEntriesAsync(
            ownerId,
            new BrewSessionPackagingQuery(sessionId)
        );

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Entries.Count);
        Assert.Equal(int.MaxValue, result.Value.Entries[0].FilledCount);
        Assert.Equal(1, result.Value.Entries[1].FilledCount);
        Assert.Equal((long)int.MaxValue + 1L, (long)result.Value.TotalFilledContainers);
    }

    [Fact]
    public async Task ListEquipmentUsesAsync_executes_single_snapshot_query_and_prevents_torn_header_and_uses()
    {
        var session = CreateSession(sessionId, ownerId, "Fermenting", version: 4);
        var eqId = Guid.Parse("66666666-6666-6666-6666-666666666601");
        var use = new BrewEquipmentUseRow
        {
            Id = Guid.Parse("77777777-7777-7777-7777-777777777701"),
            UserId = ownerId,
            BrewSessionId = sessionId,
            EquipmentId = eqId,
            Role = "Fermenter",
            NameSnapshot = "Unitank 30L",
            CapacityMl = 30_000m,
            StartedAt = t0,
            EndedAt = null,
            ConcurrencyVersion = 1,
        };
        var eq = new EquipmentRow
        {
            Id = eqId,
            UserId = ownerId,
            Name = "Unitank 30L",
            Kind = "Fermenter",
            OperationalStatus = "Active",
            CreatedAt = t0.AddDays(-10),
            UpdatedAt = t0.AddDays(-10),
        };

        var uow = new SnapshotInterceptingUnitOfWork(
            onQueryNumber: 2,
            () =>
            {
                // Simulate concurrent release between header read and uses read
                session.ConcurrencyVersion = 5;
                use.EndedAt = t0.AddHours(3);
                use.EndEventId = Guid.NewGuid();
                use.ConcurrencyVersion = 2;
            }
        );
        uow.RegisterTable([session]);
        uow.RegisterTable([use]);
        uow.RegisterTable([eq]);

        var repo = new BrewSessionPostBrewReadRepository(uow);
        var result = await repo.ListEquipmentUsesAsync(
            ownerId,
            new BrewSessionEquipmentUsesQuery(sessionId, ActiveOnly: true)
        );

        Assert.True(result.IsSuccess);
        Assert.Equal(1, uow.ExecutionCount);
        var usesResult = result.Value!;
        var isOldSnapshot =
            usesResult.SessionConcurrencyVersion == 4
            && usesResult.ActiveCount == 1
            && usesResult.TotalCount == 1
            && usesResult.Uses.Count == 1;
        var isNewSnapshot =
            usesResult.SessionConcurrencyVersion == 5
            && usesResult.ActiveCount == 0
            && usesResult.TotalCount == 1
            && usesResult.Uses.Count == 0;
        Assert.True(
            isOldSnapshot || isNewSnapshot,
            $"Torn equipment use snapshot: v={usesResult.SessionConcurrencyVersion}, active={usesResult.ActiveCount}, uses={usesResult.Uses.Count}"
        );
    }

    [Fact]
    public async Task ListHistoryAsync_executes_single_snapshot_query_and_prevents_torn_pointer_total_and_items()
    {
        var calcAId = Guid.Parse("88888888-8888-8888-8888-888888888801");
        var calcBId = Guid.Parse("88888888-8888-8888-8888-888888888802");

        // Case 1: limit=50, concurrent recalc adds B and moves pointer to B after COUNT (on query 3)
        {
            var session = CreateSession(
                sessionId,
                ownerId,
                "Fermenting",
                version: 4,
                currentCalculationId: calcAId
            );
            var calcs = new List<BrewCalculationRow>
            {
                CreateCalc(calcAId, ownerId, planId, planRevId, sessionId, "ActualResult", t0),
            };
            var uow = new SnapshotInterceptingUnitOfWork(
                onQueryNumber: 3,
                () =>
                {
                    calcs.Add(
                        CreateCalc(
                            calcBId,
                            ownerId,
                            planId,
                            planRevId,
                            sessionId,
                            "ActualResult",
                            t0.AddHours(1)
                        )
                    );
                    session.CurrentCalculationId = calcBId;
                }
            );
            uow.RegisterTable([session]);
            uow.RegisterTable(calcs);

            var repo = new BrewActualResultReadRepository(uow);
            var result = await repo.ListHistoryAsync(
                ownerId,
                new BrewActualResultHistoryQuery(sessionId, Offset: 0, Limit: 50)
            );

            Assert.True(result.IsSuccess);
            Assert.Equal(1, uow.ExecutionCount);
            var page = result.Value!;
            var isOldSnapshot =
                page.TotalRows == 1
                && !page.HasMore
                && page.Items.Count == 1
                && page.Items[0].CalculationId == calcAId
                && page.Items[0].IsCurrent;
            var isNewSnapshot =
                page.TotalRows == 2
                && !page.HasMore
                && page.Items.Count == 2
                && page.Items[0].CalculationId == calcBId
                && page.Items[0].IsCurrent
                && page.Items[1].CalculationId == calcAId
                && !page.Items[1].IsCurrent;
            Assert.True(
                isOldSnapshot || isNewSnapshot,
                $"Torn history snapshot (limit=50): total={page.TotalRows}, items=[{string.Join(",", page.Items.Select(i => $"{i.CalculationId}:{i.IsCurrent}"))}]"
            );
        }

        // Case 2: limit=1, concurrent recalc must never return [B] with TotalRows=1 and HasMore=false
        {
            var session = CreateSession(
                sessionId,
                ownerId,
                "Fermenting",
                version: 4,
                currentCalculationId: calcAId
            );
            var calcs = new List<BrewCalculationRow>
            {
                CreateCalc(calcAId, ownerId, planId, planRevId, sessionId, "ActualResult", t0),
            };
            var uow = new SnapshotInterceptingUnitOfWork(
                onQueryNumber: 3,
                () =>
                {
                    calcs.Add(
                        CreateCalc(
                            calcBId,
                            ownerId,
                            planId,
                            planRevId,
                            sessionId,
                            "ActualResult",
                            t0.AddHours(1)
                        )
                    );
                    session.CurrentCalculationId = calcBId;
                }
            );
            uow.RegisterTable([session]);
            uow.RegisterTable(calcs);

            var repo = new BrewActualResultReadRepository(uow);
            var result = await repo.ListHistoryAsync(
                ownerId,
                new BrewActualResultHistoryQuery(sessionId, Offset: 0, Limit: 1)
            );

            Assert.True(result.IsSuccess);
            Assert.Equal(1, uow.ExecutionCount);
            var page = result.Value!;
            var isOldSnapshot =
                page.TotalRows == 1
                && !page.HasMore
                && page.Items.Count == 1
                && page.Items[0].CalculationId == calcAId
                && page.Items[0].IsCurrent;
            var isNewSnapshot =
                page.TotalRows == 2
                && page.HasMore
                && page.Items.Count == 1
                && page.Items[0].CalculationId == calcBId
                && page.Items[0].IsCurrent;
            Assert.True(
                isOldSnapshot || isNewSnapshot,
                $"Torn history snapshot (limit=1): total={page.TotalRows}, hasMore={page.HasMore}, item={page.Items.FirstOrDefault()?.CalculationId}"
            );
        }
    }

    [Fact]
    public async Task PostBrew_reads_preserve_empty_visible_sessions_owner_isolation_archived_visibility_ordering_and_totals()
    {
        var archivedSessionId = Guid.Parse("44444444-4444-4444-4444-444444444402");
        var emptySessionId = Guid.Parse("44444444-4444-4444-4444-444444444403");
        var eqId = Guid.Parse("66666666-6666-6666-6666-666666666610");
        var missingEqId = Guid.Parse("66666666-6666-6666-6666-666666666611");

        var activeSession = CreateSession(sessionId, ownerId, "Packaging", version: 7);
        var archivedSession = CreateSession(
            archivedSessionId,
            ownerId,
            "Completed",
            version: 9,
            archivedAt: t0.AddDays(5)
        );
        var emptySession = CreateSession(emptySessionId, ownerId, "Planned", version: 1);

        var use2Id = Guid.Parse("77777777-7777-7777-7777-777777777712");
        var use1Id = Guid.Parse("77777777-7777-7777-7777-777777777711");
        var pkg2Id = Guid.Parse("55555555-5555-5555-5555-555555555512");
        var pkg1Id = Guid.Parse("55555555-5555-5555-5555-555555555511");

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([activeSession, archivedSession, emptySession]);
        uow.RegisterTable([
            new EquipmentRow
            {
                Id = eqId,
                UserId = ownerId,
                Name = "Keg 19L",
                Kind = "Keg",
                OperationalStatus = "Active",
                CreatedAt = t0.AddDays(-5),
                UpdatedAt = t0.AddDays(-5),
            },
        ]);
        uow.RegisterTable([
            new BrewEquipmentUseRow
            {
                Id = use2Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                EquipmentId = missingEqId,
                Role = "Fermenter",
                NameSnapshot = "Deleted Bucket",
                StartedAt = t0.AddHours(2),
                EndedAt = null,
                ConcurrencyVersion = 1,
            },
            new BrewEquipmentUseRow
            {
                Id = use1Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                EquipmentId = eqId,
                Role = "ServingVessel",
                NameSnapshot = "Keg 19L",
                CapacityMl = 19_000m,
                StartedAt = t0.AddHours(1),
                EndedAt = t0.AddHours(3),
                ConcurrencyVersion = 2,
            },
        ]);
        uow.RegisterTable([
            new PackagingEntryRow
            {
                Id = pkg2Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                ContainerKind = "Bottle",
                FilledCount = 10,
                NominalVolumeMl = 500m,
                PackagedOn = new DateOnly(2026, 12, 22),
                OperationId = Guid.NewGuid(),
                CreatedAt = t0.AddDays(2),
            },
            new PackagingEntryRow
            {
                Id = pkg1Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                ContainerKind = "Can",
                FilledCount = 6,
                NominalVolumeMl = 330m,
                PackagedOn = new DateOnly(2026, 12, 21),
                OperationId = Guid.NewGuid(),
                CreatedAt = t0.AddDays(1),
            },
        ]);

        var repo = new BrewSessionPostBrewReadRepository(uow);

        // Empty visible session
        var emptyUses = await repo.ListEquipmentUsesAsync(
            ownerId,
            new BrewSessionEquipmentUsesQuery(emptySessionId)
        );
        Assert.True(emptyUses.IsSuccess);
        Assert.Equal(emptySessionId, emptyUses.Value!.BrewSessionId);
        Assert.Equal("Planned", emptyUses.Value.SessionStatus);
        Assert.Equal(1, emptyUses.Value.SessionConcurrencyVersion);
        Assert.Empty(emptyUses.Value.Uses);
        Assert.Equal(0, emptyUses.Value.ActiveCount);
        Assert.Equal(0, emptyUses.Value.TotalCount);

        var emptyPkg = await repo.ListPackagingEntriesAsync(
            ownerId,
            new BrewSessionPackagingQuery(emptySessionId)
        );
        Assert.True(emptyPkg.IsSuccess);
        Assert.Empty(emptyPkg.Value!.Entries);
        Assert.Equal(0m, emptyPkg.Value.TotalPackagedVolumeMl);
        Assert.Equal(0, emptyPkg.Value.TotalFilledContainers);

        // Foreign owner -> NotFound
        var foreignUses = await repo.ListEquipmentUsesAsync(
            otherOwnerId,
            new BrewSessionEquipmentUsesQuery(sessionId)
        );
        Assert.False(foreignUses.IsSuccess);
        Assert.Equal(new QueryError(QueryFailureKind.NotFound, "BrewSessionId"), foreignUses.Error);

        var foreignPkg = await repo.ListPackagingEntriesAsync(
            otherOwnerId,
            new BrewSessionPackagingQuery(sessionId)
        );
        Assert.False(foreignPkg.IsSuccess);
        Assert.Equal(new QueryError(QueryFailureKind.NotFound, "BrewSessionId"), foreignPkg.Error);

        // Archived visibility
        var archivedHidden = await repo.ListEquipmentUsesAsync(
            ownerId,
            new BrewSessionEquipmentUsesQuery(archivedSessionId, IncludeArchivedSession: false)
        );
        Assert.False(archivedHidden.IsSuccess);
        Assert.Equal(
            new QueryError(QueryFailureKind.NotFound, "BrewSessionId"),
            archivedHidden.Error
        );

        var archivedVisible = await repo.ListPackagingEntriesAsync(
            ownerId,
            new BrewSessionPackagingQuery(archivedSessionId, IncludeArchivedSession: true)
        );
        Assert.True(archivedVisible.IsSuccess);
        Assert.Equal(9, archivedVisible.Value!.SessionConcurrencyVersion);

        // Ordering, ActiveOnly vs all-use counts, left-joined equipment nullability
        var allUses = await repo.ListEquipmentUsesAsync(
            ownerId,
            new BrewSessionEquipmentUsesQuery(sessionId, ActiveOnly: false)
        );
        Assert.True(allUses.IsSuccess);
        Assert.Equal([use1Id, use2Id], allUses.Value!.Uses.Select(u => u.EquipmentUseId));
        Assert.Equal("Keg", allUses.Value.Uses[0].EquipmentKind);
        Assert.Null(allUses.Value.Uses[1].EquipmentKind);
        Assert.Equal(1, allUses.Value.ActiveCount);
        Assert.Equal(2, allUses.Value.TotalCount);

        var activeOnly = await repo.ListEquipmentUsesAsync(
            ownerId,
            new BrewSessionEquipmentUsesQuery(sessionId, ActiveOnly: true)
        );
        Assert.True(activeOnly.IsSuccess);
        Assert.Equal([use2Id], activeOnly.Value!.Uses.Select(u => u.EquipmentUseId));
        Assert.Equal(1, activeOnly.Value.ActiveCount);
        Assert.Equal(2, activeOnly.Value.TotalCount);

        // Packaging ordering and totals
        var pkg = await repo.ListPackagingEntriesAsync(
            ownerId,
            new BrewSessionPackagingQuery(sessionId)
        );
        Assert.True(pkg.IsSuccess);
        Assert.Equal([pkg1Id, pkg2Id], pkg.Value!.Entries.Select(e => e.PackagingEntryId));
        Assert.Equal(6_980m, pkg.Value.TotalPackagedVolumeMl);
        Assert.Equal(16, pkg.Value.TotalFilledContainers);
    }

    [Fact]
    public async Task ListHistoryAsync_preserves_beyond_end_nonzero_total_empty_session_foreign_archived_and_scope_filters()
    {
        var emptySessionId = Guid.Parse("44444444-4444-4444-4444-444444444405");
        var archivedSessionId = Guid.Parse("44444444-4444-4444-4444-444444444406");
        var calc1 = Guid.Parse("88888888-8888-8888-8888-888888888811");
        var calc2 = Guid.Parse("88888888-8888-8888-8888-888888888812");

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            CreateSession(
                sessionId,
                ownerId,
                "Fermenting",
                version: 3,
                currentCalculationId: calc2
            ),
            CreateSession(emptySessionId, ownerId, "Planned", version: 1),
            CreateSession(
                archivedSessionId,
                ownerId,
                "Completed",
                version: 4,
                archivedAt: t0.AddDays(3)
            ),
        ]);
        uow.RegisterTable([
            CreateCalc(calc1, ownerId, planId, planRevId, sessionId, "ActualResult", t0),
            CreateCalc(
                calc2,
                ownerId,
                planId,
                planRevId,
                sessionId,
                "ActualResult",
                t0.AddHours(1)
            ),
            // Noise rows that must be excluded
            CreateCalc(
                Guid.NewGuid(),
                otherOwnerId,
                planId,
                planRevId,
                sessionId,
                "ActualResult",
                t0.AddHours(2)
            ),
            CreateCalc(
                Guid.NewGuid(),
                ownerId,
                otherPlanId,
                planRevId,
                sessionId,
                "ActualResult",
                t0.AddHours(2)
            ),
            CreateCalc(
                Guid.NewGuid(),
                ownerId,
                planId,
                otherPlanRevId,
                sessionId,
                "ActualResult",
                t0.AddHours(2)
            ),
            CreateCalc(
                Guid.NewGuid(),
                ownerId,
                planId,
                planRevId,
                sessionId,
                "ActualForecast",
                t0.AddHours(2)
            ),
        ]);

        var repo = new BrewActualResultReadRepository(uow);

        // Beyond-end page with nonzero total
        var beyondEnd = await repo.ListHistoryAsync(
            ownerId,
            new BrewActualResultHistoryQuery(sessionId, Offset: 10, Limit: 5)
        );
        Assert.True(beyondEnd.IsSuccess);
        Assert.Equal(2, beyondEnd.Value!.TotalRows);
        Assert.Empty(beyondEnd.Value.Items);
        Assert.False(beyondEnd.Value.HasMore);

        // Empty visible session
        var emptyHist = await repo.ListHistoryAsync(
            ownerId,
            new BrewActualResultHistoryQuery(emptySessionId)
        );
        Assert.True(emptyHist.IsSuccess);
        Assert.Equal(0, emptyHist.Value!.TotalRows);
        Assert.Empty(emptyHist.Value.Items);
        Assert.False(emptyHist.Value.HasMore);

        // Foreign owner and archived session
        var foreignHist = await repo.ListHistoryAsync(
            otherOwnerId,
            new BrewActualResultHistoryQuery(sessionId)
        );
        Assert.False(foreignHist.IsSuccess);
        Assert.Equal(new QueryError(QueryFailureKind.NotFound), foreignHist.Error);

        var archivedHidden = await repo.ListHistoryAsync(
            ownerId,
            new BrewActualResultHistoryQuery(archivedSessionId, IncludeArchived: false)
        );
        Assert.False(archivedHidden.IsSuccess);
        Assert.Equal(new QueryError(QueryFailureKind.NotFound), archivedHidden.Error);

        var archivedVisible = await repo.ListHistoryAsync(
            ownerId,
            new BrewActualResultHistoryQuery(archivedSessionId, IncludeArchived: true)
        );
        Assert.True(archivedVisible.IsSuccess);
        Assert.Equal(0, archivedVisible.Value!.TotalRows);
    }

    [Fact]
    public void BuildHistorySnapshotQueryable_translates_to_single_postgres_sql_with_count_limit_offset_and_order()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=u")
            .Options;
        using var db = new BrewBotDbContext(options);

        var sql = BrewActualResultReadRepository
            .BuildHistorySnapshotQueryable(
                db.Set<BrewSessionRow>(),
                db.Set<BrewCalculationRow>(),
                ownerId,
                new BrewActualResultHistoryQuery(sessionId, Offset: 10, Limit: 25)
            )
            .ToQueryString();

        Assert.Contains("brew_session", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_calculation", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("count(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("LEFT JOIN", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ORDER BY", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("LIMIT", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("OFFSET", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(";\nSELECT", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(";\r\nSELECT", sql, StringComparison.OrdinalIgnoreCase);
    }

    private static BrewSessionRow CreateSession(
        Guid id,
        Guid owner,
        string status,
        long version,
        Guid? currentCalculationId = null,
        DateTimeOffset? archivedAt = null
    ) =>
        new()
        {
            Id = id,
            UserId = owner,
            BrewPlanId = planId,
            PlanRevisionId = planRevId,
            Status = status,
            CurrentCalculationId = currentCalculationId,
            ArchivedAt = archivedAt,
            StartedAt = t0.AddDays(-1),
            CreatedAt = t0.AddDays(-1),
            UpdatedAt = t0,
            ConcurrencyVersion = version,
        };

    private static BrewCalculationRow CreateCalc(
        Guid id,
        Guid owner,
        Guid bpId,
        Guid prId,
        Guid? bsId,
        string scope,
        DateTimeOffset createdAt
    ) =>
        new()
        {
            Id = id,
            UserId = owner,
            BrewPlanId = bpId,
            PlanRevisionId = prId,
            BrewSessionId = bsId,
            Scope = scope,
            PlanVersion = 1,
            SessionVersion = 4,
            CreatedAt = createdAt,
            EngineVersion = "1.0.0",
            EfficiencySource = "PlanDefault",
            MissingInputCodes = [],
        };

    private sealed class SnapshotInterceptingUnitOfWork(int onQueryNumber, Action mutateBeforeQuery)
        : IUnitOfWork
    {
        private readonly Dictionary<Type, object> tables = new();
        private bool mutated;

        public int ExecutionCount { get; private set; }

        public void RegisterTable<T>(IEnumerable<T> data)
            where T : class
        {
            this.tables[typeof(T)] = data;
        }

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            IEnumerable<T> source =
                this.tables.TryGetValue(typeof(T), out var obj) && obj is IEnumerable<T> typed
                    ? typed
                    : Enumerable.Empty<T>();

            return source.AsTestAsyncQueryable(() =>
            {
                this.ExecutionCount++;
                if (!this.mutated && this.ExecutionCount == onQueryNumber)
                {
                    this.mutated = true;
                    mutateBeforeQuery();
                }
            });
        }

        public IRepository<T> GetRepository<T>()
            where T : class => throw new NotSupportedException();

        public void Add<T>(T entity)
            where T : class => throw new NotSupportedException();

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class => throw new NotSupportedException();

        public void Remove<T>(T entity)
            where T : class => throw new NotSupportedException();

        public void RemoveRange<T>(IEnumerable<T> entities)
            where T : class => throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
