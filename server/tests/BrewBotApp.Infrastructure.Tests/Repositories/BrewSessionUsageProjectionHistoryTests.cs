using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed partial class BrewSessionUsageAutoRecalculationTests
{
    [Fact]
    public async Task History_loader_recovers_unambiguous_rev1_event_link_and_rejects_ambiguous_or_corrupt_links()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        var opId = Guid.NewGuid();
        var usageId = Guid.NewGuid();
        var revId = Guid.NewGuid();
        var resId = Guid.NewGuid();

        session.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = usageId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = null,
                InventoryItemId = package1Id,
                CanonicalIngredientId = canonicalHopId,
                StockMode = "Tracked",
                CurrentRevisionId = revId,
                ConcurrencyVersion = 1L,
            }
        );
        session.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                UsageId = usageId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = opId,
                OriginalName = "Legacy Cascade",
                CanonicalAtUseId = canonicalHopId,
                Amount = 20m,
                Unit = "g",
                IsVoid = false,
            }
        );
        session.Reservations.Add(
            new InventoryReservationRow
            {
                Id = resId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = planIngId,
                CanonicalIngredientId = canonicalHopId,
                RequiredAmount = 20m,
                FulfilledAmount = 20m,
                ReservedAmount = 0m,
                RequiredUnit = "g",
                Status = "Fulfilled",
                ConcurrencyVersion = 1L,
            }
        );
        session.ReservationEvents.Add(
            new ReservationEventRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                ReservationId = resId,
                OperationId = opId,
                ReservedDelta = -20m,
                FulfilledDelta = 20m,
                Reason = "SessionUsageFulfillment",
                CreatedAt = baseNow,
            }
        );

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        // 1. Unambiguous single rev1 event recovers planIngId
        var loaded = await repo.LoadEffectiveOwnTrackedUsagesAsync(
            ownerId,
            sessionId,
            planId,
            planRevisionId,
            "g"
        );
        Assert.True(loaded.IsSuccess, $"History load failed: {loaded.Error}");
        var fact = Assert.Single(loaded.Value!.Facts);
        Assert.Equal(planIngId, fact.PlanIngredientId);
        Assert.True(fact.RecoveredFromLegacyEvent);
        Assert.Equal(20m, fact.Amount);

        // 2. Later revision (RevisionNumber > 1) must NOT resurrect possibly cleared association
        var rev2Id = Guid.NewGuid();
        session.Usages[0].CurrentRevisionId = rev2Id;
        session.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = rev2Id,
                UserId = ownerId,
                UsageId = usageId,
                BrewSessionId = sessionId,
                RevisionNumber = 2,
                OperationId = Guid.NewGuid(),
                OriginalName = "Legacy Cascade",
                CanonicalAtUseId = canonicalHopId,
                Amount = 15m,
                Unit = "g",
                IsVoid = false,
            }
        );
        var afterRev2 = await repo.LoadEffectiveOwnTrackedUsagesAsync(
            ownerId,
            sessionId,
            planId,
            planRevisionId,
            "g"
        );
        Assert.True(afterRev2.IsSuccess);
        var rev2Fact = Assert.Single(afterRev2.Value!.Facts);
        Assert.Null(rev2Fact.PlanIngredientId);
        Assert.False(rev2Fact.RecoveredFromLegacyEvent);

        // 3. Ambiguous two-line event on rev1 fails closed
        session.Usages[0].CurrentRevisionId = revId;
        session.UsageRevisions.RemoveAt(1);
        var res2Id = Guid.NewGuid();
        session.Reservations.Add(
            new InventoryReservationRow
            {
                Id = res2Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = Guid.Parse("99999999-9999-9999-9999-999999999922"),
                CanonicalIngredientId = canonicalHopId,
                RequiredAmount = 10m,
                FulfilledAmount = 10m,
                ReservedAmount = 0m,
                RequiredUnit = "g",
                Status = "Fulfilled",
                ConcurrencyVersion = 1L,
            }
        );
        session.ReservationEvents.Add(
            new ReservationEventRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                ReservationId = res2Id,
                OperationId = opId,
                ReservedDelta = -10m,
                FulfilledDelta = 10m,
                Reason = "SessionUsageFulfillment",
                CreatedAt = baseNow,
            }
        );
        var ambiguous = await repo.LoadEffectiveOwnTrackedUsagesAsync(
            ownerId,
            sessionId,
            planId,
            planRevisionId,
            "g"
        );
        Assert.False(ambiguous.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, ambiguous.Error!.Kind);

        // 4. Corrupt CurrentRevisionId fails closed
        session.ReservationEvents.RemoveAt(1);
        session.Usages[0].CurrentRevisionId = Guid.NewGuid();
        var corrupt = await repo.LoadEffectiveOwnTrackedUsagesAsync(
            ownerId,
            sessionId,
            planId,
            planRevisionId,
            "g"
        );
        Assert.False(corrupt.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, corrupt.Error!.Kind);

        // 5. Same rev1.OperationId shared by two usages fails closed
        session.Usages[0].CurrentRevisionId = revId;
        var usage2Id = Guid.NewGuid();
        var rev2SharedId = Guid.NewGuid();
        session.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = usage2Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = null,
                InventoryItemId = package1Id,
                CanonicalIngredientId = canonicalHopId,
                StockMode = "Tracked",
                CurrentRevisionId = rev2SharedId,
                ConcurrencyVersion = 1L,
            }
        );
        session.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = rev2SharedId,
                UserId = ownerId,
                UsageId = usage2Id,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = opId,
                OriginalName = "Shared Op Hop",
                CanonicalAtUseId = canonicalHopId,
                Amount = 5m,
                Unit = "g",
                IsVoid = false,
            }
        );
        var sharedOp = await repo.LoadEffectiveOwnTrackedUsagesAsync(
            ownerId,
            sessionId,
            planId,
            planRevisionId,
            "g"
        );
        Assert.False(sharedOp.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, sharedOp.Error!.Kind);
    }

    [Fact]
    public async Task History_loader_ignores_unrelated_stale_void_non_event_and_dirty_tracked_entities()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        var otherSessionId = Guid.Parse("66666666-6666-6666-6666-666666666699");
        var usageId = Guid.NewGuid();
        var staleRev1Id = Guid.NewGuid();
        var currentRev2Id = Guid.NewGuid();
        var voidUsageId = Guid.NewGuid();
        var voidRevId = Guid.NewGuid();
        var unlinkedUsageId = Guid.NewGuid();
        var unlinkedRevId = Guid.NewGuid();
        var nonEventOpId = Guid.NewGuid();
        var foreignUsageId = Guid.NewGuid();
        var foreignRevId = Guid.NewGuid();
        var otherSessionUsageId = Guid.NewGuid();
        var otherSessionRevId = Guid.NewGuid();
        var resId = Guid.NewGuid();

        session.Packages.RemoveAll(p => p.Id == package2Id);
        session.Packages.Single(p => p.Id == package1Id).CurrentAmount = 50m;
        session.Reservations.Add(
            new InventoryReservationRow
            {
                Id = resId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = planIngId,
                CanonicalIngredientId = canonicalHopId,
                RequiredAmount = 20m,
                FulfilledAmount = 20m,
                ReservedAmount = 0m,
                RequiredUnit = "g",
                Status = "Fulfilled",
                ConcurrencyVersion = 1L,
            }
        );

        // Target committed active usage (rev2 = 20g) with stale previous revision (rev1 = 99g)
        session.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = usageId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = planIngId,
                InventoryItemId = package1Id,
                CanonicalIngredientId = canonicalHopId,
                StockMode = "Tracked",
                CurrentRevisionId = currentRev2Id,
                ConcurrencyVersion = 2L,
            }
        );
        session.UsageRevisions.AddRange([
            new BrewUsageRevisionRow
            {
                Id = staleRev1Id,
                UserId = ownerId,
                UsageId = usageId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                OriginalName = "Cascade Stale",
                CanonicalAtUseId = canonicalHopId,
                Amount = 99m,
                Unit = "g",
                IsVoid = false,
            },
            new BrewUsageRevisionRow
            {
                Id = currentRev2Id,
                UserId = ownerId,
                UsageId = usageId,
                BrewSessionId = sessionId,
                RevisionNumber = 2,
                OperationId = Guid.NewGuid(),
                OriginalName = "Cascade Current",
                CanonicalAtUseId = canonicalHopId,
                Amount = 20m,
                Unit = "g",
                IsVoid = false,
            },
        ]);

        // Void usage (50g) must be ignored
        session.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = voidUsageId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = planIngId,
                InventoryItemId = package1Id,
                CanonicalIngredientId = canonicalHopId,
                StockMode = "Tracked",
                CurrentRevisionId = voidRevId,
                ConcurrencyVersion = 1L,
            }
        );
        session.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = voidRevId,
                UserId = ownerId,
                UsageId = voidUsageId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                OriginalName = "Cascade Void",
                CanonicalAtUseId = canonicalHopId,
                Amount = 50m,
                Unit = "g",
                IsVoid = true,
            }
        );

        // Unlinked usage (12g) with non-fulfillment extra event and zero-delta fulfillment event must stay unlinked
        session.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = unlinkedUsageId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = null,
                InventoryItemId = package1Id,
                CanonicalIngredientId = canonicalHopId,
                StockMode = "Tracked",
                CurrentRevisionId = unlinkedRevId,
                ConcurrencyVersion = 1L,
            }
        );
        session.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = unlinkedRevId,
                UserId = ownerId,
                UsageId = unlinkedUsageId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = nonEventOpId,
                OriginalName = "Cascade Unlinked",
                CanonicalAtUseId = canonicalHopId,
                Amount = 12m,
                Unit = "g",
                IsVoid = false,
            }
        );
        session.ReservationEvents.AddRange([
            new ReservationEventRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                ReservationId = resId,
                OperationId = nonEventOpId,
                ReservedDelta = -12m,
                FulfilledDelta = 12m,
                Reason = "ManualAdjustment",
                CreatedAt = baseNow,
            },
            new ReservationEventRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                ReservationId = resId,
                OperationId = nonEventOpId,
                ReservedDelta = 0m,
                FulfilledDelta = 0m,
                Reason = "SessionUsageFulfillment",
                CreatedAt = baseNow,
            },
        ]);

        // Unrelated owner usage (77g) must be ignored
        session.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = foreignUsageId,
                UserId = otherOwnerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = planIngId,
                InventoryItemId = package1Id,
                CanonicalIngredientId = canonicalHopId,
                StockMode = "Tracked",
                CurrentRevisionId = foreignRevId,
                ConcurrencyVersion = 1L,
            }
        );
        session.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = foreignRevId,
                UserId = otherOwnerId,
                UsageId = foreignUsageId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                OriginalName = "Foreign Hop",
                CanonicalAtUseId = canonicalHopId,
                Amount = 77m,
                Unit = "g",
                IsVoid = false,
            }
        );

        // Unrelated session usage (88g) must be ignored
        session.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = otherSessionUsageId,
                UserId = ownerId,
                BrewSessionId = otherSessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = planIngId,
                InventoryItemId = package1Id,
                CanonicalIngredientId = canonicalHopId,
                StockMode = "Tracked",
                CurrentRevisionId = otherSessionRevId,
                ConcurrencyVersion = 1L,
            }
        );
        session.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = otherSessionRevId,
                UserId = ownerId,
                UsageId = otherSessionUsageId,
                BrewSessionId = otherSessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                OriginalName = "Other Session Hop",
                CanonicalAtUseId = canonicalHopId,
                Amount = 88m,
                Unit = "g",
                IsVoid = false,
            }
        );

        // Fake limitation: UsageAutoRecalcTestSession serves EfUnitOfWork.GetTable<T>() from in-memory lists
        // rather than executing SQL against PostgreSQL. Attaching conflicting stale entities to the dummy EF
        // ChangeTracker verifies that the loader does not read dirty tracked instances from dbContext, not EF SQL translation.
        using var db = CreateDummyDbContext(baseNow);
        var dirtyUsage = new BrewIngredientUsageRow
        {
            Id = usageId,
            UserId = ownerId,
            BrewSessionId = sessionId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = Guid.NewGuid(),
            InventoryItemId = package1Id,
            CanonicalIngredientId = canonicalHopId,
            StockMode = "Tracked",
            CurrentRevisionId = currentRev2Id,
            ConcurrencyVersion = 99L,
        };
        var dirtyRev = new BrewUsageRevisionRow
        {
            Id = currentRev2Id,
            UserId = ownerId,
            UsageId = usageId,
            BrewSessionId = sessionId,
            RevisionNumber = 2,
            OperationId = Guid.NewGuid(),
            OriginalName = "Dirty Tracked Hop",
            CanonicalAtUseId = canonicalHopId,
            Amount = 999m,
            Unit = "g",
            IsVoid = false,
        };
        var dirtyReservation = new InventoryReservationRow
        {
            Id = resId,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = planIngId,
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 999m,
            FulfilledAmount = 999m,
            ReservedAmount = 0m,
            RequiredUnit = "g",
            Status = "Fulfilled",
            ConcurrencyVersion = 99L,
        };
        db.Attach(dirtyUsage).State = EntityState.Modified;
        db.Attach(dirtyRev).State = EntityState.Modified;
        db.Attach(dirtyReservation).State = EntityState.Modified;

        var repo = CreateRealRepo(session, dbOverride: db);

        var loaded = await repo.LoadEffectiveOwnTrackedUsagesAsync(
            ownerId,
            sessionId,
            planId,
            planRevisionId,
            "g"
        );
        Assert.True(loaded.IsSuccess, $"History load failed: {loaded.Error}");
        Assert.Equal(2, loaded.Value!.Facts.Count);

        var linkedFact = loaded.Value.Facts.Single(f => f.UsageId == usageId);
        Assert.Equal(planIngId, linkedFact.PlanIngredientId);
        Assert.Equal(20m, linkedFact.Amount);
        Assert.False(linkedFact.RecoveredFromLegacyEvent);

        var unlinkedFact = loaded.Value.Facts.Single(f => f.UsageId == unlinkedUsageId);
        Assert.Null(unlinkedFact.PlanIngredientId);
        Assert.Equal(12m, unlinkedFact.Amount);
        Assert.False(unlinkedFact.RecoveredFromLegacyEvent);

        Assert.DoesNotContain(
            loaded.Value.Facts,
            f =>
                f.UsageId is var id
                && (id == voidUsageId || id == foreignUsageId || id == otherSessionUsageId)
        );

        // Also confirm BuildUsageProjectionAsync reads committed lists (20m), ignoring dirty tracked 999m rows
        var proj = await repo.BuildUsageProjectionAsync(
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                SessionIsActive: true,
                Unit: "g",
                OperationKind: BrewSessionUsageWriteRepository
                    .BrewUsageProjectionOperationKind
                    .Correct,
                ExistingUsageId: usageId,
                ProposedPlanIngredientId: planIngId,
                ProposedAmount: 20m,
                PackageDeltas: []
            )
        );
        Assert.True(proj.IsSuccess, $"Projection failed: {proj.Error}");
        Assert.Equal(
            BrewSessionUsageProjection.UsageProjectionStatus.Valid,
            proj.Value!.Result.Status
        );
        Assert.Empty(proj.Value.Result.AllChanges);
        var line = Assert.Single(proj.Value.AffectedLines);
        Assert.Equal(planIngId, line.PlanIngredientId);
        Assert.Equal(20m, line.EffectiveUsageBefore);
        Assert.Equal(20m, line.EffectiveUsageAfter);
        var resEvidence = Assert.Single(proj.Value.Reservations);
        Assert.Equal(20m, resEvidence.RequiredAmount);
        Assert.Equal(20m, resEvidence.FulfilledAmount);
    }

    [Fact]
    public async Task History_loader_rejects_impossible_or_duplicate_rev1_fulfillment_events_and_accepts_partial_valid_fulfillment()
    {
        async Task<
            CommandResult<BrewSessionUsageWriteRepository.EffectiveTrackedUsageLoadResult>
        > RunWithEventsAsync(params (decimal FulfilledDelta, decimal ReservedDelta)[] eventDeltas)
        {
            var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
            var usageId = Guid.NewGuid();
            var revId = Guid.NewGuid();
            var opId = Guid.NewGuid();
            var resId = Guid.NewGuid();

            session.Usages.Add(
                new BrewIngredientUsageRow
                {
                    Id = usageId,
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevisionId,
                    PlanIngredientId = null,
                    InventoryItemId = package1Id,
                    CanonicalIngredientId = canonicalHopId,
                    StockMode = "Tracked",
                    CurrentRevisionId = revId,
                    ConcurrencyVersion = 1L,
                }
            );
            session.UsageRevisions.Add(
                new BrewUsageRevisionRow
                {
                    Id = revId,
                    UserId = ownerId,
                    UsageId = usageId,
                    BrewSessionId = sessionId,
                    RevisionNumber = 1,
                    OperationId = opId,
                    OriginalName = "Legacy Cascade 5g",
                    CanonicalAtUseId = canonicalHopId,
                    Amount = 5m,
                    Unit = "g",
                    IsVoid = false,
                }
            );
            session.Reservations.Add(
                new InventoryReservationRow
                {
                    Id = resId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevisionId,
                    PlanIngredientId = planIngId,
                    CanonicalIngredientId = canonicalHopId,
                    RequiredAmount = 20m,
                    FulfilledAmount = 3m,
                    ReservedAmount = 17m,
                    RequiredUnit = "g",
                    Status = "Active",
                    ConcurrencyVersion = 1L,
                }
            );

            foreach (var (fulfilledDelta, reservedDelta) in eventDeltas)
            {
                session.ReservationEvents.Add(
                    new ReservationEventRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        ReservationId = resId,
                        OperationId = opId,
                        ReservedDelta = reservedDelta,
                        FulfilledDelta = fulfilledDelta,
                        Reason = "SessionUsageFulfillment",
                        CreatedAt = baseNow,
                    }
                );
            }

            using var db = CreateDummyDbContext(baseNow);
            var repo = CreateRealRepo(session, dbOverride: db);
            return await repo.LoadEffectiveOwnTrackedUsagesAsync(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                "g"
            );
        }

        // 1. Single +6g fulfillment on 5g usage -> InvalidData
        var exceedsUsage = await RunWithEventsAsync((6m, -6m));
        Assert.False(exceedsUsage.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, exceedsUsage.Error!.Kind);
        Assert.Equal("PlanIngredientId", exceedsUsage.Error.Field);

        // 2. Two +4g fulfillment events on same reservation for 5g usage -> InvalidData
        var duplicateSameReservation = await RunWithEventsAsync((4m, -4m), (4m, -4m));
        Assert.False(duplicateSameReservation.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, duplicateSameReservation.Error!.Kind);
        Assert.Equal("PlanIngredientId", duplicateSameReservation.Error.Field);

        // 3. Contradictory ReservedDelta (positive or releasing more than fulfilled) -> InvalidData
        var overReleasedReserve = await RunWithEventsAsync((3m, -4m));
        Assert.False(overReleasedReserve.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, overReleasedReserve.Error!.Kind);

        var positiveReserveDelta = await RunWithEventsAsync((3m, 1m));
        Assert.False(positiveReserveDelta.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, positiveReserveDelta.Error!.Kind);

        // 4. Valid +3g fulfillment on 5g usage (2g excess over plan) -> recovers planIngId
        var validPartial = await RunWithEventsAsync((3m, -3m));
        Assert.True(validPartial.IsSuccess, $"Valid +3g recovery failed: {validPartial.Error}");
        var fact = Assert.Single(validPartial.Value!.Facts);
        Assert.Equal(planIngId, fact.PlanIngredientId);
        Assert.True(fact.RecoveredFromLegacyEvent);
        Assert.Equal(5m, fact.Amount);
    }
}
