using BrewBotApp.Application.BrewPlans.Commands;
using BrewBotApp.Application.BrewPlans.Models.Commands;
using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Queries;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Inventory.Matching;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Packages;
using BrewBotApp.Application.Inventory.Queries;
using BrewBotApp.Application.Inventory.Receipts;
using BrewBotApp.Application.Inventory.Reservations;
using BrewBotApp.Application.Inventory.Waste;
using BrewBotApp.Application.Recipes.Commands;
using BrewBotApp.Application.Recipes.Models.Commands;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class StockAcceptanceDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Example_A_magnum_inventory_question_resolves_canonical_totals_reservations_package_aa_and_excludes_foreign_stock()
    {
        await this.AssertOwnedDatabaseIdentityAsync();

        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        var magnumCanonicalId = Guid.NewGuid();
        await this.SeedOwnerAsync(ownerA);
        await this.SeedOwnerAsync(ownerB);
        await this.SeedCanonicalIngredientAsync(
            magnumCanonicalId,
            $"hop.magnum.example-a.{magnumCanonicalId:N}",
            "Magnum",
            "Hop"
        );

        var t0 = new DateTimeOffset(2026, 12, 30, 9, 0, 0, TimeSpan.Zero);
        var clock = new ControlledTimeProvider(t0);

        // Owner A packages: 80 g @ 12% AA, 100 g @ 14.2% AA, 50 g @ 11.5% AA.
        var pkg80 = await this.CreateHopPackageWithAaAsync(
            ownerA,
            clock,
            "stock-a-rcpt-80",
            "stock-a-upd-80",
            "Magnum 12%",
            80m,
            "g",
            magnumCanonicalId,
            12m
        );
        clock.SetUtcNow(t0.AddMinutes(1));
        var pkg100 = await this.CreateHopPackageWithAaAsync(
            ownerA,
            clock,
            "stock-a-rcpt-100",
            "stock-a-upd-100",
            "Magnum 14.2%",
            100m,
            "g",
            magnumCanonicalId,
            14.2m
        );
        clock.SetUtcNow(t0.AddMinutes(2));
        var pkg50 = await this.CreateHopPackageWithAaAsync(
            ownerA,
            clock,
            "stock-a-rcpt-50",
            "stock-a-upd-50",
            "Magnum 11.5%",
            50m,
            "g",
            magnumCanonicalId,
            11.5m
        );

        // Foreign owner B package on the same canonical to prove strict owner isolation.
        clock.SetUtcNow(t0.AddMinutes(3));
        var foreignPkg = await this.CreateHopPackageWithAaAsync(
            ownerB,
            clock,
            "stock-a-foreign-rcpt-500",
            "stock-a-foreign-upd-500",
            "Foreign Magnum 13%",
            500m,
            "g",
            magnumCanonicalId,
            13.0m
        );

        // Real FK-consistent Recipe -> BrewPlan X with 40 g active reservation for owner A.
        clock.SetUtcNow(t0.AddMinutes(4));
        Guid sourceRecipeVersionId;
        Guid sourceRecipeIngredientId;
        await using (var recipeScope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var recipeRes = await recipeScope
                .ServiceProvider.GetRequiredService<IRecipeCommands>()
                .CreateRecipeAsync(
                    new CreateRecipeCommand(
                        IdempotencyKey: "stock-a-recipe-x",
                        Name: "Magnum Test Recipe",
                        InternalNotes: "Example A prerequisite recipe",
                        Targets: new RecipeTargetsInput(
                            TargetVolumeMl: 20000m,
                            TargetVolumeBasis: "IntoFermenter"
                        ),
                        Ingredients:
                        [
                            new RecipeIngredientInput(
                                OriginalName: "Magnum",
                                Amount: 40m,
                                Unit: "g",
                                Position: 0,
                                Stage: "Boil",
                                ClientKey: "hop-magnum-1",
                                CanonicalIngredientId: magnumCanonicalId,
                                IngredientKind: "Hop",
                                AlphaAcidPercent: 12m
                            ),
                        ],
                        Steps:
                        [
                            new RecipeStepInput(
                                Kind: "Timed",
                                Position: 0,
                                Name: "Boil",
                                ClientKey: "step-boil",
                                IngredientClientKey: "hop-magnum-1",
                                DurationSeconds: 3600,
                                RelativeOffsetSeconds: 0
                            ),
                        ]
                    )
                );
            Assert.True(recipeRes.IsSuccess, $"CreateRecipeAsync failed: {recipeRes.Error}");
            sourceRecipeVersionId = recipeRes.Value!.Recipe.CurrentVersionId;
            sourceRecipeIngredientId = recipeRes.Value!.Recipe.Ingredients[0].IngredientId;
        }

        clock.SetUtcNow(t0.AddMinutes(5));
        Guid planXId;
        Guid planXRevisionId;
        Guid planXIngredientId;
        await using (var planScope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var draftRes = await planScope
                .ServiceProvider.GetRequiredService<IBrewPlanDraftCommands>()
                .CreateDraftPlanAsync(
                    new CreateBrewPlanDraftCommand(
                        IdempotencyKey: "stock-a-plan-x",
                        SourceRecipeVersionId: sourceRecipeVersionId,
                        Name: "BrewPlan X",
                        Notes: "Example A reservation plan",
                        Targets: new BrewPlanTargetsInput(
                            TargetVolumeMl: 20000m,
                            TargetVolumeBasis: "IntoFermenter"
                        ),
                        Ingredients:
                        [
                            new BrewPlanIngredientInput(
                                OriginalName: "Magnum",
                                Amount: 40m,
                                Unit: "g",
                                Position: 0,
                                Stage: "Boil",
                                ClientKey: "hop-magnum-1",
                                SourceIngredientId: sourceRecipeIngredientId,
                                CanonicalIngredientId: magnumCanonicalId,
                                IngredientKind: "Hop",
                                AlphaAcidPercent: 12m
                            ),
                        ]
                    )
                );
            Assert.True(draftRes.IsSuccess, $"CreateDraftPlanAsync failed: {draftRes.Error}");
            planXId = draftRes.Value!.PlanDetails.Metadata.PlanId;
            planXRevisionId = draftRes.Value!.PlanDetails.Revision.RevisionId;
            planXIngredientId = draftRes.Value!.PlanDetails.Ingredients[0].IngredientId;
        }

        await this.SeedActiveReservationAsync(
            ownerA,
            planXId,
            planXRevisionId,
            planXIngredientId,
            magnumCanonicalId,
            pkg80.PackageId,
            40m,
            "g",
            clock.GetUtcNow()
        );

        // Execute supported Application read queries as owner A in a fresh session.
        clock.SetUtcNow(t0.AddMinutes(10));
        await using (var queryScope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            // 1. Resolve canonical Magnum through search.
            var searchResult = await queryScope
                .ServiceProvider.GetRequiredService<ICanonicalIngredientQueries>()
                .SearchAsync(new CanonicalIngredientSearchQuery("Magnum"));
            Assert.True(searchResult.IsSuccess, $"SearchAsync failed: {searchResult.Error}");
            var resolvedCanonical = Assert.Single(
                searchResult.Value!.Items,
                item => item.Ingredient.CanonicalIngredientId == magnumCanonicalId
            );
            Assert.Equal("Magnum", resolvedCanonical.Name);
            Assert.Equal("Hop", resolvedCanonical.Ingredient.IngredientKind);

            var canonicalIdentity = new IngredientIdentity(
                IngredientKind: resolvedCanonical.Ingredient.IngredientKind,
                CanonicalIngredientId: resolvedCanonical.Ingredient.CanonicalIngredientId
            );

            // 2. Sum usable inventory via detailed balance query.
            var detailedResult = await queryScope
                .ServiceProvider.GetRequiredService<IInventoryQueries>()
                .GetDetailedAsync(new InventoryDetailedQuery(Ingredients: [canonicalIdentity]));
            Assert.True(
                detailedResult.IsSuccess,
                $"GetDetailedAsync failed: {detailedResult.Error}"
            );
            var balance = Assert.Single(detailedResult.Value!.Items);
            Assert.Equal(230m, balance.Amount);
            Assert.Equal("g", balance.Unit);
            Assert.Equal(3L, balance.PackageCount);

            // 3. Inspect package details and verify foreign exclusion.
            var packagesResult = await queryScope
                .ServiceProvider.GetRequiredService<IInventoryPackageQueries>()
                .ListPackagesAsync(new InventoryPackageFilter(Ingredients: [canonicalIdentity]));
            Assert.True(
                packagesResult.IsSuccess,
                $"ListPackagesAsync failed: {packagesResult.Error}"
            );
            var packages = packagesResult.Value!.Items;
            Assert.Equal(3, packages.Count);
            Assert.DoesNotContain(packages, p => p.Id == foreignPkg.PackageId);

            var pkgDetails = new List<InventoryPackageDetails>();
            var pkgQueries =
                queryScope.ServiceProvider.GetRequiredService<IInventoryPackageQueries>();
            foreach (var summary in packages)
            {
                var detailRes = await pkgQueries.GetPackageAsync(
                    new InventoryPackageQuery(summary.Id)
                );
                Assert.True(detailRes.IsSuccess, $"GetPackageAsync failed: {detailRes.Error}");
                pkgDetails.Add(detailRes.Value!);
            }

            Assert.Equal(
                [
                    (pkg50.PackageId, 50m, 11.5m),
                    (pkg80.PackageId, 80m, 12m),
                    (pkg100.PackageId, 100m, 14.2m),
                ],
                pkgDetails
                    .OrderBy(d => d.Package.CurrentAmount)
                    .Select(d =>
                        (d.Package.Id, d.Package.CurrentAmount, d.Package.AlphaAcidPercent!.Value)
                    )
                    .ToArray()
            );

            // 4. Inspect active reservations for owner A.
            var reservationsResult = await queryScope
                .ServiceProvider.GetRequiredService<IInventoryReservationQueries>()
                .ListActiveReservationsAsync(
                    new InventoryReservationFilter(Ingredients: [canonicalIdentity])
                );
            Assert.True(
                reservationsResult.IsSuccess,
                $"ListActiveReservationsAsync failed: {reservationsResult.Error}"
            );
            var reservation = Assert.Single(reservationsResult.Value!.Items);
            Assert.Equal(planXId, reservation.BrewPlanId);
            Assert.Equal(40m, reservation.ReservedAmount);
            Assert.Equal("g", reservation.RequiredUnit);

            // 5. Verify total/free/reserved directly from Application matching query (no test reimplementation).
            var matchResult = await queryScope
                .ServiceProvider.GetRequiredService<IInventoryMatchingQueries>()
                .MatchPackagesAsync(
                    new InventoryPackageMatchQuery(
                        CanonicalIngredientId: resolvedCanonical
                            .Ingredient
                            .CanonicalIngredientId!
                            .Value,
                        RequiredAmount: 40m,
                        Unit: "g",
                        AsOfDate: DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime),
                        IncludeSubstitutes: false
                    )
                );
            Assert.True(matchResult.IsSuccess, $"MatchPackagesAsync failed: {matchResult.Error}");
            var match = matchResult.Value!;
            Assert.Equal(230m, match.SameCanonicalUsablePhysicalAmount);
            Assert.Equal(40m, match.SameCanonicalReservedAmount);
            Assert.Equal(190m, match.SameCanonicalFreeUsableAmount);
            Assert.Equal(3, match.SameCanonicalPackages.Count);
            Assert.DoesNotContain(
                match.SameCanonicalPackages,
                c => c.Package.Package.Id == foreignPkg.PackageId
            );
        }
    }

    [Fact]
    public async Task Example_B_hop_replacement_calculates_exact_aa_equivalence_flags_unknown_reference_aa_and_leaves_stock_intact()
    {
        await this.AssertOwnedDatabaseIdentityAsync();

        var owner = Guid.NewGuid();
        var magnumCanonicalId = Guid.NewGuid();
        await this.SeedOwnerAsync(owner);
        await this.SeedCanonicalIngredientAsync(
            magnumCanonicalId,
            $"hop.magnum.example-b.{magnumCanonicalId:N}",
            "Magnum Replacement Test",
            "Hop"
        );

        var t0 = new DateTimeOffset(2026, 12, 30, 10, 0, 0, TimeSpan.Zero);
        var clock = new ControlledTimeProvider(t0);

        var stockPkg = await this.CreateHopPackageWithAaAsync(
            owner,
            clock,
            "stock-b-rcpt-100",
            "stock-b-upd-100",
            "Magnum 14.2%",
            100m,
            "g",
            magnumCanonicalId,
            14.2m
        );

        // 1. Recipe 20 g @ 12% AA vs inventory 14.2% AA -> 20 * 12 / 14.2 = 16.9014... -> 16.90 g.
        clock.SetUtcNow(t0.AddMinutes(5));
        await using (var matchScope = this.fixture.CreateCommandTestSession(owner, clock))
        {
            var matchRes = await matchScope
                .ServiceProvider.GetRequiredService<IInventoryMatchingQueries>()
                .MatchPackagesAsync(
                    new InventoryPackageMatchQuery(
                        CanonicalIngredientId: magnumCanonicalId,
                        RequiredAmount: 20m,
                        Unit: "g",
                        AsOfDate: DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime),
                        IncludeSubstitutes: false,
                        ReferenceProperties: new InventoryMatchReferenceProperties(
                            AlphaAcidPercent: 12m
                        )
                    )
                );
            Assert.True(matchRes.IsSuccess, $"MatchPackagesAsync failed: {matchRes.Error}");
            var candidate = Assert.Single(matchRes.Value!.SameCanonicalPackages);
            Assert.Equal(stockPkg.PackageId, candidate.Package.Package.Id);
            Assert.Equal(
                InventorySubstitutionAdjustmentStatus.Calculated,
                candidate.Adjustment.Status
            );
            Assert.Equal(16.90m, candidate.Adjustment.AdjustedAmount);
            Assert.Equal("g", candidate.Adjustment.Unit);
            Assert.Equal(0.8451m, candidate.Adjustment.MassRatio);
            Assert.Equal(16.90m, candidate.EffectiveRequiredAmount);
            Assert.Equal("hop_substitution_ibu_preserving", candidate.Adjustment.FormulaKey);
        }

        // 2. Unknown original AA -> explicitly unavailable.
        clock.SetUtcNow(t0.AddMinutes(6));
        await using (var unknownAaScope = this.fixture.CreateCommandTestSession(owner, clock))
        {
            var matchRes = await unknownAaScope
                .ServiceProvider.GetRequiredService<IInventoryMatchingQueries>()
                .MatchPackagesAsync(
                    new InventoryPackageMatchQuery(
                        CanonicalIngredientId: magnumCanonicalId,
                        RequiredAmount: 20m,
                        Unit: "g",
                        AsOfDate: DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime),
                        IncludeSubstitutes: false,
                        ReferenceProperties: null
                    )
                );
            Assert.True(matchRes.IsSuccess, $"MatchPackagesAsync failed: {matchRes.Error}");
            var candidate = Assert.Single(matchRes.Value!.SameCanonicalPackages);
            Assert.Equal(
                InventorySubstitutionAdjustmentStatus.UnavailableMissingReference,
                candidate.Adjustment.Status
            );
            Assert.Null(candidate.Adjustment.AdjustedAmount);
            Assert.Null(candidate.Adjustment.MassRatio);
            Assert.False(string.IsNullOrWhiteSpace(candidate.Adjustment.Reason));
            Assert.Contains(
                "alpha acid",
                candidate.Adjustment.Reason,
                StringComparison.OrdinalIgnoreCase
            );
        }

        // 3. Prove read-only suggestions left stock and ledger completely intact in a fresh context.
        await using (var verifyContext = this.CreateDbContext())
        {
            var persistedPkg = await verifyContext
                .Set<InventoryItemRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == stockPkg.PackageId);
            Assert.Equal(100m, persistedPkg.CurrentAmount);
            Assert.Equal("g", persistedPkg.InitialUnit);
            Assert.Equal(stockPkg.ConcurrencyVersion, persistedPkg.ConcurrencyVersion);

            var transactions = await verifyContext
                .Set<InventoryTransactionRow>()
                .AsNoTracking()
                .Where(m => m.InventoryItemId == stockPkg.PackageId)
                .ToListAsync();
            var onlyTransaction = Assert.Single(transactions);
            Assert.Equal("Receipt", onlyTransaction.Kind);
            Assert.Equal(100m, onlyTransaction.AmountDelta);
        }
    }

    [Fact]
    public async Task Fractional_deductions_across_mass_and_volume_units_reach_exact_zero_with_ledger_and_no_double_decrement_on_replay()
    {
        await this.AssertOwnedDatabaseIdentityAsync();

        var owner = Guid.NewGuid();
        var massCanonicalId = Guid.NewGuid();
        var volumeCanonicalId = Guid.NewGuid();
        await this.SeedOwnerAsync(owner);
        await this.SeedCanonicalIngredientAsync(
            massCanonicalId,
            $"malt.fractional.{massCanonicalId:N}",
            "Fractional Malt",
            "Malt"
        );
        await this.SeedCanonicalIngredientAsync(
            volumeCanonicalId,
            $"extract.fractional.{volumeCanonicalId:N}",
            "Fractional Liquid Extract",
            "Other"
        );

        var t0 = new DateTimeOffset(2026, 12, 30, 11, 0, 0, TimeSpan.Zero);
        var clock = new ControlledTimeProvider(t0);

        // --- Mass package: 1.5 kg (= 1500 g canonical) ---
        RecordInventoryReceiptResult massReceipt;
        await using (var scope = this.fixture.CreateCommandTestSession(owner, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IInventoryReceiptCommands>()
                .RecordReceiptAsync(
                    new RecordInventoryReceiptCommand(
                        "frac-mass-rcpt",
                        "Fractional Malt",
                        1.5m,
                        "kg",
                        massCanonicalId
                    )
                );
            Assert.True(res.IsSuccess, $"Mass receipt failed: {res.Error}");
            massReceipt = res.Value!;
        }
        Assert.Equal(1500m, massReceipt.ReceivedAmount);
        Assert.Equal("g", massReceipt.Unit);

        var massVersion = 1L;

        // Step M1: deduct 250.25 g -> 1249.75 g
        clock.SetUtcNow(t0.AddMinutes(1));
        var m1 = await this.RecordWasteStepAsync(
            owner,
            clock,
            "frac-mass-deduct-1",
            massReceipt.InventoryItemId,
            250.25m,
            "g",
            massVersion,
            "Fractional mass step 1"
        );
        Assert.Equal(1249.75m, m1.RemainingAmount);
        Assert.Equal("g", m1.Unit);
        Assert.False(m1.WasReplayed);
        massVersion = m1.PackageConcurrencyVersion;

        // Replay M1 with identical idempotency key -> no double decrement
        clock.SetUtcNow(t0.AddMinutes(2));
        var m1Replay = await this.RecordWasteStepAsync(
            owner,
            clock,
            "frac-mass-deduct-1",
            massReceipt.InventoryItemId,
            250.25m,
            "g",
            1L,
            "Fractional mass step 1"
        );
        Assert.True(m1Replay.WasReplayed);
        Assert.Equal(m1.InventoryTransactionId, m1Replay.InventoryTransactionId);
        Assert.Equal(1249.75m, m1Replay.RemainingAmount);

        // Step M2: deduct 0.5 kg (= 500 g) -> 749.75 g
        clock.SetUtcNow(t0.AddMinutes(3));
        var m2 = await this.RecordWasteStepAsync(
            owner,
            clock,
            "frac-mass-deduct-2",
            massReceipt.InventoryItemId,
            0.5m,
            "kg",
            massVersion,
            "Fractional mass step 2"
        );
        Assert.Equal(749.75m, m2.RemainingAmount);
        Assert.Equal("g", m2.Unit);
        massVersion = m2.PackageConcurrencyVersion;

        // Step M3: deduct 749.75 g -> exact 0 g
        clock.SetUtcNow(t0.AddMinutes(4));
        var m3 = await this.RecordWasteStepAsync(
            owner,
            clock,
            "frac-mass-deduct-3",
            massReceipt.InventoryItemId,
            749.75m,
            "g",
            massVersion,
            "Fractional mass step 3"
        );
        Assert.Equal(0m, m3.RemainingAmount);
        Assert.Equal("g", m3.Unit);

        // --- Volume package: 1.5 l (= 1500 ml canonical) ---
        clock.SetUtcNow(t0.AddMinutes(5));
        RecordInventoryReceiptResult volumeReceipt;
        await using (var scope = this.fixture.CreateCommandTestSession(owner, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IInventoryReceiptCommands>()
                .RecordReceiptAsync(
                    new RecordInventoryReceiptCommand(
                        "frac-vol-rcpt",
                        "Fractional Liquid Extract",
                        1.5m,
                        "l",
                        volumeCanonicalId
                    )
                );
            Assert.True(res.IsSuccess, $"Volume receipt failed: {res.Error}");
            volumeReceipt = res.Value!;
        }
        Assert.Equal(1500m, volumeReceipt.ReceivedAmount);
        Assert.Equal("ml", volumeReceipt.Unit);

        var volVersion = 1L;

        // Step V1: deduct 333.33 ml -> 1166.67 ml
        clock.SetUtcNow(t0.AddMinutes(6));
        var v1 = await this.RecordWasteStepAsync(
            owner,
            clock,
            "frac-vol-deduct-1",
            volumeReceipt.InventoryItemId,
            333.33m,
            "ml",
            volVersion,
            "Fractional volume step 1"
        );
        Assert.Equal(1166.67m, v1.RemainingAmount);
        Assert.Equal("ml", v1.Unit);
        Assert.False(v1.WasReplayed);
        volVersion = v1.PackageConcurrencyVersion;

        // Replay V1 with identical idempotency key -> no double decrement
        clock.SetUtcNow(t0.AddMinutes(7));
        var v1Replay = await this.RecordWasteStepAsync(
            owner,
            clock,
            "frac-vol-deduct-1",
            volumeReceipt.InventoryItemId,
            333.33m,
            "ml",
            1L,
            "Fractional volume step 1"
        );
        Assert.True(v1Replay.WasReplayed);
        Assert.Equal(v1.InventoryTransactionId, v1Replay.InventoryTransactionId);
        Assert.Equal(1166.67m, v1Replay.RemainingAmount);

        // Step V2: deduct 0.5 l (= 500 ml) -> 666.67 ml
        clock.SetUtcNow(t0.AddMinutes(8));
        var v2 = await this.RecordWasteStepAsync(
            owner,
            clock,
            "frac-vol-deduct-2",
            volumeReceipt.InventoryItemId,
            0.5m,
            "l",
            volVersion,
            "Fractional volume step 2"
        );
        Assert.Equal(666.67m, v2.RemainingAmount);
        Assert.Equal("ml", v2.Unit);
        volVersion = v2.PackageConcurrencyVersion;

        // Step V3: deduct 666.67 ml -> exact 0 ml
        clock.SetUtcNow(t0.AddMinutes(9));
        var v3 = await this.RecordWasteStepAsync(
            owner,
            clock,
            "frac-vol-deduct-3",
            volumeReceipt.InventoryItemId,
            666.67m,
            "ml",
            volVersion,
            "Fractional volume step 3"
        );
        Assert.Equal(0m, v3.RemainingAmount);
        Assert.Equal("ml", v3.Unit);

        // Fresh context verification of persisted balances and ledger evidence.
        await using (var verifyContext = this.CreateDbContext())
        {
            var persistedMass = await verifyContext
                .Set<InventoryItemRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == massReceipt.InventoryItemId);
            Assert.Equal(0m, persistedMass.CurrentAmount);
            Assert.Equal("g", persistedMass.InitialUnit);

            var massTransactions = await verifyContext
                .Set<InventoryTransactionRow>()
                .AsNoTracking()
                .Where(m => m.InventoryItemId == massReceipt.InventoryItemId)
                .OrderBy(m => m.CreatedAt)
                .ThenBy(m => m.Id)
                .ToListAsync();
            Assert.Equal(4, massTransactions.Count);
            Assert.Equal(
                [1500m, -250.25m, -500m, -749.75m],
                massTransactions.Select(m => m.AmountDelta)
            );
            Assert.Equal(0m, massTransactions.Sum(m => m.AmountDelta));

            var persistedVol = await verifyContext
                .Set<InventoryItemRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == volumeReceipt.InventoryItemId);
            Assert.Equal(0m, persistedVol.CurrentAmount);
            Assert.Equal("ml", persistedVol.InitialUnit);

            var volTransactions = await verifyContext
                .Set<InventoryTransactionRow>()
                .AsNoTracking()
                .Where(m => m.InventoryItemId == volumeReceipt.InventoryItemId)
                .OrderBy(m => m.CreatedAt)
                .ThenBy(m => m.Id)
                .ToListAsync();
            Assert.Equal(4, volTransactions.Count);
            Assert.Equal(
                [1500m, -333.33m, -500m, -666.67m],
                volTransactions.Select(m => m.AmountDelta)
            );
            Assert.Equal(0m, volTransactions.Sum(m => m.AmountDelta));
        }

        // Verify ledger history via Application query in a fresh session.
        await using (var historyScope = this.fixture.CreateCommandTestSession(owner, clock))
        {
            var pkgQueries =
                historyScope.ServiceProvider.GetRequiredService<IInventoryPackageQueries>();

            var massHistory = await pkgQueries.ListPackageHistoryAsync(
                new InventoryPackageHistoryQuery(massReceipt.InventoryItemId)
            );
            Assert.True(massHistory.IsSuccess, $"Mass history failed: {massHistory.Error}");
            Assert.Equal(4, massHistory.Value!.Items.Count);

            var volHistory = await pkgQueries.ListPackageHistoryAsync(
                new InventoryPackageHistoryQuery(volumeReceipt.InventoryItemId)
            );
            Assert.True(volHistory.IsSuccess, $"Volume history failed: {volHistory.Error}");
            Assert.Equal(4, volHistory.Value!.Items.Count);
        }
    }

    private async Task<(Guid PackageId, long ConcurrencyVersion)> CreateHopPackageWithAaAsync(
        Guid ownerId,
        TimeProvider clock,
        string receiptIdempotencyKey,
        string updateIdempotencyKey,
        string originalName,
        decimal amount,
        string unit,
        Guid canonicalIngredientId,
        decimal alphaAcidPercent
    )
    {
        RecordInventoryReceiptResult receipt;
        await using (var receiptScope = this.fixture.CreateCommandTestSession(ownerId, clock))
        {
            var res = await receiptScope
                .ServiceProvider.GetRequiredService<IInventoryReceiptCommands>()
                .RecordReceiptAsync(
                    new RecordInventoryReceiptCommand(
                        receiptIdempotencyKey,
                        originalName,
                        amount,
                        unit,
                        canonicalIngredientId,
                        IngredientKind: "Hop"
                    )
                );
            Assert.True(res.IsSuccess, $"RecordReceiptAsync failed: {res.Error}");
            receipt = res.Value!;
        }

        await using (var updateScope = this.fixture.CreateCommandTestSession(ownerId, clock))
        {
            var updRes = await updateScope
                .ServiceProvider.GetRequiredService<IInventoryPackageCommands>()
                .UpdatePackageAsync(
                    new UpdateInventoryPackageCommand(
                        IdempotencyKey: updateIdempotencyKey,
                        PackageId: receipt.InventoryItemId,
                        ExpectedConcurrencyVersion: 1L,
                        AlphaAcidPercent: InventoryFieldPatch<decimal?>.Set(alphaAcidPercent)
                    )
                );
            Assert.True(updRes.IsSuccess, $"UpdatePackageAsync failed: {updRes.Error}");
            return (receipt.InventoryItemId, updRes.Value!.Package.Package.ConcurrencyVersion);
        }
    }

    private async Task<RecordInventoryWasteResult> RecordWasteStepAsync(
        Guid ownerId,
        TimeProvider clock,
        string idempotencyKey,
        Guid packageId,
        decimal amount,
        string unit,
        long expectedVersion,
        string reason
    )
    {
        await using var scope = this.fixture.CreateCommandTestSession(ownerId, clock);
        var res = await scope
            .ServiceProvider.GetRequiredService<IInventoryWasteCommands>()
            .RecordWasteAsync(
                new RecordInventoryWasteCommand(
                    IdempotencyKey: idempotencyKey,
                    PackageId: packageId,
                    Amount: amount,
                    Unit: unit,
                    ExpectedConcurrencyVersion: expectedVersion,
                    Intent: InventoryWasteIntent.Requested,
                    Reason: reason
                )
            );
        Assert.True(res.IsSuccess, $"RecordWasteAsync failed: {res.Error}");
        Assert.Equal(RecordInventoryWasteStatus.Committed, res.Value!.Status);
        return res.Value!;
    }

    private async Task SeedActiveReservationAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid planRevisionId,
        Guid planIngredientId,
        Guid canonicalIngredientId,
        Guid inventoryItemId,
        decimal reservedAmount,
        string unit,
        DateTimeOffset now
    )
    {
        await using var context = this.CreateDbContext();
        context
            .Set<InventoryReservationRow>()
            .Add(
                new InventoryReservationRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewPlanId = brewPlanId,
                    PlanRevisionId = planRevisionId,
                    PlanIngredientId = planIngredientId,
                    CanonicalIngredientId = canonicalIngredientId,
                    InventoryItemId = inventoryItemId,
                    RequiredAmount = reservedAmount,
                    RequiredUnit = unit,
                    FulfilledAmount = 0m,
                    ReservedAmount = reservedAmount,
                    Status = "Active",
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                }
            );
        await context.SaveChangesAsync();
    }

    private BrewBotDbContext CreateDbContext() =>
        new(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql(this.fixture.Lease.RuntimeDataSource)
                .Options
        );

    private async Task AssertOwnedDatabaseIdentityAsync()
    {
        await using var connection =
            await this.fixture.Lease.RuntimeDataSource.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "select current_database()";
        var currentDatabase = (string?)await command.ExecuteScalarAsync();
        Assert.Equal(this.fixture.Lease.DatabaseName, currentDatabase);
    }

    private async Task SeedOwnerAsync(Guid ownerId)
    {
        await using var context = this.CreateDbContext();
        var now = DateTimeOffset.UtcNow;
        context
            .Set<AppUserRow>()
            .Add(
                new AppUserRow
                {
                    Id = ownerId,
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                }
            );
        await context.SaveChangesAsync();
    }

    private async Task SeedCanonicalIngredientAsync(
        Guid canonicalId,
        string canonicalKey,
        string name,
        string kind
    )
    {
        await using var context = this.CreateDbContext();
        var now = DateTimeOffset.UtcNow;
        context
            .Set<CanonicalIngredientRow>()
            .Add(
                new CanonicalIngredientRow
                {
                    Id = canonicalId,
                    CanonicalKey = canonicalKey,
                    Name = name,
                    Kind = kind,
                    Aliases = [],
                    IsActive = true,
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                }
            );
        await context.SaveChangesAsync();
    }

    private sealed class ControlledTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        private DateTimeOffset utcNow = initialUtcNow;

        public override DateTimeOffset GetUtcNow() => this.utcNow;

        public void SetUtcNow(DateTimeOffset value) => this.utcNow = value;
    }
}
