using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed partial class BrewSessionUsageAutoRecalculationTests
{
    private static readonly Guid linePos1Id = Guid.Parse("99999999-9999-9999-9999-999999999911");
    private static readonly Guid linePos2AId = Guid.Parse("99999999-9999-9999-9999-999999999912");
    private static readonly Guid linePos2BId = Guid.Parse("99999999-9999-9999-9999-999999999913");
    private static readonly Guid lineSubId = Guid.Parse("99999999-9999-9999-9999-999999999914");
    private static readonly Guid otherRevisionId = Guid.Parse(
        "77777777-7777-7777-7777-777777777799"
    );
    private static readonly Guid otherPkgId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc9");

    [Fact]
    public async Task Tracked_record_and_associate_require_plan_line_choice_when_ambiguous_before_confirmation_with_zero_writes()
    {
        var session = CreateStandardSession("Completed", concurrencyVersion: 1L);
        session.PlanIngredients.Clear();
        session.PlanIngredients.AddRange([
            // Inserted out of order to prove deterministic Position then Id ordering
            new BrewPlanIngredientRow
            {
                Id = linePos2BId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                CanonicalIngredientId = canonicalHopId,
                OriginalName = "Late Boil B",
                Amount = 10m,
                Unit = "g",
                StockMode = "Tracked",
                Position = 2,
                Stage = "Boil",
            },
            new BrewPlanIngredientRow
            {
                Id = linePos1Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                CanonicalIngredientId = canonicalHopId,
                OriginalName = "Bittering",
                Amount = 20m,
                Unit = "g",
                StockMode = "Tracked",
                Position = 1,
                Stage = "Boil",
            },
            new BrewPlanIngredientRow
            {
                Id = linePos2AId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                CanonicalIngredientId = canonicalHopId,
                OriginalName = "Late Boil A",
                Amount = 15m,
                Unit = "g",
                StockMode = "Tracked",
                Position = 2,
                Stage = "Whirlpool",
            },
            // Non-matching lines (must NOT appear in choices)
            new BrewPlanIngredientRow
            {
                Id = Guid.NewGuid(),
                UserId = otherOwnerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                CanonicalIngredientId = canonicalHopId,
                OriginalName = "Foreign Owner",
                Amount = 5m,
                Unit = "g",
                StockMode = "Tracked",
                Position = 0,
                Stage = "Boil",
            },
            new BrewPlanIngredientRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = otherRevisionId,
                CanonicalIngredientId = canonicalHopId,
                OriginalName = "Other Revision",
                Amount = 5m,
                Unit = "g",
                StockMode = "Tracked",
                Position = 0,
                Stage = "Boil",
            },
            new BrewPlanIngredientRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                CanonicalIngredientId = canonicalHopId,
                OriginalName = "Wrong Unit",
                Amount = 5m,
                Unit = "ml",
                StockMode = "Tracked",
                Position = 0,
                Stage = "Boil",
            },
            new BrewPlanIngredientRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                CanonicalIngredientId = canonicalHopId,
                OriginalName = "Assumed Line",
                Amount = 5m,
                Unit = "g",
                StockMode = "AssumedAvailable",
                Position = 0,
                Stage = "Boil",
            },
            new BrewPlanIngredientRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                CanonicalIngredientId = canonicalHopId,
                UnmappedPackageId = otherPkgId,
                OriginalName = "Pinned Other Pkg",
                Amount = 5m,
                Unit = "g",
                StockMode = "Tracked",
                Position = 0,
                Stage = "Boil",
            },
        ]);

        var txId = Guid.NewGuid();
        session.Transactions.Add(
            new InventoryTransactionRow
            {
                Id = txId,
                UserId = ownerId,
                InventoryItemId = package1Id,
                OperationId = Guid.NewGuid(),
                LineNumber = 0,
                Kind = "Waste",
                AmountDelta = -50m,
                Reason = "Earlier",
                OccurredAt = baseNow.AddHours(-1),
                CreatedAt = baseNow.AddHours(-1),
            }
        );

        using var db = CreateDummyDbContext(baseNow);
        var recalcSpy = new CountingNoOpRecalculator();
        var repo = CreateRealRepo(session, recalcOverride: recalcSpy, dbOverride: db);

        var resPos1 = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = linePos1Id,
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 20m,
            FulfilledAmount = 0m,
            ReservedAmount = 20m,
            RequiredUnit = "g",
            Status = "Active",
            ConcurrencyVersion = 1L,
        };
        var resPos2A = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = linePos2AId,
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 15m,
            FulfilledAmount = 0m,
            ReservedAmount = 15m,
            RequiredUnit = "g",
            Status = "Active",
            ConcurrencyVersion = 1L,
        };
        var resPos2B = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = linePos2BId,
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 10m,
            FulfilledAmount = 0m,
            ReservedAmount = 10m,
            RequiredUnit = "g",
            Status = "Active",
            ConcurrencyVersion = 1L,
        };
        session.Reservations.AddRange([resPos1, resPos2A, resPos2B]);
        var stockBefore = session.Packages.Single(p => p.Id == package1Id).CurrentAmount;

        // Record ambiguous even with ConfirmCrossPlanReservationImpact & ConfirmTerminalSessionMutation = true
        var recChoice = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "amb-rec",
                expectedSessionVersion: 1L,
                stockMode: "Tracked",
                inventoryItemId: package1Id,
                originalName: null,
                amount: 10m
            ) with
            {
                PlanIngredientId = null,
                OutsidePlan = false,
                ConfirmCrossPlanReservationImpact = true,
                ConfirmTerminalSessionMutation = true,
            }
        );
        Assert.True(recChoice.IsSuccess, $"Expected choice gate: {recChoice.Error}");
        Assert.Equal(
            BrewIngredientUsageOperationStatus.PlanIngredientChoiceRequired,
            recChoice.Value!.Status
        );
        Assert.NotNull(recChoice.Value.PlanIngredientChoices);
        Assert.Equal(
            [linePos1Id, linePos2AId, linePos2BId],
            recChoice.Value.PlanIngredientChoices!.Select(c => c.PlanIngredientId).ToArray()
        );
        Assert.Equal("Bittering", recChoice.Value.PlanIngredientChoices![0].OriginalName);
        Assert.Equal(1, recChoice.Value.PlanIngredientChoices[0].Position);
        Assert.Equal("Boil", recChoice.Value.PlanIngredientChoices[0].Stage);
        Assert.Equal(20m, recChoice.Value.PlanIngredientChoices[0].Amount);
        Assert.Equal("g", recChoice.Value.PlanIngredientChoices[0].Unit);
        Assert.Empty(session.Usages);
        Assert.Empty(session.Operations);
        Assert.Empty(session.Allocations);
        Assert.Empty(session.Events);
        Assert.Empty(session.Audits);
        Assert.Empty(session.ReservationEvents);
        Assert.Single(session.Transactions);
        Assert.Equal(stockBefore, session.Packages.Single(p => p.Id == package1Id).CurrentAmount);
        Assert.Equal(0m, resPos1.FulfilledAmount);
        Assert.Equal(20m, resPos1.ReservedAmount);
        Assert.Equal(0m, resPos2A.FulfilledAmount);
        Assert.Equal(15m, resPos2A.ReservedAmount);
        Assert.Equal(0m, resPos2B.FulfilledAmount);
        Assert.Equal(10m, resPos2B.ReservedAmount);
        Assert.Equal(1L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Equal(0, recalcSpy.CallCount);

        // Associate ambiguous even with ConfirmAssociation & ConfirmTerminalSessionMutation = true
        var assocChoice = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "amb-assoc",
                new string('a', 64),
                sessionId,
                1L,
                txId,
                10m,
                PlanIngredientId: null,
                Notes: null,
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: true,
                OutsidePlan: false
            )
        );
        Assert.True(assocChoice.IsSuccess, $"Expected assoc choice gate: {assocChoice.Error}");
        Assert.Equal(
            BrewIngredientUsageOperationStatus.PlanIngredientChoiceRequired,
            assocChoice.Value!.Status
        );
        Assert.Equal(
            [linePos1Id, linePos2AId, linePos2BId],
            assocChoice.Value.PlanIngredientChoices!.Select(c => c.PlanIngredientId).ToArray()
        );
        Assert.Empty(session.Usages);
        Assert.Empty(session.Operations);
        Assert.Empty(session.Allocations);
        Assert.Empty(session.Events);
        Assert.Empty(session.Audits);
        Assert.Empty(session.ReservationEvents);
        Assert.Single(session.Transactions);
        Assert.Equal(stockBefore, session.Packages.Single(p => p.Id == package1Id).CurrentAmount);
        Assert.Equal(1L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(2, session.RollbackCount);
        Assert.Equal(0, recalcSpy.CallCount);

        // Active session: retry BOTH with their SAME unconsumed idempotency keys and explicit choices;
        // only the chosen reservation is fulfilled in each case!
        session.Sessions[0].Status = "Brewing";

        var recResolved = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "amb-rec",
                expectedSessionVersion: 1L,
                stockMode: "Tracked",
                inventoryItemId: package1Id,
                originalName: null,
                amount: 10m
            ) with
            {
                PlanIngredientId = linePos2AId,
                OutsidePlan = false,
            }
        );
        Assert.True(recResolved.IsSuccess, $"Expected record retry success: {recResolved.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, recResolved.Value!.Status);
        Assert.Equal(linePos2AId, recResolved.Value.Usage!.PlanIngredientId);
        Assert.Null(recResolved.Value.PlanIngredientChoices);
        Assert.Equal(0m, resPos1.FulfilledAmount);
        Assert.Equal(10m, resPos2A.FulfilledAmount);
        Assert.Equal(5m, resPos2A.ReservedAmount);
        Assert.Equal(0m, resPos2B.FulfilledAmount);

        var assocResolved = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "amb-assoc",
                new string('a', 64),
                sessionId,
                2L,
                txId,
                10m,
                PlanIngredientId: linePos2BId,
                Notes: "Chosen line 2B",
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: false,
                OutsidePlan: false
            )
        );
        Assert.True(
            assocResolved.IsSuccess,
            $"Expected assoc retry success: {assocResolved.Error}"
        );
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, assocResolved.Value!.Status);
        Assert.Equal(linePos2BId, assocResolved.Value.Usage!.PlanIngredientId);
        Assert.Null(assocResolved.Value.PlanIngredientChoices);
        Assert.Equal(0m, resPos1.FulfilledAmount);
        Assert.Equal(10m, resPos2A.FulfilledAmount);
        Assert.Equal(10m, resPos2B.FulfilledAmount);
        Assert.Equal(0m, resPos2B.ReservedAmount);
        Assert.Equal("Fulfilled", resPos2B.Status);
        // Physical stock decreased ONLY by the 10g Record, never by Associate
        Assert.Equal(
            stockBefore - 10m,
            session.Packages.Single(p => p.Id == package1Id).CurrentAmount
        );
    }

    [Fact]
    public async Task Unique_resolution_persists_line_and_replays_while_outside_plan_explicit_unreserved_and_terminal_never_fallback()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        session.PlanIngredients.Clear();
        session.PlanIngredients.Add(
            new BrewPlanIngredientRow
            {
                Id = linePos1Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                CanonicalIngredientId = canonicalHopId,
                OriginalName = "Unique Hop",
                Amount = 20m,
                Unit = "g",
                StockMode = "Tracked",
                Position = 1,
                Stage = "Boil",
            }
        );
        session.PlanIngredients.Add(
            new BrewPlanIngredientRow
            {
                Id = lineSubId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                CanonicalIngredientId = canonicalMaltId,
                OriginalName = "Unreserved Line",
                Amount = 100m,
                Unit = "g",
                StockMode = "Tracked",
                Position = 2,
                Stage = "Mash",
            }
        );
        var res = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = linePos1Id,
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 20m,
            FulfilledAmount = 0m,
            ReservedAmount = 20m,
            RequiredUnit = "g",
            Status = "Active",
            ConcurrencyVersion = 1L,
        };
        session.Reservations.Add(res);

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        // 1. Explicit OutsidePlan=true leaves PlanIngredientId=null and does NOT fulfill res
        var outside = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "pl-outside",
                expectedSessionVersion: 1L,
                stockMode: "Tracked",
                inventoryItemId: package1Id,
                originalName: null,
                amount: 5m
            ) with
            {
                PlanIngredientId = null,
                OutsidePlan = true,
            }
        );
        Assert.True(outside.IsSuccess, $"OutsidePlan failed: {outside.Error}");
        Assert.Null(outside.Value!.Usage!.PlanIngredientId);
        Assert.Null(outside.Value.PlanIngredientChoices);
        Assert.Equal(0m, res.FulfilledAmount);

        // 2. Explicit unreserved line (intentional substitution) does NOT fall back to linePos1Id's reservation
        var explicitSub = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "pl-sub",
                expectedSessionVersion: 2L,
                stockMode: "Tracked",
                inventoryItemId: package1Id,
                originalName: null,
                amount: 5m
            ) with
            {
                PlanIngredientId = lineSubId,
            }
        );
        Assert.True(explicitSub.IsSuccess, $"Explicit sub failed: {explicitSub.Error}");
        Assert.Equal(lineSubId, explicitSub.Value!.Usage!.PlanIngredientId);
        Assert.Equal(0m, res.FulfilledAmount);

        // 3. Unique resolution (null PlanIngredientId, OutsidePlan=false) persists linePos1Id, fulfills res, and replays identically with PlanIngredientChoices=null
        var uniqueCmd = CreateRecordCmd(
            "pl-unique",
            expectedSessionVersion: 3L,
            stockMode: "Tracked",
            inventoryItemId: package1Id,
            originalName: null,
            amount: 20m
        ) with
        {
            PlanIngredientId = null,
            OutsidePlan = false,
        };
        var unique = await repo.RecordIngredientUsageAsync(ownerId, uniqueCmd);
        Assert.True(unique.IsSuccess, $"Unique resolve failed: {unique.Error}");
        Assert.Equal(linePos1Id, unique.Value!.Usage!.PlanIngredientId);
        Assert.Null(unique.Value.PlanIngredientChoices);
        Assert.Equal(20m, res.FulfilledAmount);
        Assert.Equal("Fulfilled", res.Status);

        var replay = await repo.RecordIngredientUsageAsync(ownerId, uniqueCmd);
        Assert.True(replay.IsSuccess && replay.Value!.WasReplayed);
        Assert.Equal(linePos1Id, replay.Value.Usage!.PlanIngredientId);
        Assert.Null(replay.Value.PlanIngredientChoices);

        // 4. AssumedAvailable with OutsidePlan=true does NOT grant permission without owner policy
        var assumedOutside = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "pl-assumed-outside",
                expectedSessionVersion: 4L,
                stockMode: "AssumedAvailable",
                inventoryItemId: null,
                canonicalIngredientId: null,
                originalName: "Unknown Salt",
                amount: 5m
            ) with
            {
                PlanIngredientId = null,
                OutsidePlan = true,
            }
        );
        Assert.False(assumedOutside.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, assumedOutside.Error!.Kind);
        Assert.Equal("StockMode", assumedOutside.Error.Field);
    }

    [Fact]
    public async Task Zero_matches_non_active_reservation_and_terminal_session_never_fulfill()
    {
        var session = CreateStandardSession("Completed", concurrencyVersion: 1L);
        session.PlanIngredients.Clear();
        session.PlanIngredients.Add(
            new BrewPlanIngredientRow
            {
                Id = linePos1Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                CanonicalIngredientId = canonicalHopId,
                OriginalName = "Terminal Hop",
                Amount = 20m,
                Unit = "g",
                StockMode = "Tracked",
                Position = 1,
                Stage = "Boil",
            }
        );
        // Contradictory active positive own reservation on terminal session fails closed with zero writes
        var activeContradiction = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = linePos1Id,
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 20m,
            FulfilledAmount = 0m,
            ReservedAmount = 20m,
            RequiredUnit = "g",
            Status = "Active",
            ConcurrencyVersion = 1L,
        };
        session.Reservations.Add(activeContradiction);

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        var contradictory = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "pl-term-contradiction",
                expectedSessionVersion: 1L,
                stockMode: "Tracked",
                inventoryItemId: package1Id,
                originalName: null,
                amount: 10m
            ) with
            {
                PlanIngredientId = null,
                ConfirmTerminalSessionMutation = true,
            }
        );
        Assert.False(contradictory.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, contradictory.Error!.Kind);
        Assert.Equal(0m, activeContradiction.FulfilledAmount);
        Assert.Equal(20m, activeContradiction.ReservedAmount);
        Assert.Empty(session.Usages);
        Assert.Empty(session.Transactions);
        Assert.Empty(session.Operations);
        Assert.Empty(session.ReservationEvents);
        Assert.Empty(session.PlanImpacts);
        Assert.Equal(1L, session.Sessions[0].ConcurrencyVersion);

        // Terminal session with released historical reservation resolves unique linePos1Id, never fulfills
        session.Reservations.Clear();
        var terminalRes = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = linePos1Id,
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 20m,
            FulfilledAmount = 0m,
            ReservedAmount = 0m,
            RequiredUnit = "g",
            Status = "Released",
            ConcurrencyVersion = 1L,
        };
        session.Reservations.Add(terminalRes);

        var term = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "pl-term",
                expectedSessionVersion: 1L,
                stockMode: "Tracked",
                inventoryItemId: package1Id,
                originalName: null,
                amount: 10m
            ) with
            {
                PlanIngredientId = null,
                ConfirmTerminalSessionMutation = true,
            }
        );
        Assert.True(term.IsSuccess, $"Terminal record failed: {term.Error}");
        Assert.Equal(linePos1Id, term.Value!.Usage!.PlanIngredientId);
        Assert.Equal(0m, terminalRes.FulfilledAmount);

        // Unmapped package with null canonical and 0 matching lines resolves to null (outside)
        var unmappedPkg = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc8");
        session.Packages.Add(
            new InventoryItemRow
            {
                Id = unmappedPkg,
                UserId = ownerId,
                OriginalName = "Mystery Adjunct",
                CanonicalIngredientId = null,
                InitialAmount = 100m,
                CurrentAmount = 100m,
                InitialUnit = "g",
                IngredientKind = "Adjunct",
                PackageState = "Open",
                ConcurrencyVersion = 1L,
            }
        );
        var zeroMatch = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "pl-zero",
                expectedSessionVersion: 2L,
                stockMode: "Tracked",
                inventoryItemId: unmappedPkg,
                originalName: null,
                amount: 5m
            ) with
            {
                PlanIngredientId = null,
                ConfirmTerminalSessionMutation = true,
            }
        );
        Assert.True(zeroMatch.IsSuccess, $"Zero match failed: {zeroMatch.Error}");
        Assert.Null(zeroMatch.Value!.Usage!.PlanIngredientId);
        Assert.Equal(0m, terminalRes.FulfilledAmount);
    }

    [Fact]
    public async Task Associate_covers_unique_canonical_and_unmapped_pin_explicit_selection_outside_plan_replay_and_not_found()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        var unmappedPkgId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc7");
        var pinnedLineId = Guid.Parse("99999999-9999-9999-9999-999999999915");
        session.Packages.Add(
            new InventoryItemRow
            {
                Id = unmappedPkgId,
                UserId = ownerId,
                OriginalName = "Custom Spice",
                CanonicalIngredientId = null,
                InitialAmount = 50m,
                CurrentAmount = 50m,
                InitialUnit = "g",
                IngredientKind = "Adjunct",
                PackageState = "Open",
                ConcurrencyVersion = 1L,
            }
        );

        session.PlanIngredients.Clear();
        session.PlanIngredients.AddRange([
            new BrewPlanIngredientRow
            {
                Id = linePos1Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                CanonicalIngredientId = canonicalHopId,
                OriginalName = "Unique Hop Line",
                Amount = 30m,
                Unit = "g",
                StockMode = "Tracked",
                Position = 1,
                Stage = "Boil",
            },
            new BrewPlanIngredientRow
            {
                Id = pinnedLineId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                CanonicalIngredientId = null,
                UnmappedPackageId = unmappedPkgId,
                OriginalName = "Pinned Spice Line",
                Amount = 15m,
                Unit = "g",
                StockMode = "Tracked",
                Position = 2,
                Stage = "Boil",
            },
            new BrewPlanIngredientRow
            {
                Id = lineSubId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                CanonicalIngredientId = canonicalMaltId,
                OriginalName = "Explicit Unreserved",
                Amount = 50m,
                Unit = "g",
                StockMode = "Tracked",
                Position = 3,
                Stage = "Mash",
            },
        ]);

        var resHop = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = linePos1Id,
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 30m,
            FulfilledAmount = 0m,
            ReservedAmount = 30m,
            RequiredUnit = "g",
            Status = "Active",
            ConcurrencyVersion = 1L,
        };
        var resPin = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = pinnedLineId,
            CanonicalIngredientId = null,
            InventoryItemId = unmappedPkgId,
            RequiredAmount = 15m,
            FulfilledAmount = 0m,
            ReservedAmount = 15m,
            RequiredUnit = "g",
            Status = "Active",
            ConcurrencyVersion = 1L,
        };
        session.Reservations.AddRange([resHop, resPin]);

        var txHopId = Guid.NewGuid();
        var txPinId = Guid.NewGuid();
        session.Transactions.AddRange([
            new InventoryTransactionRow
            {
                Id = txHopId,
                UserId = ownerId,
                InventoryItemId = package1Id,
                OperationId = Guid.NewGuid(),
                LineNumber = 0,
                Kind = "Waste",
                AmountDelta = -50m,
                Reason = "Earlier hop",
                OccurredAt = baseNow.AddHours(-2),
                CreatedAt = baseNow.AddHours(-2),
            },
            new InventoryTransactionRow
            {
                Id = txPinId,
                UserId = ownerId,
                InventoryItemId = unmappedPkgId,
                OperationId = Guid.NewGuid(),
                LineNumber = 0,
                Kind = "Waste",
                AmountDelta = -20m,
                Reason = "Earlier spice",
                OccurredAt = baseNow.AddHours(-1),
                CreatedAt = baseNow.AddHours(-1),
            },
        ]);

        var hopStockBefore = session.Packages.Single(p => p.Id == package1Id).CurrentAmount;
        var pinStockBefore = session.Packages.Single(p => p.Id == unmappedPkgId).CurrentAmount;

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        // 1. Unknown/foreign explicit PlanIngredientId -> NotFound on both Record and Associate, zero writes
        var recForeign = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "rec-foreign",
                expectedSessionVersion: 1L,
                stockMode: "Tracked",
                inventoryItemId: package1Id,
                originalName: null,
                amount: 5m
            ) with
            {
                PlanIngredientId = foreignPlanIngId,
            }
        );
        Assert.False(recForeign.IsSuccess);
        Assert.Equal(CommandFailureKind.NotFound, recForeign.Error!.Kind);
        Assert.Equal("PlanIngredientId", recForeign.Error.Field);

        var assocForeign = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "assoc-foreign",
                new string('a', 64),
                sessionId,
                1L,
                txHopId,
                5m,
                PlanIngredientId: foreignPlanIngId,
                Notes: null,
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: false
            )
        );
        Assert.False(assocForeign.IsSuccess);
        Assert.Equal(CommandFailureKind.NotFound, assocForeign.Error!.Kind);
        Assert.Equal("PlanIngredientId", assocForeign.Error.Field);
        Assert.Empty(session.Usages);
        Assert.Empty(session.Operations);

        // 2. Associate explicit OutsidePlan=true -> null line, no fulfillment, zero stock change
        var assocOut = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "assoc-out",
                new string('a', 64),
                sessionId,
                1L,
                txHopId,
                5m,
                PlanIngredientId: null,
                Notes: "Outside",
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: false,
                OutsidePlan: true
            )
        );
        Assert.True(assocOut.IsSuccess, $"Assoc outside failed: {assocOut.Error}");
        Assert.Null(assocOut.Value!.Usage!.PlanIngredientId);
        Assert.Null(assocOut.Value.PlanIngredientChoices);
        Assert.Equal(0m, resHop.FulfilledAmount);
        Assert.Equal(
            hopStockBefore,
            session.Packages.Single(p => p.Id == package1Id).CurrentAmount
        );

        // 3. Associate explicit unreserved line -> no fallback to competing resHop
        var assocSub = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "assoc-sub",
                new string('a', 64),
                sessionId,
                2L,
                txHopId,
                5m,
                PlanIngredientId: lineSubId,
                Notes: "Sub",
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: false
            )
        );
        Assert.True(assocSub.IsSuccess, $"Assoc sub failed: {assocSub.Error}");
        Assert.Equal(lineSubId, assocSub.Value!.Usage!.PlanIngredientId);
        Assert.Equal(0m, resHop.FulfilledAmount);
        Assert.Equal(
            hopStockBefore,
            session.Packages.Single(p => p.Id == package1Id).CurrentAmount
        );

        // 4. Associate unique canonical match -> persists linePos1Id, fulfills resHop, replays with original preview & PlanIngredientChoices=null
        var assocUniqueCmd = new PreparedAssociateBrewUsageTransaction(
            "assoc-uniq-hop",
            new string('a', 64),
            sessionId,
            3L,
            txHopId,
            20m,
            PlanIngredientId: null,
            Notes: "Unique hop",
            ConfirmAssociation: true,
            ConfirmTerminalSessionMutation: false
        );
        var assocUnique = await repo.AssociateStandaloneTransactionAsync(ownerId, assocUniqueCmd);
        Assert.True(assocUnique.IsSuccess, $"Assoc unique hop failed: {assocUnique.Error}");
        Assert.Equal(linePos1Id, assocUnique.Value!.Usage!.PlanIngredientId);
        Assert.Null(assocUnique.Value.PlanIngredientChoices);
        Assert.Equal(20m, resHop.FulfilledAmount);
        Assert.Equal(10m, resHop.ReservedAmount);
        Assert.Equal(10m, assocUnique.Value.AssociationPreview!.AlreadyAllocatedAmount);
        Assert.Equal(40m, assocUnique.Value.AssociationPreview.RemainingAllocatableAmount);
        Assert.Equal(
            hopStockBefore,
            session.Packages.Single(p => p.Id == package1Id).CurrentAmount
        );

        var assocReplay = await repo.AssociateStandaloneTransactionAsync(ownerId, assocUniqueCmd);
        Assert.True(assocReplay.IsSuccess && assocReplay.Value!.WasReplayed);
        Assert.Equal(linePos1Id, assocReplay.Value.Usage!.PlanIngredientId);
        Assert.Null(assocReplay.Value.PlanIngredientChoices);
        Assert.Equal(assocUnique.Value.AssociationPreview, assocReplay.Value.AssociationPreview);

        // 5. Associate unique exact UnmappedPackageId pin -> persists pinnedLineId, fulfills resPin, zero stock change
        var assocPin = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "assoc-uniq-pin",
                new string('a', 64),
                sessionId,
                4L,
                txPinId,
                15m,
                PlanIngredientId: null,
                Notes: "Unique pin",
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: false
            )
        );
        Assert.True(assocPin.IsSuccess, $"Assoc unique pin failed: {assocPin.Error}");
        Assert.Equal(pinnedLineId, assocPin.Value!.Usage!.PlanIngredientId);
        Assert.Null(assocPin.Value.PlanIngredientChoices);
        Assert.Equal(15m, resPin.FulfilledAmount);
        Assert.Equal(0m, resPin.ReservedAmount);
        Assert.Equal("Fulfilled", resPin.Status);
        Assert.Equal(
            pinStockBefore,
            session.Packages.Single(p => p.Id == unmappedPkgId).CurrentAmount
        );
    }

    [Fact]
    public async Task Active_session_does_not_fulfill_released_or_cancelled_reservations()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        session.PlanIngredients.Clear();
        session.PlanIngredients.AddRange([
            new BrewPlanIngredientRow
            {
                Id = linePos1Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                CanonicalIngredientId = canonicalHopId,
                OriginalName = "Released Line",
                Amount = 20m,
                Unit = "g",
                StockMode = "Tracked",
                Position = 1,
                Stage = "Boil",
            },
            new BrewPlanIngredientRow
            {
                Id = linePos2AId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                CanonicalIngredientId = canonicalHopId,
                OriginalName = "Cancelled Line",
                Amount = 20m,
                Unit = "g",
                StockMode = "Tracked",
                Position = 2,
                Stage = "Boil",
            },
        ]);

        var resReleased = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = linePos1Id,
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 20m,
            FulfilledAmount = 0m,
            ReservedAmount = 0m,
            RequiredUnit = "g",
            Status = "Released",
            ConcurrencyVersion = 1L,
        };
        var resCancelled = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = linePos2AId,
            CanonicalIngredientId = canonicalHopId,
            RequiredAmount = 20m,
            FulfilledAmount = 0m,
            ReservedAmount = 0m,
            RequiredUnit = "g",
            Status = "Cancelled",
            ConcurrencyVersion = 1L,
        };
        session.Reservations.AddRange([resReleased, resCancelled]);

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        var rec1 = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "inactive-rel",
                expectedSessionVersion: 1L,
                stockMode: "Tracked",
                inventoryItemId: package1Id,
                originalName: null,
                amount: 10m
            ) with
            {
                PlanIngredientId = linePos1Id,
            }
        );
        Assert.True(rec1.IsSuccess);
        Assert.Equal(0m, resReleased.FulfilledAmount);
        Assert.Equal(0m, resReleased.ReservedAmount);
        Assert.Equal("Released", resReleased.Status);

        var rec2 = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "inactive-can",
                expectedSessionVersion: 2L,
                stockMode: "Tracked",
                inventoryItemId: package1Id,
                originalName: null,
                amount: 10m
            ) with
            {
                PlanIngredientId = linePos2AId,
            }
        );
        Assert.True(rec2.IsSuccess);
        Assert.Equal(0m, resCancelled.FulfilledAmount);
        Assert.Equal(0m, resCancelled.ReservedAmount);
        Assert.Equal("Cancelled", resCancelled.Status);
    }

    private sealed class CountingNoOpRecalculator : IBrewActualResultAutoRecalculator
    {
        public int CallCount { get; private set; }

        public Task<
            CommandResult<BrewActualResultAutoRecalculationResult>
        > ApplyAfterDomainFlushAsync(
            BrewBotApp.Infrastructure.Persistence.Models.Brewing.BrewSessionRow session,
            BrewActualResultWriteContext context,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            return Task.FromResult(
                CommandResult<BrewActualResultAutoRecalculationResult>.Success(
                    new BrewActualResultAutoRecalculationResult(null)
                )
            );
        }
    }
}
