using System.Text.Json;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionAnalysisReadRepositoryPackageSwapTests
{
    private static readonly Guid ownerId = Guid.Parse("50000000-0000-0000-0000-000000000001");
    private static readonly Guid planId = Guid.Parse("50000000-0000-0000-0000-000000000002");
    private static readonly Guid planRevId = Guid.Parse("50000000-0000-0000-0000-000000000003");
    private static readonly Guid sessionId = Guid.Parse("50000000-0000-0000-0000-000000000004");
    private static readonly DateTimeOffset t0 = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("same_package_P_to_P")]
    [InlineData("target_null_P_to_null")]
    public async Task ListSessionTimelineAsync_rejects_contradictory_typed_v1_package_swap_and_preserves_raw_event(
        string mode
    )
    {
        var pkgP = Guid.NewGuid();
        Guid? afterPkg = mode == "same_package_P_to_P" ? pkgP : null;
        var (uow, oldRev2Id, newRev1Id, swapEventId) = BuildSingleSwapScenario(
            beforeInventoryId: pkgP,
            afterInventoryId: afterPkg,
            isTypedV1: true
        );

        var repo = new BrewSessionAnalysisReadRepository(uow);
        var result = await repo.ListSessionTimelineAsync(
            ownerId,
            new BrewSessionTimelineQuery(sessionId, IncludeVoidedUsages: true)
        );

        Assert.True(result.IsSuccess);
        Assert.Contains(
            result.Value!.Events,
            e => e.EventId == swapEventId && e.Kind == "IngredientUsagePackageReplaced"
        );
        var allRevs = result
            .Value.UsageHistory.SelectMany(u => u.Revisions)
            .ToDictionary(r => r.RevisionId);
        Assert.Null(allRevs[oldRev2Id].Correction);
        Assert.Null(allRevs[newRev1Id].Correction);
    }

    [Theory]
    [InlineData("same_package_P_to_P")]
    [InlineData("target_null_P_to_null")]
    public async Task ListSessionTimelineAsync_rejects_contradictory_legacy_package_swap_and_preserves_raw_event(
        string mode
    )
    {
        var pkgP = Guid.NewGuid();
        Guid? afterPkg = mode == "same_package_P_to_P" ? pkgP : null;
        var (uow, oldRev2Id, newRev1Id, swapEventId) = BuildSingleSwapScenario(
            beforeInventoryId: pkgP,
            afterInventoryId: afterPkg,
            isTypedV1: false
        );

        var repo = new BrewSessionAnalysisReadRepository(uow);
        var result = await repo.ListSessionTimelineAsync(
            ownerId,
            new BrewSessionTimelineQuery(sessionId, IncludeVoidedUsages: true)
        );

        Assert.True(result.IsSuccess);
        Assert.Contains(
            result.Value!.Events,
            e => e.EventId == swapEventId && e.Kind == "IngredientUsagePackageReplaced"
        );
        var allRevs = result
            .Value.UsageHistory.SelectMany(u => u.Revisions)
            .ToDictionary(r => r.RevisionId);
        Assert.Null(allRevs[oldRev2Id].Correction);
        Assert.Null(allRevs[newRev1Id].Correction);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task ListSessionTimelineAsync_accepts_writer_valid_package_swaps_P_to_Q_and_null_to_P_without_inferring_legacy_fields(
        bool isTypedV1,
        bool isNullToP
    )
    {
        Guid? beforePkg = isNullToP ? null : Guid.NewGuid();
        var afterPkg = Guid.NewGuid();
        var (uow, oldRev2Id, newRev1Id, swapEventId) = BuildSingleSwapScenario(
            beforeInventoryId: beforePkg,
            afterInventoryId: afterPkg,
            isTypedV1: isTypedV1
        );

        var repo = new BrewSessionAnalysisReadRepository(uow);
        var result = await repo.ListSessionTimelineAsync(
            ownerId,
            new BrewSessionTimelineQuery(sessionId, IncludeVoidedUsages: true)
        );

        Assert.True(result.IsSuccess);
        var allRevs = result
            .Value!.UsageHistory.SelectMany(u => u.Revisions)
            .ToDictionary(r => r.RevisionId);
        var voidCorr = allRevs[oldRev2Id].Correction;
        var newCorr = allRevs[newRev1Id].Correction;
        Assert.NotNull(voidCorr);
        Assert.NotNull(newCorr);
        Assert.Equal("PackageSwap", voidCorr!.Action);
        Assert.Equal("PackageSwap", newCorr!.Action);
        Assert.Equal(swapEventId, voidCorr.EventId);
        Assert.Equal(swapEventId, newCorr.EventId);

        if (isTypedV1)
        {
            Assert.Equal(beforePkg, newCorr.BeforeInventoryItemId);
            Assert.Equal(afterPkg, newCorr.AfterInventoryItemId);
        }
        else
        {
            // Never infer missing legacy metadata fields.
            Assert.Null(newCorr.BeforeInventoryItemId);
            Assert.Null(newCorr.AfterInventoryItemId);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ListSessionTimelineAsync_resolves_multiple_independent_legacy_swaps_and_preserves_predecessor_ambiguity(
        bool includeVoidedUsages
    )
    {
        var uow = new RepositoryTestUnitOfWork();
        RegisterSessionAndPlan(uow);

        var usages = new List<BrewIngredientUsageRow>();
        var revisions = new List<BrewUsageRevisionRow>();
        var events = new List<BrewEventRow>();
        var expectedSwaps =
            new List<(
                Guid OldUsageId,
                Guid OldRev1Id,
                Guid OldRev2Id,
                Guid NewUsageId,
                Guid NewRev1Id
            )>();

        for (var i = 0; i < 6; i++)
        {
            var oldUsageId = Guid.NewGuid();
            var newUsageId = Guid.NewGuid();
            var oldRev1Id = Guid.NewGuid();
            var oldRev2Id = Guid.NewGuid();
            var newRev1Id = Guid.NewGuid();
            var opRecId = Guid.NewGuid();
            var opSwapId = Guid.NewGuid();
            var pkgBefore = Guid.NewGuid();
            var pkgAfter = Guid.NewGuid();
            var ts = t0.AddMinutes(i * 10);

            var oldRev1 = MakeRev(oldRev1Id, oldUsageId, opRecId, 1, isVoid: false, ts);
            var oldRev2 = MakeRev(
                oldRev2Id,
                oldUsageId,
                opSwapId,
                2,
                isVoid: true,
                ts.AddMinutes(1)
            );
            var newRev1 = MakeRev(
                newRev1Id,
                newUsageId,
                opSwapId,
                1,
                isVoid: false,
                ts.AddMinutes(1)
            );

            var oldUsage = MakeUsage(oldUsageId, oldRev2Id, pkgBefore, ts, [oldRev1, oldRev2]);
            var newUsage = MakeUsage(newUsageId, newRev1Id, pkgAfter, ts.AddMinutes(1), [newRev1]);

            usages.Add(oldUsage);
            usages.Add(newUsage);
            revisions.Add(oldRev1);
            revisions.Add(oldRev2);
            revisions.Add(newRev1);

            events.Add(
                new BrewEventRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    OperationId = opSwapId,
                    Kind = "IngredientUsagePackageReplaced",
                    OccurredAt = ts.AddMinutes(1),
                    Description = $"Legacy swap #{i}",
                    UsageId = newUsageId,
                    Metadata = null,
                    CreatedAt = ts.AddMinutes(1),
                }
            );
            expectedSwaps.Add((oldUsageId, oldRev1Id, oldRev2Id, newUsageId, newRev1Id));
        }

        // Add one ambiguous predecessor case: two distinct non-void rev 1 rows for the same old usage.
        var ambigOldUsageId = Guid.NewGuid();
        var ambigNewUsageId = Guid.NewGuid();
        var ambigRev1A = Guid.NewGuid();
        var ambigRev1B = Guid.NewGuid();
        var ambigVoidRev2 = Guid.NewGuid();
        var ambigNewRev1 = Guid.NewGuid();
        var ambigOpRec = Guid.NewGuid();
        var ambigOpSwap = Guid.NewGuid();
        var ambigTs = t0.AddMinutes(100);
        var ambigR1A = MakeRev(ambigRev1A, ambigOldUsageId, ambigOpRec, 1, isVoid: false, ambigTs);
        var ambigR1B = MakeRev(ambigRev1B, ambigOldUsageId, ambigOpRec, 1, isVoid: false, ambigTs);
        var ambigR2 = MakeRev(
            ambigVoidRev2,
            ambigOldUsageId,
            ambigOpSwap,
            2,
            isVoid: true,
            ambigTs.AddMinutes(1)
        );
        var ambigNewR1 = MakeRev(
            ambigNewRev1,
            ambigNewUsageId,
            ambigOpSwap,
            1,
            isVoid: false,
            ambigTs.AddMinutes(1)
        );
        usages.Add(
            MakeUsage(
                ambigOldUsageId,
                ambigVoidRev2,
                Guid.NewGuid(),
                ambigTs,
                [ambigR1A, ambigR1B, ambigR2]
            )
        );
        usages.Add(
            MakeUsage(
                ambigNewUsageId,
                ambigNewRev1,
                Guid.NewGuid(),
                ambigTs.AddMinutes(1),
                [ambigNewR1]
            )
        );
        revisions.AddRange([ambigR1A, ambigR1B, ambigR2, ambigNewR1]);
        events.Add(
            new BrewEventRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                OperationId = ambigOpSwap,
                Kind = "IngredientUsagePackageReplaced",
                OccurredAt = ambigTs.AddMinutes(1),
                Description = "Legacy swap ambiguous predecessor",
                UsageId = ambigNewUsageId,
                Metadata = null,
                CreatedAt = ambigTs.AddMinutes(1),
            }
        );

        uow.RegisterTable(usages);
        uow.RegisterTable(revisions);
        uow.RegisterTable(events);
        uow.RegisterTable(Array.Empty<BrewPlanIngredientRow>());

        var repo = new BrewSessionAnalysisReadRepository(uow);
        var result = await repo.ListSessionTimelineAsync(
            ownerId,
            new BrewSessionTimelineQuery(
                sessionId,
                IncludeVoidedUsages: includeVoidedUsages,
                Limit: 20
            )
        );

        Assert.True(result.IsSuccess);
        var revsById = result
            .Value!.UsageHistory.SelectMany(u => u.Revisions)
            .ToDictionary(r => r.RevisionId);

        foreach (var swap in expectedSwaps)
        {
            var newCorr = revsById[swap.NewRev1Id].Correction;
            Assert.NotNull(newCorr);
            Assert.Equal("PackageSwap", newCorr!.Action);
            Assert.Equal(swap.OldUsageId, newCorr.BeforeUsageId);
            Assert.Equal(swap.OldRev1Id, newCorr.BeforeRevisionId);
            Assert.Equal(swap.OldRev2Id, newCorr.VoidRevisionId);
            Assert.Equal(swap.NewUsageId, newCorr.AfterUsageId);
            Assert.Equal(swap.NewRev1Id, newCorr.AfterRevisionId);
            if (includeVoidedUsages)
            {
                Assert.Equal(newCorr, revsById[swap.OldRev2Id].Correction);
            }
        }

        // Ambiguous predecessor retains null BeforeRevisionId while still linking swap.
        var ambigCorr = revsById[ambigNewRev1].Correction;
        Assert.NotNull(ambigCorr);
        Assert.Equal("PackageSwap", ambigCorr!.Action);
        Assert.Null(ambigCorr.BeforeRevisionId);
        Assert.Equal(ambigVoidRev2, ambigCorr.VoidRevisionId);

        // Deterministic O(N) indexed lookup count: at most 2 lookups per swap (missing-pred check + claim lookup),
        // never O(N^2) scanning over all revisions.
        const int totalSwaps = 7;
        Assert.Equal(totalSwaps * 2, repo.LastLegacyPredecessorLookupCount);
    }

    private static (
        RepositoryTestUnitOfWork Uow,
        Guid OldRev2Id,
        Guid NewRev1Id,
        Guid SwapEventId
    ) BuildSingleSwapScenario(Guid? beforeInventoryId, Guid? afterInventoryId, bool isTypedV1)
    {
        var uow = new RepositoryTestUnitOfWork();
        RegisterSessionAndPlan(uow);

        var oldUsageId = Guid.NewGuid();
        var newUsageId = Guid.NewGuid();
        var oldRev1Id = Guid.NewGuid();
        var oldRev2Id = Guid.NewGuid();
        var newRev1Id = Guid.NewGuid();
        var opRecId = Guid.NewGuid();
        var opSwapId = Guid.NewGuid();
        var swapEventId = Guid.NewGuid();

        var oldRev1 = MakeRev(oldRev1Id, oldUsageId, opRecId, 1, isVoid: false, t0);
        var oldRev2 = MakeRev(oldRev2Id, oldUsageId, opSwapId, 2, isVoid: true, t0.AddMinutes(5));
        var newRev1 = MakeRev(newRev1Id, newUsageId, opSwapId, 1, isVoid: false, t0.AddMinutes(5));

        var oldUsage = MakeUsage(oldUsageId, oldRev2Id, beforeInventoryId, t0, [oldRev1, oldRev2]);
        var newUsage = MakeUsage(
            newUsageId,
            newRev1Id,
            afterInventoryId,
            t0.AddMinutes(5),
            [newRev1]
        );

        JsonDocument? metadata = null;
        if (isTypedV1)
        {
            var json = JsonSerializer.Serialize(
                new
                {
                    schemaVersion = 1,
                    action = "PackageSwap",
                    reason = "Synthetic swap",
                    explicitPlanLineDetach = false,
                    voidRevisionId = oldRev2Id,
                    before = new
                    {
                        usageId = oldUsageId,
                        revisionId = oldRev1Id,
                        inventoryItemId = beforeInventoryId,
                        planIngredientId = (Guid?)null,
                    },
                    after = new
                    {
                        usageId = newUsageId,
                        revisionId = newRev1Id,
                        inventoryItemId = afterInventoryId,
                        planIngredientId = (Guid?)null,
                    },
                }
            );
            metadata = JsonDocument.Parse(json);
        }

        uow.RegisterTable([oldUsage, newUsage]);
        uow.RegisterTable([oldRev1, oldRev2, newRev1]);
        uow.RegisterTable([
            new BrewEventRow
            {
                Id = swapEventId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                OperationId = opSwapId,
                Kind = "IngredientUsagePackageReplaced",
                OccurredAt = t0.AddMinutes(5),
                Description = "Package replaced",
                UsageId = newUsageId,
                Metadata = metadata,
                CreatedAt = t0.AddMinutes(5),
            },
        ]);
        uow.RegisterTable(Array.Empty<BrewPlanIngredientRow>());

        return (uow, oldRev2Id, newRev1Id, swapEventId);
    }

    private static void RegisterSessionAndPlan(RepositoryTestUnitOfWork uow)
    {
        uow.RegisterTable([
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevId,
                Status = "Brewing",
                StartedAt = t0,
                ConcurrencyVersion = 1L,
            },
        ]);
    }

    private static BrewIngredientUsageRow MakeUsage(
        Guid usageId,
        Guid currentRevId,
        Guid? inventoryItemId,
        DateTimeOffset createdAt,
        IReadOnlyList<BrewUsageRevisionRow> revs
    ) =>
        new()
        {
            Id = usageId,
            UserId = ownerId,
            BrewSessionId = sessionId,
            BrewPlanId = planId,
            PlanRevisionId = planRevId,
            StockMode = inventoryItemId.HasValue ? "Tracked" : "AssumedAvailable",
            InventoryItemId = inventoryItemId,
            CurrentRevisionId = currentRevId,
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
            ConcurrencyVersion = 1L,
            BrewUsageRevisionItems = [.. revs],
            UsageLedgerAllocationItems = [],
        };

    private static BrewUsageRevisionRow MakeRev(
        Guid revId,
        Guid usageId,
        Guid opId,
        int revNumber,
        bool isVoid,
        DateTimeOffset createdAt
    ) =>
        new()
        {
            Id = revId,
            UserId = ownerId,
            UsageId = usageId,
            BrewSessionId = sessionId,
            RevisionNumber = revNumber,
            OperationId = opId,
            OriginalName = "Magnum",
            Amount = isVoid ? 0m : 20m,
            Unit = "g",
            IngredientKind = "Hop",
            OccurredAt = createdAt,
            IsVoid = isVoid,
            CreatedAt = createdAt,
        };
}
