using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.TestSupport.Fixtures;
using BrewBotApp.TestSupport.Postgres;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Postgres.IntegrationTests.Persistence;

public sealed class ConstraintTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    [Fact]
    public async Task Duplicate_inventory_primary_key_with_a_distinct_owner_hits_the_named_primary_key()
    {
        var existing = UnitOfWorkDatabaseTests.CreateInventoryGraph();
        var distinctOwner = UnitOfWorkDatabaseTests.CreateInventoryGraph();
        await UnitOfWorkDatabaseTests.SeedInventoryGraphAsync(fixture, existing);
        await UnitOfWorkDatabaseTests.SeedInventoryGraphAsync(fixture, distinctOwner);

        var now = DateTimeOffset.UtcNow;
        var duplicate = new InventoryItemRow
        {
            Id = existing.Item.Id,
            UserId = distinctOwner.User.Id,
            CanonicalIngredientId = distinctOwner.Canonical.Id,
            OriginalName = $"Distinct duplicate-PK fixture {Guid.NewGuid():N}",
            InitialAmount = 12m,
            InitialUnit = "g",
            CurrentAmount = 12m,
            PackageState = "Unknown",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        await using var context = fixture.CreateRuntimeContext();
        context.InventoryItems.Add(duplicate);
        var failure = await CaptureDatabaseFailureAsync(() => context.SaveChangesAsync());

        AssertSqlStateAndConstraint(failure, "23505", "pk_inventory_item");
        await using var verify = fixture.CreateRuntimeContext();
        var stored = await verify
            .InventoryItems.AsNoTracking()
            .SingleAsync(row => row.Id == existing.Item.Id);
        Assert.Equal(existing.User.Id, stored.UserId);
        Assert.Equal(existing.Canonical.Id, stored.CanonicalIngredientId);
    }

    [Fact]
    public async Task Null_required_inventory_owner_is_rejected_by_the_exact_column_not_null_constraint()
    {
        var graph = UnitOfWorkDatabaseTests.CreateInventoryGraph();
        await UnitOfWorkDatabaseTests.SeedInventoryGraphAsync(fixture, graph);
        await using (var context = fixture.CreateRuntimeContext())
        await using (
            var command = new NpgsqlCommand(
                "UPDATE brew.inventory_item SET user_id = NULL WHERE id = @id",
                (NpgsqlConnection)context.Database.GetDbConnection()
            )
        )
        {
            await context.Database.OpenConnectionAsync();
            command.Parameters.AddWithValue("id", graph.Item.Id);
            var failure = await Assert.ThrowsAsync<PostgresException>(() =>
                command.ExecuteNonQueryAsync()
            );
            Assert.Equal("23502", failure.SqlState);
            Assert.Equal("inventory_item", failure.TableName);
            Assert.Equal("user_id", failure.ColumnName);
        }

        await using var verify = fixture.CreateRuntimeContext();
        Assert.Equal(
            graph.User.Id,
            await verify
                .InventoryItems.AsNoTracking()
                .Where(row => row.Id == graph.Item.Id)
                .Select(row => row.UserId)
                .SingleAsync()
        );
    }

    [Fact]
    public async Task Existing_inventory_item_with_duplicate_canonical_key_hits_the_named_unique_constraint()
    {
        var graph = UnitOfWorkDatabaseTests.CreateInventoryGraph();
        await UnitOfWorkDatabaseTests.SeedInventoryGraphAsync(fixture, graph);
        await using var context = fixture.CreateRuntimeContext();
        var failure = await CaptureDatabaseFailureAsync(() =>
            new EfUnitOfWork(context, TimeProvider.System).ExecuteAsync(
                async (_, _) =>
                {
                    context.CanonicalIngredients.Add(
                        new CanonicalIngredientRow
                        {
                            Id = Guid.NewGuid(),
                            CanonicalKey = graph.Canonical.CanonicalKey,
                            Kind = "Malt",
                            Name = "Conflicting stable key",
                            Aliases = [],
                            DefaultStockMode = "Tracked",
                        }
                    );
                    return await Task.FromResult(0);
                }
            )
        );
        AssertSqlStateAndConstraint(failure, "23505", "uq_canonical_ingredient_key");
    }

    [Fact]
    public async Task Existing_owner_and_item_with_wrong_operation_owner_hits_the_full_owner_foreign_key()
    {
        var first = UnitOfWorkDatabaseTests.CreateInventoryGraph();
        var second = UnitOfWorkDatabaseTests.CreateInventoryGraph();
        await UnitOfWorkDatabaseTests.SeedInventoryGraphAsync(fixture, first);
        await UnitOfWorkDatabaseTests.SeedInventoryGraphAsync(fixture, second);
        await using (var confirm = fixture.CreateRuntimeContext())
        {
            Assert.True(await confirm.AppUsers.AnyAsync(row => row.Id == first.User.Id));
            Assert.True(await confirm.AppUsers.AnyAsync(row => row.Id == second.User.Id));
            Assert.True(
                await confirm
                    .Set<DomainOperationRow>()
                    .AnyAsync(row => row.Id == first.Operation.Id)
            );
            Assert.True(await confirm.InventoryItems.AnyAsync(row => row.Id == second.Item.Id));
        }

        var line = NewOperationLine(
            second.User.Id,
            first.Operation.Id,
            second.Item.Id,
            Guid.NewGuid()
        );
        await using var context = fixture.CreateRuntimeContext();
        context.Set<OperationStockLineRow>().Add(line);
        var failure = await CaptureDatabaseFailureAsync(() => context.SaveChangesAsync());
        AssertSqlStateAndConstraint(
            failure,
            "23503",
            "fk_operation_stock_line_user_id_operation_id"
        );
    }

    [Fact]
    public async Task Existing_transaction_and_inventory_item_with_wrong_inventory_context_hit_the_full_physical_foreign_key()
    {
        var graph = UnitOfWorkDatabaseTests.CreateInventoryGraph();
        await UnitOfWorkDatabaseTests.SeedInventoryGraphAsync(fixture, graph);
        var otherItemId = Guid.NewGuid();
        await using (var addItem = fixture.CreateRuntimeContext())
        {
            addItem.InventoryItems.Add(
                new InventoryItemRow
                {
                    Id = otherItemId,
                    UserId = graph.User.Id,
                    CanonicalIngredientId = graph.Canonical.Id,
                    OriginalName = "Existing second package",
                    InitialAmount = 1_000m,
                    InitialUnit = "g",
                    CurrentAmount = 1_000m,
                    IngredientKind = "Malt",
                    CreatedAt = DateTimeOffset.UtcNow,
                    UpdatedAt = DateTimeOffset.UtcNow,
                    ConcurrencyVersion = 1,
                }
            );
            await addItem.SaveChangesAsync();
        }

        await using (var confirm = fixture.CreateRuntimeContext())
        {
            Assert.True(await confirm.InventoryItems.AnyAsync(row => row.Id == otherItemId));
            Assert.True(
                await confirm
                    .Set<InventoryTransactionRow>()
                    .AnyAsync(row => row.Id == graph.Transaction.Id)
            );
            Assert.Equal(
                otherItemId,
                await confirm
                    .InventoryItems.Where(row => row.Id == otherItemId)
                    .Select(row => row.Id)
                    .SingleAsync()
            );
            Assert.Equal(
                graph.Item.Id,
                await confirm
                    .Set<InventoryTransactionRow>()
                    .Where(row => row.Id == graph.Transaction.Id)
                    .Select(row => row.InventoryItemId)
                    .SingleAsync()
            );
        }

        var line = NewOperationLine(graph.User.Id, graph.Operation.Id, otherItemId, Guid.NewGuid());
        line.ExistingTransactionId = graph.Transaction.Id;
        await using var context = fixture.CreateRuntimeContext();
        context.Set<OperationStockLineRow>().Add(line);
        var failure = await CaptureDatabaseFailureAsync(() => context.SaveChangesAsync());
        AssertSqlStateAndConstraint(
            failure,
            "23503",
            "fk_operation_stock_line_user_id_inventory_item_id__7e01b4613dd7"
        );
    }

    [Fact]
    public async Task Existing_plan_calculation_and_session_with_wrong_calculation_session_hit_the_physical_context_foreign_key()
    {
        var graph = BrewingGraph.Create();
        await SeedBrewingGraphAsync(graph);
        await using (var confirm = fixture.CreateRuntimeContext())
        {
            Assert.True(
                await confirm.Set<BrewSessionRow>().AnyAsync(row => row.Id == graph.Session.Id)
            );
            Assert.True(
                await confirm
                    .Set<BrewCalculationRow>()
                    .AnyAsync(row => row.Id == graph.PlanCalculation.Id)
            );
            Assert.Null(
                await confirm
                    .Set<BrewCalculationRow>()
                    .Where(row => row.Id == graph.PlanCalculation.Id)
                    .Select(row => row.BrewSessionId)
                    .SingleAsync()
            );
        }

        var input = new CalculationUsageInputRow
        {
            Id = Guid.NewGuid(),
            UserId = graph.Session.UserId,
            CalculationId = graph.PlanCalculation.Id,
            BrewSessionId = graph.Session.Id,
            UsageRevisionId = graph.UsageRevision.Id,
            CreatedAt = DateTimeOffset.UtcNow,
            CanonicalAtCalculationId = graph.InventoryGraph.Canonical.Id,
            EffectiveExtractAsIsPercent = graph.InventoryGraph.Item.ExtractPercent,
            EffectiveExtractAsIsPercentSource = "Snapshot",
            EffectiveAlphaAcidPercentSource = "Unknown",
            EffectiveColorEbc = 5.2m,
            EffectiveColorEbcSource = "Reference",
        };
        await using var context = fixture.CreateRuntimeContext();
        context.Set<CalculationUsageInputRow>().Add(input);
        var failure = await CaptureDatabaseFailureAsync(() => context.SaveChangesAsync());
        AssertSqlStateAndConstraint(
            failure,
            "23503",
            "fk_calculation_usage_input_user_id_brew_session_id_409b50a1ad75"
        );
    }

    [Fact]
    public async Task Existing_usage_and_inventory_item_with_wrong_operation_stock_context_hit_the_physical_foreign_key()
    {
        var graph = BrewingGraph.Create();
        await SeedBrewingGraphAsync(graph);
        var otherItemId = (await AddSiblingInventoryItemAsync(graph, addTransaction: false)).ItemId;
        await using (var confirm = fixture.CreateRuntimeContext())
        {
            Assert.True(await confirm.InventoryItems.AnyAsync(row => row.Id == otherItemId));
            Assert.True(
                await confirm
                    .Set<BrewIngredientUsageRow>()
                    .AnyAsync(row => row.Id == graph.Usage.Id)
            );
            Assert.NotEqual(
                otherItemId,
                await confirm
                    .Set<BrewIngredientUsageRow>()
                    .Where(row => row.Id == graph.Usage.Id)
                    .Select(row => row.InventoryItemId)
                    .SingleAsync()
            );
        }

        var line = NewOperationLine(
            graph.InventoryGraph.User.Id,
            graph.InventoryGraph.Operation.Id,
            otherItemId,
            Guid.NewGuid()
        );
        line.ExistingUsageId = graph.Usage.Id;
        await using var context = fixture.CreateRuntimeContext();
        context.Set<OperationStockLineRow>().Add(line);
        var failure = await CaptureDatabaseFailureAsync(() => context.SaveChangesAsync());
        AssertSqlStateAndConstraint(
            failure,
            "23503",
            "fk_operation_stock_line_user_id_inventory_item_id__a09514e30104"
        );
    }

    [Fact]
    public async Task Existing_usage_and_transaction_with_wrong_allocation_inventory_context_hit_the_physical_foreign_key()
    {
        var graph = BrewingGraph.Create();
        await SeedBrewingGraphAsync(graph);
        var sibling = await AddSiblingInventoryItemAsync(graph, addTransaction: true);
        await using (var confirm = fixture.CreateRuntimeContext())
        {
            Assert.True(await confirm.InventoryItems.AnyAsync(row => row.Id == sibling.ItemId));
            Assert.True(
                await confirm
                    .Set<InventoryTransactionRow>()
                    .AnyAsync(row => row.Id == sibling.TransactionId)
            );
            Assert.True(
                await confirm
                    .Set<BrewIngredientUsageRow>()
                    .AnyAsync(row => row.Id == graph.Usage.Id)
            );
        }

        await using var context = fixture.CreateRuntimeContext();
        context
            .Set<UsageLedgerAllocationRow>()
            .Add(
                new UsageLedgerAllocationRow
                {
                    Id = Guid.NewGuid(),
                    UserId = graph.InventoryGraph.User.Id,
                    UsageId = graph.Usage.Id,
                    InventoryItemId = sibling.ItemId,
                    TransactionId = sibling.TransactionId,
                    OperationId = graph.InventoryGraph.Operation.Id,
                    LineNumber = 73,
                    ConsumedDelta = -1m,
                    Kind = "StockEffect",
                    CreatedAt = DateTimeOffset.UtcNow,
                }
            );
        var failure = await CaptureDatabaseFailureAsync(() => context.SaveChangesAsync());
        AssertSqlStateAndConstraint(
            failure,
            "23503",
            "fk_usage_ledger_allocation_user_id_inventory_item_id_usage_id"
        );
    }

    [Fact]
    public async Task Existing_session_and_calculation_with_wrong_current_calculation_session_hit_the_physical_foreign_key()
    {
        var graph = BrewingGraph.Create();
        await SeedBrewingGraphAsync(graph);
        await using (var confirm = fixture.CreateRuntimeContext())
        {
            Assert.True(
                await confirm.Set<BrewSessionRow>().AnyAsync(row => row.Id == graph.Session.Id)
            );
            Assert.True(
                await confirm
                    .Set<BrewCalculationRow>()
                    .AnyAsync(row => row.Id == graph.PlanCalculation.Id)
            );
            Assert.Null(
                await confirm
                    .Set<BrewCalculationRow>()
                    .Where(row => row.Id == graph.PlanCalculation.Id)
                    .Select(row => row.BrewSessionId)
                    .SingleAsync()
            );
        }

        await using var context = fixture.CreateRuntimeContext();
        var session = await context
            .Set<BrewSessionRow>()
            .SingleAsync(row => row.Id == graph.Session.Id);
        session.CurrentCalculationId = graph.PlanCalculation.Id;
        var failure = await CaptureDatabaseFailureAsync(() =>
            new EfUnitOfWork(context, TimeProvider.System).ExecuteAsync(
                async (_, _) => await Task.FromResult(0)
            )
        );
        AssertSqlStateAndConstraint(
            failure,
            "23503",
            "fk_brew_session_user_id_id_current_calculation_id"
        );
    }

    [Fact]
    public async Task Existing_session_and_plan_calculation_with_wrong_measurement_input_session_hit_the_physical_foreign_key()
    {
        var graph = BrewingGraph.Create();
        await SeedBrewingGraphAsync(graph);
        await using (var confirm = fixture.CreateRuntimeContext())
        {
            Assert.True(
                await confirm.Set<BrewSessionRow>().AnyAsync(row => row.Id == graph.Session.Id)
            );
            Assert.True(
                await confirm
                    .Set<BrewCalculationRow>()
                    .AnyAsync(row => row.Id == graph.PlanCalculation.Id)
            );
            Assert.True(
                await confirm
                    .Set<MeasurementRevisionRow>()
                    .AnyAsync(row => row.Id == graph.MeasurementRevision.Id)
            );
        }

        await using var context = fixture.CreateRuntimeContext();
        context
            .Set<CalculationMeasurementInputRow>()
            .Add(
                new CalculationMeasurementInputRow
                {
                    Id = Guid.NewGuid(),
                    UserId = graph.InventoryGraph.User.Id,
                    CalculationId = graph.PlanCalculation.Id,
                    BrewSessionId = graph.Session.Id,
                    MeasurementRevisionId = graph.MeasurementRevision.Id,
                    CorrectionId = graph.Correction.Id,
                    CreatedAt = DateTimeOffset.UtcNow,
                }
            );
        var failure = await CaptureDatabaseFailureAsync(() => context.SaveChangesAsync());
        AssertSqlStateAndConstraint(
            failure,
            "23503",
            "fk_calculation_measurement_input_user_id_brew_sess_76228d82ca43"
        );
    }

    [Fact]
    public async Task Existing_plan_and_revision_with_wrong_frozen_revision_hit_the_physical_session_foreign_key()
    {
        var graph = RecipePlanGraph.Create();
        var secondRevisionId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var secondRevision = new BrewPlanRevisionRow
        {
            Id = secondRevisionId,
            UserId = graph.User.Id,
            BrewPlanId = graph.Plan.Id,
            SourceRecipeVersionId = graph.RecipeVersion.Id,
            RevisionNumber = 2,
            NameSnapshot = "Existing unfrozen revision",
            OperationId = graph.Operation.Id,
            CreatedAt = now,
        };
        await SeedRecipePlanWithExtraRevisionAsync(graph, secondRevision);
        await using (var confirm = fixture.CreateRuntimeContext())
        {
            Assert.Equal(
                graph.Revision.Id,
                await confirm
                    .BrewPlans.Where(row => row.Id == graph.Plan.Id)
                    .Select(row => row.FrozenRevisionId)
                    .SingleAsync()
            );
            Assert.True(
                await confirm.BrewPlanRevisions.AnyAsync(row => row.Id == secondRevisionId)
            );
        }

        var wrongSession = new BrewSessionRow
        {
            Id = Guid.NewGuid(),
            UserId = graph.User.Id,
            BrewPlanId = graph.Plan.Id,
            PlanRevisionId = secondRevisionId,
            Name = "Existing but not frozen revision",
            Status = "Brewing",
            StartedAt = now,
            RemindersEnabled = false,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        await using var context = fixture.CreateRuntimeContext();
        context.Set<BrewSessionRow>().Add(wrongSession);
        var failure = await CaptureDatabaseFailureAsync(() => context.SaveChangesAsync());
        AssertSqlStateAndConstraint(
            failure,
            "23503",
            "fk_brew_session_user_id_brew_plan_id_plan_revision_id"
        );
    }

    [Theory]
    [InlineData("InitialUnit", "stone", "ck_inventory_item_value_initial_unit")]
    [InlineData("GrainState", "Fermented", "ck_inventory_item_value_grain_state")]
    [InlineData("CurrentAmount", "-1", "ck_inventory_item_value_current_amount")]
    public async Task Invalid_unit_enum_or_numeric_boundary_hits_its_named_check(
        string property,
        string value,
        string constraint
    )
    {
        var graph = UnitOfWorkDatabaseTests.CreateInventoryGraph();
        await UnitOfWorkDatabaseTests.SeedInventoryGraphAsync(fixture, graph);
        await using var context = fixture.CreateRuntimeContext();
        var actual = await context.InventoryItems.SingleAsync(row => row.Id == graph.Item.Id);
        switch (property)
        {
            case "InitialUnit":
                actual.InitialUnit = value;
                break;
            case "GrainState":
                actual.GrainState = value;
                break;
            case "CurrentAmount":
                actual.CurrentAmount = decimal.Parse(
                    value,
                    System.Globalization.CultureInfo.InvariantCulture
                );
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(property));
        }
        var failure = await CaptureDatabaseFailureAsync(() =>
            new EfUnitOfWork(context, TimeProvider.System).ExecuteAsync(
                async (_, _) => await Task.FromResult(0)
            )
        );
        AssertSqlStateAndConstraint(failure, "23514", constraint);
    }

    [Fact]
    public async Task Restrict_delete_of_an_inventory_item_with_an_existing_ledger_row_hits_the_named_foreign_key()
    {
        var user = NewUser();
        var ingredient = NewCanonical();
        var itemId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await using (var seed = fixture.CreateRuntimeContext())
        {
            await new EfUnitOfWork(seed, TimeProvider.System).ExecuteAsync(
                async (scope, token) =>
                {
                    seed.AppUsers.Add(user);
                    var operation = new DomainOperationRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = user.Id,
                        Kind = "RestrictFixture",
                        IdempotencyKey = $"task4-restrict-{Guid.NewGuid():N}",
                        RequestHash = new string('b', 64),
                        Status = "Committed",
                        CommittedAt = now,
                        CreatedAt = now,
                        UpdatedAt = now,
                        ConcurrencyVersion = 1,
                    };
                    seed.Set<DomainOperationRow>().Add(operation);
                    seed.CanonicalIngredients.Add(ingredient);
                    seed.InventoryItems.Add(
                        new InventoryItemRow
                        {
                            Id = itemId,
                            UserId = user.Id,
                            CanonicalIngredientId = ingredient.Id,
                            OriginalName = "Restrict fixture package",
                            InitialAmount = 100m,
                            InitialUnit = "g",
                            CurrentAmount = 90m,
                            IngredientKind = "Malt",
                            CreatedAt = now,
                            UpdatedAt = now,
                            ConcurrencyVersion = 1,
                        }
                    );
                    seed.Set<InventoryTransactionRow>()
                        .Add(
                            new InventoryTransactionRow
                            {
                                Id = transactionId,
                                UserId = user.Id,
                                InventoryItemId = itemId,
                                OperationId = operation.Id,
                                Kind = "ManualAdjustment",
                                AmountDelta = -10m,
                                OccurredAt = now,
                                Reason = "Delete restriction proof",
                                CreatedAt = now,
                            }
                        );
                    await scope.FlushAsync(token);
                    return 0;
                }
            );
        }

        await using var context = fixture.CreateRuntimeContext();
        var item = await context.InventoryItems.SingleAsync(row => row.Id == itemId);
        context.InventoryItems.Remove(item);
        var failure = await CaptureDatabaseFailureAsync(() =>
            new EfUnitOfWork(context, TimeProvider.System).ExecuteAsync(
                async (_, _) => await Task.FromResult(0)
            )
        );
        AssertSqlStateAndConstraint(
            failure,
            "23001",
            "fk_inventory_transaction_user_id_inventory_item_id"
        );
    }

    [Fact]
    public async Task Concurrent_stale_inventory_update_is_rejected_and_keeps_the_winning_version()
    {
        var graph = UnitOfWorkDatabaseTests.CreateInventoryGraph();
        await UnitOfWorkDatabaseTests.SeedInventoryGraphAsync(fixture, graph);
        await using var first = fixture.CreateRuntimeContext();
        await using var stale = fixture.CreateRuntimeContext();
        var firstItem = await first.InventoryItems.SingleAsync(row => row.Id == graph.Item.Id);
        var staleItem = await stale.InventoryItems.SingleAsync(row => row.Id == graph.Item.Id);
        var originalVersion = staleItem.ConcurrencyVersion;
        firstItem.Notes = "winning concurrent edit";
        staleItem.Notes = "stale concurrent edit";
        await new EfUnitOfWork(first, TimeProvider.System).ExecuteAsync(
            async (_, _) => await Task.FromResult(0)
        );

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            new EfUnitOfWork(stale, TimeProvider.System).ExecuteAsync(
                async (_, _) => await Task.FromResult(0)
            )
        );
        await using var verify = fixture.CreateRuntimeContext();
        var current = await verify
            .InventoryItems.AsNoTracking()
            .SingleAsync(row => row.Id == graph.Item.Id);
        Assert.Equal("winning concurrent edit", current.Notes);
        Assert.Equal(originalVersion + 1, current.ConcurrencyVersion);
    }

    [Fact]
    public async Task Measurement_selection_and_calculation_inputs_accept_PreBoilGravity_all_first_release_roles_and_multiple_null_role_inputs()
    {
        var graph = BrewingGraph.Create();
        await SeedBrewingGraphAsync(graph);
        var now = new DateTimeOffset(2026, 12, 15, 11, 0, 0, TimeSpan.Zero);
        var roles = new[]
        {
            "OG",
            "FG",
            "PreBoilGravity",
            "PreBoilVolume",
            "PostBoilVolume",
            "IntoFermenterVolume",
            "PackagedVolume",
        };

        var extraCalcId = Guid.NewGuid();
        var nullCalcId = Guid.NewGuid();
        await using (var context = fixture.CreateRuntimeContext())
        {
            await new EfUnitOfWork(context, TimeProvider.System).ExecuteAsync(
                async (scope, token) =>
                {
                    context
                        .Set<BrewCalculationRow>()
                        .AddRange(
                            NewActualResultCalculation(graph, extraCalcId, now),
                            NewActualResultCalculation(graph, nullCalcId, now.AddSeconds(1))
                        );

                    var existingSelectionRole = graph.Selection.Role;
                    for (var i = 0; i < roles.Length; i++)
                    {
                        var role = roles[i];
                        var measurementId = Guid.NewGuid();
                        var revisionId = Guid.NewGuid();
                        var isVolume = role.EndsWith("Volume", StringComparison.Ordinal);
                        context
                            .Set<BrewMeasurementRow>()
                            .Add(
                                new BrewMeasurementRow
                                {
                                    Id = measurementId,
                                    UserId = graph.Session.UserId,
                                    BrewSessionId = graph.Session.Id,
                                    Kind = isVolume ? "Volume" : "Density",
                                    CreatedAt = now,
                                    UpdatedAt = now,
                                    ConcurrencyVersion = 1,
                                }
                            );
                        await scope.FlushAsync(token);

                        context
                            .Set<MeasurementRevisionRow>()
                            .Add(
                                new MeasurementRevisionRow
                                {
                                    Id = revisionId,
                                    UserId = graph.Session.UserId,
                                    MeasurementId = measurementId,
                                    BrewSessionId = graph.Session.Id,
                                    RevisionNumber = 1,
                                    OperationId = graph.InventoryGraph.Operation.Id,
                                    RawValue = isVolume ? 20m : 1.045m,
                                    RawUnit = isVolume ? "L" : "SG",
                                    Stage = "PreBoil",
                                    Method = isVolume ? "Volumetric" : "Hydrometer",
                                    ObservedOn = new DateOnly(2026, 12, 15),
                                    ObservedTimeZone = "UTC",
                                    TimePrecision = "Date",
                                    FermentationContext = "BeforeAlcohol",
                                    IsVoid = false,
                                    CreatedAt = now,
                                }
                            );

                        if (role != existingSelectionRole)
                        {
                            context
                                .Set<BrewMeasurementSelectionRow>()
                                .Add(
                                    new BrewMeasurementSelectionRow
                                    {
                                        Id = Guid.NewGuid(),
                                        UserId = graph.Session.UserId,
                                        BrewSessionId = graph.Session.Id,
                                        Role = role,
                                        MeasurementId = measurementId,
                                        OperationId = graph.InventoryGraph.Operation.Id,
                                        CreatedAt = now,
                                        UpdatedAt = now,
                                        ConcurrencyVersion = 1,
                                    }
                                );
                        }

                        context
                            .Set<CalculationMeasurementInputRow>()
                            .Add(
                                new CalculationMeasurementInputRow
                                {
                                    Id = Guid.NewGuid(),
                                    UserId = graph.Session.UserId,
                                    CalculationId = extraCalcId,
                                    BrewSessionId = graph.Session.Id,
                                    MeasurementRevisionId = revisionId,
                                    Role = role,
                                    CreatedAt = now,
                                }
                            );

                        if (i < 2)
                        {
                            context
                                .Set<CalculationMeasurementInputRow>()
                                .Add(
                                    new CalculationMeasurementInputRow
                                    {
                                        Id = Guid.NewGuid(),
                                        UserId = graph.Session.UserId,
                                        CalculationId = nullCalcId,
                                        BrewSessionId = graph.Session.Id,
                                        MeasurementRevisionId = revisionId,
                                        Role = null,
                                        CreatedAt = now,
                                    }
                                );
                        }
                    }

                    await scope.FlushAsync(token);
                    return 0;
                }
            );
        }

        await using var verify = fixture.CreateRuntimeContext();
        var storedSelectionRoles = await verify
            .Set<BrewMeasurementSelectionRow>()
            .AsNoTracking()
            .Where(row => row.BrewSessionId == graph.Session.Id)
            .Select(row => row.Role)
            .ToListAsync();
        Assert.Equal(roles.Order().ToArray(), storedSelectionRoles.Order().ToArray());

        var storedInputRoles = await verify
            .Set<CalculationMeasurementInputRow>()
            .AsNoTracking()
            .Where(row => row.CalculationId == extraCalcId)
            .Select(row => row.Role)
            .ToListAsync();
        Assert.Equal(roles.Order().ToArray(), storedInputRoles.Order().ToArray());

        var storedNullRoles = await verify
            .Set<CalculationMeasurementInputRow>()
            .AsNoTracking()
            .Where(row => row.CalculationId == nullCalcId)
            .Select(row => row.Role)
            .ToListAsync();
        Assert.Equal(2, storedNullRoles.Count);
        Assert.All(storedNullRoles, role => Assert.Null(role));
    }

    [Fact]
    public async Task Invalid_and_duplicate_roles_hit_their_exact_named_constraints()
    {
        var graph = BrewingGraph.Create();
        await SeedBrewingGraphAsync(graph);
        var now = new DateTimeOffset(2026, 12, 15, 11, 5, 0, TimeSpan.Zero);

        await using (var invalidSelectionContext = fixture.CreateRuntimeContext())
        {
            invalidSelectionContext
                .Set<BrewMeasurementSelectionRow>()
                .Add(
                    new BrewMeasurementSelectionRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = graph.Session.UserId,
                        BrewSessionId = graph.Session.Id,
                        Role = "MashGravity",
                        MeasurementId = graph.Measurement.Id,
                        OperationId = graph.InventoryGraph.Operation.Id,
                        CreatedAt = now,
                        UpdatedAt = now,
                        ConcurrencyVersion = 1,
                    }
                );
            var failure = await CaptureDatabaseFailureAsync(() =>
                invalidSelectionContext.SaveChangesAsync()
            );
            AssertSqlStateAndConstraint(
                failure,
                "23514",
                "ck_brew_measurement_selection_value_role"
            );
        }

        var calcId = Guid.NewGuid();
        await using (var setupContext = fixture.CreateRuntimeContext())
        {
            setupContext
                .Set<BrewCalculationRow>()
                .Add(NewActualResultCalculation(graph, calcId, now));
            await setupContext.SaveChangesAsync();
        }

        await using (var invalidInputRoleContext = fixture.CreateRuntimeContext())
        {
            invalidInputRoleContext
                .Set<CalculationMeasurementInputRow>()
                .Add(
                    new CalculationMeasurementInputRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = graph.Session.UserId,
                        CalculationId = calcId,
                        BrewSessionId = graph.Session.Id,
                        MeasurementRevisionId = graph.MeasurementRevision.Id,
                        Role = "MashGravity",
                        CreatedAt = now,
                    }
                );
            var failure = await CaptureDatabaseFailureAsync(() =>
                invalidInputRoleContext.SaveChangesAsync()
            );
            AssertSqlStateAndConstraint(
                failure,
                "23514",
                "ck_calculation_measurement_input_value_role"
            );
        }

        await using (var duplicateRoleContext = fixture.CreateRuntimeContext())
        {
            duplicateRoleContext
                .Set<CalculationMeasurementInputRow>()
                .AddRange(
                    new CalculationMeasurementInputRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = graph.Session.UserId,
                        CalculationId = calcId,
                        BrewSessionId = graph.Session.Id,
                        MeasurementRevisionId = graph.MeasurementRevision.Id,
                        Role = "PreBoilGravity",
                        CreatedAt = now,
                    },
                    new CalculationMeasurementInputRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = graph.Session.UserId,
                        CalculationId = calcId,
                        BrewSessionId = graph.Session.Id,
                        MeasurementRevisionId = graph.OriginalExtractRevision.Id,
                        Role = "PreBoilGravity",
                        CreatedAt = now,
                    }
                );
            var failure = await CaptureDatabaseFailureAsync(() =>
                duplicateRoleContext.SaveChangesAsync()
            );
            AssertSqlStateAndConstraint(failure, "23505", "uq_calculation_measurement_input_role");
        }
    }

    [Fact]
    public async Task Boil_step_snapshot_accepts_valid_bounds_and_rejects_invalid_version_status_bounds_partial_and_non_actual_scopes()
    {
        var graph = BrewingGraph.Create();
        await SeedBrewingGraphAsync(graph);
        var start = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
        var end = new DateTimeOffset(2026, 12, 15, 11, 30, 0, TimeSpan.Zero);

        var equalBoundsId = Guid.NewGuid();
        var incompleteBoundsId = Guid.NewGuid();
        await using (var validContext = fixture.CreateRuntimeContext())
        {
            var equalBounds = NewActualResultCalculation(graph, equalBoundsId, end);
            equalBounds.BoilStepId = graph.SessionStep.Id;
            equalBounds.BoilStepVersion = 1;
            equalBounds.BoilStepStatus = "Completed";
            equalBounds.BoilStartedAt = end;
            equalBounds.BoilEndedAt = end;

            var incompleteBounds = NewActualResultCalculation(
                graph,
                incompleteBoundsId,
                end.AddSeconds(1)
            );
            incompleteBounds.BoilStepId = graph.SessionStep.Id;
            incompleteBounds.BoilStepVersion = 1;
            incompleteBounds.BoilStepStatus = "Active";
            incompleteBounds.BoilStartedAt = start;
            incompleteBounds.BoilEndedAt = null;

            validContext.Set<BrewCalculationRow>().AddRange(equalBounds, incompleteBounds);
            await validContext.SaveChangesAsync();
        }

        async Task AssertRejectedAsync(
            Action<BrewCalculationRow> mutate,
            string expectedSqlState,
            string expectedConstraint
        )
        {
            await using var context = fixture.CreateRuntimeContext();
            var row = NewActualResultCalculation(graph, Guid.NewGuid(), end);
            row.BoilStepId = graph.SessionStep.Id;
            row.BoilStepVersion = 1;
            row.BoilStepStatus = "Completed";
            row.BoilStartedAt = start;
            row.BoilEndedAt = end;
            mutate(row);
            context.Set<BrewCalculationRow>().Add(row);
            var failure = await CaptureDatabaseFailureAsync(() => context.SaveChangesAsync());
            AssertSqlStateAndConstraint(failure, expectedSqlState, expectedConstraint);
        }

        await AssertRejectedAsync(
            row => row.BoilStepVersion = 0,
            "23514",
            "ck_brew_calculation_value_boil_step_version"
        );
        await AssertRejectedAsync(
            row => row.BoilStepStatus = "Boiling",
            "23514",
            "ck_brew_calculation_value_boil_step_status"
        );
        await AssertRejectedAsync(
            row =>
            {
                row.BoilStartedAt = end;
                row.BoilEndedAt = start;
            },
            "23514",
            "ck_brew_calculation_boil_step_snapshot"
        );
        await AssertRejectedAsync(
            row => row.BoilStepVersion = null,
            "23514",
            "ck_brew_calculation_boil_step_snapshot"
        );
        await AssertRejectedAsync(
            row =>
            {
                row.BoilStepId = null;
                row.BoilStepVersion = null;
                row.BoilStepStatus = null;
                row.BoilStartedAt = start;
                row.BoilEndedAt = null;
            },
            "23514",
            "ck_brew_calculation_boil_step_snapshot"
        );
        await AssertRejectedAsync(
            row =>
            {
                row.Scope = "Plan";
                row.BrewSessionId = null;
                row.SessionVersion = null;
            },
            "23514",
            "ck_brew_calculation_boil_step_snapshot"
        );
        await AssertRejectedAsync(
            row => row.Scope = "ActualForecast",
            "23514",
            "ck_brew_calculation_boil_step_snapshot"
        );
    }

    [Fact]
    public async Task Boil_step_foreign_keys_reject_existing_step_from_another_session_of_same_owner_and_from_another_owner()
    {
        var primary = BrewingGraph.Create();
        var otherOwner = BrewingGraph.Create();
        await SeedBrewingGraphAsync(primary);
        await SeedBrewingGraphAsync(otherOwner);
        var siblingStepId = await SeedSiblingSessionStepForSameOwnerAsync(primary);

        await using (var confirm = fixture.CreateRuntimeContext())
        {
            Assert.True(
                await confirm.Set<BrewSessionStepRow>().AnyAsync(row => row.Id == siblingStepId)
            );
            Assert.True(
                await confirm
                    .Set<BrewSessionStepRow>()
                    .AnyAsync(row => row.Id == otherOwner.SessionStep.Id)
            );
        }

        foreach (var wrongStepId in new[] { siblingStepId, otherOwner.SessionStep.Id })
        {
            await using (var sessionContext = fixture.CreateRuntimeContext())
            {
                var session = await sessionContext
                    .Set<BrewSessionRow>()
                    .SingleAsync(row => row.Id == primary.Session.Id);
                session.BoilStepId = wrongStepId;
                var failure = await CaptureDatabaseFailureAsync(() =>
                    sessionContext.SaveChangesAsync()
                );
                AssertSqlStateAndConstraint(
                    failure,
                    "23503",
                    "fk_brew_session_user_id_id_boil_step_id"
                );
            }

            await using (var calculationContext = fixture.CreateRuntimeContext())
            {
                var calc = NewActualResultCalculation(
                    primary,
                    Guid.NewGuid(),
                    DateTimeOffset.UtcNow
                );
                calc.BoilStepId = wrongStepId;
                calc.BoilStepVersion = 1;
                calc.BoilStepStatus = "Completed";
                calculationContext.Set<BrewCalculationRow>().Add(calc);
                var failure = await CaptureDatabaseFailureAsync(() =>
                    calculationContext.SaveChangesAsync()
                );
                AssertSqlStateAndConstraint(
                    failure,
                    "23503",
                    "fk_brew_calculation_user_id_brew_session_id_boil_step_id"
                );
            }
        }
    }

    private async Task<Guid> SeedSiblingSessionStepForSameOwnerAsync(BrewingGraph primary)
    {
        var now = new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
        var userId = primary.Session.UserId;
        var recipeVersionId = primary.InventoryGraph.PlanGraph.RecipeVersion.Id;
        var operationId = primary.InventoryGraph.Operation.Id;
        var planId = Guid.NewGuid();
        var revisionId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var stepId = Guid.NewGuid();

        await using var write = fixture.CreateRuntimeContext();
        await new EfUnitOfWork(write, TimeProvider.System).ExecuteAsync(
            async (scope, token) =>
            {
                var plan = new BrewPlanRow
                {
                    Id = planId,
                    UserId = userId,
                    SourceRecipeVersionId = recipeVersionId,
                    SourceRecipeName = "Sibling plan recipe",
                    Name = "Sibling owner plan",
                    Status = "Started",
                    SchedulePrecision = "Unscheduled",
                    CurrentRevisionId = revisionId,
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1,
                };
                write.BrewPlans.Add(plan);
                await scope.FlushAsync(token);

                write.BrewPlanRevisions.Add(
                    new BrewPlanRevisionRow
                    {
                        Id = revisionId,
                        UserId = userId,
                        BrewPlanId = planId,
                        SourceRecipeVersionId = recipeVersionId,
                        RevisionNumber = 1,
                        NameSnapshot = "Sibling plan rev 1",
                        OperationId = operationId,
                        CreatedAt = now,
                    }
                );
                plan.FrozenRevisionId = revisionId;
                plan.FrozenAt = now;
                await scope.FlushAsync(token);

                write
                    .Set<BrewSessionRow>()
                    .Add(
                        new BrewSessionRow
                        {
                            Id = sessionId,
                            UserId = userId,
                            BrewPlanId = planId,
                            PlanRevisionId = revisionId,
                            Name = "Sibling session",
                            Status = "Brewing",
                            StartedAt = now,
                            RemindersEnabled = false,
                            CreatedAt = now,
                            UpdatedAt = now,
                            ConcurrencyVersion = 1,
                        }
                    );
                await scope.FlushAsync(token);

                write
                    .Set<BrewSessionStepRow>()
                    .Add(
                        new BrewSessionStepRow
                        {
                            Id = stepId,
                            UserId = userId,
                            BrewSessionId = sessionId,
                            BrewPlanId = planId,
                            PlanRevisionId = revisionId,
                            Kind = "Timed",
                            NameSnapshot = "Sibling boil step",
                            Position = 1,
                            Status = "Completed",
                            ActualStartAt = now,
                            ActualEndAt = now.AddMinutes(60),
                            CreatedAt = now,
                            UpdatedAt = now,
                            ConcurrencyVersion = 1,
                        }
                    );
                await scope.FlushAsync(token);
                return 0;
            }
        );

        return stepId;
    }

    private static BrewCalculationRow NewActualResultCalculation(
        BrewingGraph graph,
        Guid id,
        DateTimeOffset createdAt
    ) =>
        new()
        {
            Id = id,
            UserId = graph.Session.UserId,
            BrewPlanId = graph.Session.BrewPlanId,
            PlanRevisionId = graph.Session.PlanRevisionId,
            BrewSessionId = graph.Session.Id,
            Scope = "ActualResult",
            PlanVersion = 1,
            SessionVersion = 1,
            EngineVersion = "1.0.0",
            EfficiencySource = "Unknown",
            MissingInputCodes = [],
            CreatedAt = createdAt,
        };

    private async Task SeedBrewingGraphAsync(BrewingGraph graph)
    {
        var inventory = graph.InventoryGraph;
        inventory.Canonical.CanonicalKey = $"task4.brewing.{Guid.NewGuid():N}";
        var plan = inventory.PlanGraph;
        await using var write = fixture.CreateRuntimeContext();
        await new EfUnitOfWork(write, TimeProvider.System).ExecuteAsync<object?>(
            async (scope, token) =>
            {
                write.AppUsers.Add(inventory.User);
                write.Set<DomainOperationRow>().Add(inventory.Operation);
                write.Set<RecipeRow>().Add(plan.Recipe);
                write.Set<RecipeVersionRow>().Add(plan.RecipeVersion);
                write.Set<CanonicalIngredientRow>().Add(inventory.Canonical);
                write.BrewPlans.Add(plan.Plan);
                write.Set<EquipmentRow>().Add(plan.Equipment);
                await scope.FlushAsync(token);

                plan.Recipe.CurrentVersionId = plan.RecipeVersion.Id;
                plan.Revision.BrewPlan = plan.Plan;
                write.Set<BrewPlanRevisionRow>().Add(plan.Revision);
                write.Set<RecipeIngredientRow>().Add(plan.RecipeIngredient);
                write.Set<RecipeStepRow>().Add(plan.RecipeStep);
                write.Set<BrewPlanIngredientRow>().Add(plan.PlanIngredient);
                write.Set<BrewPlanIngredientRow>().Add(inventory.PlanIngredient);
                write.Set<BrewPlanStepRow>().Add(plan.PlanStep);
                write.Set<BrewPlanEquipmentRow>().Add(plan.PlanEquipment);
                write.Set<BrewPlanWaterRow>().Add(plan.PlanWater);
                write.Set<BrewPlanWaterAdditionRow>().Add(plan.WaterAddition);
                plan.Plan.FrozenRevisionId = plan.Revision.Id;
                plan.Plan.FrozenAt = DateTimeOffset.UtcNow;
                await scope.FlushAsync(token);

                write.Set<InventoryItemRow>().Add(inventory.Item);
                write.Set<InventoryValuationRow>().Add(inventory.Valuation);
                write.Set<InventoryTransactionRow>().Add(inventory.Transaction);
                write.Set<InventoryReservationRow>().Add(inventory.Reservation);
                write.Set<ReservationEventRow>().Add(inventory.ReservationEvent);
                write.Set<InventoryMappingEventRow>().Add(inventory.Mapping);
                write.Set<IngredientStockPolicyRow>().Add(inventory.StockPolicy);
                write.Set<OperationStockLineRow>().Add(inventory.OperationLine);
                write.Set<OperationPlanImpactRow>().Add(inventory.PlanImpact);
                write.Set<DomainAuditRow>().Add(inventory.Audit);
                write.Set<OperationExpectationRow>().Add(inventory.Expectation);
                write.Set<BrewSessionRow>().Add(graph.Session);
                write.Set<BrewSessionStepRow>().Add(graph.SessionStep);
                write.Set<BrewIngredientUsageRow>().Add(graph.Usage);
                write.Set<BrewIngredientUsageRow>().Add(graph.UnknownStockUsage);
                write.Set<BrewMeasurementRow>().Add(graph.Measurement);
                write.Set<BrewMeasurementRow>().Add(graph.OriginalExtractMeasurement);
                await scope.FlushAsync(token);

                write.Set<BrewUsageRevisionRow>().Add(graph.UsageRevision);
                write.Set<UsageLedgerAllocationRow>().Add(graph.Allocation);
                write.Set<MeasurementRevisionRow>().Add(graph.MeasurementRevision);
                write.Set<MeasurementRevisionRow>().Add(graph.OriginalExtractRevision);
                write.Set<MeasurementCorrectionRow>().Add(graph.Correction);
                write.Set<BrewMeasurementSelectionRow>().Add(graph.Selection);
                write.Set<BrewCalculationRow>().Add(graph.PlanCalculation);
                write.Set<BrewCalculationRow>().Add(graph.ActualCalculation);
                write.Set<CalculationUsageInputRow>().Add(graph.UsageInput);
                write.Set<CalculationMeasurementInputRow>().Add(graph.MeasurementInput);
                write.Set<BrewEventRow>().Add(graph.BrewEvent);
                write.Set<BrewEquipmentUseRow>().Add(graph.EquipmentUse);
                write.Set<PackagingEntryRow>().Add(graph.Packaging);
                graph.Session.CurrentCalculationId = graph.ActualCalculation.Id;
                graph.Usage.CurrentRevisionId = graph.UsageRevision.Id;
                graph.Measurement.CurrentRevisionId = graph.MeasurementRevision.Id;
                graph.OriginalExtractMeasurement.CurrentRevisionId = graph
                    .OriginalExtractRevision
                    .Id;
                await scope.FlushAsync(token);
                inventory.Item.CurrentValuationId = inventory.Valuation.Id;
                await scope.FlushAsync(token);
                return null;
            }
        );
    }

    private async Task<(Guid ItemId, Guid TransactionId)> AddSiblingInventoryItemAsync(
        BrewingGraph graph,
        bool addTransaction
    )
    {
        var inventory = graph.InventoryGraph;
        var itemId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await using var context = fixture.CreateRuntimeContext();
        var item = new InventoryItemRow
        {
            Id = itemId,
            UserId = inventory.User.Id,
            CanonicalIngredientId = inventory.Canonical.Id,
            OriginalName = "Existing sibling inventory package",
            InitialAmount = 500m,
            InitialUnit = "g",
            CurrentAmount = 500m,
            IngredientKind = "Malt",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        context.InventoryItems.Add(item);
        if (addTransaction)
        {
            context
                .Set<InventoryTransactionRow>()
                .Add(
                    new InventoryTransactionRow
                    {
                        Id = transactionId,
                        UserId = inventory.User.Id,
                        InventoryItemId = itemId,
                        OperationId = inventory.Operation.Id,
                        LineNumber = 67,
                        Kind = "ManualAdjustment",
                        AmountDelta = 500m,
                        OccurredAt = now,
                        Reason = "Sibling package opening balance",
                        CreatedAt = now,
                    }
                );
        }

        await context.SaveChangesAsync();
        return (itemId, transactionId);
    }

    private async Task SeedRecipePlanWithExtraRevisionAsync(
        RecipePlanGraph graph,
        BrewPlanRevisionRow secondRevision
    )
    {
        await using var write = fixture.CreateRuntimeContext();
        await new EfUnitOfWork(write, TimeProvider.System).ExecuteAsync(
            async (scope, token) =>
            {
                write.AppUsers.Add(graph.User);
                write.Set<DomainOperationRow>().Add(graph.Operation);
                write.Set<RecipeRow>().Add(graph.Recipe);
                write.Set<RecipeVersionRow>().Add(graph.RecipeVersion);
                write.BrewPlans.Add(graph.Plan);
                await scope.FlushAsync(token);
                graph.Revision.BrewPlan = graph.Plan;
                write.BrewPlanRevisions.Add(graph.Revision);
                graph.Recipe.CurrentVersionId = graph.RecipeVersion.Id;
                write.BrewPlanRevisions.Add(secondRevision);
                await scope.FlushAsync(token);
                graph.Plan.FrozenRevisionId = graph.Revision.Id;
                graph.Plan.FrozenAt = DateTimeOffset.UtcNow;
                await scope.FlushAsync(token);
                return 0;
            }
        );
    }

    private static OperationStockLineRow NewOperationLine(
        Guid userId,
        Guid operationId,
        Guid itemId,
        Guid id
    ) =>
        new()
        {
            Id = id,
            UserId = userId,
            OperationId = operationId,
            Position = 42,
            InventoryItemId = itemId,
            AmountDelta = -1m,
            IngredientKind = "Malt",
            CreatedAt = DateTimeOffset.UtcNow,
        };

    private static async Task<Exception> CaptureDatabaseFailureAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception failure)
        {
            return failure;
        }

        throw new Xunit.Sdk.XunitException(
            "Expected PostgreSQL to reject the invalid persistence row."
        );
    }

    private static void AssertSqlStateAndConstraint(
        Exception failure,
        string sqlState,
        string constraint
    )
    {
        for (var current = failure; current is not null; current = current.InnerException)
        {
            if (current is not PostgresException postgres)
            {
                continue;
            }

            Assert.Equal(sqlState, postgres.SqlState);
            Assert.Equal(constraint, postgres.ConstraintName);
            return;
        }

        throw new Xunit.Sdk.XunitException(
            $"Expected SQLSTATE {sqlState} and constraint {constraint}; actual {failure.GetType().Name}: {failure.Message}"
        );
    }

    private static AppUserRow NewUser() =>
        new()
        {
            Id = Guid.NewGuid(),
            DisplayName = "Restrict test owner",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            ConcurrencyVersion = 1,
        };

    private static CanonicalIngredientRow NewCanonical() =>
        new()
        {
            Id = Guid.NewGuid(),
            CanonicalKey = $"task4.restrict.{Guid.NewGuid():N}",
            Kind = "Malt",
            Name = "Restrict test canonical",
            Aliases = [],
            DefaultStockMode = "Tracked",
        };
}
