using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed partial class BrewSessionUsageAutoRecalculationTests
{
    [Fact]
    public async Task Projection_input_handles_100g_decision_example_with_separate_categories_and_deterministic_versions()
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
            },
            // Ignored: historical Released wrong-revision reservation, foreign owner, archived supply
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = futurePlanId,
                PlanRevisionId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                CanonicalIngredientId = canonicalHopId,
                RequiredAmount = 999m,
                FulfilledAmount = 0m,
                ReservedAmount = 0m,
                RequiredUnit = "g",
                Status = "Released",
                ConcurrencyVersion = 1L,
            },
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = otherOwnerId,
                BrewPlanId = futurePlanId,
                PlanRevisionId = futureRevId,
                PlanIngredientId = Guid.NewGuid(),
                CanonicalIngredientId = canonicalHopId,
                RequiredAmount = 500m,
                FulfilledAmount = 0m,
                ReservedAmount = 500m,
                RequiredUnit = "g",
                Status = "Active",
                ConcurrencyVersion = 1L,
            },
        ]);
        session.Packages.Add(
            new InventoryItemRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OriginalName = "Archived Supply",
                CanonicalIngredientId = canonicalHopId,
                InitialAmount = 500m,
                CurrentAmount = 500m,
                InitialUnit = "g",
                IngredientKind = "Hop",
                PackageState = "Open",
                ArchivedAt = baseNow.AddDays(-1),
                ConcurrencyVersion = 1L,
            }
        );

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        var r30 = await repo.BuildUsageProjectionAsync(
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
        Assert.True(r30.IsSuccess, $"30g failed: {r30.Error}");
        Assert.Equal(
            BrewSessionUsageProjection.UsageProjectionStatus.Valid,
            r30.Value!.Result.Status
        );
        Assert.Equal(
            3L,
            r30.Value.Packages.Single(p => p.PackageId == package1Id).ConcurrencyVersion
        );
        Assert.DoesNotContain(r30.Value.Packages, p => p.AmountBefore == 500m);
        Assert.Equal(3, r30.Value.Reservations.Count);
        Assert.True(r30.Value.Result.RequiresOtherPlanConfirmation);
        Assert.False(r30.Value.Result.RequiresSiblingConfirmation);
        Assert.Equal(-10m, Assert.Single(r30.Value.Result.OtherPlanChanges).ReservedDelta);
        Assert.Empty(r30.Value.Result.SiblingChanges);

        var r70 = await repo.BuildUsageProjectionAsync(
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
        Assert.True(r70.IsSuccess, $"70g failed: {r70.Error}");
        Assert.Equal(
            BrewSessionUsageProjection.UsageProjectionStatus.Valid,
            r70.Value!.Result.Status
        );
        Assert.True(r70.Value.Result.RequiresOtherPlanConfirmation);
        Assert.True(r70.Value.Result.RequiresSiblingConfirmation);
        Assert.Equal(-40m, Assert.Single(r70.Value.Result.OtherPlanChanges).ReservedDelta);
        var sib = Assert.Single(r70.Value.Result.SiblingChanges);
        Assert.Equal(-10m, sib.ReservedDelta);
        Assert.Equal(30m, sib.NewReservedAmount);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
    }

    [Fact]
    public async Task Projection_input_fails_closed_on_contradictory_active_demand_missing_or_archived_plan_bad_status_and_missing_pin()
    {
        var futurePlanId = Guid.Parse("77777777-7777-7777-7777-777777777755");
        var futureRevId = Guid.Parse("77777777-7777-7777-7777-777777777756");
        var futureLineId = Guid.Parse("99999999-9999-9999-9999-999999999955");

        BrewSessionUsageWriteRepository.BrewUsageProjectionRequest BaseReq() =>
            new(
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
                ProposedPlanIngredientId: null,
                ProposedAmount: 10m,
                PackageDeltas: [new(package1Id, -10m)]
            );

        // 1. Active positive wrong-revision OTHER-plan demand
        {
            var s = CreateStandardSession("Brewing", 1L);
            s.Packages.RemoveAll(p => p.Id == package2Id);
            s.Plans.Add(
                new BrewPlanRow
                {
                    Id = futurePlanId,
                    UserId = ownerId,
                    CurrentRevisionId = futureRevId,
                    Status = "Planned",
                }
            );
            s.PlanRevisions.Add(
                new BrewPlanRevisionRow
                {
                    Id = futureRevId,
                    UserId = ownerId,
                    BrewPlanId = futurePlanId,
                    RevisionNumber = 1,
                    NameSnapshot = "Future",
                }
            );
            s.Reservations.Add(
                new InventoryReservationRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewPlanId = futurePlanId,
                    PlanRevisionId = Guid.NewGuid(),
                    PlanIngredientId = futureLineId,
                    CanonicalIngredientId = canonicalHopId,
                    RequiredAmount = 50m,
                    FulfilledAmount = 0m,
                    ReservedAmount = 50m,
                    RequiredUnit = "g",
                    Status = "Active",
                    ConcurrencyVersion = 1L,
                }
            );
            using var db = CreateDummyDbContext(baseNow);
            var res = await CreateRealRepo(s, dbOverride: db).BuildUsageProjectionAsync(BaseReq());
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
        }

        // 2. Active positive wrong-revision OWN-plan demand
        {
            var s = CreateStandardSession("Brewing", 1L);
            s.Packages.RemoveAll(p => p.Id == package2Id);
            s.Reservations.Add(
                new InventoryReservationRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = Guid.NewGuid(),
                    PlanIngredientId = planIngId,
                    CanonicalIngredientId = canonicalHopId,
                    RequiredAmount = 50m,
                    FulfilledAmount = 0m,
                    ReservedAmount = 50m,
                    RequiredUnit = "g",
                    Status = "Active",
                    ConcurrencyVersion = 1L,
                }
            );
            using var db = CreateDummyDbContext(baseNow);
            var res = await CreateRealRepo(s, dbOverride: db).BuildUsageProjectionAsync(BaseReq());
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
        }

        // 3. Missing other plan
        {
            var s = CreateStandardSession("Brewing", 1L);
            s.Packages.RemoveAll(p => p.Id == package2Id);
            s.Reservations.Add(
                new InventoryReservationRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewPlanId = futurePlanId,
                    PlanRevisionId = futureRevId,
                    PlanIngredientId = futureLineId,
                    CanonicalIngredientId = canonicalHopId,
                    RequiredAmount = 50m,
                    FulfilledAmount = 0m,
                    ReservedAmount = 50m,
                    RequiredUnit = "g",
                    Status = "Active",
                    ConcurrencyVersion = 1L,
                }
            );
            using var db = CreateDummyDbContext(baseNow);
            var res = await CreateRealRepo(s, dbOverride: db).BuildUsageProjectionAsync(BaseReq());
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
        }

        // 4. Archived other plan holding active positive reservation
        {
            var s = CreateStandardSession("Brewing", 1L);
            s.Packages.RemoveAll(p => p.Id == package2Id);
            s.Plans.Add(
                new BrewPlanRow
                {
                    Id = futurePlanId,
                    UserId = ownerId,
                    CurrentRevisionId = futureRevId,
                    ArchivedAt = baseNow.AddDays(-1),
                    Status = "Planned",
                }
            );
            s.PlanRevisions.Add(
                new BrewPlanRevisionRow
                {
                    Id = futureRevId,
                    UserId = ownerId,
                    BrewPlanId = futurePlanId,
                    RevisionNumber = 1,
                    NameSnapshot = "Archived",
                }
            );
            s.Reservations.Add(
                new InventoryReservationRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewPlanId = futurePlanId,
                    PlanRevisionId = futureRevId,
                    PlanIngredientId = futureLineId,
                    CanonicalIngredientId = canonicalHopId,
                    RequiredAmount = 50m,
                    FulfilledAmount = 0m,
                    ReservedAmount = 50m,
                    RequiredUnit = "g",
                    Status = "Active",
                    ConcurrencyVersion = 1L,
                }
            );
            using var db = CreateDummyDbContext(baseNow);
            var res = await CreateRealRepo(s, dbOverride: db).BuildUsageProjectionAsync(BaseReq());
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
        }

        // 5. Missing exact owned BrewPlanRevisionRow
        {
            var s = CreateStandardSession("Brewing", 1L);
            s.Packages.RemoveAll(p => p.Id == package2Id);
            s.Plans.Add(
                new BrewPlanRow
                {
                    Id = futurePlanId,
                    UserId = ownerId,
                    CurrentRevisionId = futureRevId,
                    Status = "Planned",
                }
            );
            s.Reservations.Add(
                new InventoryReservationRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewPlanId = futurePlanId,
                    PlanRevisionId = futureRevId,
                    PlanIngredientId = futureLineId,
                    CanonicalIngredientId = canonicalHopId,
                    RequiredAmount = 50m,
                    FulfilledAmount = 0m,
                    ReservedAmount = 50m,
                    RequiredUnit = "g",
                    Status = "Active",
                    ConcurrencyVersion = 1L,
                }
            );
            using var db = CreateDummyDbContext(baseNow);
            var res = await CreateRealRepo(s, dbOverride: db).BuildUsageProjectionAsync(BaseReq());
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
        }

        // 6. Unknown session status
        {
            var s = CreateStandardSession("Paused", 1L);
            using var db = CreateDummyDbContext(baseNow);
            var res = await CreateRealRepo(s, dbOverride: db).BuildUsageProjectionAsync(BaseReq());
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
        }

        // 7. Missing required pinned package on touched own line
        {
            var s = CreateStandardSession("Brewing", 1L);
            s.Packages.RemoveAll(p => p.Id == package2Id);
            s.Reservations.Add(
                new InventoryReservationRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevisionId,
                    PlanIngredientId = planIngId,
                    CanonicalIngredientId = canonicalHopId,
                    InventoryItemId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccc99"),
                    RequiredAmount = 20m,
                    FulfilledAmount = 0m,
                    ReservedAmount = 20m,
                    RequiredUnit = "g",
                    Status = "Active",
                    ConcurrencyVersion = 1L,
                }
            );
            using var db = CreateDummyDbContext(baseNow);
            var res = await CreateRealRepo(s, dbOverride: db)
                .BuildUsageProjectionAsync(BaseReq() with { ProposedPlanIngredientId = planIngId });
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
        }
    }

    [Fact]
    public async Task Projection_input_enforces_strict_physical_delta_evidence_per_operation_kind()
    {
        var session = CreateStandardSession("Brewing", 1L);
        session.Packages.RemoveAll(p => p.Id == package2Id);
        var usageId = Guid.NewGuid();
        var revId = Guid.NewGuid();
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
        session.Reservations.Add(
            new InventoryReservationRow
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
                ConcurrencyVersion = 1L,
            }
        );
        session.Packages.Add(
            new InventoryItemRow
            {
                Id = package2Id,
                UserId = ownerId,
                OriginalName = "Cascade B",
                CanonicalIngredientId = canonicalHopId,
                InitialAmount = 100m,
                CurrentAmount = 100m,
                InitialUnit = "g",
                IngredientKind = "Hop",
                PackageState = "Open",
                ConcurrencyVersion = 1L,
            }
        );

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        var badCases = new BrewSessionUsageWriteRepository.BrewUsageProjectionRequest[]
        {
            // Record missing delta
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                true,
                "g",
                BrewSessionUsageWriteRepository.BrewUsageProjectionOperationKind.Record,
                null,
                null,
                10m,
                []
            ),
            // Record wrong delta (-5 != -10)
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                true,
                "g",
                BrewSessionUsageWriteRepository.BrewUsageProjectionOperationKind.Record,
                null,
                null,
                10m,
                [new(package1Id, -5m)]
            ),
            // Associate missing zero delta
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                true,
                "g",
                BrewSessionUsageWriteRepository.BrewUsageProjectionOperationKind.Associate,
                null,
                null,
                10m,
                []
            ),
            // PackageSwap wrong new delta (-10 != -20)
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                true,
                "g",
                BrewSessionUsageWriteRepository.BrewUsageProjectionOperationKind.PackageSwap,
                usageId,
                planIngId,
                20m,
                [new(package1Id, 20m), new(package2Id, -10m)]
            ),
            // PackageSwap return > old amount (25 > 20)
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                true,
                "g",
                BrewSessionUsageWriteRepository.BrewUsageProjectionOperationKind.PackageSwap,
                usageId,
                planIngId,
                20m,
                [new(package1Id, 25m), new(package2Id, -20m)]
            ),
            // PackageSwap missing second package
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                true,
                "g",
                BrewSessionUsageWriteRepository.BrewUsageProjectionOperationKind.PackageSwap,
                usageId,
                planIngId,
                20m,
                [new(package1Id, 20m)]
            ),
            // Void return > old amount
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                true,
                "g",
                BrewSessionUsageWriteRepository.BrewUsageProjectionOperationKind.Void,
                usageId,
                null,
                0m,
                [new(package1Id, 25m)]
            ),
            // Void negative return
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                true,
                "g",
                BrewSessionUsageWriteRepository.BrewUsageProjectionOperationKind.Void,
                usageId,
                null,
                0m,
                [new(package1Id, -5m)]
            ),
            // Correct wrong package
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                true,
                "g",
                BrewSessionUsageWriteRepository.BrewUsageProjectionOperationKind.Correct,
                usageId,
                planIngId,
                15m,
                [new(package2Id, 5m)]
            ),
        };

        foreach (var c in badCases)
        {
            var r = await repo.BuildUsageProjectionAsync(c);
            Assert.False(r.IsSuccess, $"Expected InvalidData for {c.OperationKind}");
            Assert.Equal(CommandFailureKind.InvalidData, r.Error!.Kind);
        }

        // Empty PackageDeltas on unchanged-stock Correct still includes old package in evidence and returns Valid
        var emptyDeltaOk = await repo.BuildUsageProjectionAsync(
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                true,
                "g",
                BrewSessionUsageWriteRepository.BrewUsageProjectionOperationKind.Correct,
                usageId,
                planIngId,
                20m,
                []
            )
        );
        Assert.True(emptyDeltaOk.IsSuccess);
        Assert.Equal(
            BrewSessionUsageProjection.UsageProjectionStatus.Valid,
            emptyDeltaOk.Value!.Result.Status
        );
        Assert.Contains(emptyDeltaOk.Value.Packages, p => p.PackageId == package1Id);
    }

    [Fact]
    public async Task Projection_input_covers_real_cross_pool_swap_stale_historical_canonical_clarification_and_ordered_choice()
    {
        var session = CreateStandardSession("Brewing", 1L);
        var line2Id = Guid.Parse("99999999-9999-9999-9999-999999999922");
        var futurePlanId = Guid.Parse("77777777-7777-7777-7777-777777777755");
        var futureRevId = Guid.Parse("77777777-7777-7777-7777-777777777756");
        var futureLineId = Guid.Parse("99999999-9999-9999-9999-999999999955");
        var futurePlan2Id = Guid.Parse("77777777-7777-7777-7777-777777777765");
        var futureRev2Id = Guid.Parse("77777777-7777-7777-7777-777777777766");
        var futureLine2Id = Guid.Parse("99999999-9999-9999-9999-999999999965");
        var unrelatedCanonId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee77");
        var usageId = Guid.NewGuid();
        var revId = Guid.NewGuid();

        // Package A in canonicalHopId (0g before), Package B in canonicalMaltId (40g before), unrelated package in unrelatedCanonId (500g)
        session.Packages.Single(p => p.Id == package1Id).CurrentAmount = 0m;
        session.Packages.Single(p => p.Id == package2Id).CurrentAmount = 40m;
        session.Packages.Single(p => p.Id == package2Id).CanonicalIngredientId = canonicalMaltId;
        session.Packages.Add(
            new InventoryItemRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OriginalName = "Unrelated D",
                CanonicalIngredientId = unrelatedCanonId,
                InitialAmount = 500m,
                CurrentAmount = 500m,
                InitialUnit = "g",
                IngredientKind = "Adjunct",
                PackageState = "Open",
                ConcurrencyVersion = 1L,
            }
        );
        session.Plans.AddRange([
            new BrewPlanRow
            {
                Id = futurePlanId,
                UserId = ownerId,
                CurrentRevisionId = futureRevId,
                ScheduledAt = baseNow.AddDays(10),
                ScheduledOn = DateOnly.FromDateTime(baseNow.AddDays(10).UtcDateTime),
                Status = "Planned",
            },
            new BrewPlanRow
            {
                Id = futurePlan2Id,
                UserId = ownerId,
                CurrentRevisionId = futureRev2Id,
                ScheduledAt = baseNow.AddDays(10),
                ScheduledOn = DateOnly.FromDateTime(baseNow.AddDays(10).UtcDateTime),
                Status = "Planned",
            },
        ]);
        session.PlanRevisions.AddRange([
            new BrewPlanRevisionRow
            {
                Id = futureRevId,
                UserId = ownerId,
                BrewPlanId = futurePlanId,
                RevisionNumber = 1,
                NameSnapshot = "Future 1",
            },
            new BrewPlanRevisionRow
            {
                Id = futureRev2Id,
                UserId = ownerId,
                BrewPlanId = futurePlan2Id,
                RevisionNumber = 1,
                NameSnapshot = "Future 2",
            },
        ]);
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
                OriginalName = "Hop A",
                CanonicalAtUseId = canonicalHopId,
                Amount = 25m,
                Unit = "g",
                IsVoid = false,
            }
        );
        // Pin on package1Id has STALE historical canonical unrelatedCanonId (must NOT pull unrelated D pool!)
        session.Reservations.AddRange([
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = planIngId,
                CanonicalIngredientId = unrelatedCanonId,
                InventoryItemId = package1Id,
                RequiredAmount = 25m,
                FulfilledAmount = 25m,
                ReservedAmount = 0m,
                RequiredUnit = "g",
                Status = "Fulfilled",
                ConcurrencyVersion = 1L,
            },
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = line2Id,
                CanonicalIngredientId = canonicalMaltId,
                RequiredAmount = 25m,
                FulfilledAmount = 0m,
                ReservedAmount = 0m,
                RequiredUnit = "g",
                Status = "Active",
                ConcurrencyVersion = 1L,
            },
            // Two tied future plans on canonicalMaltId
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = futurePlanId,
                PlanRevisionId = futureRevId,
                PlanIngredientId = futureLineId,
                CanonicalIngredientId = canonicalMaltId,
                RequiredAmount = 20m,
                FulfilledAmount = 0m,
                ReservedAmount = 20m,
                RequiredUnit = "g",
                Status = "Active",
                ConcurrencyVersion = 1L,
            },
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = futurePlan2Id,
                PlanRevisionId = futureRev2Id,
                PlanIngredientId = futureLine2Id,
                CanonicalIngredientId = canonicalMaltId,
                RequiredAmount = 20m,
                FulfilledAmount = 0m,
                ReservedAmount = 20m,
                RequiredUnit = "g",
                Status = "Active",
                ConcurrencyVersion = 1L,
            },
        ]);

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        // Real cross-pool swap (A 0->25 in C, B 40->15 in D) with tied future plans => NeedsTargetPlanClarification; unrelated D NOT loaded!
        var req = new BrewSessionUsageWriteRepository.BrewUsageProjectionRequest(
            ownerId,
            sessionId,
            planId,
            planRevisionId,
            true,
            "g",
            BrewSessionUsageWriteRepository.BrewUsageProjectionOperationKind.PackageSwap,
            usageId,
            line2Id,
            25m,
            [new(package1Id, 25m), new(package2Id, -25m)]
        );
        var clar = await repo.BuildUsageProjectionAsync(req);
        Assert.True(clar.IsSuccess, $"Clarification failed: {clar.Error}");
        Assert.DoesNotContain(
            clar.Value!.Packages,
            p => p.CanonicalIngredientId == unrelatedCanonId
        );
        Assert.Equal(
            BrewSessionUsageProjection.UsageProjectionStatus.NeedsTargetPlanClarification,
            clar.Value.Result.Status
        );
        Assert.Equal(
            [futurePlanId, futurePlan2Id],
            clar.Value.Result.Clarification!.CandidatePlanIds
        );

        // Retry with scoped ordered choice for futurePlan2Id => Valid, cuts 20 from futurePlan2Id and 5 from futurePlanId
        var maltPoolKey = new BrewSessionUsageProjection.ReservationPoolKey(
            BrewSessionUsageProjection.UsageReservationPoolScope.CanonicalPool,
            canonicalMaltId,
            "g"
        );
        var chosen = await repo.BuildUsageProjectionAsync(
            req with
            {
                ExplicitAffectedPlanChoices = [new(maltPoolKey, futurePlan2Id)],
            }
        );
        Assert.True(chosen.IsSuccess);
        Assert.Equal(
            BrewSessionUsageProjection.UsageProjectionStatus.Valid,
            chosen.Value!.Result.Status
        );
        Assert.Equal(2, chosen.Value.Result.OtherPlanChanges.Count);
        Assert.Equal(futurePlan2Id, chosen.Value.Result.OtherPlanChanges[0].BrewPlanId);
        Assert.Equal(-20m, chosen.Value.Result.OtherPlanChanges[0].ReservedDelta);
        Assert.Equal(futurePlanId, chosen.Value.Result.OtherPlanChanges[1].BrewPlanId);
        Assert.Equal(-5m, chosen.Value.Result.OtherPlanChanges[1].ReservedDelta);
        Assert.Equal(
            25m,
            chosen
                .Value.Result.OwnChanges.Single(c => c.PlanIngredientId == planIngId)
                .NewReservedAmount
        );
        Assert.Equal(
            25m,
            chosen
                .Value.Result.OwnChanges.Single(c => c.PlanIngredientId == line2Id)
                .NewFulfilledAmount
        );
    }

    [Fact]
    public async Task Projection_input_handles_same_canonical_swap_full_assoc_reversal_reassign_unlink_and_terminal()
    {
        var session = CreateStandardSession("Brewing", 1L);
        var line2Id = Guid.Parse("99999999-9999-9999-9999-999999999922");
        var futurePlanId = Guid.Parse("77777777-7777-7777-7777-777777777755");
        var futureRevId = Guid.Parse("77777777-7777-7777-7777-777777777756");
        var futureLineId = Guid.Parse("99999999-9999-9999-9999-999999999955");
        var usageId = Guid.NewGuid();
        var revId = Guid.NewGuid();

        session.Packages.Single(p => p.Id == package1Id).CurrentAmount = 0m;
        session.Packages.Single(p => p.Id == package2Id).CurrentAmount = 60m;
        session.Packages.Single(p => p.Id == package2Id).CanonicalIngredientId = canonicalHopId;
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
                NameSnapshot = "Future 60",
            }
        );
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
                Amount = 25m,
                Unit = "g",
                IsVoid = false,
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
                RequiredAmount = 25m,
                FulfilledAmount = 25m,
                ReservedAmount = 0m,
                RequiredUnit = "g",
                Status = "Fulfilled",
                ConcurrencyVersion = 1L,
            },
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = futurePlanId,
                PlanRevisionId = futureRevId,
                PlanIngredientId = futureLineId,
                CanonicalIngredientId = canonicalHopId,
                RequiredAmount = 60m,
                FulfilledAmount = 0m,
                ReservedAmount = 60m,
                RequiredUnit = "g",
                Status = "Active",
                ConcurrencyVersion = 1L,
            },
        ]);

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        // Same-canonical swap A 0->25, B 60->35 => Valid, empty AllChanges
        var swap = await repo.BuildUsageProjectionAsync(
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                true,
                "g",
                BrewSessionUsageWriteRepository.BrewUsageProjectionOperationKind.PackageSwap,
                usageId,
                planIngId,
                25m,
                [new(package1Id, 25m), new(package2Id, -25m)]
            )
        );
        Assert.True(swap.IsSuccess);
        Assert.Equal(
            BrewSessionUsageProjection.UsageProjectionStatus.Valid,
            swap.Value!.Result.Status
        );
        Assert.Empty(swap.Value.Result.AllChanges);

        // Full association reversal (zero physical return) with 0 free stock restores 0
        session.Packages.RemoveAll(p => p.Id == package2Id);
        session.Packages.Single(p => p.Id == package1Id).CurrentAmount = 60m;
        var fullAssocVoid = await repo.BuildUsageProjectionAsync(
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                true,
                "g",
                BrewSessionUsageWriteRepository.BrewUsageProjectionOperationKind.Void,
                usageId,
                null,
                0m,
                [new(package1Id, 0m)]
            )
        );
        Assert.True(fullAssocVoid.IsSuccess);
        Assert.Equal(
            BrewSessionUsageProjection.UsageProjectionStatus.Valid,
            fullAssocVoid.Value!.Result.Status
        );
        var fa = Assert.Single(fullAssocVoid.Value.Result.OwnChanges);
        Assert.Equal(0m, fa.NewFulfilledAmount);
        Assert.Equal(0m, fa.NewReservedAmount);
        Assert.Equal(25m, fa.ResultingDeficitAmount);

        // Reassign + unlink at unchanged physical balance (80g, line2=40, future=40)
        session.Packages.Single(p => p.Id == package1Id).CurrentAmount = 80m;
        session.Reservations[0].RequiredAmount = 20m;
        session.Reservations[0].FulfilledAmount = 20m;
        session.Reservations[1].RequiredAmount = 40m;
        session.Reservations[1].ReservedAmount = 40m;
        session.UsageRevisions[0].Amount = 20m;
        session.Reservations.Add(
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
                ConcurrencyVersion = 1L,
            }
        );

        var reassign = await repo.BuildUsageProjectionAsync(
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                true,
                "g",
                BrewSessionUsageWriteRepository.BrewUsageProjectionOperationKind.Correct,
                usageId,
                line2Id,
                20m,
                []
            )
        );
        Assert.True(reassign.IsSuccess);
        Assert.Equal(
            BrewSessionUsageProjection.UsageProjectionStatus.Valid,
            reassign.Value!.Result.Status
        );
        Assert.Equal(2, reassign.Value.Result.OwnChanges.Count);

        var unlink = await repo.BuildUsageProjectionAsync(
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                true,
                "g",
                BrewSessionUsageWriteRepository.BrewUsageProjectionOperationKind.Correct,
                usageId,
                null,
                20m,
                []
            )
        );
        Assert.True(unlink.IsSuccess);
        Assert.Equal(
            BrewSessionUsageProjection.UsageProjectionStatus.Valid,
            unlink.Value!.Result.Status
        );
        var ul = Assert.Single(unlink.Value.Result.OwnChanges);
        Assert.Equal(0m, ul.NewFulfilledAmount);
        Assert.Equal(0m, ul.NewReservedAmount);

        // Terminal session affects other plan without own changes
        session.Sessions[0].Status = "Completed";
        session.Reservations.RemoveAt(2);
        var term = await repo.BuildUsageProjectionAsync(
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                false,
                "g",
                BrewSessionUsageWriteRepository.BrewUsageProjectionOperationKind.Record,
                null,
                null,
                50m,
                [new(package1Id, -50m)]
            )
        );
        Assert.True(term.IsSuccess);
        Assert.Equal(
            BrewSessionUsageProjection.UsageProjectionStatus.Valid,
            term.Value!.Result.Status
        );
        Assert.Empty(term.Value.Result.OwnChanges);
        Assert.Equal(-10m, Assert.Single(term.Value.Result.OtherPlanChanges).ReservedDelta);
    }

    [Fact]
    public async Task Projection_input_handles_overuse_reductions_and_void_excess_with_effective_totals()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        var usage1Id = Guid.NewGuid();
        var rev1Id = Guid.NewGuid();

        session.Packages.RemoveAll(p => p.Id == package2Id);
        session.Packages.Single(p => p.Id == package1Id).CurrentAmount = 50m;
        session.Reservations.Add(
            new InventoryReservationRow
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
                ConcurrencyVersion = 1L,
            }
        );
        session.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = usage1Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = planIngId,
                InventoryItemId = package1Id,
                CanonicalIngredientId = canonicalHopId,
                StockMode = "Tracked",
                CurrentRevisionId = rev1Id,
                ConcurrencyVersion = 1L,
            }
        );
        session.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = rev1Id,
                UserId = ownerId,
                UsageId = usage1Id,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                OriginalName = "Cascade",
                CanonicalAtUseId = canonicalHopId,
                Amount = 30m,
                Unit = "g",
                IsVoid = false,
            }
        );

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        // 1. Overuse 30 -> 25 (still >= required 20): Valid, no reservation changes
        var reduce30To25 = await repo.BuildUsageProjectionAsync(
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
                ExistingUsageId: usage1Id,
                ProposedPlanIngredientId: planIngId,
                ProposedAmount: 25m,
                PackageDeltas: [new(package1Id, 5m)]
            )
        );
        Assert.True(reduce30To25.IsSuccess, $"30->25 failed: {reduce30To25.Error}");
        Assert.Equal(
            BrewSessionUsageProjection.UsageProjectionStatus.Valid,
            reduce30To25.Value!.Result.Status
        );
        Assert.Empty(reduce30To25.Value.Result.AllChanges);
        var line30To25 = Assert.Single(reduce30To25.Value.AffectedLines);
        Assert.Equal(planIngId, line30To25.PlanIngredientId);
        Assert.Equal(30m, line30To25.EffectiveUsageBefore);
        Assert.Equal(25m, line30To25.EffectiveUsageAfter);

        // 2. Overuse 25 -> 15 with free supply: Valid, fulfilled becomes 15 and reserved becomes 5
        session.UsageRevisions[0].Amount = 25m;
        var reduce25To15 = await repo.BuildUsageProjectionAsync(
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
                ExistingUsageId: usage1Id,
                ProposedPlanIngredientId: planIngId,
                ProposedAmount: 15m,
                PackageDeltas: [new(package1Id, 10m)]
            )
        );
        Assert.True(reduce25To15.IsSuccess, $"25->15 failed: {reduce25To15.Error}");
        Assert.Equal(
            BrewSessionUsageProjection.UsageProjectionStatus.Valid,
            reduce25To15.Value!.Result.Status
        );
        var line25To15 = Assert.Single(reduce25To15.Value.AffectedLines);
        Assert.Equal(planIngId, line25To15.PlanIngredientId);
        Assert.Equal(25m, line25To15.EffectiveUsageBefore);
        Assert.Equal(15m, line25To15.EffectiveUsageAfter);
        var ownChange = Assert.Single(reduce25To15.Value.Result.OwnChanges);
        Assert.Equal(15m, ownChange.NewFulfilledAmount);
        Assert.Equal(5m, ownChange.NewReservedAmount);
        Assert.Equal(0m, ownChange.ResultingDeficitAmount);
        Assert.Empty(reduce25To15.Value.Result.OtherPlanChanges);
        Assert.Empty(reduce25To15.Value.Result.SiblingChanges);

        // 3. Two additions 20 + 15: void excess 15 => still 20 fulfilled, no reservation changes
        session.UsageRevisions[0].Amount = 20m;
        var usage2Id = Guid.NewGuid();
        var rev2Id = Guid.NewGuid();
        session.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = usage2Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = planIngId,
                InventoryItemId = package1Id,
                CanonicalIngredientId = canonicalHopId,
                StockMode = "Tracked",
                CurrentRevisionId = rev2Id,
                ConcurrencyVersion = 1L,
            }
        );
        session.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = rev2Id,
                UserId = ownerId,
                UsageId = usage2Id,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                OriginalName = "Cascade Excess",
                CanonicalAtUseId = canonicalHopId,
                Amount = 15m,
                Unit = "g",
                IsVoid = false,
            }
        );

        var voidExcess = await repo.BuildUsageProjectionAsync(
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                SessionIsActive: true,
                Unit: "g",
                OperationKind: BrewSessionUsageWriteRepository
                    .BrewUsageProjectionOperationKind
                    .Void,
                ExistingUsageId: usage2Id,
                ProposedPlanIngredientId: null,
                ProposedAmount: 0m,
                PackageDeltas: [new(package1Id, 15m)]
            )
        );
        Assert.True(voidExcess.IsSuccess, $"Void excess failed: {voidExcess.Error}");
        Assert.Equal(
            BrewSessionUsageProjection.UsageProjectionStatus.Valid,
            voidExcess.Value!.Result.Status
        );
        Assert.Empty(voidExcess.Value.Result.AllChanges);
        var lineVoidExcess = Assert.Single(voidExcess.Value.AffectedLines);
        Assert.Equal(planIngId, lineVoidExcess.PlanIngredientId);
        Assert.Equal(35m, lineVoidExcess.EffectiveUsageBefore);
        Assert.Equal(20m, lineVoidExcess.EffectiveUsageAfter);
    }

    [Fact]
    public async Task Projection_input_handles_partial_association_reversal_unchanged_stock_unlink_and_rejects_foreign_owner()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        var usageId = Guid.NewGuid();
        var revId = Guid.NewGuid();

        session.Packages.RemoveAll(p => p.Id == package2Id);
        session.Packages.Single(p => p.Id == package1Id).CurrentAmount = 20m;
        session.Reservations.Add(
            new InventoryReservationRow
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
                ConcurrencyVersion = 1L,
            }
        );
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

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        // 1. Partial association 20 -> 10 with zero physical return restores 10 reserved from free stock
        var partialReversal = await repo.BuildUsageProjectionAsync(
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
                ProposedAmount: 10m,
                PackageDeltas: [new(package1Id, 0m)]
            )
        );
        Assert.True(partialReversal.IsSuccess, $"Partial reversal failed: {partialReversal.Error}");
        Assert.Equal(
            BrewSessionUsageProjection.UsageProjectionStatus.Valid,
            partialReversal.Value!.Result.Status
        );
        var partialPkg = Assert.Single(partialReversal.Value.Packages);
        Assert.Equal(20m, partialPkg.AmountBefore);
        Assert.Equal(20m, partialPkg.AmountAfter);
        var partialLine = Assert.Single(partialReversal.Value.AffectedLines);
        Assert.Equal(planIngId, partialLine.PlanIngredientId);
        Assert.Equal(20m, partialLine.EffectiveUsageBefore);
        Assert.Equal(10m, partialLine.EffectiveUsageAfter);
        var partialOwn = Assert.Single(partialReversal.Value.Result.OwnChanges);
        Assert.Equal(10m, partialOwn.NewFulfilledAmount);
        Assert.Equal(10m, partialOwn.NewReservedAmount);
        Assert.Equal(0m, partialOwn.ResultingDeficitAmount);

        // 2. Unchanged-stock unlink with 20 free restores 20 reserved
        var unlink = await repo.BuildUsageProjectionAsync(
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
                ProposedPlanIngredientId: null,
                ProposedAmount: 20m,
                PackageDeltas: []
            )
        );
        Assert.True(unlink.IsSuccess, $"Unlink failed: {unlink.Error}");
        Assert.Equal(
            BrewSessionUsageProjection.UsageProjectionStatus.Valid,
            unlink.Value!.Result.Status
        );
        var unlinkPkg = Assert.Single(unlink.Value.Packages);
        Assert.Equal(20m, unlinkPkg.AmountBefore);
        Assert.Equal(20m, unlinkPkg.AmountAfter);
        var unlinkLine = Assert.Single(unlink.Value.AffectedLines);
        Assert.Equal(planIngId, unlinkLine.PlanIngredientId);
        Assert.Equal(20m, unlinkLine.EffectiveUsageBefore);
        Assert.Equal(0m, unlinkLine.EffectiveUsageAfter);
        var unlinkOwn = Assert.Single(unlink.Value.Result.OwnChanges);
        Assert.Equal(0m, unlinkOwn.NewFulfilledAmount);
        Assert.Equal(20m, unlinkOwn.NewReservedAmount);
        Assert.Equal(0m, unlinkOwn.ResultingDeficitAmount);

        // 3. Foreign owner session is rejected with NotFound
        var foreign = await repo.BuildUsageProjectionAsync(
            new(
                otherOwnerId,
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
                ProposedAmount: 5m,
                PackageDeltas: [new(package1Id, -5m)]
            )
        );
        Assert.False(foreign.IsSuccess);
        Assert.Equal(CommandFailureKind.NotFound, foreign.Error!.Kind);
    }

    [Fact]
    public async Task Projection_input_skips_terminal_immutable_own_fulfilled_pin_on_archived_package_while_preserving_active_pin_rejection()
    {
        var session = CreateStandardSession("Completed", concurrencyVersion: 1L);
        var pkgA = session.Packages.Single(p => p.Id == package1Id);
        pkgA.CurrentAmount = 0m;
        pkgA.ArchivedAt = baseNow.AddHours(-1);

        var pkgB = session.Packages.Single(p => p.Id == package2Id);
        pkgB.CurrentAmount = 15m;
        pkgB.ArchivedAt = null;

        var priorUsageId = Guid.NewGuid();
        var priorRevId = Guid.NewGuid();
        session.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = priorUsageId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = planIngId,
                InventoryItemId = package1Id,
                CanonicalIngredientId = canonicalHopId,
                StockMode = "Tracked",
                CurrentRevisionId = priorRevId,
                ConcurrencyVersion = 1L,
            }
        );
        session.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = priorRevId,
                UserId = ownerId,
                UsageId = priorUsageId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                OriginalName = "Archived Bag A",
                CanonicalAtUseId = canonicalHopId,
                Amount = 20m,
                Unit = "g",
                IsVoid = false,
            }
        );

        var ownResId = Guid.NewGuid();
        var ownRes = new InventoryReservationRow
        {
            Id = ownResId,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = planIngId,
            CanonicalIngredientId = canonicalHopId,
            InventoryItemId = package1Id,
            RequiredAmount = 20m,
            FulfilledAmount = 20m,
            ReservedAmount = 0m,
            RequiredUnit = "g",
            Status = "Fulfilled",
            ConcurrencyVersion = 1L,
        };
        session.Reservations.Add(ownRes);

        var otherPlanId = Guid.Parse("77777777-7777-7777-7777-777777775401");
        var otherPlanRevId = Guid.NewGuid();
        var otherResId = Guid.NewGuid();
        session.Plans.Add(
            new BrewPlanRow
            {
                Id = otherPlanId,
                UserId = ownerId,
                Name = "Future Plan B",
                Status = "Planned",
                ScheduledAt = baseNow.AddDays(3),
                ScheduledOn = DateOnly.FromDateTime(baseNow.AddDays(3).UtcDateTime),
                CurrentRevisionId = otherPlanRevId,
                ConcurrencyVersion = 1L,
            }
        );
        session.PlanRevisions.Add(
            new BrewPlanRevisionRow
            {
                Id = otherPlanRevId,
                UserId = ownerId,
                BrewPlanId = otherPlanId,
                RevisionNumber = 1,
                NameSnapshot = "Future Plan B",
            }
        );
        session.Reservations.Add(
            new InventoryReservationRow
            {
                Id = otherResId,
                UserId = ownerId,
                BrewPlanId = otherPlanId,
                PlanRevisionId = otherPlanRevId,
                PlanIngredientId = Guid.NewGuid(),
                CanonicalIngredientId = canonicalHopId,
                InventoryItemId = package2Id,
                RequiredAmount = 15m,
                FulfilledAmount = 0m,
                ReservedAmount = 15m,
                RequiredUnit = "g",
                Status = "Active",
                ConcurrencyVersion = 1L,
            }
        );

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        // 1. Terminal record of +5g from live B with explicit line L: Valid, 0 own changes, -5 other plan, A excluded
        var terminalRes = await repo.BuildUsageProjectionAsync(
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                SessionIsActive: false,
                Unit: "g",
                OperationKind: BrewSessionUsageWriteRepository
                    .BrewUsageProjectionOperationKind
                    .Record,
                ExistingUsageId: null,
                ProposedPlanIngredientId: planIngId,
                ProposedAmount: 5m,
                PackageDeltas: [new(package2Id, -5m)]
            )
        );
        Assert.True(terminalRes.IsSuccess, $"Terminal projection failed: {terminalRes.Error}");
        var ev = terminalRes.Value!;
        Assert.Equal(BrewSessionUsageProjection.UsageProjectionStatus.Valid, ev.Result.Status);
        Assert.DoesNotContain(ev.Packages, p => p.PackageId == package1Id);
        Assert.DoesNotContain(ev.Reservations, r => r.ReservationId == ownResId);
        Assert.Empty(ev.Result.OwnChanges);
        Assert.Empty(ev.Result.SiblingChanges);
        var otherCut = Assert.Single(ev.Result.OtherPlanChanges);
        Assert.Single(ev.Result.AllChanges);
        Assert.Equal(otherResId, otherCut.ReservationId);
        Assert.Equal(-5m, otherCut.ReservedDelta);

        // 2. Contradictory active positive own reservation on terminal session MUST still fail closed
        ownRes.Status = "Active";
        ownRes.ReservedAmount = 5m;
        var corruptTerminal = await repo.BuildUsageProjectionAsync(
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                SessionIsActive: false,
                Unit: "g",
                OperationKind: BrewSessionUsageWriteRepository
                    .BrewUsageProjectionOperationKind
                    .Record,
                ExistingUsageId: null,
                ProposedPlanIngredientId: planIngId,
                ProposedAmount: 5m,
                PackageDeltas: [new(package2Id, -5m)]
            )
        );
        Assert.False(corruptTerminal.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, corruptTerminal.Error!.Kind);

        // 3. Active session with Fulfilled own pin on archived A MUST still fail closed (active pin protection preserved)
        ownRes.Status = "Fulfilled";
        ownRes.ReservedAmount = 0m;
        session.Sessions.Single(s => s.Id == sessionId).Status = "Brewing";
        var activePinnedArchived = await repo.BuildUsageProjectionAsync(
            new(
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
                ProposedAmount: 5m,
                PackageDeltas: [new(package2Id, -5m)]
            )
        );
        Assert.False(activePinnedArchived.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, activePinnedArchived.Error!.Kind);
        Assert.Equal("InventoryItemId", activePinnedArchived.Error.Field);
    }

    [Fact]
    public async Task Projection_input_allows_historical_associate_on_archived_empty_package_while_excluding_it_from_live_supply_and_preserving_pins()
    {
        var baseNow = new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
        var ownerId = Guid.NewGuid();
        var otherOwnerId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var planRevisionId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var unpinnedLineId = Guid.NewGuid();
        var pinnedLineId = Guid.NewGuid();
        var archivedPkgId = Guid.NewGuid();
        var livePkgId = Guid.NewGuid();

        var session = new UsageAutoRecalcTestSession();
        session.Plans.Add(
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                Name = "Historical Associate Plan",
                Status = "Brewing",
                CurrentRevisionId = planRevisionId,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
            }
        );
        session.PlanRevisions.Add(
            new BrewPlanRevisionRow
            {
                Id = planRevisionId,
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
                PlanRevisionId = planRevisionId,
                Status = "Brewing",
                ConcurrencyVersion = 1L,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
            }
        );

        var archivedPkg = new InventoryItemRow
        {
            Id = archivedPkgId,
            UserId = ownerId,
            OriginalName = "Cascade Archived",
            CanonicalIngredientId = canonicalId,
            InitialUnit = "g",
            CurrentAmount = 0m,
            ConcurrencyVersion = 4L,
            ArchivedAt = baseNow.AddHours(-1),
            CreatedAt = baseNow.AddDays(-2),
            UpdatedAt = baseNow.AddHours(-1),
        };
        session.Packages.Add(archivedPkg);
        session.Packages.Add(
            new InventoryItemRow
            {
                Id = livePkgId,
                UserId = ownerId,
                OriginalName = "Cascade Live",
                CanonicalIngredientId = canonicalId,
                InitialUnit = "g",
                CurrentAmount = 50m,
                ConcurrencyVersion = 1L,
                CreatedAt = baseNow.AddDays(-1),
                UpdatedAt = baseNow,
            }
        );

        // Unpinned reservation on canonical C
        session.Reservations.Add(
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = unpinnedLineId,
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
            }
        );

        // Active reservation pinned directly to archivedPkgId
        session.Reservations.Add(
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = pinnedLineId,
                CanonicalIngredientId = canonicalId,
                InventoryItemId = archivedPkgId,
                RequiredUnit = "g",
                RequiredAmount = 10m,
                FulfilledAmount = 0m,
                ReservedAmount = 10m,
                Status = "Active",
                ConcurrencyVersion = 1L,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
            }
        );

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        // 1. Off-plan historical Associate on archived empty package succeeds and excludes archived package from live supply
        var offPlanRes = await repo.BuildUsageProjectionAsync(
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                SessionIsActive: true,
                Unit: "g",
                OperationKind: BrewSessionUsageWriteRepository
                    .BrewUsageProjectionOperationKind
                    .Associate,
                ExistingUsageId: null,
                ProposedPlanIngredientId: null,
                ProposedAmount: 5m,
                PackageDeltas: [new(archivedPkgId, 0m)]
            )
        );
        Assert.True(
            offPlanRes.IsSuccess,
            $"Off-plan archived Associate failed: {offPlanRes.Error}"
        );
        Assert.Equal(
            BrewSessionUsageProjection.UsageProjectionStatus.Valid,
            offPlanRes.Value!.Result.Status
        );
        Assert.DoesNotContain(offPlanRes.Value.Packages, p => p.PackageId == archivedPkgId);
        Assert.Empty(offPlanRes.Value.Result.AllChanges);

        // 2. On-plan historical Associate on unpinned canonical line keeps archived package out of live supply even for same canonical
        var onPlanRes = await repo.BuildUsageProjectionAsync(
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                SessionIsActive: true,
                Unit: "g",
                OperationKind: BrewSessionUsageWriteRepository
                    .BrewUsageProjectionOperationKind
                    .Associate,
                ExistingUsageId: null,
                ProposedPlanIngredientId: unpinnedLineId,
                ProposedAmount: 5m,
                PackageDeltas: [new(archivedPkgId, 0m)]
            )
        );
        Assert.True(onPlanRes.IsSuccess, $"On-plan archived Associate failed: {onPlanRes.Error}");
        Assert.DoesNotContain(onPlanRes.Value!.Packages, p => p.PackageId == archivedPkgId);
        Assert.Contains(onPlanRes.Value.Packages, p => p.PackageId == livePkgId);
        var ownFul = Assert.Single(onPlanRes.Value.Result.OwnChanges);
        Assert.Equal(5m, ownFul.FulfilledDelta);
        Assert.Equal(-5m, ownFul.ReservedDelta);

        // 3. Active reservation pinned to archived package STILL fails closed
        var activePinRes = await repo.BuildUsageProjectionAsync(
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                SessionIsActive: true,
                Unit: "g",
                OperationKind: BrewSessionUsageWriteRepository
                    .BrewUsageProjectionOperationKind
                    .Associate,
                ExistingUsageId: null,
                ProposedPlanIngredientId: pinnedLineId,
                ProposedAmount: 5m,
                PackageDeltas: [new(archivedPkgId, 0m)]
            )
        );
        Assert.False(activePinRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, activePinRes.Error!.Kind);
        Assert.Equal("InventoryItemId", activePinRes.Error.Field);

        // 4. Non-empty archived source fails closed
        archivedPkg.CurrentAmount = 5m;
        var nonEmptyArchived = await repo.BuildUsageProjectionAsync(
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                SessionIsActive: true,
                Unit: "g",
                OperationKind: BrewSessionUsageWriteRepository
                    .BrewUsageProjectionOperationKind
                    .Associate,
                ExistingUsageId: null,
                ProposedPlanIngredientId: null,
                ProposedAmount: 5m,
                PackageDeltas: [new(archivedPkgId, 0m)]
            )
        );
        Assert.False(nonEmptyArchived.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, nonEmptyArchived.Error!.Kind);
        Assert.Equal("InventoryItemId", nonEmptyArchived.Error.Field);
        archivedPkg.CurrentAmount = 0m;

        // 5. Wrong unit or foreign owner on archived source fails closed
        archivedPkg.InitialUnit = "ml";
        var wrongUnit = await repo.BuildUsageProjectionAsync(
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                SessionIsActive: true,
                Unit: "g",
                OperationKind: BrewSessionUsageWriteRepository
                    .BrewUsageProjectionOperationKind
                    .Associate,
                ExistingUsageId: null,
                ProposedPlanIngredientId: null,
                ProposedAmount: 5m,
                PackageDeltas: [new(archivedPkgId, 0m)]
            )
        );
        Assert.False(wrongUnit.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, wrongUnit.Error!.Kind);
        Assert.Equal("InventoryItemId", wrongUnit.Error.Field);
        archivedPkg.InitialUnit = "g";

        archivedPkg.UserId = otherOwnerId;
        var foreignOwner = await repo.BuildUsageProjectionAsync(
            new(
                ownerId,
                sessionId,
                planId,
                planRevisionId,
                SessionIsActive: true,
                Unit: "g",
                OperationKind: BrewSessionUsageWriteRepository
                    .BrewUsageProjectionOperationKind
                    .Associate,
                ExistingUsageId: null,
                ProposedPlanIngredientId: null,
                ProposedAmount: 5m,
                PackageDeltas: [new(archivedPkgId, 0m)]
            )
        );
        Assert.False(foreignOwner.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, foreignOwner.Error!.Kind);
        Assert.Equal("InventoryItemId", foreignOwner.Error.Field);
        archivedPkg.UserId = ownerId;

        // 6. Non-Associate movement on archived package still fails closed
        var recordOnArchived = await repo.BuildUsageProjectionAsync(
            new(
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
                ProposedPlanIngredientId: null,
                ProposedAmount: 5m,
                PackageDeltas: [new(archivedPkgId, -5m)]
            )
        );
        Assert.False(recordOnArchived.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, recordOnArchived.Error!.Kind);
        Assert.Equal("InventoryItemId", recordOnArchived.Error.Field);
    }
}
