using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Notifications;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class ReminderWorkerConcurrencyAndRepeatDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private readonly OwnedPersistenceFixture fixture = fixture;

    [Theory]
    [InlineData(QueryTrackingBehavior.TrackAll)]
    [InlineData(QueryTrackingBehavior.NoTracking)]
    public async Task Simultaneous_workers_keyset_discovery_local_day_plan_domain_immutability_and_repeat_interval_work_in_postgres(
        QueryTrackingBehavior trackingBehavior
    )
    {
        // Europe/Minsk is UTC+3. ScheduledOn = 2026-12-28 becomes overdue at 2026-12-29 00:00:00+03:00 = 2026-12-28 21:00:00Z.
        var t0 = new DateTimeOffset(2026, 12, 28, 21, 5, 0, TimeSpan.Zero);
        const int repeatSeconds = 600;
        var clock = new ReminderWorkerMutableClock(t0);
        var telegramOffset = trackingBehavior == QueryTrackingBehavior.NoTracking ? 100L : 0L;

        var ownerA = await ReminderWorkerTestHarness.SeedOwnerWithTelegramAsync(
            this.fixture,
            telegramUserId: 710001L + telegramOffset,
            telegramChatId: 710001L + telegramOffset,
            repeatSeconds: repeatSeconds,
            nowUtc: t0.AddHours(-2),
            timeZone: "UTC"
        );
        var ownerB = await ReminderWorkerTestHarness.SeedOwnerWithTelegramAsync(
            this.fixture,
            telegramUserId: 710002L + telegramOffset,
            telegramChatId: 710002L + telegramOffset,
            repeatSeconds: repeatSeconds,
            nowUtc: t0.AddHours(-2),
            timeZone: "Europe/Minsk"
        );

        try
        {
            var sessionScenario =
                await ReminderWorkerTestHarness.SeedDueSessionWithStepsAndReservationAsync(
                    this.fixture,
                    ownerA.UserId,
                    t0.AddHours(-1),
                    mashInPlannedUtc: t0.AddMinutes(-30),
                    mashOutPlannedUtc: t0.AddMinutes(-20),
                    boilPlannedUtc: t0.AddMinutes(-10),
                    gravityCheckPlannedUtc: null,
                    includeStockAndReservation: true
                );

            // Make MashIn Active with ActualStartAt = t0 - 45m so MashPh is due at t0 - 30m.
            // Together with WaterSalts (t0 - 60m) and IodineTest (MashOut - 10m = t0 - 15m),
            // we have 3 distinct late items in exact order: WaterSalts, MashPh, IodineTest.
            await using (var db = this.fixture.CreateRuntimeContext())
            {
                var mashIn = await db.Set<BrewSessionStepRow>()
                    .SingleAsync(x => x.Id == sessionScenario.MashInStepId);
                mashIn.Status = "Active";
                mashIn.ActualStartAt = t0.AddMinutes(-45);
                var mashOut = await db.Set<BrewSessionStepRow>()
                    .SingleAsync(x => x.Id == sessionScenario.MashOutStepId);
                mashOut.EstimatedStartAt = t0.AddMinutes(-5);
                await db.SaveChangesAsync();
            }

            // Snapshot stock, reservation, session, and steps before any worker runs.
            decimal stockAmountBefore;
            long stockVersionBefore;
            decimal reservationAmountBefore;
            string reservationStatusBefore;
            long reservationVersionBefore;
            long sessionVersionBefore;
            string sessionStatusBefore;
            Dictionary<Guid, (string Status, long Version, DateTimeOffset? EstStart)> stepsBefore;

            await using (var verify = this.fixture.CreateRuntimeContext())
            {
                Assert.Equal(
                    0,
                    await verify
                        .Set<NotificationRow>()
                        .CountAsync(n => n.UserId == ownerA.UserId || n.UserId == ownerB.UserId)
                );
                Assert.Equal(
                    0,
                    await verify
                        .Set<NotificationDeliveryRow>()
                        .CountAsync(d => d.UserId == ownerA.UserId || d.UserId == ownerB.UserId)
                );

                var item = await verify
                    .Set<InventoryItemRow>()
                    .AsNoTracking()
                    .SingleAsync(x => x.Id == sessionScenario.InventoryItemId!.Value);
                stockAmountBefore = item.CurrentAmount;
                stockVersionBefore = item.ConcurrencyVersion;

                var reservation = await verify
                    .Set<InventoryReservationRow>()
                    .AsNoTracking()
                    .SingleAsync(x => x.Id == sessionScenario.ReservationId!.Value);
                reservationAmountBefore = reservation.ReservedAmount;
                reservationStatusBefore = reservation.Status;
                reservationVersionBefore = reservation.ConcurrencyVersion;

                var sessionRow = await verify
                    .Set<BrewSessionRow>()
                    .AsNoTracking()
                    .SingleAsync(x => x.Id == sessionScenario.SessionId);
                sessionVersionBefore = sessionRow.ConcurrencyVersion;
                sessionStatusBefore = sessionRow.Status;

                stepsBefore = await verify
                    .Set<BrewSessionStepRow>()
                    .AsNoTracking()
                    .Where(x => x.BrewSessionId == sessionScenario.SessionId)
                    .ToDictionaryAsync(
                        x => x.Id,
                        x => (x.Status, x.ConcurrencyVersion, x.EstimatedStartAt)
                    );
            }

            // Release two independent workers simultaneously against the same due session.
            var workerAId = Guid.NewGuid();
            var workerBId = Guid.NewGuid();
            var nextMessageId = 1000L;
            var transport = new RecordingReminderTransport(
                async (request, ct) =>
                {
                    // Fresh DB read before transport completes proves persisted one-use reservation (InFlight + permit nonce + version 2).
                    await using var preSendDb = this.fixture.CreateRuntimeContext();
                    var persisted = await preSendDb
                        .Set<NotificationDeliveryRow>()
                        .AsNoTracking()
                        .SingleAsync(d => d.DeliveryKey == request.IdempotencyKey, ct);
                    Assert.Equal(ReminderDispatchDeliveryStatuses.InFlight, persisted.Status);
                    Assert.Equal(2L, persisted.ConcurrencyVersion);
                    Assert.NotNull(persisted.LeaseOwner);
                    Assert.NotEqual(Guid.Empty, persisted.LeaseOwner.Value);
                    Assert.NotEqual(workerAId, persisted.LeaseOwner.Value);
                    Assert.NotEqual(workerBId, persisted.LeaseOwner.Value);

                    var msgId = Interlocked.Increment(ref nextMessageId);
                    return ReminderSendTransportResult.Sent(msgId);
                }
            );
            var leaseDuration = TimeSpan.FromMinutes(2);

            await using var providerA = ReminderWorkerTestHarness.CreateWorkerServiceProvider(
                this.fixture,
                clock,
                trackingBehavior
            );
            await using var providerB = ReminderWorkerTestHarness.CreateWorkerServiceProvider(
                this.fixture,
                clock,
                trackingBehavior
            );

            var syncTimeout = TimeSpan.FromSeconds(10);
            using var barrier = new Barrier(2);
            var workerATask = Task.Run(async () =>
            {
                await using var scope = providerA.CreateAsyncScope();
                var worker = scope.ServiceProvider.GetRequiredService<IReminderSweepWorker>();
                Assert.True(
                    barrier.SignalAndWait(syncTimeout),
                    "Worker A failed to synchronize at barrier."
                );
                return await worker.RunTickAsync(workerAId, leaseDuration, transport, pageSize: 10);
            });
            var workerBTask = Task.Run(async () =>
            {
                await using var scope = providerB.CreateAsyncScope();
                var worker = scope.ServiceProvider.GetRequiredService<IReminderSweepWorker>();
                Assert.True(
                    barrier.SignalAndWait(syncTimeout),
                    "Worker B failed to synchronize at barrier."
                );
                return await worker.RunTickAsync(workerBId, leaseDuration, transport, pageSize: 10);
            });

            var tickResults = await Task.WhenAll(workerATask, workerBTask);

            // Exactly one winner claimed and sent; loser claimed nothing; no duplicate transport submission.
            Assert.Equal(1, tickResults.Sum(r => r.ClaimedCount));
            Assert.Equal(1, tickResults.Sum(r => r.SentCount));
            Assert.Equal(0, tickResults.Sum(r => r.ErrorCount));
            Assert.Single(tickResults, r => r.ClaimedCount == 1 && r.SentCount == 1);
            Assert.Single(tickResults, r => r.ClaimedCount == 0 && r.SentCount == 0);
            Assert.Equal(1, transport.CallCount);

            Guid initialDeliveryId;
            await using (var verify = this.fixture.CreateRuntimeContext())
            {
                var deliveries = await verify
                    .Set<NotificationDeliveryRow>()
                    .AsNoTracking()
                    .Where(d => d.UserId == ownerA.UserId)
                    .ToListAsync();
                var delivery = Assert.Single(deliveries);
                initialDeliveryId = delivery.Id;
                Assert.Equal(ReminderDispatchDeliveryKinds.CatchUp, delivery.Kind);
                Assert.Equal(ReminderDispatchDeliveryStatuses.Sent, delivery.Status);
                Assert.Equal(t0, delivery.SentAt);
                Assert.Equal(3L, delivery.ConcurrencyVersion);
                Assert.Null(delivery.LeaseOwner);
                Assert.Null(delivery.LeaseUntil);

                var deliveryItems = await verify
                    .Set<NotificationDeliveryItemRow>()
                    .AsNoTracking()
                    .Where(i => i.DeliveryId == delivery.Id)
                    .OrderBy(i => i.Position)
                    .ToListAsync();
                Assert.Equal(3, deliveryItems.Count);

                var notifications = await verify
                    .Set<NotificationRow>()
                    .AsNoTracking()
                    .Where(n =>
                        n.UserId == ownerA.UserId && n.BrewSessionId == sessionScenario.SessionId
                    )
                    .ToDictionaryAsync(n => n.Id);
                Assert.Equal(3, notifications.Count);

                var orderedKinds = deliveryItems
                    .Select(i => notifications[i.NotificationId].Kind)
                    .ToArray();
                Assert.Equal(
                    new[]
                    {
                        ReminderSchedule.KindWaterSalts,
                        ReminderSchedule.KindMashPh,
                        ReminderSchedule.KindIodineTest,
                    },
                    orderedKinds
                );
                Assert.All(
                    notifications.Values,
                    n =>
                    {
                        Assert.Equal("Sent", n.Status);
                        Assert.Equal(2L, n.ConcurrencyVersion);
                    }
                );
            }

            // Seed a separate plan for ownerB overdue at local day boundary (2026-12-28 in Europe/Minsk)
            // with its own active reservation and stock, and exercise real keyset worker discovery across small pages (pageSize: 1).
            var overduePlan =
                await ReminderWorkerTestHarness.SeedOverdueDatePlanWithReservationAsync(
                    this.fixture,
                    ownerB.UserId,
                    scheduledOn: new DateOnly(2026, 12, 28),
                    scheduleTimeZone: "Europe/Minsk",
                    nowUtc: t0.AddDays(-1)
                );

            decimal overdueStockAmountBefore;
            long overdueStockVersionBefore;
            decimal overdueResAmountBefore;
            string overdueResStatusBefore;
            long overdueResVersionBefore;
            await using (var verify = this.fixture.CreateRuntimeContext())
            {
                var overdueItem = await verify
                    .Set<InventoryItemRow>()
                    .AsNoTracking()
                    .SingleAsync(x => x.Id == overduePlan.InventoryItemId);
                overdueStockAmountBefore = overdueItem.CurrentAmount;
                overdueStockVersionBefore = overdueItem.ConcurrencyVersion;

                var overdueRes = await verify
                    .Set<InventoryReservationRow>()
                    .AsNoTracking()
                    .SingleAsync(x => x.Id == overduePlan.ReservationId);
                overdueResAmountBefore = overdueRes.ReservedAmount;
                overdueResStatusBefore = overdueRes.Status;
                overdueResVersionBefore = overdueRes.ConcurrencyVersion;
                Assert.Equal("Active", overdueResStatusBefore);
            }

            var pageCount = 0;
            var totalPlanClaimed = 0;
            var totalPlanSent = 0;
            ReminderSweepCursor? cursor = null;
            do
            {
                await using var scope = providerA.CreateAsyncScope();
                var worker = scope.ServiceProvider.GetRequiredService<IReminderSweepWorker>();
                var pageResult = await worker.RunTickAsync(
                    workerAId,
                    leaseDuration,
                    transport,
                    pageSize: 1,
                    continuation: cursor
                );
                Assert.Equal(0, pageResult.ErrorCount);
                totalPlanClaimed += pageResult.ClaimedCount;
                totalPlanSent += pageResult.SentCount;
                cursor = pageResult.NextCursor;
                pageCount++;
            } while (cursor is not null && pageCount < 20);

            Assert.Null(cursor);
            Assert.True(
                pageCount >= 2,
                $"Expected multiple keyset pages with pageSize=1, got {pageCount}."
            );
            Assert.Equal(1, totalPlanClaimed);
            Assert.Equal(1, totalPlanSent);
            Assert.Equal(2, transport.CallCount);

            // Verify plan delivery is separate from session delivery (no merged scopes).
            await using (var verify = this.fixture.CreateRuntimeContext())
            {
                var planDeliveries = await verify
                    .Set<NotificationDeliveryRow>()
                    .AsNoTracking()
                    .Where(d => d.UserId == ownerB.UserId)
                    .ToListAsync();
                var planDelivery = Assert.Single(planDeliveries);
                Assert.Equal(ReminderDispatchDeliveryKinds.CatchUp, planDelivery.Kind);
                Assert.Equal(ReminderDispatchDeliveryStatuses.Sent, planDelivery.Status);
                Assert.Equal(3L, planDelivery.ConcurrencyVersion);

                var planNotif = await verify
                    .Set<NotificationRow>()
                    .AsNoTracking()
                    .SingleAsync(n =>
                        n.UserId == ownerB.UserId && n.BrewPlanId == overduePlan.PlanId
                    );
                Assert.Equal(ReminderSchedule.KindPlanOverdue, planNotif.Kind);
                Assert.Null(planNotif.BrewSessionId);
                Assert.Equal("Sent", planNotif.Status);
                Assert.Equal(2L, planNotif.ConcurrencyVersion);

                // Confirm started session stock/reservation/session/steps and overdue plan stock/reservation are unchanged.
                var itemAfter = await verify
                    .Set<InventoryItemRow>()
                    .AsNoTracking()
                    .SingleAsync(x => x.Id == sessionScenario.InventoryItemId!.Value);
                Assert.Equal(stockAmountBefore, itemAfter.CurrentAmount);
                Assert.Equal(stockVersionBefore, itemAfter.ConcurrencyVersion);

                var resAfter = await verify
                    .Set<InventoryReservationRow>()
                    .AsNoTracking()
                    .SingleAsync(x => x.Id == sessionScenario.ReservationId!.Value);
                Assert.Equal(reservationAmountBefore, resAfter.ReservedAmount);
                Assert.Equal(reservationStatusBefore, resAfter.Status);
                Assert.Equal(reservationVersionBefore, resAfter.ConcurrencyVersion);

                var overdueItemAfter = await verify
                    .Set<InventoryItemRow>()
                    .AsNoTracking()
                    .SingleAsync(x => x.Id == overduePlan.InventoryItemId);
                Assert.Equal(overdueStockAmountBefore, overdueItemAfter.CurrentAmount);
                Assert.Equal(overdueStockVersionBefore, overdueItemAfter.ConcurrencyVersion);

                var overdueResAfter = await verify
                    .Set<InventoryReservationRow>()
                    .AsNoTracking()
                    .SingleAsync(x => x.Id == overduePlan.ReservationId);
                Assert.Equal(overdueResAmountBefore, overdueResAfter.ReservedAmount);
                Assert.Equal(overdueResStatusBefore, overdueResAfter.Status);
                Assert.Equal(overdueResVersionBefore, overdueResAfter.ConcurrencyVersion);

                var sessionAfter = await verify
                    .Set<BrewSessionRow>()
                    .AsNoTracking()
                    .SingleAsync(x => x.Id == sessionScenario.SessionId);
                Assert.Equal(sessionVersionBefore, sessionAfter.ConcurrencyVersion);
                Assert.Equal(sessionStatusBefore, sessionAfter.Status);

                var stepsAfter = await verify
                    .Set<BrewSessionStepRow>()
                    .AsNoTracking()
                    .Where(x => x.BrewSessionId == sessionScenario.SessionId)
                    .ToDictionaryAsync(
                        x => x.Id,
                        x => (x.Status, x.ConcurrencyVersion, x.EstimatedStartAt)
                    );
                Assert.Equal(stepsBefore, stepsAfter);
            }

            // Before repeat interval: no repeat is claimed or sent.
            clock.SetUtcNow(t0.AddSeconds(repeatSeconds - 1));
            await using (var scope = providerA.CreateAsyncScope())
            {
                var worker = scope.ServiceProvider.GetRequiredService<IReminderSweepWorker>();
                var beforeRepeat = await worker.RunTickAsync(
                    workerAId,
                    leaseDuration,
                    transport,
                    pageSize: 10
                );
                Assert.Equal(0, beforeRepeat.ClaimedCount);
                Assert.Equal(0, beforeRepeat.SentCount);
                Assert.Equal(0, beforeRepeat.ErrorCount);
            }
            Assert.Equal(2, transport.CallCount);

            // At exact repeat interval: distinct delivery is created and latest SentAt is recorded.
            var tRepeat = t0.AddSeconds(repeatSeconds);
            clock.SetUtcNow(tRepeat);
            await using (var scope = providerA.CreateAsyncScope())
            {
                var worker = scope.ServiceProvider.GetRequiredService<IReminderSweepWorker>();
                var repeatTick = await worker.RunTickAsync(
                    workerAId,
                    leaseDuration,
                    transport,
                    pageSize: 10
                );
                Assert.Equal(2, repeatTick.ClaimedCount);
                Assert.Equal(2, repeatTick.SentCount);
                Assert.Equal(0, repeatTick.ErrorCount);
            }
            Assert.Equal(4, transport.CallCount);

            await using (var verify = this.fixture.CreateRuntimeContext())
            {
                var sessionDeliveries = await verify
                    .Set<NotificationDeliveryRow>()
                    .AsNoTracking()
                    .Where(d => d.UserId == ownerA.UserId)
                    .OrderBy(d => d.CreatedAt)
                    .ToListAsync();
                Assert.Equal(2, sessionDeliveries.Count);
                Assert.NotEqual(initialDeliveryId, sessionDeliveries[1].Id);
                Assert.Equal(ReminderDispatchDeliveryStatuses.Sent, sessionDeliveries[1].Status);
                Assert.Equal(tRepeat, sessionDeliveries[1].SentAt);
                Assert.Equal(3L, sessionDeliveries[1].ConcurrencyVersion);

                var repeatedNotifs = await verify
                    .Set<NotificationRow>()
                    .AsNoTracking()
                    .Where(n =>
                        n.UserId == ownerA.UserId && n.BrewSessionId == sessionScenario.SessionId
                    )
                    .ToListAsync();
                Assert.All(
                    repeatedNotifs,
                    n =>
                    {
                        Assert.Equal("Sent", n.Status);
                        Assert.Equal(3L, n.ConcurrencyVersion);
                    }
                );

                // Fresh assertions after repeat: both owners' stock, reservations, session, and steps remain unchanged.
                var itemAfterRepeat = await verify
                    .Set<InventoryItemRow>()
                    .AsNoTracking()
                    .SingleAsync(x => x.Id == sessionScenario.InventoryItemId!.Value);
                Assert.Equal(stockAmountBefore, itemAfterRepeat.CurrentAmount);
                Assert.Equal(stockVersionBefore, itemAfterRepeat.ConcurrencyVersion);

                var resAfterRepeat = await verify
                    .Set<InventoryReservationRow>()
                    .AsNoTracking()
                    .SingleAsync(x => x.Id == sessionScenario.ReservationId!.Value);
                Assert.Equal(reservationAmountBefore, resAfterRepeat.ReservedAmount);
                Assert.Equal(reservationStatusBefore, resAfterRepeat.Status);
                Assert.Equal(reservationVersionBefore, resAfterRepeat.ConcurrencyVersion);

                var overdueItemAfterRepeat = await verify
                    .Set<InventoryItemRow>()
                    .AsNoTracking()
                    .SingleAsync(x => x.Id == overduePlan.InventoryItemId);
                Assert.Equal(overdueStockAmountBefore, overdueItemAfterRepeat.CurrentAmount);
                Assert.Equal(overdueStockVersionBefore, overdueItemAfterRepeat.ConcurrencyVersion);

                var overdueResAfterRepeat = await verify
                    .Set<InventoryReservationRow>()
                    .AsNoTracking()
                    .SingleAsync(x => x.Id == overduePlan.ReservationId);
                Assert.Equal(overdueResAmountBefore, overdueResAfterRepeat.ReservedAmount);
                Assert.Equal(overdueResStatusBefore, overdueResAfterRepeat.Status);
                Assert.Equal(overdueResVersionBefore, overdueResAfterRepeat.ConcurrencyVersion);

                var sessionAfterRepeat = await verify
                    .Set<BrewSessionRow>()
                    .AsNoTracking()
                    .SingleAsync(x => x.Id == sessionScenario.SessionId);
                Assert.Equal(sessionVersionBefore, sessionAfterRepeat.ConcurrencyVersion);
                Assert.Equal(sessionStatusBefore, sessionAfterRepeat.Status);

                var stepsAfterRepeat = await verify
                    .Set<BrewSessionStepRow>()
                    .AsNoTracking()
                    .Where(x => x.BrewSessionId == sessionScenario.SessionId)
                    .ToDictionaryAsync(
                        x => x.Id,
                        x => (x.Status, x.ConcurrencyVersion, x.EstimatedStartAt)
                    );
                Assert.Equal(stepsBefore, stepsAfterRepeat);
            }
        }
        finally
        {
            await ReminderWorkerTestHarness.QuiesceOwnerScopesAsync(
                this.fixture,
                clock.GetUtcNow(),
                ownerA.UserId,
                ownerB.UserId
            );
        }
    }
}

public sealed class ReminderWorkerLeaseAndSuppressionDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Expired_claim_reclaim_stale_token_fencing_one_use_permit_with_preflight_insert_and_suppression_work_in_postgres()
    {
        var t0 = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
        var clock = new ReminderWorkerMutableClock(t0);

        var owner = await ReminderWorkerTestHarness.SeedOwnerWithTelegramAsync(
            this.fixture,
            telegramUserId: 720001L,
            telegramChatId: 720001L,
            repeatSeconds: 900,
            nowUtc: t0.AddHours(-2)
        );

        var session1 = await ReminderWorkerTestHarness.SeedDueSessionWithStepsAndReservationAsync(
            this.fixture,
            owner.UserId,
            t0.AddHours(-1),
            mashInPlannedUtc: t0.AddMinutes(-20),
            mashOutPlannedUtc: t0.AddMinutes(30),
            boilPlannedUtc: t0.AddMinutes(90),
            gravityCheckPlannedUtc: null
        );

        await using var provider = ReminderWorkerTestHarness.CreateWorkerServiceProvider(
            this.fixture,
            clock
        );
        var scope1 = new ReminderReconciliationScope(
            owner.UserId,
            session1.PlanId,
            session1.SessionId
        );
        var workerA = Guid.NewGuid();
        var workerB = Guid.NewGuid();
        var lease = TimeSpan.FromMinutes(2);

        // 1. Worker A claims delivery, then clock advances past lease expiry.
        ClaimedReminderDelivery staleClaimA;
        await using (var s = provider.CreateAsyncScope())
        {
            var dispatch = s.ServiceProvider.GetRequiredService<IReminderDispatchRepository>();
            var claimA = await dispatch.TryClaimAsync(scope1, workerA, lease);
            Assert.True(
                claimA.IsClaimed,
                $"Expected Claimed, got {claimA.Status} (Field={claimA.Field})"
            );
            staleClaimA = claimA.Claim!;
        }

        clock.Advance(lease + TimeSpan.FromSeconds(5));

        // 2. Worker B reclaims under the same logical DeliveryKey.
        ClaimedReminderDelivery freshClaimB;
        await using (var s = provider.CreateAsyncScope())
        {
            var dispatch = s.ServiceProvider.GetRequiredService<IReminderDispatchRepository>();
            var claimB = await dispatch.TryClaimAsync(scope1, workerB, lease);
            Assert.True(claimB.IsClaimed);
            freshClaimB = claimB.Claim!;
        }

        Assert.Equal(staleClaimA.DeliveryId, freshClaimB.DeliveryId);
        Assert.Equal(staleClaimA.DeliveryKey, freshClaimB.DeliveryKey);
        Assert.Equal(workerB, freshClaimB.LeaseOwner);
        Assert.True(freshClaimB.ConcurrencyVersion > staleClaimA.ConcurrencyVersion);

        // 3. Stale token from Worker A is fenced out before any transport invocation.
        var transport = new RecordingReminderTransport();
        await using (var s = provider.CreateAsyncScope())
        {
            var sendService = s.ServiceProvider.GetRequiredService<IReminderSendService>();
            var staleSend = await sendService.SendAsync(staleClaimA, transport);
            Assert.Equal(ReminderSendStatus.StaleClaim, staleSend.Status);
            Assert.False(staleSend.TransportAttempted);
        }
        Assert.Equal(0, transport.CallCount);

        // 4. Before Prepare: assert MashPh absent, set actual mash-in at now (not in future) so reconciliation during PrepareAsync inserts a further future MashPh item.
        var mashInActualStartUtc = clock.GetUtcNow();
        await using (var db = this.fixture.CreateRuntimeContext())
        {
            var mashPhBeforePrepare = await db.Set<NotificationRow>()
                .AsNoTracking()
                .CountAsync(n =>
                    n.UserId == owner.UserId
                    && n.BrewSessionId == session1.SessionId
                    && n.Kind == ReminderSchedule.KindMashPh
                );
            Assert.Equal(0, mashPhBeforePrepare);

            var mashInStep = await db.Set<BrewSessionStepRow>()
                .SingleAsync(x => x.Id == session1.MashInStepId);
            mashInStep.Status = "Active";
            mashInStep.ActualStartAt = mashInActualStartUtc;
            await db.SaveChangesAsync();
        }

        // PrepareAsync reconciles (inserting the future MashPh notification) and persists the one-use permit nonce.
        ReminderSendPrepareResult prepare;
        await using (var s = provider.CreateAsyncScope())
        {
            var sendRepo = s.ServiceProvider.GetRequiredService<IReminderSendRepository>();
            prepare = await sendRepo.PrepareAsync(freshClaimB);
            Assert.True(prepare.IsPrepared);
        }
        var permitB = prepare.Permit!;
        Assert.True(permitB.ConcurrencyVersion > freshClaimB.ConcurrencyVersion);

        // Verify the future notification was persisted with future due time and persisted permit version is ahead of claim.
        await using (var verify = this.fixture.CreateRuntimeContext())
        {
            var futureNotif = await verify
                .Set<NotificationRow>()
                .AsNoTracking()
                .SingleAsync(n =>
                    n.UserId == owner.UserId
                    && n.BrewSessionId == session1.SessionId
                    && n.Kind == ReminderSchedule.KindMashPh
                );
            Assert.Equal("Pending", futureNotif.Status);
            Assert.Equal(mashInActualStartUtc, futureNotif.BasisActualStartAt);
            Assert.Equal(mashInActualStartUtc.AddSeconds(900), futureNotif.PlannedAt);

            var persistedDelivery = await verify
                .Set<NotificationDeliveryRow>()
                .AsNoTracking()
                .SingleAsync(d => d.Id == freshClaimB.DeliveryId);
            Assert.Equal(permitB.ConcurrencyVersion, persistedDelivery.ConcurrencyVersion);
            Assert.True(persistedDelivery.ConcurrencyVersion > freshClaimB.ConcurrencyVersion);
        }

        // Replay PrepareAsync with the same claim before finalize: must be fenced out as stale.
        await using (var s = provider.CreateAsyncScope())
        {
            var sendRepo = s.ServiceProvider.GetRequiredService<IReminderSendRepository>();
            var replayPrepare = await sendRepo.PrepareAsync(freshClaimB);
            Assert.False(replayPrepare.IsPrepared);
            Assert.NotNull(replayPrepare.TerminalResult);
            Assert.Equal(ReminderSendStatus.StaleClaim, replayPrepare.TerminalResult.Status);
        }

        // FinalizeAsync succeeds once using the permit, and a second FinalizeAsync with the same one-use permit is fenced out.
        await using (var s = provider.CreateAsyncScope())
        {
            var sendRepo = s.ServiceProvider.GetRequiredService<IReminderSendRepository>();
            var firstFinalize = await sendRepo.FinalizeAsync(
                permitB,
                ReminderSendTransportResult.Sent(55501L)
            );
            Assert.Equal(ReminderSendStatus.Sent, firstFinalize.Status);
            Assert.Equal(55501L, firstFinalize.ExternalMessageId);
        }

        await using (var s = provider.CreateAsyncScope())
        {
            var sendRepo = s.ServiceProvider.GetRequiredService<IReminderSendRepository>();
            var secondFinalize = await sendRepo.FinalizeAsync(
                permitB,
                ReminderSendTransportResult.Sent(55502L)
            );
            Assert.Equal(ReminderSendStatus.StaleClaim, secondFinalize.Status);
        }

        // 5. Suppress obsolete claim on terminal transition (Completed) before send; no transport invocation.
        var session2 = await ReminderWorkerTestHarness.SeedDueSessionWithStepsAndReservationAsync(
            this.fixture,
            owner.UserId,
            clock.GetUtcNow().AddHours(-1),
            mashInPlannedUtc: clock.GetUtcNow().AddMinutes(-15),
            mashOutPlannedUtc: clock.GetUtcNow().AddMinutes(45),
            boilPlannedUtc: clock.GetUtcNow().AddMinutes(105),
            gravityCheckPlannedUtc: null
        );
        var scope2 = new ReminderReconciliationScope(
            owner.UserId,
            session2.PlanId,
            session2.SessionId
        );

        ClaimedReminderDelivery claimForSuppress;
        await using (var s = provider.CreateAsyncScope())
        {
            var dispatch = s.ServiceProvider.GetRequiredService<IReminderDispatchRepository>();
            var claim = await dispatch.TryClaimAsync(scope2, workerA, lease);
            Assert.True(claim.IsClaimed);
            claimForSuppress = claim.Claim!;
        }

        // Transition session2 to Completed before SendAsync.
        await using (var db = this.fixture.CreateRuntimeContext())
        {
            var row = await db.Set<BrewSessionRow>().SingleAsync(x => x.Id == session2.SessionId);
            row.Status = "Completed";
            row.CompletedAt = clock.GetUtcNow();
            row.ConcurrencyVersion++;
            await db.SaveChangesAsync();
        }

        await using (var s = provider.CreateAsyncScope())
        {
            var sendService = s.ServiceProvider.GetRequiredService<IReminderSendService>();
            var suppressed = await sendService.SendAsync(claimForSuppress, transport);
            Assert.Equal(ReminderSendStatus.Suppressed, suppressed.Status);
            Assert.False(suppressed.TransportAttempted);
        }
        Assert.Equal(0, transport.CallCount);

        await using (var verify = this.fixture.CreateRuntimeContext())
        {
            var delivery = await verify
                .Set<NotificationDeliveryRow>()
                .AsNoTracking()
                .SingleAsync(d => d.Id == claimForSuppress.DeliveryId);
            Assert.Equal(ReminderDispatchDeliveryStatuses.Cancelled, delivery.Status);
            Assert.Null(delivery.SentAt);
        }
    }
}

public sealed class ReminderWorkerAcknowledgementAndReadDatabaseTests(
    OwnedPersistenceFixture fixture
) : IClassFixture<OwnedPersistenceFixture>
{
    private readonly OwnedPersistenceFixture fixture = fixture;

    [Theory]
    [InlineData(QueryTrackingBehavior.TrackAll)]
    [InlineData(QueryTrackingBehavior.NoTracking)]
    public async Task Acknowledge_one_grouped_member_idempotent_replay_sibling_repeat_wrong_owner_denied_and_read_projection_work_in_postgres(
        QueryTrackingBehavior trackingBehavior
    )
    {
        var t0 = new DateTimeOffset(2026, 12, 29, 15, 0, 0, TimeSpan.Zero);
        const int repeatSeconds = 600;
        var clock = new ReminderWorkerMutableClock(t0);
        var telegramOffset = trackingBehavior == QueryTrackingBehavior.NoTracking ? 100L : 0L;

        var owner = await ReminderWorkerTestHarness.SeedOwnerWithTelegramAsync(
            this.fixture,
            telegramUserId: 730001L + telegramOffset,
            telegramChatId: 730001L + telegramOffset,
            repeatSeconds: repeatSeconds,
            nowUtc: t0.AddHours(-2)
        );
        var otherOwner = await ReminderWorkerTestHarness.SeedOwnerWithTelegramAsync(
            this.fixture,
            telegramUserId: 730002L + telegramOffset,
            telegramChatId: 730002L + telegramOffset,
            repeatSeconds: repeatSeconds,
            nowUtc: t0.AddHours(-2)
        );

        try
        {
            var scenario =
                await ReminderWorkerTestHarness.SeedDueSessionWithStepsAndReservationAsync(
                    this.fixture,
                    owner.UserId,
                    t0.AddHours(-1),
                    mashInPlannedUtc: t0.AddMinutes(-25),
                    mashOutPlannedUtc: t0.AddMinutes(-10),
                    boilPlannedUtc: t0.AddMinutes(90),
                    gravityCheckPlannedUtc: null
                );

            await using var workerProvider = ReminderWorkerTestHarness.CreateWorkerServiceProvider(
                this.fixture,
                clock,
                trackingBehavior
            );
            var workerId = Guid.NewGuid();
            var nextMessageId = 2000L;
            var transport = new RecordingReminderTransport(
                async (request, ct) =>
                {
                    await using var preSendDb = this.fixture.CreateRuntimeContext();
                    var persisted = await preSendDb
                        .Set<NotificationDeliveryRow>()
                        .AsNoTracking()
                        .SingleAsync(d => d.DeliveryKey == request.IdempotencyKey, ct);
                    Assert.Equal(ReminderDispatchDeliveryStatuses.InFlight, persisted.Status);
                    Assert.Equal(2L, persisted.ConcurrencyVersion);
                    Assert.NotNull(persisted.LeaseOwner);
                    Assert.NotEqual(Guid.Empty, persisted.LeaseOwner.Value);
                    Assert.NotEqual(workerId, persisted.LeaseOwner.Value);

                    var msgId = Interlocked.Increment(ref nextMessageId);
                    return ReminderSendTransportResult.Sent(msgId);
                }
            );

            // Deliver grouped CatchUp (WaterSalts + IodineTest).
            await using (var s = workerProvider.CreateAsyncScope())
            {
                var worker = s.ServiceProvider.GetRequiredService<IReminderSweepWorker>();
                var tick = await worker.RunTickAsync(
                    workerId,
                    TimeSpan.FromMinutes(2),
                    transport,
                    pageSize: 10
                );
                Assert.Equal(1, tick.ClaimedCount);
                Assert.Equal(1, tick.SentCount);
                Assert.Equal(0, tick.ErrorCount);
            }
            Assert.Equal(1, transport.CallCount);

            Guid waterSaltsNotifId;
            long waterSaltsVersion;
            Guid iodineNotifId;
            await using (var verify = this.fixture.CreateRuntimeContext())
            {
                var delivery = await verify
                    .Set<NotificationDeliveryRow>()
                    .AsNoTracking()
                    .SingleAsync(d => d.UserId == owner.UserId);
                Assert.Equal(ReminderDispatchDeliveryStatuses.Sent, delivery.Status);
                Assert.Equal(3L, delivery.ConcurrencyVersion);

                var notifs = await verify
                    .Set<NotificationRow>()
                    .AsNoTracking()
                    .Where(n => n.UserId == owner.UserId && n.BrewSessionId == scenario.SessionId)
                    .ToListAsync();
                var waterSalts = notifs.Single(n => n.Kind == ReminderSchedule.KindWaterSalts);
                var iodine = notifs.Single(n => n.Kind == ReminderSchedule.KindIodineTest);
                Assert.Equal("Sent", waterSalts.Status);
                Assert.Equal(2L, waterSalts.ConcurrencyVersion);
                Assert.Equal("Sent", iodine.Status);
                Assert.Equal(2L, iodine.ConcurrencyVersion);
                waterSaltsNotifId = waterSalts.Id;
                waterSaltsVersion = waterSalts.ConcurrencyVersion;
                iodineNotifId = iodine.Id;
            }

            // Wrong owner is denied with NotFound on NotificationId.
            await using (
                var otherProvider = ReminderWorkerTestHarness.CreateAcknowledgementCommandProvider(
                    this.fixture,
                    otherOwner.UserId,
                    clock,
                    trackingBehavior
                )
            )
            await using (var otherScope = otherProvider.CreateAsyncScope())
            {
                var ackCommands =
                    otherScope.ServiceProvider.GetRequiredService<IReminderAcknowledgementCommands>();
                var denied = await ackCommands.AcknowledgeReminderAsync(
                    new AcknowledgeReminderCommand(
                        "ack-wrong-owner",
                        waterSaltsNotifId,
                        waterSaltsVersion
                    )
                );
                Assert.False(denied.IsSuccess);
                Assert.NotNull(denied.Error);
                Assert.Equal(CommandFailureKind.NotFound, denied.Error.Kind);
                Assert.Equal("NotificationId", denied.Error.Field);
            }

            // Owner acknowledges WaterSalts, then replays same key in same scoped provider, then in a fresh scope.
            var ackCommand = new AcknowledgeReminderCommand(
                "ack-watersalts-1",
                waterSaltsNotifId,
                waterSaltsVersion
            );
            ReminderAcknowledgementResult firstAck;
            await using (
                var ownerProvider = ReminderWorkerTestHarness.CreateAcknowledgementCommandProvider(
                    this.fixture,
                    owner.UserId,
                    clock,
                    trackingBehavior
                )
            )
            {
                await using (var ownerScope = ownerProvider.CreateAsyncScope())
                {
                    var ackCommands =
                        ownerScope.ServiceProvider.GetRequiredService<IReminderAcknowledgementCommands>();
                    var first = await ackCommands.AcknowledgeReminderAsync(ackCommand);
                    Assert.True(first.IsSuccess, $"Unexpected ack error: {first.Error}");
                    firstAck = first.Value!;
                    Assert.False(firstAck.WasReplayed);
                    Assert.Equal("Acknowledged", firstAck.Status);

                    var sameScopeReplay = await ackCommands.AcknowledgeReminderAsync(ackCommand);
                    Assert.True(
                        sameScopeReplay.IsSuccess,
                        $"Unexpected replay error: {sameScopeReplay.Error}"
                    );
                    Assert.True(sameScopeReplay.Value!.WasReplayed);
                    Assert.Equal(firstAck.OperationId, sameScopeReplay.Value.OperationId);
                    Assert.Equal(
                        firstAck.AcknowledgedAtUtc,
                        sameScopeReplay.Value.AcknowledgedAtUtc
                    );
                    Assert.Equal(
                        firstAck.NotificationConcurrencyVersion,
                        sameScopeReplay.Value.NotificationConcurrencyVersion
                    );
                }

                await using (var freshScope = ownerProvider.CreateAsyncScope())
                {
                    var ackCommands =
                        freshScope.ServiceProvider.GetRequiredService<IReminderAcknowledgementCommands>();
                    var freshScopeReplay = await ackCommands.AcknowledgeReminderAsync(ackCommand);
                    Assert.True(
                        freshScopeReplay.IsSuccess,
                        $"Unexpected fresh-scope replay error: {freshScopeReplay.Error}"
                    );
                    Assert.True(freshScopeReplay.Value!.WasReplayed);
                    Assert.Equal(firstAck.OperationId, freshScopeReplay.Value.OperationId);
                    Assert.Equal(
                        firstAck.NotificationConcurrencyVersion,
                        freshScopeReplay.Value.NotificationConcurrencyVersion
                    );
                }
            }

            // Check fresh acknowledged row status, timestamp, and version once after replay.
            await using (var verify = this.fixture.CreateRuntimeContext())
            {
                var ackedRow = await verify
                    .Set<NotificationRow>()
                    .AsNoTracking()
                    .SingleAsync(n => n.Id == waterSaltsNotifId);
                Assert.Equal("Acknowledged", ackedRow.Status);
                Assert.Equal(firstAck.AcknowledgedAtUtc, ackedRow.AcknowledgedAt);
                Assert.Equal(firstAck.NotificationConcurrencyVersion, ackedRow.ConcurrencyVersion);
                Assert.Equal(waterSaltsVersion + 1, ackedRow.ConcurrencyVersion);
            }

            // Advance clock to repeat interval: only unacknowledged sibling (IodineTest) is repeated.
            var tRepeat = t0.AddSeconds(repeatSeconds);
            clock.SetUtcNow(tRepeat);
            await using (var s = workerProvider.CreateAsyncScope())
            {
                var worker = s.ServiceProvider.GetRequiredService<IReminderSweepWorker>();
                var repeatTick = await worker.RunTickAsync(
                    workerId,
                    TimeSpan.FromMinutes(2),
                    transport,
                    pageSize: 10
                );
                Assert.Equal(1, repeatTick.ClaimedCount);
                Assert.Equal(1, repeatTick.SentCount);
                Assert.Equal(0, repeatTick.ErrorCount);
            }
            Assert.Equal(2, transport.CallCount);

            await using (var verify = this.fixture.CreateRuntimeContext())
            {
                var deliveries = await verify
                    .Set<NotificationDeliveryRow>()
                    .AsNoTracking()
                    .Where(d => d.UserId == owner.UserId)
                    .OrderBy(d => d.CreatedAt)
                    .ToListAsync();
                Assert.Equal(2, deliveries.Count);
                var repeatDelivery = deliveries[1];
                Assert.Equal(ReminderDispatchDeliveryKinds.Single, repeatDelivery.Kind);
                Assert.Equal(ReminderDispatchDeliveryStatuses.Sent, repeatDelivery.Status);
                Assert.Equal(tRepeat, repeatDelivery.SentAt);
                Assert.Equal(3L, repeatDelivery.ConcurrencyVersion);

                var repeatItems = await verify
                    .Set<NotificationDeliveryItemRow>()
                    .AsNoTracking()
                    .Where(i => i.DeliveryId == repeatDelivery.Id)
                    .ToListAsync();
                var repeatedItem = Assert.Single(repeatItems);
                Assert.Equal(iodineNotifId, repeatedItem.NotificationId);

                var repeatedSibling = await verify
                    .Set<NotificationRow>()
                    .AsNoTracking()
                    .SingleAsync(n => n.Id == iodineNotifId);
                Assert.Equal("Sent", repeatedSibling.Status);
                Assert.Equal(3L, repeatedSibling.ConcurrencyVersion);
            }

            // Verify read projection with a command interceptor rejecting any non-read SQL.
            var readOnlyGuard = new ReadOnlySqlGuardInterceptor();
            await using (
                var readScope = this.fixture.CreateCommandTestSession(
                    owner.UserId,
                    clock,
                    interceptors: [readOnlyGuard]
                )
            )
            {
                var queries =
                    readScope.ServiceProvider.GetRequiredService<ISessionReminderReadQueries>();
                var pageResult = await queries.GetSessionRemindersAsync(
                    new SessionRemindersQuery(scenario.SessionId, Offset: 0, Limit: 20)
                );
                Assert.True(pageResult.IsSuccess, $"Unexpected query error: {pageResult.Error}");
                var page = pageResult.Value!;
                Assert.Equal(scenario.SessionId, page.BrewSessionId);
                Assert.Equal(1, page.TotalCount);

                var iodineItem = Assert.Single(page.Items);
                Assert.Equal(ReminderSchedule.KindIodineTest, iodineItem.Kind);
                Assert.Equal("Sent", iodineItem.Status);
                Assert.Equal(tRepeat, iodineItem.LastSuccessfulSentAtUtc);
            }
            Assert.True(
                readOnlyGuard.ExecutedCommandCount > 0,
                "Expected read-only SQL interceptor to observe at least one query command."
            );
        }
        finally
        {
            await ReminderWorkerTestHarness.QuiesceOwnerScopesAsync(
                this.fixture,
                clock.GetUtcNow(),
                owner.UserId,
                otherOwner.UserId
            );
        }
    }
}
