using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed partial class BrewSessionUsageAutoRecalculationTests
{
    private static readonly Guid otherOwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    private static readonly Guid canonicalSaltId = Guid.Parse(
        "eeeeeeee-eeee-eeee-eeee-eeeeeeeeeee2"
    );
    private static readonly Guid canonicalMaltId = Guid.Parse(
        "eeeeeeee-eeee-eeee-eeee-eeeeeeeeeee3"
    );
    private static readonly Guid canonicalHopBId = Guid.Parse(
        "eeeeeeee-eeee-eeee-eeee-eeeeeeeeeee4"
    );
    private static readonly Guid saltPlanIngId = Guid.Parse("99999999-9999-9999-9999-999999999902");
    private static readonly Guid unmappedAssumedPlanIngId = Guid.Parse(
        "99999999-9999-9999-9999-999999999903"
    );
    private static readonly Guid foreignPlanIngId = Guid.Parse(
        "99999999-9999-9999-9999-999999999999"
    );

    [Fact]
    public async Task AssumedAvailable_binds_permission_to_actual_canonical_identity_honors_owner_policy_and_rejects_unknown_or_mismatched_ids()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        session.CanonicalIngredients.Add(
            new CanonicalIngredientRow
            {
                Id = canonicalSaltId,
                CanonicalKey = "gypsum",
                Kind = "WaterAddition",
                Name = "Gypsum",
                Aliases = [],
                DefaultStockMode = "AssumedAvailable",
            }
        );
        session.CanonicalIngredients.Add(
            new CanonicalIngredientRow
            {
                Id = canonicalMaltId,
                CanonicalKey = "pilsner-malt",
                Kind = "Malt",
                Name = "Pilsner Malt",
                Aliases = [],
                DefaultStockMode = "Tracked",
            }
        );
        session.PlanIngredients.Add(
            new BrewPlanIngredientRow
            {
                Id = saltPlanIngId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                CanonicalIngredientId = canonicalSaltId,
                OriginalName = "Gypsum",
                Amount = 5m,
                Unit = "g",
                StockMode = "AssumedAvailable",
                Stage = "Mash",
            }
        );
        session.PlanIngredients.Add(
            new BrewPlanIngredientRow
            {
                Id = unmappedAssumedPlanIngId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                CanonicalIngredientId = null,
                OriginalName = "Generic Salt",
                Amount = 3m,
                Unit = "g",
                StockMode = "AssumedAvailable",
                Stage = "Mash",
            }
        );
        // Other owner's policy must never authorize ownerId
        session.StockPolicies.Add(
            new IngredientStockPolicyRow
            {
                Id = Guid.NewGuid(),
                UserId = otherOwnerId,
                CanonicalIngredientId = canonicalMaltId,
                Mode = "AssumedAvailable",
            }
        );

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        // 1. Salt AssumedAvailable plan line + Malt CanonicalIngredientId -> InvalidRequest("CanonicalIngredientId"), zero writes
        var mismatch = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "assumed-mismatch",
                expectedSessionVersion: 1L,
                stockMode: "AssumedAvailable",
                inventoryItemId: null,
                canonicalIngredientId: canonicalMaltId,
                originalName: "Pilsner Malt",
                amount: 1000m
            ) with
            {
                PlanIngredientId = saltPlanIngId,
                IngredientKind = "Malt",
            }
        );
        Assert.False(mismatch.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, mismatch.Error!.Kind);
        Assert.Equal("CanonicalIngredientId", mismatch.Error.Field);
        Assert.Empty(session.Usages);
        Assert.Empty(session.Operations);

        // 2. Canonical-less AssumedAvailable plan line cannot confer permission to unrelated Malt ID -> Conflict("StockMode"), zero writes
        var unmappedToMalt = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "assumed-unmapped-to-malt",
                expectedSessionVersion: 1L,
                stockMode: "AssumedAvailable",
                inventoryItemId: null,
                canonicalIngredientId: canonicalMaltId,
                originalName: "Pilsner Malt",
                amount: 1000m
            ) with
            {
                PlanIngredientId = unmappedAssumedPlanIngId,
                IngredientKind = "Malt",
            }
        );
        Assert.False(unmappedToMalt.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, unmappedToMalt.Error!.Kind);
        Assert.Equal("StockMode", unmappedToMalt.Error.Field);
        Assert.Empty(session.Usages);

        // 3. Unknown global CanonicalIngredientId -> NotFound("CanonicalIngredientId") before FK, zero writes
        var unknownCanonicalId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee99");
        session.StockPolicies.Add(
            new IngredientStockPolicyRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                CanonicalIngredientId = unknownCanonicalId,
                Mode = "AssumedAvailable",
            }
        );
        var unknownCanonical = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "assumed-unknown-canon",
                expectedSessionVersion: 1L,
                stockMode: "AssumedAvailable",
                inventoryItemId: null,
                canonicalIngredientId: unknownCanonicalId,
                originalName: "Ghost Ingredient",
                amount: 5m
            ) with
            {
                PlanIngredientId = null,
                IngredientKind = "WaterAddition",
            }
        );
        Assert.False(unknownCanonical.IsSuccess);
        Assert.Equal(CommandFailureKind.NotFound, unknownCanonical.Error!.Kind);
        Assert.Equal("CanonicalIngredientId", unknownCanonical.Error.Field);
        Assert.Empty(session.Usages);

        // 4. Missing/foreign PlanIngredientId remains NotFound("PlanIngredientId")
        var missingPlanLine = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "assumed-foreign-line",
                expectedSessionVersion: 1L,
                stockMode: "AssumedAvailable",
                inventoryItemId: null,
                canonicalIngredientId: null,
                originalName: "Gypsum",
                amount: 5m
            ) with
            {
                PlanIngredientId = foreignPlanIngId,
                IngredientKind = "WaterAddition",
            }
        );
        Assert.False(missingPlanLine.IsSuccess);
        Assert.Equal(CommandFailureKind.NotFound, missingPlanLine.Error!.Kind);
        Assert.Equal("PlanIngredientId", missingPlanLine.Error.Field);
        Assert.Empty(session.Usages);

        // 5. Omitted canonical on Salt line honors owner's explicit Tracked policy -> Conflict("StockMode"), zero writes
        var saltTrackedPolicy = new IngredientStockPolicyRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            CanonicalIngredientId = canonicalSaltId,
            Mode = "Tracked",
        };
        session.StockPolicies.Add(saltTrackedPolicy);
        var vetoedByTracked = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "assumed-salt-veto",
                expectedSessionVersion: 1L,
                stockMode: "AssumedAvailable",
                inventoryItemId: null,
                canonicalIngredientId: null,
                originalName: "Gypsum",
                amount: 5m
            ) with
            {
                PlanIngredientId = saltPlanIngId,
                IngredientKind = "WaterAddition",
            }
        );
        Assert.False(vetoedByTracked.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, vetoedByTracked.Error!.Kind);
        Assert.Equal("StockMode", vetoedByTracked.Error.Field);
        Assert.Empty(session.Usages);

        // 6. Remove Tracked veto -> omitted canonical on Salt AssumedAvailable line resolves & persists canonicalSaltId on usage + revision, stock-free, exact replay
        session.StockPolicies.Remove(saltTrackedPolicy);
        var saltCmd = CreateRecordCmd(
            "assumed-salt-ok",
            expectedSessionVersion: 1L,
            stockMode: "AssumedAvailable",
            inventoryItemId: null,
            canonicalIngredientId: null,
            originalName: "Gypsum",
            amount: 5m
        ) with
        {
            PlanIngredientId = saltPlanIngId,
            IngredientKind = "WaterAddition",
        };
        var saltOk = await repo.RecordIngredientUsageAsync(ownerId, saltCmd);
        Assert.True(saltOk.IsSuccess, $"Expected Salt AssumedAvailable to succeed: {saltOk.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, saltOk.Value!.Status);
        Assert.Equal(canonicalSaltId, saltOk.Value.Usage!.CanonicalAtUseId);
        Assert.Equal(canonicalSaltId, session.Usages.Single().CanonicalIngredientId);
        Assert.Equal(canonicalSaltId, session.UsageRevisions.Single().CanonicalAtUseId);
        Assert.Empty(session.Transactions);
        Assert.Empty(session.Allocations);

        var saltReplay = await repo.RecordIngredientUsageAsync(ownerId, saltCmd);
        Assert.True(saltReplay.IsSuccess && saltReplay.Value!.WasReplayed);
        Assert.Equal(canonicalSaltId, saltReplay.Value.Usage!.CanonicalAtUseId);
        Assert.Equal(saltOk.Value.OperationId, saltReplay.Value.OperationId);

        // 7. Canonical-less AssumedAvailable line with omitted canonical succeeds and persists null canonical (stock-free)
        var unmappedNullCmd = CreateRecordCmd(
            "assumed-unmapped-null",
            expectedSessionVersion: 2L,
            stockMode: "AssumedAvailable",
            inventoryItemId: null,
            canonicalIngredientId: null,
            originalName: "Generic Salt",
            amount: 3m
        ) with
        {
            PlanIngredientId = unmappedAssumedPlanIngId,
            IngredientKind = "WaterAddition",
        };
        var unmappedNullOk = await repo.RecordIngredientUsageAsync(ownerId, unmappedNullCmd);
        Assert.True(
            unmappedNullOk.IsSuccess,
            $"Expected canonical-less AssumedAvailable to succeed: {unmappedNullOk.Error}"
        );
        Assert.Null(unmappedNullOk.Value!.Usage!.CanonicalAtUseId);
        Assert.Empty(session.Transactions);
        Assert.Empty(session.Allocations);

        // 8. Owner's explicit AssumedAvailable policy on Malt succeeds independent of another owner's Tracked policy
        session.StockPolicies.RemoveAll(p =>
            p.UserId == otherOwnerId && p.CanonicalIngredientId == canonicalMaltId
        );
        session.StockPolicies.Add(
            new IngredientStockPolicyRow
            {
                Id = Guid.NewGuid(),
                UserId = otherOwnerId,
                CanonicalIngredientId = canonicalMaltId,
                Mode = "Tracked",
            }
        );
        session.StockPolicies.Add(
            new IngredientStockPolicyRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                CanonicalIngredientId = canonicalMaltId,
                Mode = "AssumedAvailable",
            }
        );
        var ownerPolicyWithUnmappedLine = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "assumed-owner-policy-malt",
                expectedSessionVersion: 3L,
                stockMode: "AssumedAvailable",
                inventoryItemId: null,
                canonicalIngredientId: canonicalMaltId,
                originalName: "Pilsner Malt",
                amount: 1000m
            ) with
            {
                PlanIngredientId = unmappedAssumedPlanIngId,
                IngredientKind = "Malt",
            }
        );
        Assert.True(
            ownerPolicyWithUnmappedLine.IsSuccess,
            $"Expected owner AssumedAvailable policy to succeed: {ownerPolicyWithUnmappedLine.Error}"
        );
        Assert.Equal(canonicalMaltId, ownerPolicyWithUnmappedLine.Value!.Usage!.CanonicalAtUseId);
        Assert.Empty(session.Transactions);
        Assert.Empty(session.Allocations);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("foreign-owner")]
    [InlineData("other-plan")]
    [InlineData("previous-revision")]
    public async Task AssumedAvailable_rejects_seeded_foreign_or_stale_revision_PlanIngredientId_and_accepts_own_frozen_line(
        string lineScenario
    )
    {
        var foreignOwnerPlanId = Guid.Parse("77777777-7777-7777-7777-777777777791");
        var foreignOwnerPlanRevId = Guid.Parse("66666666-6666-6666-6666-666666666691");
        var otherPlanId = Guid.Parse("77777777-7777-7777-7777-777777777792");
        var otherPlanRevId = Guid.Parse("66666666-6666-6666-6666-666666666692");
        var previousPlanRevId = Guid.Parse("66666666-6666-6666-6666-666666666690");

        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        session.CanonicalIngredients.Add(
            new CanonicalIngredientRow
            {
                Id = canonicalSaltId,
                CanonicalKey = "gypsum",
                Kind = "WaterAddition",
                Name = "Gypsum",
                Aliases = [],
                DefaultStockMode = "AssumedAvailable",
            }
        );

        void SeedPlanLine(Guid id, Guid lineOwnerId, Guid linePlanId, Guid lineRevId) =>
            session.PlanIngredients.Add(
                new BrewPlanIngredientRow
                {
                    Id = id,
                    UserId = lineOwnerId,
                    BrewPlanId = linePlanId,
                    PlanRevisionId = lineRevId,
                    CanonicalIngredientId = canonicalSaltId,
                    OriginalName = "Gypsum",
                    Amount = 5m,
                    Unit = "g",
                    StockMode = "AssumedAvailable",
                    Stage = "Mash",
                }
            );

        if (lineScenario == "foreign-owner")
        {
            session.Plans.Add(
                new BrewPlanRow
                {
                    Id = foreignOwnerPlanId,
                    UserId = otherOwnerId,
                    SourceRecipeVersionId = Guid.NewGuid(),
                    SourceRecipeName = "Other Owner Plan",
                    SchedulePrecision = "Date",
                    CurrentRevisionId = foreignOwnerPlanRevId,
                    FrozenRevisionId = foreignOwnerPlanRevId,
                    Name = "Other Owner Plan",
                    Status = "Started",
                    CreatedAt = baseNow.AddDays(-5),
                    UpdatedAt = baseNow.AddDays(-5),
                    ConcurrencyVersion = 1L,
                }
            );
            session.PlanRevisions.Add(
                new BrewPlanRevisionRow
                {
                    Id = foreignOwnerPlanRevId,
                    UserId = otherOwnerId,
                    BrewPlanId = foreignOwnerPlanId,
                    SourceRecipeVersionId = Guid.NewGuid(),
                    RevisionNumber = 1,
                    NameSnapshot = "Other Owner Plan",
                    TargetVolumeMl = 20_000m,
                    CreatedAt = baseNow.AddDays(-5),
                }
            );
            SeedPlanLine(foreignPlanIngId, otherOwnerId, foreignOwnerPlanId, foreignOwnerPlanRevId);
            var seeded = Assert.Single(session.PlanIngredients, l => l.Id == foreignPlanIngId);
            Assert.Equal(otherOwnerId, seeded.UserId);
            Assert.Equal(foreignOwnerPlanId, seeded.BrewPlanId);
            Assert.Equal(foreignOwnerPlanRevId, seeded.PlanRevisionId);
        }
        else if (lineScenario == "other-plan")
        {
            session.Plans.Add(
                new BrewPlanRow
                {
                    Id = otherPlanId,
                    UserId = ownerId,
                    SourceRecipeVersionId = Guid.NewGuid(),
                    SourceRecipeName = "Same Owner Other Plan",
                    SchedulePrecision = "Date",
                    CurrentRevisionId = otherPlanRevId,
                    FrozenRevisionId = otherPlanRevId,
                    Name = "Same Owner Other Plan",
                    Status = "Started",
                    CreatedAt = baseNow.AddDays(-5),
                    UpdatedAt = baseNow.AddDays(-5),
                    ConcurrencyVersion = 1L,
                }
            );
            session.PlanRevisions.Add(
                new BrewPlanRevisionRow
                {
                    Id = otherPlanRevId,
                    UserId = ownerId,
                    BrewPlanId = otherPlanId,
                    SourceRecipeVersionId = Guid.NewGuid(),
                    RevisionNumber = 1,
                    NameSnapshot = "Same Owner Other Plan",
                    TargetVolumeMl = 20_000m,
                    CreatedAt = baseNow.AddDays(-5),
                }
            );
            SeedPlanLine(foreignPlanIngId, ownerId, otherPlanId, otherPlanRevId);
            var seeded = Assert.Single(session.PlanIngredients, l => l.Id == foreignPlanIngId);
            Assert.Equal(ownerId, seeded.UserId);
            Assert.NotEqual(planId, seeded.BrewPlanId);
            Assert.Equal(otherPlanId, seeded.BrewPlanId);
        }
        else if (lineScenario == "previous-revision")
        {
            var frozenRevision = Assert.Single(session.PlanRevisions, r => r.Id == planRevisionId);
            frozenRevision.RevisionNumber = 2;
            session.PlanRevisions.Add(
                new BrewPlanRevisionRow
                {
                    Id = previousPlanRevId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    SourceRecipeVersionId = frozenRevision.SourceRecipeVersionId,
                    RevisionNumber = 1,
                    NameSnapshot = "Previous Revision Plan",
                    TargetVolumeMl = 20_000m,
                    CreatedAt = baseNow.AddDays(-6),
                }
            );
            SeedPlanLine(foreignPlanIngId, ownerId, planId, previousPlanRevId);
            var seeded = Assert.Single(session.PlanIngredients, l => l.Id == foreignPlanIngId);
            Assert.Equal(ownerId, seeded.UserId);
            Assert.Equal(planId, seeded.BrewPlanId);
            Assert.NotEqual(planRevisionId, seeded.PlanRevisionId);
            Assert.Equal(previousPlanRevId, seeded.PlanRevisionId);
        }
        else
        {
            Assert.DoesNotContain(session.PlanIngredients, l => l.Id == foreignPlanIngId);
        }

        // Seed own frozen line for positive control with the same valid inputs
        SeedPlanLine(saltPlanIngId, ownerId, planId, planRevisionId);

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        var baseCmd = CreateRecordCmd(
            $"assumed-line-reject-{lineScenario}",
            expectedSessionVersion: 1L,
            stockMode: "AssumedAvailable",
            inventoryItemId: null,
            canonicalIngredientId: canonicalSaltId,
            originalName: "Gypsum",
            amount: 5m
        ) with
        {
            PlanIngredientId = foreignPlanIngId,
            IngredientKind = "WaterAddition",
        };

        var rejected = await repo.RecordIngredientUsageAsync(ownerId, baseCmd);
        Assert.False(rejected.IsSuccess);
        Assert.Equal(CommandFailureKind.NotFound, rejected.Error?.Kind);
        Assert.Equal("PlanIngredientId", rejected.Error?.Field);
        Assert.Equal(1L, session.Sessions[0].ConcurrencyVersion);
        Assert.Empty(session.Operations);
        Assert.Empty(session.Usages);
        Assert.Empty(session.UsageRevisions);
        Assert.Empty(session.Transactions);
        Assert.Empty(session.Allocations);
        Assert.Empty(session.Audits);
        Assert.Empty(session.Events);
        Assert.Empty(session.Calculations);

        // Positive control: own frozen line with the same valid inputs succeeds
        var accepted = await repo.RecordIngredientUsageAsync(
            ownerId,
            baseCmd with
            {
                IdempotencyKey = $"assumed-line-ok-{lineScenario}",
                PlanIngredientId = saltPlanIngId,
            }
        );
        Assert.True(accepted.IsSuccess, $"Expected own frozen line to succeed: {accepted.Error}");
        Assert.Equal(BrewIngredientUsageOperationStatus.Committed, accepted.Value!.Status);
        Assert.Equal(saltPlanIngId, accepted.Value.Usage!.PlanIngredientId);
        Assert.Equal(canonicalSaltId, accepted.Value.Usage.CanonicalAtUseId);
        Assert.Equal(2L, session.Sessions[0].ConcurrencyVersion);
        Assert.Empty(session.Transactions);
        Assert.Empty(session.Allocations);
    }

    [Fact]
    public async Task Package_replacement_uses_replacement_properties_including_nulls_without_inheriting_old_package_while_ordinary_edit_retains_A()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        session.CanonicalIngredients.Add(
            new CanonicalIngredientRow
            {
                Id = canonicalHopBId,
                CanonicalKey = "mystery-hop-b",
                Kind = "Hop",
                Name = "Mystery Hop B",
                Aliases = [],
                DefaultStockMode = "Tracked",
            }
        );

        // Enrich Package A (package1Id) with all nullable package-derived properties populated
        var pkgA = session.Packages.Single(p => p.Id == package1Id);
        pkgA.ManufacturerName = "Yakima Chief";
        pkgA.CountryOfOrigin = "US";
        pkgA.Form = "WholeLeaf";
        pkgA.CropYear = 2025;
        pkgA.AlphaAcidPercent = 12m;
        pkgA.ColorEbc = 2.5m;
        pkgA.ExtractPercent = 78m;
        pkgA.ExtractBasis = "AsIs";
        pkgA.MoisturePercent = 8.5m;
        pkgA.ConcentrationPercent = 100m;
        pkgA.ConcentrationBasis = "MassFraction";
        pkgA.DensityGPerMl = 0.65m;
        pkgA.GrainState = "Whole";

        // Package B (unknown AA and ALL nullable properties null, distinct canonical)
        var pkgBUnknownId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc3");
        session.Packages.Add(
            new InventoryItemRow
            {
                Id = pkgBUnknownId,
                UserId = ownerId,
                OriginalName = "Unknown Hop B",
                CanonicalIngredientId = canonicalHopBId,
                InitialAmount = 200m,
                CurrentAmount = 200m,
                InitialUnit = "g",
                IngredientKind = "Hop",
                ManufacturerName = null,
                CountryOfOrigin = null,
                Form = null,
                CropYear = null,
                AlphaAcidPercent = null,
                ColorEbc = null,
                ExtractPercent = null,
                ExtractBasis = null,
                MoisturePercent = null,
                ConcentrationPercent = null,
                ConcentrationBasis = null,
                DensityGPerMl = null,
                GrainState = null,
                PackageState = "Open",
                ConcurrencyVersion = 1L,
            }
        );

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        // 1. Record 30g of Hop A (12% AA, WholeLeaf) -> real ActualResult computes IBU = 41.52
        var recA = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "swap-rec-a",
                expectedSessionVersion: 1L,
                stockMode: "Tracked",
                inventoryItemId: package1Id,
                originalName: null,
                amount: 30m,
                occurredAt: boilStart
            )
        );
        Assert.True(recA.IsSuccess, $"Record A failed: {recA.Error}");
        Assert.Equal("MassFraction", recA.Value!.Usage!.ConcentrationBasis);
        var usageAId = recA.Value.Usage.UsageId;
        var calcAfterA = session.Calculations.Single(c =>
            c.Id == session.Sessions[0].CurrentCalculationId
        );
        Assert.Equal(41.52m, calcAfterA.Ibu);

        // 2. Ordinary same-package partial edit (no replacementInventoryItemId) -> retains all A properties
        var partialEditCmd = CreateCorrectCmd(
            "swap-partial-edit-a",
            usageAId,
            expectedSessionVersion: 2L
        ) with
        {
            Notes = BrewSessionFieldPatch<string?>.Of("Updated note only"),
            Reason = "Note fix",
        };
        var editA = await repo.CorrectIngredientUsageAsync(ownerId, partialEditCmd);
        Assert.True(editA.IsSuccess, $"Partial edit A failed: {editA.Error}");
        Assert.Equal(12m, editA.Value!.Usage!.AlphaAcidPercent);
        Assert.Equal("Yakima Chief", editA.Value.Usage.ManufacturerName);
        Assert.Equal("US", editA.Value.Usage.CountryOfOrigin);
        Assert.Equal("WholeLeaf", editA.Value.Usage.Form);
        Assert.Equal(2025, editA.Value.Usage.CropYear);
        Assert.Equal(2.5m, editA.Value.Usage.ColorEbc);
        Assert.Equal(78m, editA.Value.Usage.ExtractPercent);
        Assert.Equal("AsIs", editA.Value.Usage.ExtractBasis);
        Assert.Equal(8.5m, editA.Value.Usage.MoisturePercent);
        Assert.Equal(100m, editA.Value.Usage.ConcentrationPercent);
        Assert.Equal("MassFraction", editA.Value.Usage.ConcentrationBasis);
        Assert.Equal(0.65m, editA.Value.Usage.DensityGPerMl);
        Assert.Equal("Whole", editA.Value.Usage.GrainState);
        Assert.Equal("Updated note only", editA.Value.Usage.Notes);
        Assert.Equal(boilStart, editA.Value.Usage.OccurredAt);

        // 3a. Paired basis validation on replacement must NOT inherit A's ExtractBasis or ConcentrationBasis
        var swapMissingExtractBasis = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd(
                "swap-missing-extract-basis",
                usageAId,
                expectedSessionVersion: 3L,
                replacementPackageId: pkgBUnknownId
            ) with
            {
                ExtractPercent = BrewSessionFieldPatch<decimal?>.Of(80m),
                Reason = "Missing extract basis",
            }
        );
        Assert.False(swapMissingExtractBasis.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, swapMissingExtractBasis.Error!.Kind);
        Assert.Equal("ExtractBasis", swapMissingExtractBasis.Error.Field);
        Assert.Single(session.Usages);

        var swapMissingConcBasis = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd(
                "swap-missing-conc-basis",
                usageAId,
                expectedSessionVersion: 3L,
                replacementPackageId: pkgBUnknownId
            ) with
            {
                ConcentrationPercent = BrewSessionFieldPatch<decimal?>.Of(90m),
                Reason = "Missing conc basis",
            }
        );
        Assert.False(swapMissingConcBasis.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, swapMissingConcBasis.Error!.Kind);
        Assert.Equal("ConcentrationBasis", swapMissingConcBasis.Error.Field);
        Assert.Single(session.Usages);

        // 3b. Swap A -> B (unknown AA & all nullable properties null) -> NO fallback to A, UnknownHopAlphaAcid warning, IBU becomes null (no invented IBU)
        var swapToUnknownCmd = CreateCorrectCmd(
            "swap-a-to-b-unknown",
            usageAId,
            expectedSessionVersion: 3L,
            replacementPackageId: pkgBUnknownId
        );
        var swapB = await repo.CorrectIngredientUsageAsync(ownerId, swapToUnknownCmd);
        Assert.True(swapB.IsSuccess, $"Swap A->B failed: {swapB.Error}");
        var usageB = swapB.Value!.Usage!;
        Assert.Equal(pkgBUnknownId, usageB.InventoryItemId);
        Assert.Equal(canonicalHopBId, usageB.CanonicalAtUseId);
        Assert.Equal("Unknown Hop B", usageB.OriginalName);
        Assert.Null(usageB.AlphaAcidPercent);
        Assert.Null(usageB.ManufacturerName);
        Assert.Null(usageB.CountryOfOrigin);
        Assert.Null(usageB.Form);
        Assert.Null(usageB.CropYear);
        Assert.Null(usageB.ColorEbc);
        Assert.Null(usageB.ExtractPercent);
        Assert.Null(usageB.ExtractBasis);
        Assert.Null(usageB.MoisturePercent);
        Assert.Null(usageB.ConcentrationPercent);
        Assert.Null(usageB.ConcentrationBasis);
        Assert.Null(usageB.DensityGPerMl);
        Assert.Null(usageB.GrainState);
        // Common event fields (OccurredAt & Notes) are preserved from A
        Assert.Equal(boilStart, usageB.OccurredAt);
        Assert.Equal("Updated note only", usageB.Notes);
        Assert.Contains(swapB.Value.Warnings, w => w.Code == "UnknownHopAlphaAcid");

        // Original immutable revision of A, void revision of A, and both ledger effects are preserved
        var revA1 = session.UsageRevisions.Single(r =>
            r.UsageId == usageAId && r.RevisionNumber == 1
        );
        Assert.Equal(12m, revA1.AlphaAcidPercent);
        Assert.Equal(canonicalHopId, revA1.CanonicalAtUseId);
        Assert.False(revA1.IsVoid);
        var revAVoid = session.UsageRevisions.Single(r => r.UsageId == usageAId && r.IsVoid);
        Assert.Equal(0m, revAVoid.Amount);
        Assert.Contains(
            session.Allocations,
            a =>
                a.UsageId == usageAId
                && a.InventoryItemId == package1Id
                && a.Kind == "StockEffect"
                && a.ConsumedDelta == -30m
        );
        Assert.Contains(
            session.Allocations,
            a =>
                a.UsageId == usageB.UsageId
                && a.InventoryItemId == pkgBUnknownId
                && a.Kind == "StockEffect"
                && a.ConsumedDelta == 30m
        );

        // Real ActualResult recalculation must NOT invent IBU from A's 12%
        var calcAfterSwapB = session.Calculations.Single(c =>
            c.Id == session.Sessions[0].CurrentCalculationId
        );
        Assert.Null(calcAfterSwapB.Ibu);

        // Replay of swap preserves null AA and UnknownHopAlphaAcid warning
        var swapBReplay = await repo.CorrectIngredientUsageAsync(ownerId, swapToUnknownCmd);
        Assert.True(swapBReplay.IsSuccess && swapBReplay.Value!.WasReplayed);
        Assert.Null(swapBReplay.Value.Usage!.AlphaAcidPercent);
        Assert.Contains(swapBReplay.Value.Warnings, w => w.Code == "UnknownHopAlphaAcid");

        // 4. Swap B -> package2Id with explicit 14% AA patch -> explicit 14% wins
        var swapExplicitCmd = CreateCorrectCmd(
            "swap-b-explicit-14",
            usageB.UsageId,
            expectedSessionVersion: 4L,
            replacementPackageId: package2Id
        ) with
        {
            AlphaAcidPercent = BrewSessionFieldPatch<decimal?>.Of(14m),
            Reason = "Explicit AA override",
        };
        var swapExplicit = await repo.CorrectIngredientUsageAsync(ownerId, swapExplicitCmd);
        Assert.True(swapExplicit.IsSuccess, $"Swap explicit 14% failed: {swapExplicit.Error}");
        Assert.Equal(14m, swapExplicit.Value!.Usage!.AlphaAcidPercent);
        Assert.DoesNotContain(swapExplicit.Value.Warnings, w => w.Code == "UnknownHopAlphaAcid");

        // 5. Swap to package1Id without patch -> package1Id's known 12% and manufacturer win (not 14% from previous usage)
        var swapKnownCmd = CreateCorrectCmd(
            "swap-known-pkg1",
            swapExplicit.Value.Usage.UsageId,
            expectedSessionVersion: 5L,
            replacementPackageId: package1Id
        );
        var swapKnown = await repo.CorrectIngredientUsageAsync(ownerId, swapKnownCmd);
        Assert.True(swapKnown.IsSuccess, $"Swap to known pkg1 failed: {swapKnown.Error}");
        Assert.Equal(12m, swapKnown.Value!.Usage!.AlphaAcidPercent);
        Assert.Equal("Yakima Chief", swapKnown.Value.Usage.ManufacturerName);

        // 6. Explicit null AA patch on swap to known package wins over package's 12% and emits UnknownHopAlphaAcid
        var swapExplicitNullCmd = CreateCorrectCmd(
            "swap-explicit-null-aa",
            swapKnown.Value.Usage.UsageId,
            expectedSessionVersion: 6L,
            replacementPackageId: package2Id
        ) with
        {
            AlphaAcidPercent = BrewSessionFieldPatch<decimal?>.Of(null),
            Reason = "Mark AA unknown",
        };
        var swapExplicitNull = await repo.CorrectIngredientUsageAsync(ownerId, swapExplicitNullCmd);
        Assert.True(
            swapExplicitNull.IsSuccess,
            $"Swap explicit null AA failed: {swapExplicitNull.Error}"
        );
        Assert.Null(swapExplicitNull.Value!.Usage!.AlphaAcidPercent);
        Assert.Contains(swapExplicitNull.Value.Warnings, w => w.Code == "UnknownHopAlphaAcid");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Package_replacement_isolates_alpha_acid_loss_from_known_hop_form_in_auto_recalculation(
        bool provideExplicitAlphaAcid
    )
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        session.CanonicalIngredients.Add(
            new CanonicalIngredientRow
            {
                Id = canonicalHopBId,
                CanonicalKey = "mystery-hop-b",
                Kind = "Hop",
                Name = "Mystery Hop B",
                Aliases = [],
                DefaultStockMode = "Tracked",
            }
        );

        var pkgA = session.Packages.Single(p => p.Id == package1Id);
        pkgA.Form = "WholeLeaf";
        pkgA.AlphaAcidPercent = 12m;

        // Package B keeps the SAME known WholeLeaf form; only AA is null.
        var pkgBKnownFormId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc4");
        session.Packages.Add(
            new InventoryItemRow
            {
                Id = pkgBKnownFormId,
                UserId = ownerId,
                OriginalName = "Known-Form Hop B",
                CanonicalIngredientId = canonicalHopBId,
                InitialAmount = 200m,
                CurrentAmount = 200m,
                InitialUnit = "g",
                IngredientKind = "Hop",
                Form = "WholeLeaf",
                AlphaAcidPercent = null,
                PackageState = "Open",
                ConcurrencyVersion = 1L,
            }
        );

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        // 1. Record 30g of Hop A (WholeLeaf, 12% AA) -> 41.52 IBU
        var recA = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                $"aa-iso-rec-a-{provideExplicitAlphaAcid}",
                expectedSessionVersion: 1L,
                stockMode: "Tracked",
                inventoryItemId: package1Id,
                originalName: null,
                amount: 30m,
                occurredAt: boilStart
            )
        );
        Assert.True(recA.IsSuccess, $"Record A failed: {recA.Error}");
        var usageA = recA.Value!.Usage!;
        Assert.Equal("WholeLeaf", usageA.Form);
        Assert.Equal(12m, usageA.AlphaAcidPercent);
        var calcAfterA = session.Calculations.Single(c =>
            c.Id == session.Sessions[0].CurrentCalculationId
        );
        Assert.Equal(41.52m, calcAfterA.Ibu);

        // 2. Replace A -> B keeping identical form, mass, and timing; isolate AA only.
        var replaceCmd = CreateCorrectCmd(
            $"aa-iso-swap-b-{provideExplicitAlphaAcid}",
            usageA.UsageId,
            expectedSessionVersion: 2L,
            replacementPackageId: pkgBKnownFormId
        );
        if (provideExplicitAlphaAcid)
        {
            replaceCmd = replaceCmd with
            {
                AlphaAcidPercent = BrewSessionFieldPatch<decimal?>.Of(12m),
                Reason = "Known AA override",
            };
        }

        var swapB = await repo.CorrectIngredientUsageAsync(ownerId, replaceCmd);
        Assert.True(swapB.IsSuccess, $"Swap A->B failed: {swapB.Error}");
        var usageB = swapB.Value!.Usage!;
        Assert.Equal(pkgBKnownFormId, usageB.InventoryItemId);
        Assert.Equal("WholeLeaf", usageB.Form);
        Assert.Equal(30m, usageB.Amount);
        Assert.Equal(boilStart, usageB.OccurredAt);

        var calcAfterB = session.Calculations.Single(c =>
            c.Id == session.Sessions[0].CurrentCalculationId
        );
        var usageInputB = Assert.Single(
            session.CalculationUsageInputs,
            ui => ui.CalculationId == calcAfterB.Id
        );
        Assert.Equal(usageB.RevisionId, usageInputB.UsageRevisionId);
        Assert.DoesNotContain(
            calcAfterB.MissingInputCodes,
            code => code.StartsWith("USAGE_HOP_FORM_UNKNOWN", StringComparison.Ordinal)
        );

        if (provideExplicitAlphaAcid)
        {
            Assert.Equal(12m, usageB.AlphaAcidPercent);
            Assert.Equal(12m, usageInputB.EffectiveAlphaAcidPercent);
            Assert.Equal("Snapshot", usageInputB.EffectiveAlphaAcidPercentSource);
            Assert.DoesNotContain(
                calcAfterB.MissingInputCodes,
                code => code.StartsWith("USAGE_ALPHA_ACID_MISSING", StringComparison.Ordinal)
            );
            Assert.Equal(41.52m, calcAfterB.Ibu);
        }
        else
        {
            Assert.Null(usageB.AlphaAcidPercent);
            Assert.Null(usageInputB.EffectiveAlphaAcidPercent);
            Assert.Equal("Unknown", usageInputB.EffectiveAlphaAcidPercentSource);
            Assert.Contains(
                $"USAGE_ALPHA_ACID_MISSING:{usageB.UsageId:D}",
                calcAfterB.MissingInputCodes
            );
            Assert.Null(calcAfterB.Ibu);
        }
    }

    [Theory]
    [InlineData(null, "unspecified", null)]
    [InlineData("Adjunct", "unspecified", "Adjunct")]
    [InlineData(null, "explicit-value", "Other")]
    [InlineData("Adjunct", "explicit-value", "Other")]
    [InlineData("Adjunct", "explicit-null", null)]
    public async Task Package_replacement_selects_IngredientKind_by_patch_then_replacement_presence_including_nulls(
        string? replacementKind,
        string patchMode,
        string? expectedKind
    )
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        session.CanonicalIngredients.Add(
            new CanonicalIngredientRow
            {
                Id = canonicalHopBId,
                CanonicalKey = "kind-var-b",
                Kind = "Hop",
                Name = "Kind Variation B",
                Aliases = [],
                DefaultStockMode = "Tracked",
            }
        );

        var pkgA = session.Packages.Single(p => p.Id == package1Id);
        pkgA.IngredientKind = "Hop";
        pkgA.Form = "WholeLeaf";
        pkgA.AlphaAcidPercent = 12m;

        var pkgBId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc5");
        session.Packages.Add(
            new InventoryItemRow
            {
                Id = pkgBId,
                UserId = ownerId,
                OriginalName = "Package B",
                CanonicalIngredientId = canonicalHopBId,
                InitialAmount = 200m,
                CurrentAmount = 200m,
                InitialUnit = "g",
                IngredientKind = replacementKind,
                Form = "WholeLeaf",
                AlphaAcidPercent = null,
                PackageState = "Open",
                ConcurrencyVersion = 1L,
            }
        );

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        var recA = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                $"kind-rec-a-{replacementKind ?? "null"}-{patchMode}",
                expectedSessionVersion: 1L,
                stockMode: "Tracked",
                inventoryItemId: package1Id,
                originalName: null,
                amount: 30m,
                occurredAt: boilStart
            )
        );
        Assert.True(recA.IsSuccess, $"Record A failed: {recA.Error}");
        var usageA = recA.Value!.Usage!;
        Assert.Equal("Hop", usageA.IngredientKind);
        var revA1 = session.UsageRevisions.Single(r => r.Id == usageA.RevisionId);
        Assert.Equal("Hop", revA1.IngredientKind);

        var patch = patchMode switch
        {
            "unspecified" => BrewSessionFieldPatch<string?>.Unspecified,
            "explicit-value" => BrewSessionFieldPatch<string?>.Of("Other"),
            "explicit-null" => BrewSessionFieldPatch<string?>.Of(null),
            _ => throw new ArgumentOutOfRangeException(nameof(patchMode), patchMode, null),
        };

        var swapCmd = CreateCorrectCmd(
            $"kind-swap-b-{replacementKind ?? "null"}-{patchMode}",
            usageA.UsageId,
            expectedSessionVersion: 2L,
            replacementPackageId: pkgBId
        ) with
        {
            IngredientKind = patch,
            Reason = $"IngredientKind {patchMode}",
        };

        var swapB = await repo.CorrectIngredientUsageAsync(ownerId, swapCmd);
        Assert.True(swapB.IsSuccess, $"Swap A->B failed: {swapB.Error}");
        var usageB = swapB.Value!.Usage!;
        Assert.Equal(pkgBId, usageB.InventoryItemId);
        Assert.Equal(expectedKind, usageB.IngredientKind);
        Assert.Null(usageB.AlphaAcidPercent);

        var revB = session.UsageRevisions.Single(r => r.Id == usageB.RevisionId);
        Assert.Equal(expectedKind, revB.IngredientKind);
        Assert.Null(revB.AlphaAcidPercent);

        // Original revision of A stays immutable
        Assert.Equal(
            "Hop",
            session.UsageRevisions.Single(r => r.Id == usageA.RevisionId).IngredientKind
        );
    }

    [Fact]
    public async Task Ordinary_edit_retains_revision_IngredientKind_when_stock_differs_and_explicit_null_clears_it()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        var pkgA = session.Packages.Single(p => p.Id == package1Id);
        pkgA.IngredientKind = "Hop";
        pkgA.Form = "WholeLeaf";
        pkgA.AlphaAcidPercent = 12m;

        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        var recA = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "kind-ord-rec-a",
                expectedSessionVersion: 1L,
                stockMode: "Tracked",
                inventoryItemId: package1Id,
                originalName: null,
                amount: 30m,
                occurredAt: boilStart
            )
        );
        Assert.True(recA.IsSuccess, $"Record A failed: {recA.Error}");
        var usageA = recA.Value!.Usage!;
        Assert.Equal("Hop", usageA.IngredientKind);
        Assert.Equal(
            "Hop",
            session.UsageRevisions.Single(r => r.Id == usageA.RevisionId).IngredientKind
        );

        // Mutate stock row after recording; ordinary unspecified edit must keep revision's "Hop"
        pkgA.IngredientKind = "Malt";

        var editUnspecified = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("kind-ord-unspec", usageA.UsageId, expectedSessionVersion: 2L) with
            {
                Notes = BrewSessionFieldPatch<string?>.Of("Note only"),
                Reason = "Update note without touching IngredientKind",
            }
        );
        Assert.True(editUnspecified.IsSuccess, $"Ordinary edit failed: {editUnspecified.Error}");
        var usageAfterUnspec = editUnspecified.Value!.Usage!;
        Assert.Equal("Hop", usageAfterUnspec.IngredientKind);
        Assert.Equal(
            "Hop",
            session.UsageRevisions.Single(r => r.Id == usageAfterUnspec.RevisionId).IngredientKind
        );

        // Explicit null clears known revision value on ordinary edit
        var editExplicitNull = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("kind-ord-null", usageA.UsageId, expectedSessionVersion: 3L) with
            {
                IngredientKind = BrewSessionFieldPatch<string?>.Of(null),
                Reason = "Clear IngredientKind explicitly",
            }
        );
        Assert.True(
            editExplicitNull.IsSuccess,
            $"Explicit null edit failed: {editExplicitNull.Error}"
        );
        var usageAfterNull = editExplicitNull.Value!.Usage!;
        Assert.Null(usageAfterNull.IngredientKind);
        Assert.Null(
            session.UsageRevisions.Single(r => r.Id == usageAfterNull.RevisionId).IngredientKind
        );
    }
}
