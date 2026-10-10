using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;

namespace BrewBotApp.TestSupport.Fixtures;

public sealed class BrewingGraph
{
    private BrewingGraph(
        InventoryGraph inventoryGraph,
        BrewSessionRow session,
        BrewSessionStepRow sessionStep,
        BrewIngredientUsageRow usage,
        BrewUsageRevisionRow usageRevision,
        UsageLedgerAllocationRow allocation,
        BrewIngredientUsageRow unknownStockUsage,
        BrewMeasurementRow measurement,
        BrewMeasurementRow originalExtractMeasurement,
        MeasurementRevisionRow measurementRevision,
        MeasurementRevisionRow originalExtractRevision,
        MeasurementCorrectionRow correction,
        BrewMeasurementSelectionRow selection,
        BrewCalculationRow planCalculation,
        BrewCalculationRow actualCalculation,
        CalculationUsageInputRow usageInput,
        CalculationMeasurementInputRow measurementInput,
        BrewEventRow brewEvent,
        BrewEquipmentUseRow equipmentUse,
        PackagingEntryRow packaging,
        OperationStockLineRow operationUsageLine
    )
    {
        InventoryGraph = inventoryGraph;
        Session = session;
        SessionStep = sessionStep;
        Usage = usage;
        UsageRevision = usageRevision;
        UnknownStockUsage = unknownStockUsage;
        Allocation = allocation;
        Measurement = measurement;
        OriginalExtractMeasurement = originalExtractMeasurement;
        MeasurementRevision = measurementRevision;
        OriginalExtractRevision = originalExtractRevision;
        Correction = correction;
        Selection = selection;
        PlanCalculation = planCalculation;
        ActualCalculation = actualCalculation;
        UsageInput = usageInput;
        MeasurementInput = measurementInput;
        BrewEvent = brewEvent;
        EquipmentUse = equipmentUse;
        Packaging = packaging;
        OperationUsageLine = operationUsageLine;
    }

    public InventoryGraph InventoryGraph { get; }
    public BrewSessionRow Session { get; }
    public BrewSessionStepRow SessionStep { get; }
    public BrewIngredientUsageRow Usage { get; }
    public BrewUsageRevisionRow UsageRevision { get; }
    public BrewIngredientUsageRow UnknownStockUsage { get; }
    public UsageLedgerAllocationRow Allocation { get; }
    public BrewMeasurementRow Measurement { get; }
    public BrewMeasurementRow OriginalExtractMeasurement { get; }
    public MeasurementRevisionRow MeasurementRevision { get; }
    public MeasurementRevisionRow OriginalExtractRevision { get; }
    public MeasurementCorrectionRow Correction { get; }
    public BrewMeasurementSelectionRow Selection { get; }
    public BrewCalculationRow PlanCalculation { get; }
    public BrewCalculationRow ActualCalculation { get; }
    public CalculationUsageInputRow UsageInput { get; }
    public CalculationMeasurementInputRow MeasurementInput { get; }
    public BrewEventRow BrewEvent { get; }
    public BrewEquipmentUseRow EquipmentUse { get; }
    public PackagingEntryRow Packaging { get; }
    public OperationStockLineRow OperationUsageLine { get; }

    public static BrewingGraph Create()
    {
        var inventory = InventoryGraph.Create();
        var plan = inventory.PlanGraph;
        var userId = inventory.User.Id;
        var sessionId = Guid.NewGuid();
        var usageId = Guid.NewGuid();
        var measurementId = Guid.NewGuid();
        var originalExtractMeasurementId = Guid.NewGuid();
        var usageRevisionId = Guid.NewGuid();
        var measurementRevisionId = Guid.NewGuid();
        var originalExtractRevisionId = Guid.NewGuid();
        var actualCalculationId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 10, 8, 14, 0, 0, TimeSpan.Zero);
        var session = new BrewSessionRow
        {
            Id = sessionId,
            UserId = userId,
            BrewPlanId = plan.Plan.Id,
            Name = "October brew session",
            Status = "Brewing",
            StartedAt = now,
            RemindersEnabled = false,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
            PlanRevisionId = plan.Revision.Id,
        };
        var sessionStep = new BrewSessionStepRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            BrewSessionId = sessionId,
            BrewPlanId = plan.Plan.Id,
            PlanStepId = plan.PlanStep.Id,
            Kind = "Timed",
            NameSnapshot = "Mash rest",
            Position = 0,
            Status = "Completed",
            EstimatedStartAt = now,
            EstimatedEndAt = now.AddMinutes(60),
            ActualStartAt = now.AddMinutes(2),
            ActualEndAt = now.AddMinutes(62),
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
            PlanRevisionId = plan.Revision.Id,
        };
        var usage = new BrewIngredientUsageRow
        {
            Id = usageId,
            UserId = userId,
            BrewSessionId = sessionId,
            BrewPlanId = plan.Plan.Id,
            PlanIngredientId = plan.PlanIngredient.Id,
            InventoryItemId = inventory.Item.Id,
            CanonicalIngredientId = inventory.Canonical.Id,
            StockMode = "Tracked",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
            PlanRevisionId = plan.Revision.Id,
        };
        var unknownStockUsage = new BrewIngredientUsageRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            BrewSessionId = sessionId,
            BrewPlanId = plan.Plan.Id,
            PlanIngredientId = null,
            InventoryItemId = null,
            CanonicalIngredientId = null,
            StockMode = "AssumedAvailable",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
            PlanRevisionId = plan.Revision.Id,
        };
        var usageRevision = new BrewUsageRevisionRow
        {
            Id = usageRevisionId,
            UserId = userId,
            UsageId = usageId,
            BrewSessionId = sessionId,
            RevisionNumber = 1,
            OperationId = inventory.Operation.Id,
            OriginalName = "Pilsner malt",
            CanonicalAtUseId = inventory.Canonical.Id,
            Amount = 100m,
            Unit = "g",
            IngredientKind = "Malt",
            ManufacturerName = "Known maltster",
            Form = "Whole",
            CropYear = 2026,
            ExtractPercent = 80.123456m,
            ExtractBasis = "AsIs",
            GrainState = "Whole",
            ValuationId = inventory.Valuation.Id,
            OccurredAt = now.AddMinutes(45),
            IsVoid = false,
            CreatedAt = now,
        };
        var allocation = new UsageLedgerAllocationRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            UsageId = usageId,
            InventoryItemId = inventory.Item.Id,
            TransactionId = inventory.Transaction.Id,
            OperationId = inventory.Operation.Id,
            LineNumber = 1,
            ConsumedDelta = -100m,
            Kind = "StockEffect",
            CreatedAt = now,
        };
        var measurement = new BrewMeasurementRow
        {
            Id = measurementId,
            UserId = userId,
            BrewSessionId = sessionId,
            Kind = "Density",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var originalExtractMeasurement = new BrewMeasurementRow
        {
            Id = originalExtractMeasurementId,
            UserId = userId,
            BrewSessionId = sessionId,
            Kind = "Density",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var measurementRevision = new MeasurementRevisionRow
        {
            Id = measurementRevisionId,
            UserId = userId,
            MeasurementId = measurementId,
            BrewSessionId = sessionId,
            RevisionNumber = 1,
            OperationId = inventory.Operation.Id,
            RawValue = 7.125123456789m,
            RawUnit = "Brix",
            Stage = "Fermentation",
            StepId = sessionStep.Id,
            Method = "Refractometer",
            ObservedOn = new DateOnly(2026, 10, 8),
            ObservedTimeZone = "Europe/Minsk",
            TimePrecision = "Date",
            FermentationContext = "AlcoholPresent",
            InstrumentOffset = 0.125m,
            InstrumentOffsetUnit = "Brix",
            CalibrationTemperatureC = 20m,
            WortCorrectionFactor = 1.04m,
            IsVoid = false,
            CreatedAt = now,
        };
        var originalExtractRevision = new MeasurementRevisionRow
        {
            Id = originalExtractRevisionId,
            UserId = userId,
            MeasurementId = originalExtractMeasurementId,
            BrewSessionId = sessionId,
            RevisionNumber = 1,
            OperationId = inventory.Operation.Id,
            RawValue = 12.5m,
            RawUnit = "Brix",
            Stage = "IntoFermenter",
            Method = "Refractometer",
            ObservedOn = new DateOnly(2026, 10, 8),
            ObservedAt = now,
            ObservedTimeZone = "Europe/Minsk",
            TimePrecision = "Instant",
            FermentationContext = "BeforeAlcohol",
            IsVoid = false,
            CreatedAt = now,
        };
        var correction = new MeasurementCorrectionRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            MeasurementRevisionId = measurementRevisionId,
            BrewSessionId = sessionId,
            OriginalExtractRevisionId = originalExtractRevisionId,
            FormulaKey = "refractometer-fermentation",
            FormulaVersion = "1.0",
            CorrectedValue = 1.025m,
            CorrectedUnit = "SG",
            OriginalExtractBrix = 12.5m,
            State = "Calculated",
            CreatedAt = now,
        };
        var selection = new BrewMeasurementSelectionRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            BrewSessionId = sessionId,
            Role = "FG",
            MeasurementId = measurementId,
            OperationId = inventory.Operation.Id,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var planCalculation = new BrewCalculationRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            BrewPlanId = plan.Plan.Id,
            BrewSessionId = null,
            Scope = "Plan",
            PlanVersion = 1,
            EngineVersion = "fixture-1",
            EfficiencySource = "Unknown",
            MissingInputCodes = ["plan-efficiency-unknown"],
            CreatedAt = now,
            PlanRevisionId = plan.Revision.Id,
        };
        var actualCalculation = new BrewCalculationRow
        {
            Id = actualCalculationId,
            UserId = userId,
            BrewPlanId = plan.Plan.Id,
            BrewSessionId = sessionId,
            Scope = "ActualForecast",
            PlanVersion = 1,
            SessionVersion = 1,
            EngineVersion = "fixture-1",
            EffectiveEfficiencyPercent = 72.125m,
            EffectiveEfficiencyBasis = "MashExtraction",
            EfficiencySource = "Explicit",
            IntoFermenterMl = 20_000m,
            Ibu = 32.5m,
            OgBrix = 12.5m,
            MissingInputCodes = [],
            CreatedAt = now,
            PlanRevisionId = plan.Revision.Id,
        };
        var usageInput = new CalculationUsageInputRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            CalculationId = actualCalculationId,
            BrewSessionId = sessionId,
            UsageRevisionId = usageRevisionId,
            CreatedAt = now,
            CanonicalAtCalculationId = inventory.Canonical.Id,
            EffectiveExtractAsIsPercent = 80.123456m,
            EffectiveExtractAsIsPercentSource = "Snapshot",
            EffectiveAlphaAcidPercent = null,
            EffectiveAlphaAcidPercentSource = "Unknown",
            EffectiveColorEbc = 5.2m,
            EffectiveColorEbcSource = "Reference",
        };
        var measurementInput = new CalculationMeasurementInputRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            CalculationId = actualCalculationId,
            BrewSessionId = sessionId,
            MeasurementRevisionId = measurementRevisionId,
            CorrectionId = correction.Id,
            CreatedAt = now,
        };
        var brewEvent = new BrewEventRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            BrewSessionId = sessionId,
            OperationId = inventory.Operation.Id,
            Kind = "IngredientRecorded",
            OccurredAt = now.AddMinutes(45),
            Description = "Added 100 g of the selected malt package",
            StepId = sessionStep.Id,
            UsageId = usageId,
            MeasurementId = measurementId,
            CreatedAt = now,
        };
        var equipmentUse = new BrewEquipmentUseRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            BrewSessionId = sessionId,
            BrewPlanId = plan.Plan.Id,
            PlanEquipmentId = plan.PlanEquipment.Id,
            EquipmentId = plan.Equipment.Id,
            Role = "Boil kettle",
            NameSnapshot = "Plan kettle, frozen choice",
            CapacityMl = 40_000m,
            StartedAt = now,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
            PlanRevisionId = plan.Revision.Id,
        };
        var packaging = new PackagingEntryRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            BrewSessionId = sessionId,
            ContainerKind = "Bottle 500 ml",
            FilledCount = 40,
            NominalVolumeMl = 500m,
            PackagedOn = new DateOnly(2026, 10, 15),
            OperationId = inventory.Operation.Id,
            CreatedAt = now,
        };
        var operationUsageLine = new OperationStockLineRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            OperationId = inventory.Operation.Id,
            Position = 1,
            InventoryItemId = inventory.Item.Id,
            AmountDelta = -100m,
            ExistingUsageId = usageId,
            RequestedActualAmount = 100m,
            IngredientKind = "Malt",
            CreatedAt = now,
        };

        return new BrewingGraph(
            inventory,
            session,
            sessionStep,
            usage,
            usageRevision,
            allocation,
            unknownStockUsage,
            measurement,
            originalExtractMeasurement,
            measurementRevision,
            originalExtractRevision,
            correction,
            selection,
            planCalculation,
            actualCalculation,
            usageInput,
            measurementInput,
            brewEvent,
            equipmentUse,
            packaging,
            operationUsageLine
        );
    }
}
