using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;

namespace BrewBotApp.TestSupport.Fixtures;

public sealed class InventoryGraph
{
    private InventoryGraph(
        RecipePlanGraph planGraph,
        CanonicalIngredientRow canonical,
        BrewPlanIngredientRow planIngredient,
        InventoryItemRow item,
        InventoryValuationRow valuation,
        InventoryTransactionRow transaction,
        InventoryReservationRow reservation,
        ReservationEventRow reservationEvent,
        InventoryMappingEventRow mapping,
        IngredientStockPolicyRow stockPolicy,
        OperationStockLineRow operationLine,
        OperationPlanImpactRow planImpact,
        DomainAuditRow audit,
        OperationExpectationRow expectation
    )
    {
        PlanGraph = planGraph;
        Canonical = canonical;
        PlanIngredient = planIngredient;
        Item = item;
        Valuation = valuation;
        Transaction = transaction;
        Reservation = reservation;
        ReservationEvent = reservationEvent;
        Mapping = mapping;
        StockPolicy = stockPolicy;
        OperationLine = operationLine;
        PlanImpact = planImpact;
        Audit = audit;
        Expectation = expectation;
    }

    public RecipePlanGraph PlanGraph { get; }
    public AppUserRow User => PlanGraph.User;
    public DomainOperationRow Operation => PlanGraph.Operation;
    public BrewPlanRow Plan => PlanGraph.Plan;
    public CanonicalIngredientRow Canonical { get; }
    public BrewPlanIngredientRow PlanIngredient { get; }
    public InventoryItemRow Item { get; }
    public InventoryValuationRow Valuation { get; }
    public InventoryTransactionRow Transaction { get; }
    public InventoryReservationRow Reservation { get; }
    public ReservationEventRow ReservationEvent { get; }
    public InventoryMappingEventRow Mapping { get; }
    public IngredientStockPolicyRow StockPolicy { get; }
    public OperationStockLineRow OperationLine { get; }
    public OperationPlanImpactRow PlanImpact { get; }
    public DomainAuditRow Audit { get; }
    public OperationExpectationRow Expectation { get; }

    public static InventoryGraph Create()
    {
        var planGraph = RecipePlanGraph.Create();
        var userId = planGraph.User.Id;
        var planId = planGraph.Plan.Id;
        var planRevisionId = planGraph.Revision.Id;
        var sourceVersionId = planGraph.RecipeVersion.Id;
        var operationId = planGraph.Operation.Id;
        var canonicalId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);
        var canonical = new CanonicalIngredientRow
        {
            Id = canonicalId,
            CanonicalKey = "roundtrip.inventory.pilsner",
            Kind = "Malt",
            Name = "Pilsner",
            Aliases = ["Pilsner malt"],
            DefaultStockMode = "Tracked",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var planIngredient = new BrewPlanIngredientRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            BrewPlanId = planId,
            SourceRecipeVersionId = sourceVersionId,
            CanonicalIngredientId = canonicalId,
            OriginalName = "Pilsner malt",
            Amount = 2_500.125m,
            Unit = "g",
            IngredientKind = "Malt",
            ManufacturerName = "Known maltster",
            PropertyBasis = "Package",
            StockMode = "Tracked",
            Position = 0,
            Stage = "Mash",
            CreatedAt = now,
            PlanRevisionId = planRevisionId,
        };
        var item = new InventoryItemRow
        {
            Id = itemId,
            UserId = userId,
            CanonicalIngredientId = canonicalId,
            OriginalName = "Pilsner malt, crop 2026",
            InitialAmount = 5_000m,
            InitialUnit = "g",
            CurrentAmount = 4_900m,
            IngredientKind = "Malt",
            ManufacturerName = "Known maltster",
            Form = "Whole",
            CropYear = 2026,
            ExtractPercent = 80.123456m,
            ExtractBasis = "AsIs",
            GrainState = "Whole",
            PackageState = "Open",
            PurchasedOn = new DateOnly(2026, 9, 1),
            OpenedOn = new DateOnly(2026, 10, 1),
            StorageLocation = "grain cabinet",
            Notes = "Measured remaining stock",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var valuation = new InventoryValuationRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            InventoryItemId = itemId,
            Price = 12.3456m,
            Currency = "EUR",
            BasisAmount = 5_000m,
            BasisUnit = "g",
            Source = "Purchase receipt",
            OperationId = operationId,
            CreatedAt = now,
        };
        var transaction = new InventoryTransactionRow
        {
            Id = transactionId,
            UserId = userId,
            InventoryItemId = itemId,
            OperationId = operationId,
            LineNumber = 0,
            Kind = "Purchase",
            AmountDelta = 5_000m,
            OccurredAt = now.AddDays(-30),
            Reason = "Purchased one five kilogram sack",
            CreatedAt = now,
        };
        var reservation = new InventoryReservationRow
        {
            Id = reservationId,
            UserId = userId,
            BrewPlanId = planId,
            PlanIngredientId = planIngredient.Id,
            CanonicalIngredientId = canonicalId,
            InventoryItemId = itemId,
            RequiredAmount = 1_000m,
            RequiredUnit = "g",
            FulfilledAmount = 100m,
            ReservedAmount = 500m,
            Status = "Active",
            ExpiresAt = now.AddDays(1),
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
            PlanRevisionId = planRevisionId,
        };
        var reservationEvent = new ReservationEventRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            ReservationId = reservationId,
            OperationId = operationId,
            ReservedDelta = 500m,
            FulfilledDelta = 100m,
            Reason = "Initial reservation",
            CreatedAt = now,
        };
        var mapping = new InventoryMappingEventRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            InventoryItemId = itemId,
            OldCanonicalId = canonicalId,
            NewCanonicalId = canonicalId,
            OperationId = operationId,
            CreatedAt = now,
        };
        var stockPolicy = new IngredientStockPolicyRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            CanonicalIngredientId = canonicalId,
            Mode = "Tracked",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var operationLine = new OperationStockLineRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            OperationId = operationId,
            Position = 0,
            InventoryItemId = itemId,
            AmountDelta = -100m,
            RequestedActualAmount = 100m,
            ExistingTransactionId = transactionId,
            IngredientKind = "Malt",
            ManufacturerName = "Known maltster",
            Form = "Whole",
            CropYear = 2026,
            GrainState = "Whole",
            CreatedAt = now,
        };
        var planImpact = new OperationPlanImpactRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            OperationId = operationId,
            ReservationId = reservationId,
            ReservedReduction = 10m,
            ResultingDeficit = 25.5m,
            CreatedAt = now,
        };
        var audit = new DomainAuditRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            OperationId = operationId,
            EntityKind = "InventoryItem",
            EntityId = itemId,
            Action = "PurchaseRecorded",
            Details = JsonDocument.Parse("{\"amount\":5000,\"unit\":\"g\"}"),
            CreatedAt = now,
        };
        var expectation = new OperationExpectationRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            OperationId = operationId,
            EntityKind = "InventoryItem",
            EntityId = itemId,
            ExpectedVersion = 1,
            CreatedAt = now,
        };

        return new InventoryGraph(
            planGraph,
            canonical,
            planIngredient,
            item,
            valuation,
            transaction,
            reservation,
            reservationEvent,
            mapping,
            stockPolicy,
            operationLine,
            planImpact,
            audit,
            expectation
        );
    }
}
