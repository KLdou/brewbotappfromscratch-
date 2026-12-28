using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed partial class BrewSessionUsageAutoRecalculationTests
{
    [Fact]
    public async Task Apply_projection_stages_100g_30g_and_70g_examples_with_exact_events_impacts_and_single_batch()
    {
        // --- 100g example: 30g usage => 20 own fulfilled, 10 cut from future plan ---
        var (session30, futurePlanId30, futureRevId30, line2Id30, futureLineId30) =
            Create100gDecisionSession();
        var counter30 = new CountingUnitOfWorkSession(session30);
        using var db30 = CreateDummyDbContext(baseNow);
        var repo30 = CreateCountingRepo(counter30, db30);
        var op30 = Guid.NewGuid();
        var applyTime = new DateTimeOffset(2026, 12, 23, 18, 0, 0, TimeSpan.Zero);

        var proj30 = await repo30.BuildUsageProjectionAsync(
            new BrewSessionUsageWriteRepository.BrewUsageProjectionRequest(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                SessionIsActive: true,
                Unit: "g",
                OperationKind: BrewSessionUsageWriteRepository
                    .BrewUsageProjectionOperationKind
                    .Record,
                ExistingUsageId: null,
                ProposedPlanIngredientId: planIngId,
                ProposedAmount: 30m,
                PackageDeltas: [new(package1Id, -30m)]
            )
        );
        Assert.True(proj30.IsSuccess, $"proj30 failed: {proj30.Error}");
        Assert.Equal(
            BrewSessionUsageProjection.UsageProjectionStatus.Valid,
            proj30.Value!.Result.Status
        );

        var ownRes30 = session30.Reservations.Single(r => r.PlanIngredientId == planIngId);
        var sibRes30 = session30.Reservations.Single(r => r.PlanIngredientId == line2Id30);
        var futRes30 = session30.Reservations.Single(r => r.PlanIngredientId == futureLineId30);

        counter30.ResetCounts();
        var apply30 = await repo30.ApplyProjectedReservationEffectsAsync(
            ownerId,
            op30,
            proj30.Value,
            applyTime
        );
        Assert.True(apply30.IsSuccess, $"apply30 failed: {apply30.Error}");
        Assert.Equal(1, counter30.ReservationQueryCount);
        Assert.Equal(2, apply30.Value!.UpdatedReservationCount);
        Assert.Equal(2, apply30.Value.AddedEventCount);
        Assert.Equal(1, apply30.Value.AddedPlanImpactCount);
        Assert.Equal(0, session30.FlushCount);
        Assert.Equal(0, session30.CommitCount);

        // Own reservation updated + version advanced once + UpdatedAt stamped
        Assert.Equal(20m, ownRes30.FulfilledAmount);
        Assert.Equal(0m, ownRes30.ReservedAmount);
        Assert.Equal("Fulfilled", ownRes30.Status);
        Assert.Equal(5L, ownRes30.ConcurrencyVersion);
        Assert.Equal(applyTime, ownRes30.UpdatedAt);

        // Untouched sibling reservation NOT mutated
        Assert.Equal(0m, sibRes30.FulfilledAmount);
        Assert.Equal(40m, sibRes30.ReservedAmount);
        Assert.Equal("Active", sibRes30.Status);
        Assert.Equal(5L, sibRes30.ConcurrencyVersion);
        Assert.NotEqual(applyTime, sibRes30.UpdatedAt);

        // Future reservation reduced by 10 + version advanced once
        Assert.Equal(0m, futRes30.FulfilledAmount);
        Assert.Equal(30m, futRes30.ReservedAmount);
        Assert.Equal("Active", futRes30.Status);
        Assert.Equal(7L, futRes30.ConcurrencyVersion);
        Assert.Equal(applyTime, futRes30.UpdatedAt);

        // Events & impacts exact match
        Assert.Equal(2, session30.ReservationEvents.Count);
        Assert.Equal(2, session30.ReservationEvents.Select(e => e.Id).Distinct().Count());
        var ownEv30 = session30.ReservationEvents.Single(e => e.ReservationId == ownRes30.Id);
        Assert.Equal(ownerId, ownEv30.UserId);
        Assert.Equal(op30, ownEv30.OperationId);
        Assert.Equal(20m, ownEv30.FulfilledDelta);
        Assert.Equal(-20m, ownEv30.ReservedDelta);
        Assert.Equal("SessionUsageFulfillment", ownEv30.Reason);
        Assert.Equal(applyTime, ownEv30.CreatedAt);

        var futEv30 = session30.ReservationEvents.Single(e => e.ReservationId == futRes30.Id);
        Assert.Equal(0m, futEv30.FulfilledDelta);
        Assert.Equal(-10m, futEv30.ReservedDelta);
        Assert.Equal("CrossPlanSessionUsageImpact", futEv30.Reason);

        var imp30 = Assert.Single(session30.PlanImpacts);
        Assert.Equal(ownerId, imp30.UserId);
        Assert.Equal(op30, imp30.OperationId);
        Assert.Equal(futRes30.Id, imp30.ReservationId);
        Assert.Equal(10m, imp30.ReservedReduction);
        Assert.Equal(10m, imp30.ResultingDeficit);
        Assert.Equal(applyTime, imp30.CreatedAt);

        // --- 100g example: 70g usage => 20 own, 40 future, 10 sibling ---
        var (session70, _, _, line2Id70, futureLineId70) = Create100gDecisionSession();
        var counter70 = new CountingUnitOfWorkSession(session70);
        using var db70 = CreateDummyDbContext(baseNow);
        var repo70 = CreateCountingRepo(counter70, db70);
        var op70 = Guid.NewGuid();

        var proj70 = await repo70.BuildUsageProjectionAsync(
            new BrewSessionUsageWriteRepository.BrewUsageProjectionRequest(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                SessionIsActive: true,
                Unit: "g",
                OperationKind: BrewSessionUsageWriteRepository
                    .BrewUsageProjectionOperationKind
                    .Record,
                ExistingUsageId: null,
                ProposedPlanIngredientId: planIngId,
                ProposedAmount: 70m,
                PackageDeltas: [new(package1Id, -70m)]
            )
        );
        Assert.True(proj70.IsSuccess, $"proj70 failed: {proj70.Error}");
        Assert.Equal(
            BrewSessionUsageProjection.UsageProjectionStatus.Valid,
            proj70.Value!.Result.Status
        );

        var ownRes70 = session70.Reservations.Single(r => r.PlanIngredientId == planIngId);
        var sibRes70 = session70.Reservations.Single(r => r.PlanIngredientId == line2Id70);
        var futRes70 = session70.Reservations.Single(r => r.PlanIngredientId == futureLineId70);

        counter70.ResetCounts();
        var apply70 = await repo70.ApplyProjectedReservationEffectsAsync(
            ownerId,
            op70,
            proj70.Value,
            applyTime
        );
        Assert.True(apply70.IsSuccess, $"apply70 failed: {apply70.Error}");
        Assert.Equal(1, counter70.ReservationQueryCount);
        Assert.Equal(3, apply70.Value!.UpdatedReservationCount);
        Assert.Equal(3, apply70.Value.AddedEventCount);
        Assert.Equal(2, apply70.Value.AddedPlanImpactCount);
        Assert.Equal(0, session70.FlushCount);
        Assert.Equal(0, session70.CommitCount);

        Assert.Equal(20m, ownRes70.FulfilledAmount);
        Assert.Equal(0m, ownRes70.ReservedAmount);
        Assert.Equal("Fulfilled", ownRes70.Status);
        Assert.Equal(5L, ownRes70.ConcurrencyVersion);

        Assert.Equal(0m, futRes70.FulfilledAmount);
        Assert.Equal(0m, futRes70.ReservedAmount);
        Assert.Equal("Active", futRes70.Status);
        Assert.Equal(7L, futRes70.ConcurrencyVersion);

        Assert.Equal(0m, sibRes70.FulfilledAmount);
        Assert.Equal(30m, sibRes70.ReservedAmount);
        Assert.Equal("Active", sibRes70.Status);
        Assert.Equal(6L, sibRes70.ConcurrencyVersion);

        // No impact row for pure own fulfillment; one each for future and sibling
        Assert.DoesNotContain(session70.PlanImpacts, i => i.ReservationId == ownRes70.Id);
        Assert.Equal(2, session70.PlanImpacts.Count);
        Assert.Equal(2, session70.PlanImpacts.Select(i => i.Id).Distinct().Count());
        var futImp70 = session70.PlanImpacts.Single(i => i.ReservationId == futRes70.Id);
        Assert.Equal(40m, futImp70.ReservedReduction);
        Assert.Equal(40m, futImp70.ResultingDeficit);
        var sibImp70 = session70.PlanImpacts.Single(i => i.ReservationId == sibRes70.Id);
        Assert.Equal(10m, sibImp70.ReservedReduction);
        Assert.Equal(10m, sibImp70.ResultingDeficit);

        // Package stock itself untouched by ApplyProjectedReservationEffectsAsync
        Assert.Equal(100m, session70.Packages.Single(p => p.Id == package1Id).CurrentAmount);
        Assert.Equal(3L, session70.Packages.Single(p => p.Id == package1Id).ConcurrencyVersion);

        // Suppress unused tuple element warning cleanly
        Assert.NotEqual(Guid.Empty, futurePlanId30);
        Assert.NotEqual(Guid.Empty, futureRevId30);
    }

    [Fact]
    public async Task Apply_projection_handles_overuse_reversal_partial_capacity_prior_shortage_and_combined_own_plus_sibling()
    {
        var applyTime = new DateTimeOffset(2026, 12, 23, 18, 5, 0, TimeSpan.Zero);

        // 1. Overuse reversal restoring only available capacity (own line 20 -> 10, zero physical return, only 4g free)
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        var line2Id = Guid.Parse("99999999-9999-9999-9999-999999999922");
        var usageId = Guid.NewGuid();
        var revId = Guid.NewGuid();
        session.Packages.RemoveAll(p => p.Id == package2Id);
        session.Packages.Single(p => p.Id == package1Id).CurrentAmount = 34m;

        var ownRes = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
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
            ConcurrencyVersion = 2L,
        };
        var sibRes = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = line2Id,
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 35m, // prior shortage of 5m (30 reserved out of 35 required)
            FulfilledAmount = 0m,
            ReservedAmount = 30m,
            RequiredUnit = "g",
            Status = "Active",
            ConcurrencyVersion = 3L,
        };
        session.Reservations.AddRange([ownRes, sibRes]);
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
                OperationId = Guid.NewGuid(),
                OriginalName = "Cascade",
                CanonicalAtUseId = canonicalHopId,
                Amount = 20m,
                Unit = "g",
                IsVoid = false,
            }
        );

        var counter = new CountingUnitOfWorkSession(session);
        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateCountingRepo(counter, db);

        var revProj = await repo.BuildUsageProjectionAsync(
            new BrewSessionUsageWriteRepository.BrewUsageProjectionRequest(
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
                ProposedAmount: 10m,
                PackageDeltas: [new(package1Id, 0m)]
            )
        );
        Assert.True(revProj.IsSuccess, $"revProj failed: {revProj.Error}");
        Assert.Equal(
            BrewSessionUsageProjection.UsageProjectionStatus.Valid,
            revProj.Value!.Result.Status
        );

        var revApply = await repo.ApplyProjectedReservationEffectsAsync(
            ownerId,
            Guid.NewGuid(),
            revProj.Value,
            applyTime
        );
        Assert.True(revApply.IsSuccess, $"revApply failed: {revApply.Error}");
        Assert.Equal(10m, ownRes.FulfilledAmount);
        Assert.Equal(4m, ownRes.ReservedAmount); // only 4g free capacity restored
        Assert.Equal("Active", ownRes.Status);
        Assert.Equal(3L, ownRes.ConcurrencyVersion);
        Assert.Equal(3L, sibRes.ConcurrencyVersion); // untouched
        Assert.Empty(session.PlanImpacts); // pure own reversal emits no impact row

        // 2. Combined own fulfillment + sibling reduction on the same reservation + repeated cuts aggregated into ONE impact row
        // Start state: Required=20, Fulfilled=0, Reserved=15 (prior shortage=5).
        // Transition 1 (OwnFulfillment): Fulfilled 0->5, Reserved 15->10, Status Active->Active
        // Transition 2 (SiblingReduction, Package): Reserved 10->6, Deficit 9
        // Transition 3 (SiblingReduction, CanonicalPool): Reserved 6->2, Deficit 13 (final)
        var comboRes = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = Guid.Parse("99999999-9999-9999-9999-999999999933"),
            CanonicalIngredientId = canonicalHopId,
            InventoryItemId = package1Id,
            RequiredAmount = 20m,
            FulfilledAmount = 0m,
            ReservedAmount = 15m,
            RequiredUnit = "g",
            Status = "Active",
            ConcurrencyVersion = 10L,
        };
        session.Reservations.Add(comboRes);

        var comboEvidence = new BrewSessionUsageWriteRepository.BrewUsageProjectionEvidence(
            sessionId,
            planId,
            planRevisionId,
            SessionIsActive: true,
            Unit: "g",
            Packages: [],
            Reservations:
            [
                new(
                    comboRes.Id,
                    comboRes.BrewPlanId,
                    comboRes.PlanRevisionId,
                    comboRes.PlanIngredientId,
                    comboRes.CanonicalIngredientId,
                    comboRes.InventoryItemId,
                    comboRes.RequiredUnit,
                    comboRes.RequiredAmount,
                    comboRes.FulfilledAmount,
                    comboRes.ReservedAmount,
                    comboRes.Status,
                    comboRes.ConcurrencyVersion,
                    ScheduledAt: null,
                    ScheduledOn: null,
                    PlanName: null
                ),
            ],
            AffectedLines: [],
            Result: CreateComboProjectionResult(comboRes),
            LegacyNotes: []
        );

        var comboOp = Guid.NewGuid();
        counter.ResetCounts();
        var comboApply = await repo.ApplyProjectedReservationEffectsAsync(
            ownerId,
            comboOp,
            comboEvidence,
            applyTime
        );
        Assert.True(comboApply.IsSuccess, $"comboApply failed: {comboApply.Error}");
        Assert.Equal(1, counter.ReservationQueryCount);
        Assert.Equal(1, comboApply.Value!.UpdatedReservationCount);
        Assert.Equal(3, comboApply.Value.AddedEventCount);
        Assert.Equal(1, comboApply.Value.AddedPlanImpactCount);

        // Concurrency version advanced ONCE for the affected reservation despite 3 transitions
        Assert.Equal(11L, comboRes.ConcurrencyVersion);
        Assert.Equal(5m, comboRes.FulfilledAmount);
        Assert.Equal(2m, comboRes.ReservedAmount);
        Assert.Equal("Active", comboRes.Status);
        Assert.Equal(11L, comboApply.Value.NextReservationConcurrencyVersions[comboRes.Id]);

        var comboImpact = Assert.Single(session.PlanImpacts);
        Assert.Equal(comboOp, comboImpact.OperationId);
        Assert.Equal(comboRes.Id, comboImpact.ReservationId);
        Assert.Equal(8m, comboImpact.ReservedReduction); // 4 + 4 aggregated
        Assert.Equal(13m, comboImpact.ResultingDeficit); // 20 - 5 - 2 final deficit (includes prior 5 shortage)

        // 3. Net-zero reserved balance across 2 actual transitions (OwnFulfillmentReversal +5 then SiblingReduction -5) still advances version once
        var netZeroRes = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = Guid.Parse("99999999-9999-9999-9999-999999999944"),
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 10m,
            FulfilledAmount = 10m,
            ReservedAmount = 0m,
            RequiredUnit = "g",
            Status = "Fulfilled",
            ConcurrencyVersion = 7L,
        };
        session.Reservations.Add(netZeroRes);
        var netZeroEvidence = new BrewSessionUsageWriteRepository.BrewUsageProjectionEvidence(
            sessionId,
            planId,
            planRevisionId,
            SessionIsActive: true,
            Unit: "g",
            Packages: [],
            Reservations:
            [
                new(
                    netZeroRes.Id,
                    netZeroRes.BrewPlanId,
                    netZeroRes.PlanRevisionId,
                    netZeroRes.PlanIngredientId,
                    netZeroRes.CanonicalIngredientId,
                    netZeroRes.InventoryItemId,
                    netZeroRes.RequiredUnit,
                    netZeroRes.RequiredAmount,
                    netZeroRes.FulfilledAmount,
                    netZeroRes.ReservedAmount,
                    netZeroRes.Status,
                    netZeroRes.ConcurrencyVersion,
                    ScheduledAt: null,
                    ScheduledOn: null,
                    PlanName: null
                ),
            ],
            AffectedLines: [],
            Result: CreateNetZeroTransitionResult(netZeroRes),
            LegacyNotes: []
        );
        var netZeroApply = await repo.ApplyProjectedReservationEffectsAsync(
            ownerId,
            Guid.NewGuid(),
            netZeroEvidence,
            applyTime
        );
        Assert.True(netZeroApply.IsSuccess, $"netZeroApply failed: {netZeroApply.Error}");
        Assert.Equal(8L, netZeroRes.ConcurrencyVersion);
        Assert.Equal(5m, netZeroRes.FulfilledAmount);
        Assert.Equal(0m, netZeroRes.ReservedAmount);
        Assert.Equal("Active", netZeroRes.Status);
        var nzImpact = session.PlanImpacts.Single(i => i.ReservationId == netZeroRes.Id);
        Assert.Equal(5m, nzImpact.ReservedReduction);
        Assert.Equal(5m, nzImpact.ResultingDeficit);
    }

    [Fact]
    public async Task Apply_projection_is_noop_when_empty_and_rejects_invalid_clarification_stale_dirty_foreign_or_missing_last_row_atomically()
    {
        var applyTime = new DateTimeOffset(2026, 12, 23, 18, 10, 0, TimeSpan.Zero);
        var (session, _, _, line2Id, futureLineId) = Create100gDecisionSession();
        var counter = new CountingUnitOfWorkSession(session);
        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateCountingRepo(counter, db);

        var ownRes = session.Reservations.Single(r => r.PlanIngredientId == planIngId);
        var sibRes = session.Reservations.Single(r => r.PlanIngredientId == line2Id);
        var futRes = session.Reservations.Single(r => r.PlanIngredientId == futureLineId);

        // 1. No-op valid projection: 0 reservation queries, 0 staged rows
        var noOpEv = new BrewSessionUsageWriteRepository.BrewUsageProjectionEvidence(
            sessionId,
            planId,
            planRevisionId,
            SessionIsActive: true,
            Unit: "g",
            Packages: [],
            Reservations: [],
            AffectedLines: [],
            Result: new BrewSessionUsageProjection.UsageProjectionResult(
                BrewSessionUsageProjection.UsageProjectionStatus.Valid,
                null,
                null,
                [],
                [],
                [],
                [],
                null,
                false,
                false
            ),
            LegacyNotes: []
        );
        counter.ResetCounts();
        var noOpRes = await repo.ApplyProjectedReservationEffectsAsync(
            ownerId,
            Guid.NewGuid(),
            noOpEv,
            applyTime
        );
        Assert.True(noOpRes.IsSuccess);
        Assert.Equal(0, counter.ReservationQueryCount);
        Assert.Equal(0, noOpRes.Value!.UpdatedReservationCount);
        Assert.Empty(session.ReservationEvents);
        Assert.Empty(session.PlanImpacts);

        // 2. Reject Invalid and NeedsTargetPlanClarification
        var invalidEv = noOpEv with
        {
            Result = noOpEv.Result with
            {
                Status = BrewSessionUsageProjection.UsageProjectionStatus.Invalid,
                ErrorCode = "Broken",
            },
        };
        var invalidRes = await repo.ApplyProjectedReservationEffectsAsync(
            ownerId,
            Guid.NewGuid(),
            invalidEv,
            applyTime
        );
        Assert.False(invalidRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, invalidRes.Error!.Kind);

        var clarEv = noOpEv with
        {
            Result = noOpEv.Result with
            {
                Status = BrewSessionUsageProjection
                    .UsageProjectionStatus
                    .NeedsTargetPlanClarification,
                Clarification = new BrewSessionUsageProjection.TargetPlanClarification(
                    new BrewSessionUsageProjection.ReservationPoolKey(
                        BrewSessionUsageProjection.UsageReservationPoolScope.CanonicalPool,
                        canonicalHopId,
                        "g"
                    ),
                    10m,
                    [futRes.BrewPlanId],
                    [],
                    false
                ),
            },
        };
        var clarRes = await repo.ApplyProjectedReservationEffectsAsync(
            ownerId,
            Guid.NewGuid(),
            clarEv,
            applyTime
        );
        Assert.False(clarRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, clarRes.Error!.Kind);

        // Build valid 70g projection touching ownRes, futRes, sibRes (3 rows)
        var proj70 = await repo.BuildUsageProjectionAsync(
            new BrewSessionUsageWriteRepository.BrewUsageProjectionRequest(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                SessionIsActive: true,
                Unit: "g",
                OperationKind: BrewSessionUsageWriteRepository
                    .BrewUsageProjectionOperationKind
                    .Record,
                ExistingUsageId: null,
                ProposedPlanIngredientId: planIngId,
                ProposedAmount: 70m,
                PackageDeltas: [new(package1Id, -70m)]
            )
        );
        Assert.True(proj70.IsSuccess);
        var valid70 = proj70.Value!;

        // 3. Stale LAST row (sibling concurrency version changed) => Conflict, zero mutations across ALL 3 rows
        sibRes.ConcurrencyVersion = 99L;
        var staleLast = await repo.ApplyProjectedReservationEffectsAsync(
            ownerId,
            Guid.NewGuid(),
            valid70,
            applyTime
        );
        Assert.False(staleLast.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, staleLast.Error!.Kind);
        Assert.Equal(0m, ownRes.FulfilledAmount);
        Assert.Equal(4L, ownRes.ConcurrencyVersion);
        Assert.Equal(40m, futRes.ReservedAmount);
        Assert.Equal(6L, futRes.ConcurrencyVersion);
        Assert.Equal(40m, sibRes.ReservedAmount);
        Assert.Equal(99L, sibRes.ConcurrencyVersion);
        Assert.Empty(session.ReservationEvents);
        Assert.Empty(session.PlanImpacts);
        sibRes.ConcurrencyVersion = 5L;

        // 4. Foreign-owner LAST row => Conflict, zero mutations
        sibRes.UserId = otherOwnerId;
        var foreignLast = await repo.ApplyProjectedReservationEffectsAsync(
            ownerId,
            Guid.NewGuid(),
            valid70,
            applyTime
        );
        Assert.False(foreignLast.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, foreignLast.Error!.Kind);
        Assert.Equal(0m, ownRes.FulfilledAmount);
        Assert.Empty(session.ReservationEvents);
        Assert.Empty(session.PlanImpacts);
        sibRes.UserId = ownerId;

        // 5. Missing LAST row => Conflict, zero mutations
        session.Reservations.Remove(sibRes);
        var missingLast = await repo.ApplyProjectedReservationEffectsAsync(
            ownerId,
            Guid.NewGuid(),
            valid70,
            applyTime
        );
        Assert.False(missingLast.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, missingLast.Error!.Kind);
        Assert.Equal(0m, ownRes.FulfilledAmount);
        Assert.Empty(session.ReservationEvents);
        Assert.Empty(session.PlanImpacts);
        session.Reservations.Add(sibRes);

        // 6. Long.MaxValue concurrency version overflow => Conflict, zero mutations
        sibRes.ConcurrencyVersion = long.MaxValue;
        var maxVerProj = valid70 with
        {
            Reservations = valid70
                .Reservations.Select(r =>
                    r.ReservationId == sibRes.Id ? r with { ConcurrencyVersion = long.MaxValue } : r
                )
                .ToArray(),
        };
        var overflowRes = await repo.ApplyProjectedReservationEffectsAsync(
            ownerId,
            Guid.NewGuid(),
            maxVerProj,
            applyTime
        );
        Assert.False(overflowRes.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, overflowRes.Error!.Kind);
        Assert.Empty(session.ReservationEvents);
        sibRes.ConcurrencyVersion = 5L;

        // 7. Dirty/stale tracked entity in EF ChangeTracker (with unrelated entry left attached!) => Conflict, unrelated NOT detached
        using var dirtyDb = CreateDummyDbContext(baseNow);
        var unrelatedRow = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = Guid.NewGuid(),
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 5m,
            FulfilledAmount = 0m,
            ReservedAmount = 5m,
            RequiredUnit = "g",
            Status = "Active",
            ConcurrencyVersion = 1L,
        };
        dirtyDb.Attach(unrelatedRow);
        var staleTrackedSib = new InventoryReservationRow
        {
            Id = sibRes.Id,
            UserId = sibRes.UserId,
            BrewPlanId = sibRes.BrewPlanId,
            PlanRevisionId = sibRes.PlanRevisionId,
            PlanIngredientId = sibRes.PlanIngredientId,
            CanonicalIngredientId = sibRes.CanonicalIngredientId,
            InventoryItemId = sibRes.InventoryItemId,
            RequiredAmount = sibRes.RequiredAmount,
            FulfilledAmount = sibRes.FulfilledAmount,
            ReservedAmount = 999m, // stale/dirty
            RequiredUnit = sibRes.RequiredUnit,
            Status = sibRes.Status,
            ConcurrencyVersion = sibRes.ConcurrencyVersion,
        };
        dirtyDb.Attach(staleTrackedSib).State = EntityState.Modified;

        var dirtyRepo = CreateCountingRepo(counter, dirtyDb);
        var dirtyRes = await dirtyRepo.ApplyProjectedReservationEffectsAsync(
            ownerId,
            Guid.NewGuid(),
            valid70,
            applyTime
        );
        Assert.False(dirtyRes.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, dirtyRes.Error!.Kind);
        Assert.Equal(EntityState.Unchanged, dirtyDb.Entry(unrelatedRow).State);
        Assert.Equal(999m, staleTrackedSib.ReservedAmount); // not overwritten
        Assert.Equal(0m, ownRes.FulfilledAmount);
        Assert.Empty(session.ReservationEvents);
        Assert.Empty(session.PlanImpacts);

        // 8. Unchanged tracked entity matching stale evidence while fresh DB snapshot moved forward => Conflict via AsNoTracking bypass
        using var staleIdentityDb = CreateDummyDbContext(baseNow);
        var unchangedStaleSib = new InventoryReservationRow
        {
            Id = sibRes.Id,
            UserId = sibRes.UserId,
            BrewPlanId = sibRes.BrewPlanId,
            PlanRevisionId = sibRes.PlanRevisionId,
            PlanIngredientId = sibRes.PlanIngredientId,
            CanonicalIngredientId = sibRes.CanonicalIngredientId,
            InventoryItemId = sibRes.InventoryItemId,
            RequiredAmount = sibRes.RequiredAmount,
            FulfilledAmount = sibRes.FulfilledAmount,
            ReservedAmount = sibRes.ReservedAmount,
            RequiredUnit = sibRes.RequiredUnit,
            Status = sibRes.Status,
            ConcurrencyVersion = sibRes.ConcurrencyVersion,
        };
        staleIdentityDb.Attach(unchangedStaleSib);
        sibRes.ConcurrencyVersion = 77L; // fresh DB moved forward while identity map stayed at 5L
        var staleIdentityRepo = CreateCountingRepo(counter, staleIdentityDb);
        counter.ResetCounts();
        var staleIdentityRes = await staleIdentityRepo.ApplyProjectedReservationEffectsAsync(
            ownerId,
            Guid.NewGuid(),
            valid70,
            applyTime
        );
        Assert.False(staleIdentityRes.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, staleIdentityRes.Error!.Kind);
        Assert.Equal(1, counter.ReservationQueryCount); // single AsNoTracking batch detected DB drift
        Assert.Equal(0m, ownRes.FulfilledAmount);
        Assert.Empty(session.ReservationEvents);
        Assert.Empty(session.PlanImpacts);
        sibRes.ConcurrencyVersion = 5L;
    }

    private (
        UsageAutoRecalcTestSession Session,
        Guid FuturePlanId,
        Guid FutureRevId,
        Guid Line2Id,
        Guid FutureLineId
    ) Create100gDecisionSession()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        var line2Id = Guid.Parse("99999999-9999-9999-9999-999999999922");
        var futurePlanId = Guid.Parse("77777777-7777-7777-7777-777777777755");
        var futureRevId = Guid.Parse("77777777-7777-7777-7777-777777777756");
        var futureLineId = Guid.Parse("99999999-9999-9999-9999-999999999955");

        session.Packages.RemoveAll(p => p.Id == package2Id);
        session.Packages.Single(p => p.Id == package1Id).CurrentAmount = 100m;
        session.Packages.Single(p => p.Id == package1Id).ConcurrencyVersion = 3L;
        session.Plans.Add(
            new BrewPlanRow
            {
                Id = futurePlanId,
                UserId = ownerId,
                CurrentRevisionId = futureRevId,
                ScheduledAt = baseNow.AddDays(10),
                ScheduledOn = DateOnly.FromDateTime(baseNow.AddDays(10).UtcDateTime),
                Status = "Planned",
            }
        );
        session.PlanRevisions.Add(
            new BrewPlanRevisionRow
            {
                Id = futureRevId,
                UserId = ownerId,
                BrewPlanId = futurePlanId,
                RevisionNumber = 1,
                NameSnapshot = "Future Brew",
            }
        );
        session.Reservations.AddRange([
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = planIngId,
                CanonicalIngredientId = canonicalHopId,
                RequiredAmount = 20m,
                FulfilledAmount = 0m,
                ReservedAmount = 20m,
                RequiredUnit = "g",
                Status = "Active",
                ConcurrencyVersion = 4L,
                UpdatedAt = baseNow,
            },
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = line2Id,
                CanonicalIngredientId = canonicalHopId,
                RequiredAmount = 40m,
                FulfilledAmount = 0m,
                ReservedAmount = 40m,
                RequiredUnit = "g",
                Status = "Active",
                ConcurrencyVersion = 5L,
                UpdatedAt = baseNow,
            },
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = futurePlanId,
                PlanRevisionId = futureRevId,
                PlanIngredientId = futureLineId,
                CanonicalIngredientId = canonicalHopId,
                RequiredAmount = 40m,
                FulfilledAmount = 0m,
                ReservedAmount = 40m,
                RequiredUnit = "g",
                Status = "Active",
                ConcurrencyVersion = 6L,
                UpdatedAt = baseNow,
            },
        ]);

        return (session, futurePlanId, futureRevId, line2Id, futureLineId);
    }

    private static BrewSessionUsageWriteRepository CreateCountingRepo(
        CountingUnitOfWorkSession session,
        BrewBotDbContext db
    )
    {
        var clock = new FixedTimeProvider(baseNow);
        var uow = new EfUnitOfWork(session, clock);
        session.Inner.TrackedContext = db;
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
        var recalc = new BrewActualResultAutoRecalculator(uow, db, writer);
        return new BrewSessionUsageWriteRepository(uow, db, recalc, clock);
    }

    private static BrewSessionUsageProjection.UsageProjectionResult CreateComboProjectionResult(
        InventoryReservationRow r
    )
    {
        var own = new BrewSessionUsageProjection.ReservationChange(
            r.Id,
            r.BrewPlanId,
            r.PlanIngredientId,
            null,
            null,
            null,
            BrewSessionUsageProjection.UsageReservationChangeKind.OwnFulfillment,
            null,
            0m,
            5m,
            5m,
            15m,
            10m,
            -5m,
            5m,
            "Active",
            "Active",
            "SessionUsageFulfillment"
        );
        var cut1 = new BrewSessionUsageProjection.ReservationChange(
            r.Id,
            r.BrewPlanId,
            r.PlanIngredientId,
            null,
            null,
            null,
            BrewSessionUsageProjection.UsageReservationChangeKind.SiblingReduction,
            BrewSessionUsageProjection.UsageReservationPoolScope.Package,
            5m,
            5m,
            0m,
            10m,
            6m,
            -4m,
            9m,
            "Active",
            "Active",
            "SiblingReservationPoolImpact"
        );
        var cut2 = new BrewSessionUsageProjection.ReservationChange(
            r.Id,
            r.BrewPlanId,
            r.PlanIngredientId,
            null,
            null,
            null,
            BrewSessionUsageProjection.UsageReservationChangeKind.SiblingReduction,
            BrewSessionUsageProjection.UsageReservationPoolScope.CanonicalPool,
            5m,
            5m,
            0m,
            6m,
            2m,
            -4m,
            13m,
            "Active",
            "Active",
            "SiblingReservationPoolImpact"
        );
        return new BrewSessionUsageProjection.UsageProjectionResult(
            BrewSessionUsageProjection.UsageProjectionStatus.Valid,
            null,
            null,
            [own],
            [],
            [cut1, cut2],
            [own, cut1, cut2],
            null,
            false,
            true
        );
    }

    private static BrewSessionUsageProjection.UsageProjectionResult CreateNetZeroTransitionResult(
        InventoryReservationRow r
    )
    {
        var own = new BrewSessionUsageProjection.ReservationChange(
            r.Id,
            r.BrewPlanId,
            r.PlanIngredientId,
            null,
            null,
            null,
            BrewSessionUsageProjection.UsageReservationChangeKind.OwnFulfillmentReversal,
            null,
            10m,
            5m,
            -5m,
            0m,
            5m,
            5m,
            0m,
            "Fulfilled",
            "Active",
            "SessionUsageCorrectionReversal"
        );
        var cut = new BrewSessionUsageProjection.ReservationChange(
            r.Id,
            r.BrewPlanId,
            r.PlanIngredientId,
            null,
            null,
            null,
            BrewSessionUsageProjection.UsageReservationChangeKind.SiblingReduction,
            BrewSessionUsageProjection.UsageReservationPoolScope.CanonicalPool,
            5m,
            5m,
            0m,
            5m,
            0m,
            -5m,
            5m,
            "Active",
            "Active",
            "SiblingReservationPoolImpact"
        );
        return new BrewSessionUsageProjection.UsageProjectionResult(
            BrewSessionUsageProjection.UsageProjectionStatus.Valid,
            null,
            null,
            [own],
            [],
            [cut],
            [own, cut],
            null,
            false,
            true
        );
    }

    [Fact]
    public async Task Apply_projection_applies_OwnReservationReduction_with_single_version_bump_and_rejects_malformed_inputs()
    {
        var applyTime = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
        var (session, _, _, _, futureLineId) = Create100gDecisionSession();
        var counter = new CountingUnitOfWorkSession(session);
        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateCountingRepo(counter, db);

        var ownRes = session.Reservations.Single(r => r.PlanIngredientId == planIngId);
        ownRes.RequiredAmount = 20m;
        ownRes.FulfilledAmount = 10m;
        ownRes.ReservedAmount = 10m;
        ownRes.Status = "Active";
        ownRes.ConcurrencyVersion = 3L;

        var ownCut = new BrewSessionUsageProjection.ReservationChange(
            ownRes.Id,
            planId,
            planIngId,
            null,
            null,
            null,
            BrewSessionUsageProjection.UsageReservationChangeKind.OwnReservationReduction,
            BrewSessionUsageProjection.UsageReservationPoolScope.CanonicalPool,
            10m,
            10m,
            0m,
            10m,
            0m,
            -10m,
            10m,
            "Active",
            "Active",
            "OwnReservationPoolImpact"
        );
        var snap = new BrewSessionUsageWriteRepository.BrewUsageProjectionReservationEvidence(
            ownRes.Id,
            ownRes.BrewPlanId,
            ownRes.PlanRevisionId,
            ownRes.PlanIngredientId,
            ownRes.CanonicalIngredientId,
            ownRes.InventoryItemId,
            ownRes.RequiredUnit,
            ownRes.RequiredAmount,
            ownRes.FulfilledAmount,
            ownRes.ReservedAmount,
            ownRes.Status,
            ownRes.ConcurrencyVersion,
            null,
            null,
            null
        );

        var validEv = new BrewSessionUsageWriteRepository.BrewUsageProjectionEvidence(
            sessionId,
            planId,
            planRevisionId,
            SessionIsActive: true,
            Unit: "g",
            Packages: [],
            Reservations: [snap],
            AffectedLines: [new(planIngId, 10m, 10m)],
            Result: new BrewSessionUsageProjection.UsageProjectionResult(
                BrewSessionUsageProjection.UsageProjectionStatus.Valid,
                null,
                null,
                OwnChanges: [],
                OtherPlanChanges: [],
                SiblingChanges: [],
                AllChanges: [ownCut],
                Clarification: null,
                RequiresOtherPlanConfirmation: false,
                RequiresSiblingConfirmation: false,
                OwnReservationReductions: [ownCut],
                RequiresOwnReservationConfirmation: true
            ),
            LegacyNotes: []
        );

        // 1. Malformed: OwnReservationReduction placed in SiblingChanges
        var wrongListEv = validEv with
        {
            Result = validEv.Result with
            {
                SiblingChanges = [ownCut],
                OwnReservationReductions = [],
            },
        };
        var wrongListRes = await repo.ApplyProjectedReservationEffectsAsync(
            ownerId,
            Guid.NewGuid(),
            wrongListEv,
            applyTime
        );
        Assert.False(wrongListRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, wrongListRes.Error!.Kind);

        // 2. Malformed: OwnReservationReduction for unaffected line (AffectedLines empty)
        var unaffectedEv = validEv with
        {
            AffectedLines = [],
        };
        var unaffectedRes = await repo.ApplyProjectedReservationEffectsAsync(
            ownerId,
            Guid.NewGuid(),
            unaffectedEv,
            applyTime
        );
        Assert.False(unaffectedRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, unaffectedRes.Error!.Kind);

        // 3. Malformed: OwnReservationReduction on terminal/inactive session
        var inactiveEv = validEv with
        {
            SessionIsActive = false,
        };
        var inactiveRes = await repo.ApplyProjectedReservationEffectsAsync(
            ownerId,
            Guid.NewGuid(),
            inactiveEv,
            applyTime
        );
        Assert.False(inactiveRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, inactiveRes.Error!.Kind);

        // 4. Malformed: OwnReservationReduction on foreign plan reservation
        var futRes = session.Reservations.Single(r => r.PlanIngredientId == futureLineId);
        var foreignCut = ownCut with
        {
            ReservationId = futRes.Id,
            BrewPlanId = futRes.BrewPlanId,
            PlanIngredientId = futRes.PlanIngredientId,
            OldFulfilledAmount = futRes.FulfilledAmount,
            NewFulfilledAmount = futRes.FulfilledAmount,
            OldReservedAmount = futRes.ReservedAmount,
            NewReservedAmount = futRes.ReservedAmount - 10m,
            ResultingDeficitAmount = 10m,
        };
        var foreignEv = validEv with
        {
            Reservations =
            [
                new(
                    futRes.Id,
                    futRes.BrewPlanId,
                    futRes.PlanRevisionId,
                    futRes.PlanIngredientId,
                    futRes.CanonicalIngredientId,
                    futRes.InventoryItemId,
                    futRes.RequiredUnit,
                    futRes.RequiredAmount,
                    futRes.FulfilledAmount,
                    futRes.ReservedAmount,
                    futRes.Status,
                    futRes.ConcurrencyVersion,
                    null,
                    null,
                    null
                ),
            ],
            AffectedLines = [new(futRes.PlanIngredientId, 0m, 0m)],
            Result = validEv.Result with
            {
                OwnReservationReductions = [foreignCut],
                AllChanges = [foreignCut],
            },
        };
        var foreignApply = await repo.ApplyProjectedReservationEffectsAsync(
            ownerId,
            Guid.NewGuid(),
            foreignEv,
            applyTime
        );
        Assert.False(foreignApply.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, foreignApply.Error!.Kind);

        // Verify zero mutations after all malformed rejections
        Assert.Equal(3L, ownRes.ConcurrencyVersion);
        Assert.Equal(10m, ownRes.ReservedAmount);
        Assert.Empty(session.ReservationEvents);
        Assert.Empty(session.PlanImpacts);

        // 5. Valid OwnReservationReduction applies cleanly: version increments ONCE, audit & impact written
        var opId = Guid.NewGuid();
        var ok = await repo.ApplyProjectedReservationEffectsAsync(
            ownerId,
            opId,
            validEv,
            applyTime
        );
        Assert.True(ok.IsSuccess, $"valid OwnReservationReduction failed: {ok.Error}");
        Assert.Equal(1, ok.Value!.UpdatedReservationCount);
        Assert.Equal(1, ok.Value.AddedEventCount);
        Assert.Equal(1, ok.Value.AddedPlanImpactCount);
        Assert.Equal(4L, ownRes.ConcurrencyVersion);
        Assert.Equal(10m, ownRes.FulfilledAmount);
        Assert.Equal(0m, ownRes.ReservedAmount);
        Assert.Equal("Active", ownRes.Status);

        var evRow = Assert.Single(session.ReservationEvents, e => e.OperationId == opId);
        Assert.Equal("OwnReservationPoolImpact", evRow.Reason);
        Assert.Equal(0m, evRow.FulfilledDelta);
        Assert.Equal(-10m, evRow.ReservedDelta);

        var impactRow = Assert.Single(session.PlanImpacts, i => i.OperationId == opId);
        Assert.Equal(ownRes.Id, impactRow.ReservationId);
        Assert.Equal(10m, impactRow.ReservedReduction);
        Assert.Equal(10m, impactRow.ResultingDeficit);
    }

    [Fact]
    public async Task Build_and_apply_rejects_sub_micro_numeric_18_6_deltas_and_stores_exact_0_000001g()
    {
        var baseNow = new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
        var ownerId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var planRevId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var lineId = Guid.NewGuid();
        var pkgId = Guid.NewGuid();
        var resId = Guid.NewGuid();

        var session = new UsageAutoRecalcTestSession();
        session.Plans.Add(
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                Name = "Precision Plan",
                Status = "Brewing",
                CurrentRevisionId = planRevId,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
            }
        );
        session.PlanRevisions.Add(
            new BrewPlanRevisionRow
            {
                Id = planRevId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                CreatedAt = baseNow,
            }
        );
        session.Sessions.Add(
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevId,
                Status = "Brewing",
                ConcurrencyVersion = 1L,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
            }
        );
        session.Packages.Add(
            new InventoryItemRow
            {
                Id = pkgId,
                UserId = ownerId,
                OriginalName = "Citra",
                CanonicalIngredientId = canonicalId,
                InitialUnit = "g",
                CurrentAmount = 100m,
                ConcurrencyVersion = 1L,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
            }
        );
        var ownRes = new InventoryReservationRow
        {
            Id = resId,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevId,
            PlanIngredientId = lineId,
            CanonicalIngredientId = canonicalId,
            InventoryItemId = null,
            RequiredUnit = "g",
            RequiredAmount = 20m,
            FulfilledAmount = 0m,
            ReservedAmount = 20m,
            Status = "Active",
            ConcurrencyVersion = 1L,
            CreatedAt = baseNow,
            UpdatedAt = baseNow,
        };
        session.Reservations.Add(ownRes);

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        BrewSessionUsageWriteRepository.BrewUsageProjectionRequest MakeRecord(
            decimal amount,
            decimal pkgDelta
        ) =>
            new(
                ownerId,
                sessionId,
                planId,
                planRevId,
                SessionIsActive: true,
                Unit: "g",
                OperationKind: BrewSessionUsageWriteRepository
                    .BrewUsageProjectionOperationKind
                    .Record,
                ExistingUsageId: null,
                ProposedPlanIngredientId: lineId,
                ProposedAmount: amount,
                PackageDeltas: [new(pkgId, pkgDelta)]
            );

        // 1. Sub-micro 0.0000004 g and 0.0000005 g rejected at Build before any writes
        var subMicro = await repo.BuildUsageProjectionAsync(MakeRecord(0.0000004m, -0.0000004m));
        Assert.False(subMicro.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, subMicro.Error!.Kind);
        Assert.Equal("ProposedAmount", subMicro.Error.Field);

        var halfMicro = await repo.BuildUsageProjectionAsync(MakeRecord(0.0000005m, -0.0000005m));
        Assert.False(halfMicro.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, halfMicro.Error!.Kind);
        Assert.Equal("ProposedAmount", halfMicro.Error.Field);

        // 2. Non-representable signed package delta rejected independently
        var badDelta = await repo.BuildUsageProjectionAsync(MakeRecord(1m, -1.0000004m));
        Assert.False(badDelta.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, badDelta.Error!.Kind);
        Assert.Equal("PackageDeltas", badDelta.Error.Field);

        // 3. Extreme negative and out-of-range values fail cleanly without throwing
        var extremeNegAmt = await repo.BuildUsageProjectionAsync(MakeRecord(decimal.MinValue, -1m));
        Assert.False(extremeNegAmt.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, extremeNegAmt.Error!.Kind);
        Assert.Equal("ProjectionRequest", extremeNegAmt.Error.Field);

        var extremeNegDelta = await repo.BuildUsageProjectionAsync(
            MakeRecord(1m, decimal.MinValue)
        );
        Assert.False(extremeNegDelta.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, extremeNegDelta.Error!.Kind);
        Assert.Equal("PackageDeltas", extremeNegDelta.Error.Field);

        var overflowAmt = await repo.BuildUsageProjectionAsync(
            MakeRecord(1_000_000_000_000m, -1_000_000_000_000m)
        );
        Assert.False(overflowAmt.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, overflowAmt.Error!.Kind);
        Assert.Equal("ProposedAmount", overflowAmt.Error.Field);

        // 4. Direct Apply with sub-micro deltas also rejects with InvalidData(ProjectionResult) and zero writes
        var validBase = await repo.BuildUsageProjectionAsync(MakeRecord(0.000001m, -0.000001m));
        Assert.True(validBase.IsSuccess, $"Valid 0.000001g build failed: {validBase.Error}");
        var baseChange = Assert.Single(validBase.Value!.Result.OwnChanges);
        var subMicroChange = baseChange with
        {
            FulfilledDelta = 0.0000004m,
            ReservedDelta = -0.0000004m,
            NewFulfilledAmount = 0.0000004m,
            NewReservedAmount = 19.9999996m,
        };
        var subMicroEv = validBase.Value with
        {
            Result = validBase.Value.Result with
            {
                OwnChanges = [subMicroChange],
                AllChanges = [subMicroChange],
            },
        };
        var badApply = await repo.ApplyProjectedReservationEffectsAsync(
            ownerId,
            Guid.NewGuid(),
            subMicroEv,
            baseNow.AddMinutes(1)
        );
        Assert.False(badApply.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, badApply.Error!.Kind);
        Assert.Equal("ProjectionResult", badApply.Error.Field);
        Assert.Equal(0m, ownRes.FulfilledAmount);
        Assert.Equal(20m, ownRes.ReservedAmount);
        Assert.Equal(1L, ownRes.ConcurrencyVersion);
        Assert.Empty(session.ReservationEvents);
        Assert.Empty(session.PlanImpacts);

        // 5. Representable trailing zeros (0.000001000g) are accepted
        var trailingZeros = await repo.BuildUsageProjectionAsync(
            MakeRecord(0.000001000m, -0.000001000m)
        );
        Assert.True(
            trailingZeros.IsSuccess,
            $"Representable trailing zeros failed: {trailingZeros.Error}"
        );

        // 6. Exact 0.000001g Build -> Apply stores exact changes without rounding
        var opId = Guid.NewGuid();
        var applied = await repo.ApplyProjectedReservationEffectsAsync(
            ownerId,
            opId,
            validBase.Value,
            baseNow.AddMinutes(2)
        );
        Assert.True(applied.IsSuccess, $"Exact 0.000001g apply failed: {applied.Error}");
        Assert.Equal(1, applied.Value!.UpdatedReservationCount);
        Assert.Equal(1, applied.Value.AddedEventCount);
        Assert.Equal(0, applied.Value.AddedPlanImpactCount);
        Assert.Equal(2L, ownRes.ConcurrencyVersion);
        Assert.Equal(0.000001m, ownRes.FulfilledAmount);
        Assert.Equal(19.999999m, ownRes.ReservedAmount);
        Assert.Equal("Active", ownRes.Status);

        var evRow = Assert.Single(session.ReservationEvents, e => e.OperationId == opId);
        Assert.Equal(0.000001m, evRow.FulfilledDelta);
        Assert.Equal(-0.000001m, evRow.ReservedDelta);
    }

    private sealed class CountingUnitOfWorkSession(UsageAutoRecalcTestSession inner)
        : IUnitOfWorkSession
    {
        public UsageAutoRecalcTestSession Inner { get; } = inner;

        public bool HasQueryFault => this.Inner.HasQueryFault;

        public bool HasPendingChanges => this.Inner.HasPendingChanges;

        public int ReservationQueryCount { get; private set; }

        public void ResetCounts() => this.ReservationQueryCount = 0;

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (typeof(T) == typeof(InventoryReservationRow))
            {
                this.ReservationQueryCount++;
            }

            return this.Inner.GetTable<T>();
        }

        public void Add<T>(T entity)
            where T : class => this.Inner.Add(entity);

        public void AddRange<T>(IReadOnlyCollection<T> entities)
            where T : class => this.Inner.AddRange(entities);

        public void Remove<T>(T entity)
            where T : class => this.Inner.Remove(entity);

        public void RemoveRange<T>(IReadOnlyCollection<T> entities)
            where T : class => this.Inner.RemoveRange(entities);

        public Task BeginAsync(CancellationToken cancellationToken) =>
            this.Inner.BeginAsync(cancellationToken);

        public Task FlushAsync(CancellationToken cancellationToken) =>
            this.Inner.FlushAsync(cancellationToken);

        public Task CommitAsync(CancellationToken cancellationToken) =>
            this.Inner.CommitAsync(cancellationToken);

        public Task RollbackAsync(CancellationToken cancellationToken) =>
            this.Inner.RollbackAsync(cancellationToken);

        public Task DisposeTransactionAsync(CancellationToken cancellationToken) =>
            this.Inner.DisposeTransactionAsync(cancellationToken);

        public ValueTask DisposeAsync() => this.Inner.DisposeAsync();
    }
}
