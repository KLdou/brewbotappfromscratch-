using BrewBotApp.Application.Notifications;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class ReminderSweepTests
{
    private const string dummyConnectionString =
        "Host=localhost;Database=brewbot_test;Username=u;Password=p";

    private static readonly DateTimeOffset baseNow = new(2026, 12, 29, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AddBrewBotPersistence_RegistersWorkerAndDiscoveryAsScopedWithoutTransport()
    {
        var services = new ServiceCollection();
        services.AddBrewBotPersistence(dummyConnectionString);

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true }
        );

        await using var scope1 = provider.CreateAsyncScope();
        await using var scope2 = provider.CreateAsyncScope();

        var worker1 = scope1.ServiceProvider.GetRequiredService<IReminderSweepWorker>();
        var worker2 = scope2.ServiceProvider.GetRequiredService<IReminderSweepWorker>();
        var discovery1 =
            scope1.ServiceProvider.GetRequiredService<IReminderSweepDiscoveryRepository>();
        var discovery2 =
            scope2.ServiceProvider.GetRequiredService<IReminderSweepDiscoveryRepository>();

        Assert.NotNull(worker1);
        Assert.NotSame(worker1, worker2);
        Assert.NotNull(discovery1);
        Assert.NotSame(discovery1, discovery2);
    }

    [Fact]
    public void AddBrewBotApplication_DoesNotRegisterSweepWorker()
    {
        var services = new ServiceCollection();
        services.AddBrewBotApplication();

        Assert.DoesNotContain(services, d => d.ServiceType == typeof(IReminderSweepWorker));
        Assert.DoesNotContain(
            services,
            d => d.ServiceType == typeof(IReminderSweepDiscoveryRepository)
        );
    }

    [Fact]
    public void DiscoveryQueries_TranslateToNpgsqlSqlWithKeysetAndBoundAndNoOffset()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(dummyConnectionString)
            .Options;

        using var dbContext = new BrewBotDbContext(options);
        var cursorId = Guid.Parse("11111111-1111-1111-1111-111111111111");

        var planSql = ReminderSweepDiscoveryRepository
            .BuildPlanRootsQueryable(
                dbContext.Set<BrewPlanRow>(),
                dbContext.Set<NotificationRow>(),
                cursorId,
                26
            )
            .ToQueryString();
        var sessionSql = ReminderSweepDiscoveryRepository
            .BuildSessionRootsQueryable(
                dbContext.Set<BrewSessionRow>(),
                dbContext.Set<NotificationRow>(),
                cursorId,
                26
            )
            .ToQueryString();

        Assert.Contains("ORDER BY", planSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("LIMIT", planSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("OFFSET", planSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("EXISTS", planSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(">", planSql, StringComparison.Ordinal);
        Assert.Contains("Custom", planSql, StringComparison.Ordinal);

        Assert.Contains("ORDER BY", sessionSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("LIMIT", sessionSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("OFFSET", sessionSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("EXISTS", sessionSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(">", sessionSql, StringComparison.Ordinal);
        Assert.Contains("Custom", sessionSql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DiscoverAsync_SelectsActiveAndRetirementRootsAcrossOwnersWithoutDuplicates()
    {
        var session = new ReminderDispatchRepositoryTestSession();
        var uow = new EfUnitOfWork(session, TimeProvider.System);
        var ownerA = Guid.Parse("00000000-0000-0000-0000-00000000000a");
        var ownerB = Guid.Parse("00000000-0000-0000-0000-00000000000b");

        // Included plans:
        var plannedNoNotif = CreatePlan(
            Guid.Parse("00000000-0000-0000-0000-000000000101"),
            ownerA,
            "Planned",
            archivedAt: null
        );
        var archivedWithPending = CreatePlan(
            Guid.Parse("00000000-0000-0000-0000-000000000102"),
            ownerA,
            "Planned",
            archivedAt: baseNow
        );
        var startedWithFailed = CreatePlan(
            Guid.Parse("00000000-0000-0000-0000-000000000103"),
            ownerB,
            "Started",
            archivedAt: null
        );
        // Excluded plans:
        var archivedWithCustomOnly = CreatePlan(
            Guid.Parse("00000000-0000-0000-0000-000000000104"),
            ownerA,
            "Cancelled",
            archivedAt: baseNow
        );
        var completedWithAckOnly = CreatePlan(
            Guid.Parse("00000000-0000-0000-0000-000000000105"),
            ownerB,
            "Completed",
            archivedAt: null
        );

        session.Plans.AddRange(
            new[]
            {
                plannedNoNotif,
                archivedWithPending,
                startedWithFailed,
                archivedWithCustomOnly,
                completedWithAckOnly,
            }
        );

        // Included sessions:
        var brewingNoNotif = CreateSession(
            Guid.Parse("00000000-0000-0000-0000-000000000201"),
            ownerA,
            startedWithFailed.Id,
            "Brewing",
            remindersEnabled: true,
            archivedAt: null
        );
        var fermentingWithMultiple = CreateSession(
            Guid.Parse("00000000-0000-0000-0000-000000000202"),
            ownerB,
            startedWithFailed.Id,
            "Fermenting",
            remindersEnabled: true,
            archivedAt: null
        );
        var disabledWithSent = CreateSession(
            Guid.Parse("00000000-0000-0000-0000-000000000203"),
            ownerA,
            startedWithFailed.Id,
            "Packaging",
            remindersEnabled: false,
            archivedAt: null
        );
        var cancelledWithFailed = CreateSession(
            Guid.Parse("00000000-0000-0000-0000-000000000204"),
            ownerB,
            startedWithFailed.Id,
            "Cancelled",
            remindersEnabled: true,
            archivedAt: null
        );
        // Excluded sessions:
        var disabledNoNotif = CreateSession(
            Guid.Parse("00000000-0000-0000-0000-000000000205"),
            ownerA,
            startedWithFailed.Id,
            "Brewing",
            remindersEnabled: false,
            archivedAt: null
        );
        var completedCustomOnly = CreateSession(
            Guid.Parse("00000000-0000-0000-0000-000000000206"),
            ownerB,
            startedWithFailed.Id,
            "Completed",
            remindersEnabled: true,
            archivedAt: null
        );

        session.Sessions.AddRange(
            new[]
            {
                brewingNoNotif,
                fermentingWithMultiple,
                disabledWithSent,
                cancelledWithFailed,
                disabledNoNotif,
                completedCustomOnly,
            }
        );

        session.Notifications.AddRange(
            new[]
            {
                CreateNotification(
                    ownerA,
                    archivedWithPending.Id,
                    null,
                    "PlanBrewDay",
                    ReminderNotificationStatuses.Pending
                ),
                CreateNotification(
                    ownerB,
                    startedWithFailed.Id,
                    null,
                    "PlanBrewDay",
                    ReminderNotificationStatuses.Failed
                ),
                CreateNotification(
                    ownerA,
                    archivedWithCustomOnly.Id,
                    null,
                    "Custom",
                    ReminderNotificationStatuses.Pending
                ),
                CreateNotification(
                    ownerB,
                    completedWithAckOnly.Id,
                    null,
                    "PlanBrewDay",
                    ReminderNotificationStatuses.Acknowledged
                ),
                CreateNotification(
                    ownerB,
                    startedWithFailed.Id,
                    fermentingWithMultiple.Id,
                    "StepDue",
                    ReminderNotificationStatuses.Pending
                ),
                CreateNotification(
                    ownerB,
                    startedWithFailed.Id,
                    fermentingWithMultiple.Id,
                    "StepDue",
                    ReminderNotificationStatuses.Sent
                ),
                CreateNotification(
                    ownerA,
                    startedWithFailed.Id,
                    disabledWithSent.Id,
                    "StepDue",
                    ReminderNotificationStatuses.Sent
                ),
                CreateNotification(
                    ownerB,
                    startedWithFailed.Id,
                    cancelledWithFailed.Id,
                    "StepDue",
                    ReminderNotificationStatuses.Failed
                ),
                CreateNotification(
                    ownerB,
                    startedWithFailed.Id,
                    completedCustomOnly.Id,
                    "Custom",
                    ReminderNotificationStatuses.Pending
                ),
            }
        );

        var repo = new ReminderSweepDiscoveryRepository(uow);
        var page = await repo.DiscoverAsync(50);

        Assert.Null(page.NextCursor);
        Assert.Equal(
            new[]
            {
                new ReminderReconciliationScope(ownerA, plannedNoNotif.Id, null),
                new ReminderReconciliationScope(ownerA, archivedWithPending.Id, null),
                new ReminderReconciliationScope(ownerB, startedWithFailed.Id, null),
                new ReminderReconciliationScope(ownerA, startedWithFailed.Id, brewingNoNotif.Id),
                new ReminderReconciliationScope(
                    ownerB,
                    startedWithFailed.Id,
                    fermentingWithMultiple.Id
                ),
                new ReminderReconciliationScope(ownerA, startedWithFailed.Id, disabledWithSent.Id),
                new ReminderReconciliationScope(
                    ownerB,
                    startedWithFailed.Id,
                    cancelledWithFailed.Id
                ),
            },
            page.Scopes
        );
    }

    [Fact]
    public async Task DiscoverAsync_KeysetPaginationAcrossPhasesHandlesDeletionsAndRestarts()
    {
        var session = new ReminderDispatchRepositoryTestSession();
        var uow = new EfUnitOfWork(session, TimeProvider.System);
        var owner = Guid.Parse("00000000-0000-0000-0000-00000000000a");

        var plan1 = CreatePlan(
            Guid.Parse("00000000-0000-0000-0000-000000000101"),
            owner,
            "Planned",
            null
        );
        var plan2 = CreatePlan(
            Guid.Parse("00000000-0000-0000-0000-000000000102"),
            owner,
            "Planned",
            null
        );
        var session1 = CreateSession(
            Guid.Parse("00000000-0000-0000-0000-000000000201"),
            owner,
            plan1.Id,
            "Brewing",
            true,
            null
        );
        var session2 = CreateSession(
            Guid.Parse("00000000-0000-0000-0000-000000000202"),
            owner,
            plan1.Id,
            "Fermenting",
            true,
            null
        );

        session.Plans.AddRange(new[] { plan1, plan2 });
        session.Sessions.AddRange(new[] { session1, session2 });

        var repo = new ReminderSweepDiscoveryRepository(uow);

        // Tick 1: pageSize=3 spans both plan1, plan2, and session1
        var page1 = await repo.DiscoverAsync(3);
        Assert.Equal(3, page1.Scopes.Count);
        Assert.Equal(plan1.Id, page1.Scopes[0].BrewPlanId);
        Assert.Null(page1.Scopes[0].BrewSessionId);
        Assert.Equal(plan2.Id, page1.Scopes[1].BrewPlanId);
        Assert.Null(page1.Scopes[1].BrewSessionId);
        Assert.Equal(session1.Id, page1.Scopes[2].BrewSessionId);
        Assert.Equal(
            new ReminderSweepCursor(ReminderSweepPhase.Sessions, session1.Id),
            page1.NextCursor
        );

        // Delete earlier session1 between ticks — must NOT skip session2
        session.Sessions.Remove(session1);

        var page2 = await repo.DiscoverAsync(3, page1.NextCursor);
        Assert.Single(page2.Scopes);
        Assert.Equal(session2.Id, page2.Scopes[0].BrewSessionId);
        Assert.Null(page2.NextCursor);

        // Add a new earlier plan — picked up on next cycle with null cursor
        var plan0 = CreatePlan(
            Guid.Parse("00000000-0000-0000-0000-000000000100"),
            owner,
            "Planned",
            null
        );
        session.Plans.Add(plan0);

        var nextCycle = await repo.DiscoverAsync(2, continuation: null);
        Assert.Equal(2, nextCycle.Scopes.Count);
        Assert.Equal(plan0.Id, nextCycle.Scopes[0].BrewPlanId);
        Assert.Equal(plan1.Id, nextCycle.Scopes[1].BrewPlanId);
        Assert.Equal(
            new ReminderSweepCursor(ReminderSweepPhase.Plans, plan1.Id),
            nextCycle.NextCursor
        );
    }

    [Fact]
    public async Task RunTickAsync_RejectsMalformedArgumentsBeforeDoingWork()
    {
        var discoveryCalls = 0;
        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IReminderSweepDiscoveryRepository>(_ => new DelegateDiscoveryRepository(
            (_, _, _) =>
            {
                discoveryCalls++;
                return Task.FromResult(
                    new ReminderSweepDiscoveryPage(Array.Empty<ReminderReconciliationScope>(), null)
                );
            }
        ));
        services.AddScoped<IReminderSweepWorker, ReminderSweepWorker>();

        using var provider = services.BuildServiceProvider();
        var worker = provider.GetRequiredService<IReminderSweepWorker>();
        var transport = new DelegateTransport(
            (_, _) => Task.FromResult(ReminderSendTransportResult.Sent(1L))
        );

        await Assert.ThrowsAsync<ArgumentException>(() =>
            worker.RunTickAsync(Guid.Empty, TimeSpan.FromMinutes(1), transport, 10)
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            worker.RunTickAsync(Guid.NewGuid(), TimeSpan.Zero, transport, 10)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            worker.RunTickAsync(Guid.NewGuid(), TimeSpan.FromMinutes(1), null!, 10)
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            worker.RunTickAsync(Guid.NewGuid(), TimeSpan.FromMinutes(1), transport, 0)
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            worker.RunTickAsync(Guid.NewGuid(), TimeSpan.FromMinutes(1), transport, 201)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            worker.RunTickAsync(
                Guid.NewGuid(),
                TimeSpan.FromMinutes(1),
                transport,
                10,
                new ReminderSweepCursor(ReminderSweepPhase.Plans, Guid.Empty)
            )
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            worker.RunTickAsync(
                Guid.NewGuid(),
                TimeSpan.FromMinutes(1),
                transport,
                10,
                new ReminderSweepCursor((ReminderSweepPhase)99, Guid.NewGuid())
            )
        );

        Assert.Equal(0, discoveryCalls);
    }

    [Fact]
    public async Task RunTickAsync_RejectsSubMicrosecondAndOverflowingLeaseBeforeDiscoveryAndAllowsTenTicks()
    {
        var discoveryCalls = 0;
        // Truncates to 9999-12-31T23:59:59.9999800+00:00 (MaxValue - normalizedNow == 19 ticks).
        var nearMaxNow = new DateTimeOffset(9999, 12, 31, 23, 59, 59, TimeSpan.Zero).AddTicks(
            9_999_987
        );
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(new FixedTimeProvider(nearMaxNow));
        services.AddScoped<IReminderSweepDiscoveryRepository>(_ => new DelegateDiscoveryRepository(
            (_, _, _) =>
            {
                discoveryCalls++;
                return Task.FromResult(
                    new ReminderSweepDiscoveryPage(Array.Empty<ReminderReconciliationScope>(), null)
                );
            }
        ));
        services.AddScoped<IReminderSweepWorker, ReminderSweepWorker>();

        using var provider = services.BuildServiceProvider();
        var worker = provider.GetRequiredService<IReminderSweepWorker>();
        var transport = new DelegateTransport(
            (_, _) => Task.FromResult(ReminderSendTransportResult.Sent(1L))
        );

        for (var ticks = 1L; ticks <= 9L; ticks++)
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                worker.RunTickAsync(Guid.NewGuid(), TimeSpan.FromTicks(ticks), transport, 10)
            );
        }

        // 20 ticks overflows DateTimeOffset.MaxValue - normalizedNow (19 ticks).
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            worker.RunTickAsync(Guid.NewGuid(), TimeSpan.FromTicks(20), transport, 10)
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            worker.RunTickAsync(Guid.NewGuid(), TimeSpan.MaxValue, transport, 10)
        );

        Assert.Equal(0, discoveryCalls);

        // Positive boundary: exactly 10 ticks (1 microsecond) is accepted and reaches discovery.
        var result = await worker.RunTickAsync(
            Guid.NewGuid(),
            TimeSpan.FromTicks(10),
            transport,
            10
        );

        Assert.Equal(1, discoveryCalls);
        Assert.Null(result.NextCursor);
        Assert.Equal(0, result.ClaimedCount);
        Assert.Equal(0, result.SentCount);
        Assert.Equal(0, result.StaleOrSkippedCount);
        Assert.Equal(0, result.ErrorCount);
    }

    [Fact]
    public async Task RunTickAsync_UsesFreshAsyncScopePerItemCountsTypedOutcomesAndContinuesAfterErrors()
    {
        var scope1 = new ReminderReconciliationScope(Guid.NewGuid(), Guid.NewGuid(), null);
        var scope2 = new ReminderReconciliationScope(Guid.NewGuid(), Guid.NewGuid(), null);
        var scope3 = new ReminderReconciliationScope(Guid.NewGuid(), Guid.NewGuid(), null);
        var scope4 = new ReminderReconciliationScope(Guid.NewGuid(), Guid.NewGuid(), null);
        var scope5 = new ReminderReconciliationScope(Guid.NewGuid(), Guid.NewGuid(), null);
        var expectedNextCursor = new ReminderSweepCursor(
            ReminderSweepPhase.Plans,
            scope5.BrewPlanId
        );

        var scopeMarkers = new List<Guid>();
        var sendScopes = new List<Guid>();
        var disposedScopes = new List<Guid>();
        var sendCallCount = 0;

        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ScopeTracker>(_ => new ScopeTracker(disposedScopes));
        services.AddScoped<IReminderSweepDiscoveryRepository>(_ => new DelegateDiscoveryRepository(
            (_, _, _) =>
                Task.FromResult(
                    new ReminderSweepDiscoveryPage(
                        new[] { scope1, scope2, scope3, scope4, scope5 },
                        expectedNextCursor
                    )
                )
        ));
        services.AddScoped<IReminderDispatchRepository>(sp =>
        {
            var tracker = sp.GetRequiredService<ScopeTracker>();
            return new DelegateDispatchRepository(
                (scope, workerId, lease, _) =>
                {
                    scopeMarkers.Add(tracker.Id);
                    if (scope == scope1)
                    {
                        return Task.FromResult(ReminderDispatchClaimResult.Conflict("lease"));
                    }

                    if (scope == scope2)
                    {
                        return Task.FromResult(
                            ReminderDispatchClaimResult.UnavailableRecipient("telegram")
                        );
                    }

                    if (scope == scope3)
                    {
                        return Task.FromResult(ReminderDispatchClaimResult.None());
                    }

                    if (scope == scope4)
                    {
                        return Task.FromResult(
                            ReminderDispatchClaimResult.Claimed(CreateClaim(scope, workerId))
                        );
                    }

                    return Task.FromResult(
                        ReminderDispatchClaimResult.Claimed(CreateClaim(scope, workerId))
                    );
                }
            );
        });
        services.AddScoped<IReminderSendService>(sp =>
        {
            var tracker = sp.GetRequiredService<ScopeTracker>();
            return new DelegateSendService(
                (claim, _, _) =>
                {
                    sendCallCount++;
                    sendScopes.Add(tracker.Id);
                    if (claim.Scope == scope4)
                    {
                        return Task.FromResult(
                            ReminderSendResult.Failed(claim.DeliveryId, 2, "permanent_error")
                        );
                    }

                    return Task.FromResult(
                        ReminderSendResult.Sent(claim.DeliveryId, 2, baseNow, 12345L)
                    );
                }
            );
        });
        services.AddScoped<IReminderSweepWorker, ReminderSweepWorker>();

        using var provider = services.BuildServiceProvider();
        var worker = provider.GetRequiredService<IReminderSweepWorker>();
        var transport = new DelegateTransport(
            (_, _) => Task.FromResult(ReminderSendTransportResult.Sent(1L))
        );

        var result = await worker.RunTickAsync(
            Guid.NewGuid(),
            TimeSpan.FromMinutes(5),
            transport,
            10
        );

        Assert.Equal(expectedNextCursor, result.NextCursor);
        Assert.Equal(2, result.ClaimedCount);
        Assert.Equal(1, result.SentCount);
        Assert.Equal(2, result.StaleOrSkippedCount);
        Assert.Equal(2, result.ErrorCount);
        Assert.Equal(2, sendCallCount);

        // 5 distinct per-item scopes, all disposed
        Assert.Equal(5, scopeMarkers.Distinct().Count());
        Assert.All(scopeMarkers, id => Assert.Contains(id, disposedScopes));
        // Claim and send for scope4 and scope5 ran in the exact same per-item scope
        Assert.Equal(scopeMarkers[3], sendScopes[0]);
        Assert.Equal(scopeMarkers[4], sendScopes[1]);
    }

    [Fact]
    public async Task RunTickAsync_PropagatesCancellationAndUnexpectedExceptions()
    {
        var scope1 = new ReminderReconciliationScope(Guid.NewGuid(), Guid.NewGuid(), null);
        var scope2 = new ReminderReconciliationScope(Guid.NewGuid(), Guid.NewGuid(), null);
        using var cts = new CancellationTokenSource();
        var processed = 0;

        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IReminderSweepDiscoveryRepository>(_ => new DelegateDiscoveryRepository(
            (_, _, _) =>
                Task.FromResult(new ReminderSweepDiscoveryPage(new[] { scope1, scope2 }, null))
        ));
        services.AddScoped<IReminderDispatchRepository>(_ => new DelegateDispatchRepository(
            (_, _, _, ct) =>
            {
                processed++;
                cts.Cancel();
                return Task.FromResult(ReminderDispatchClaimResult.None());
            }
        ));
        services.AddScoped<IReminderSendService>(_ => new DelegateSendService(
            (_, _, _) => throw new InvalidOperationException("Should not send")
        ));
        services.AddScoped<IReminderSweepWorker, ReminderSweepWorker>();

        using var provider = services.BuildServiceProvider();
        var worker = provider.GetRequiredService<IReminderSweepWorker>();
        var transport = new DelegateTransport(
            (_, _) => Task.FromResult(ReminderSendTransportResult.Sent(1L))
        );

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            worker.RunTickAsync(
                Guid.NewGuid(),
                TimeSpan.FromMinutes(1),
                transport,
                10,
                null,
                cts.Token
            )
        );
        Assert.Equal(1, processed);

        // Unexpected fault propagates
        var faultServices = new ServiceCollection();
        faultServices.AddSingleton(TimeProvider.System);
        faultServices.AddScoped<IReminderSweepDiscoveryRepository>(
            _ => new DelegateDiscoveryRepository(
                (_, _, _) => Task.FromResult(new ReminderSweepDiscoveryPage(new[] { scope1 }, null))
            )
        );
        faultServices.AddScoped<IReminderDispatchRepository>(_ => new DelegateDispatchRepository(
            (_, _, _, _) => throw new InvalidOperationException("boom")
        ));
        faultServices.AddScoped<IReminderSendService>(_ => new DelegateSendService(
            (_, _, _) => throw new InvalidOperationException("Should not send")
        ));
        faultServices.AddScoped<IReminderSweepWorker, ReminderSweepWorker>();

        using var faultProvider = faultServices.BuildServiceProvider();
        var faultWorker = faultProvider.GetRequiredService<IReminderSweepWorker>();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            faultWorker.RunTickAsync(Guid.NewGuid(), TimeSpan.FromMinutes(1), transport, 10)
        );
        Assert.Equal("boom", ex.Message);
    }

    private static BrewPlanRow CreatePlan(
        Guid id,
        Guid userId,
        string status,
        DateTimeOffset? archivedAt
    ) =>
        new()
        {
            Id = id,
            UserId = userId,
            SourceRecipeVersionId = Guid.NewGuid(),
            SourceRecipeName = "Test Recipe",
            Name = "Test Plan",
            Status = status,
            SchedulePrecision = "DateOnly",
            CreatedAt = baseNow,
            UpdatedAt = baseNow,
            ArchivedAt = archivedAt,
            CurrentRevisionId = Guid.NewGuid(),
        };

    private static BrewSessionRow CreateSession(
        Guid id,
        Guid userId,
        Guid planId,
        string status,
        bool remindersEnabled,
        DateTimeOffset? archivedAt
    ) =>
        new()
        {
            Id = id,
            UserId = userId,
            BrewPlanId = planId,
            Status = status,
            StartedAt = baseNow,
            RemindersEnabled = remindersEnabled,
            CreatedAt = baseNow,
            UpdatedAt = baseNow,
            ArchivedAt = archivedAt,
            PlanRevisionId = Guid.NewGuid(),
        };

    private static NotificationRow CreateNotification(
        Guid userId,
        Guid? planId,
        Guid? sessionId,
        string kind,
        string status
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            BrewPlanId = planId,
            BrewSessionId = sessionId,
            Kind = kind,
            DeduplicationKey = $"key-{Guid.NewGuid():N}",
            PlannedAt = baseNow,
            ScheduleGeneration = 1,
            Status = status,
            CreatedAt = baseNow,
            UpdatedAt = baseNow,
        };

    private static ClaimedReminderDelivery CreateClaim(
        ReminderReconciliationScope scope,
        Guid workerId
    ) =>
        new(
            scope,
            Guid.NewGuid(),
            Guid.NewGuid(),
            123456789L,
            $"key-{Guid.NewGuid():N}",
            ReminderDispatchDeliveryKinds.Single,
            "Reminder body",
            workerId,
            baseNow.AddMinutes(5),
            1L,
            1,
            baseNow,
            new[] { Guid.NewGuid() }
        );

    private sealed class ScopeTracker : IAsyncDisposable
    {
        private readonly List<Guid> disposed;

        public ScopeTracker(List<Guid> disposed)
        {
            this.disposed = disposed;
        }

        public Guid Id { get; } = Guid.NewGuid();

        public ValueTask DisposeAsync()
        {
            this.disposed.Add(this.Id);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class DelegateDiscoveryRepository : IReminderSweepDiscoveryRepository
    {
        private readonly Func<
            int,
            ReminderSweepCursor?,
            CancellationToken,
            Task<ReminderSweepDiscoveryPage>
        > handler;

        public DelegateDiscoveryRepository(
            Func<
                int,
                ReminderSweepCursor?,
                CancellationToken,
                Task<ReminderSweepDiscoveryPage>
            > handler
        )
        {
            this.handler = handler;
        }

        public Task<ReminderSweepDiscoveryPage> DiscoverAsync(
            int pageSize,
            ReminderSweepCursor? continuation = null,
            CancellationToken cancellationToken = default
        ) => this.handler(pageSize, continuation, cancellationToken);
    }

    private sealed class DelegateDispatchRepository : IReminderDispatchRepository
    {
        private readonly Func<
            ReminderReconciliationScope,
            Guid,
            TimeSpan,
            CancellationToken,
            Task<ReminderDispatchClaimResult>
        > handler;

        public DelegateDispatchRepository(
            Func<
                ReminderReconciliationScope,
                Guid,
                TimeSpan,
                CancellationToken,
                Task<ReminderDispatchClaimResult>
            > handler
        )
        {
            this.handler = handler;
        }

        public Task<ReminderDispatchClaimResult> TryClaimAsync(
            ReminderReconciliationScope scope,
            Guid workerId,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken = default
        ) => this.handler(scope, workerId, leaseDuration, cancellationToken);
    }

    private sealed class DelegateSendService : IReminderSendService
    {
        private readonly Func<
            ClaimedReminderDelivery,
            IReminderSendTransport,
            CancellationToken,
            Task<ReminderSendResult>
        > handler;

        public DelegateSendService(
            Func<
                ClaimedReminderDelivery,
                IReminderSendTransport,
                CancellationToken,
                Task<ReminderSendResult>
            > handler
        )
        {
            this.handler = handler;
        }

        public Task<ReminderSendResult> SendAsync(
            ClaimedReminderDelivery claim,
            IReminderSendTransport transport,
            CancellationToken cancellationToken = default
        ) => this.handler(claim, transport, cancellationToken);
    }

    private sealed class DelegateTransport : IReminderSendTransport
    {
        private readonly Func<
            ReminderSendTransportRequest,
            CancellationToken,
            Task<ReminderSendTransportResult>
        > handler;

        public DelegateTransport(
            Func<
                ReminderSendTransportRequest,
                CancellationToken,
                Task<ReminderSendTransportResult>
            > handler
        )
        {
            this.handler = handler;
        }

        public Task<ReminderSendTransportResult> SendAsync(
            ReminderSendTransportRequest request,
            CancellationToken cancellationToken = default
        ) => this.handler(request, cancellationToken);
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset utcNow;

        public FixedTimeProvider(DateTimeOffset utcNow)
        {
            this.utcNow = utcNow;
        }

        public override DateTimeOffset GetUtcNow() => this.utcNow;
    }
}
