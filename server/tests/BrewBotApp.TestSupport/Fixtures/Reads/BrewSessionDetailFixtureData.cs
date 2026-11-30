using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

public static class BrewSessionDetailFixtureData
{
    private static readonly DateTimeOffset baseTime = new(2026, 10, 13, 9, 0, 0, TimeSpan.Zero);

    public static IReadOnlyList<BrewSessionStepRow> CreateSteps() =>
        [
            new()
            {
                Id = Id("2e", 1),
                UserId = ReadFixtureIds.OwnerA,
                BrewSessionId = BrewPlanFixtureIds.Session1,
                BrewPlanId = BrewPlanFixtureIds.Plan3,
                PlanRevisionId = BrewPlanFixtureIds.Revision5,
                PlanStepId = BrewPlanFixtureIds.Step7,
                ParentStepId = null,
                Kind = "Timed",
                NameSnapshot = "Actual mash rest",
                Position = 1,
                Status = "Completed",
                EstimatedStartAt = Time(5),
                EstimatedEndAt = Time(35),
                ActualStartAt = Time(8),
                ActualEndAt = Time(40),
                ConfirmedAt = Time(42),
                Notes = "Rest needed extra minutes",
                CreatedAt = Time(5),
                UpdatedAt = Time(45),
                ConcurrencyVersion = 1L,
            },
            new()
            {
                Id = Id("2e", 2),
                UserId = ReadFixtureIds.OwnerA,
                BrewSessionId = BrewPlanFixtureIds.Session1,
                BrewPlanId = BrewPlanFixtureIds.Plan3,
                PlanRevisionId = BrewPlanFixtureIds.Revision5,
                PlanStepId = BrewPlanFixtureIds.Step8,
                ParentStepId = Id("2e", 1),
                Kind = "Action",
                NameSnapshot = "Mash check",
                Position = 1,
                Status = "Active",
                EstimatedStartAt = Time(10),
                EstimatedEndAt = null,
                ActualStartAt = Time(13),
                ActualEndAt = null,
                ConfirmedAt = null,
                Notes = null,
                CreatedAt = Time(5),
                UpdatedAt = Time(45),
                ConcurrencyVersion = 1L,
            },
            new()
            {
                Id = Id("2e", 3),
                UserId = ReadFixtureIds.OwnerA,
                BrewSessionId = BrewPlanFixtureIds.Session5,
                BrewPlanId = BrewPlanFixtureIds.Plan7,
                PlanRevisionId = BrewPlanFixtureIds.Revision9,
                PlanStepId = null,
                ParentStepId = null,
                Kind = "Wait",
                NameSnapshot = "Stopped hold",
                Position = 0,
                Status = "Cancelled",
                EstimatedStartAt = null,
                EstimatedEndAt = null,
                ActualStartAt = null,
                ActualEndAt = null,
                ConfirmedAt = null,
                Notes = null,
                CreatedAt = Time(5),
                UpdatedAt = Time(45),
                ConcurrencyVersion = 1L,
            },
        ];

    public static IReadOnlyList<BrewIngredientUsageRow> CreateUsages() =>
        [
            new()
            {
                Id = Id("2f", 1),
                UserId = ReadFixtureIds.OwnerA,
                BrewSessionId = BrewPlanFixtureIds.Session1,
                BrewPlanId = BrewPlanFixtureIds.Plan3,
                PlanRevisionId = BrewPlanFixtureIds.Revision5,
                StockMode = "Tracked",
                PlanIngredientId = BrewPlanFixtureIds.Ingredient7,
                InventoryItemId = ReadFixtureIds.OwnerAPilsnerPackage1,
                CanonicalIngredientId = ReadFixtureIds.PilsnerMalt,
                CurrentRevisionId = Id("30", 2),
                CreatedAt = Time(10),
                UpdatedAt = Time(45),
                ConcurrencyVersion = 1L,
            },
            CreateAssumedUsage(
                number: 2,
                sessionId: BrewPlanFixtureIds.Session1,
                planId: BrewPlanFixtureIds.Plan3,
                planRevisionId: BrewPlanFixtureIds.Revision5,
                currentRevisionNumber: 3
            ),
            CreateAssumedUsage(
                number: 3,
                sessionId: BrewPlanFixtureIds.Session1,
                planId: BrewPlanFixtureIds.Plan3,
                planRevisionId: BrewPlanFixtureIds.Revision5,
                currentRevisionNumber: 5
            ),
            CreateAssumedUsage(
                number: 4,
                sessionId: BrewPlanFixtureIds.Session5,
                planId: BrewPlanFixtureIds.Plan7,
                planRevisionId: BrewPlanFixtureIds.Revision9,
                currentRevisionNumber: 6
            ),
            CreateAssumedUsage(
                number: 5,
                sessionId: BrewPlanFixtureIds.Session2,
                planId: BrewPlanFixtureIds.Plan4,
                planRevisionId: BrewPlanFixtureIds.Revision6,
                currentRevisionNumber: null
            ),
        ];

    public static IReadOnlyList<BrewUsageRevisionRow> CreateRevisions() =>
        [
            new()
            {
                Id = Id("30", 1),
                UserId = ReadFixtureIds.OwnerA,
                UsageId = Id("2f", 1),
                BrewSessionId = BrewPlanFixtureIds.Session1,
                RevisionNumber = 1,
                OperationId = Id("31", 1),
                OriginalName = "Saved lot P-04",
                CanonicalAtUseId = ReadFixtureIds.PilsnerMalt,
                Amount = 105.000000m,
                Unit = "g",
                IngredientKind = "Malt",
                ColorEbc = 0m,
                ExtractPercent = 80m,
                ExtractBasis = "DryBasis",
                MoisturePercent = 4.2m,
                GrainState = "Milled",
                ValuationId = null,
                OccurredAt = Time(12),
                IsVoid = false,
                Notes = null,
                CreatedAt = Time(21),
            },
            new()
            {
                Id = Id("30", 2),
                UserId = ReadFixtureIds.OwnerA,
                UsageId = Id("2f", 1),
                BrewSessionId = BrewPlanFixtureIds.Session1,
                RevisionNumber = 2,
                OperationId = Id("31", 2),
                OriginalName = "Saved lot P-04",
                CanonicalAtUseId = ReadFixtureIds.PilsnerMalt,
                Amount = 96.250000m,
                Unit = "g",
                IngredientKind = "Malt",
                ColorEbc = 0m,
                ExtractPercent = 80m,
                ExtractBasis = "DryBasis",
                MoisturePercent = 4.2m,
                GrainState = "Milled",
                ValuationId = null,
                OccurredAt = Time(12),
                IsVoid = false,
                Notes = "Corrected actual amount",
                CreatedAt = Time(22),
            },
            new()
            {
                Id = Id("30", 3),
                UserId = ReadFixtureIds.OwnerA,
                UsageId = Id("2f", 2),
                BrewSessionId = BrewPlanFixtureIds.Session1,
                RevisionNumber = 1,
                OperationId = Id("31", 3),
                OriginalName = "Saved acid sample",
                Amount = 2.125000m,
                Unit = "ml",
                IngredientKind = "WaterAddition",
                ConcentrationPercent = 10m,
                ConcentrationBasis = "MassFraction",
                DensityGPerMl = 1.12m,
                ValuationId = null,
                OccurredAt = null,
                IsVoid = false,
                Notes = null,
                CreatedAt = Time(23),
            },
            new()
            {
                Id = Id("30", 4),
                UserId = ReadFixtureIds.OwnerA,
                UsageId = Id("2f", 3),
                BrewSessionId = BrewPlanFixtureIds.Session1,
                RevisionNumber = 1,
                OperationId = Id("31", 4),
                OriginalName = "Saved erroneous addition",
                Amount = 5.000000m,
                Unit = "g",
                IngredientKind = null,
                ValuationId = null,
                OccurredAt = Time(15),
                IsVoid = false,
                Notes = null,
                CreatedAt = Time(24),
            },
            new()
            {
                Id = Id("30", 5),
                UserId = ReadFixtureIds.OwnerA,
                UsageId = Id("2f", 3),
                BrewSessionId = BrewPlanFixtureIds.Session1,
                RevisionNumber = 2,
                OperationId = Id("31", 5),
                OriginalName = "Saved erroneous addition",
                Amount = 0.000000m,
                Unit = "g",
                IngredientKind = null,
                ValuationId = null,
                OccurredAt = Time(15),
                IsVoid = true,
                Notes = "Duplicate entry was voided",
                CreatedAt = Time(25),
            },
            new()
            {
                Id = Id("30", 6),
                UserId = ReadFixtureIds.OwnerA,
                UsageId = Id("2f", 4),
                BrewSessionId = BrewPlanFixtureIds.Session5,
                RevisionNumber = 1,
                OperationId = Id("31", 6),
                OriginalName = "Saved tablet",
                Amount = 2.000000m,
                Unit = "each",
                IngredientKind = "FiningOrProcessingAid",
                ValuationId = null,
                OccurredAt = Time(17),
                IsVoid = false,
                Notes = null,
                CreatedAt = Time(26),
            },
        ];

    public static IReadOnlyList<DomainOperationRow> CreateOperations() =>
        [
            CreateOperation(
                number: 1,
                kind: "FixtureRecordUsage",
                targetPlanId: BrewPlanFixtureIds.Plan3,
                targetSessionId: BrewPlanFixtureIds.Session1
            ),
            CreateOperation(
                number: 2,
                kind: "FixtureCorrectUsage",
                targetPlanId: BrewPlanFixtureIds.Plan3,
                targetSessionId: BrewPlanFixtureIds.Session1
            ),
            CreateOperation(
                number: 3,
                kind: "FixtureRecordUsage",
                targetPlanId: BrewPlanFixtureIds.Plan3,
                targetSessionId: BrewPlanFixtureIds.Session1
            ),
            CreateOperation(
                number: 4,
                kind: "FixtureRecordUsage",
                targetPlanId: BrewPlanFixtureIds.Plan3,
                targetSessionId: BrewPlanFixtureIds.Session1
            ),
            CreateOperation(
                number: 5,
                kind: "FixtureVoidUsage",
                targetPlanId: BrewPlanFixtureIds.Plan3,
                targetSessionId: BrewPlanFixtureIds.Session1
            ),
            CreateOperation(
                number: 6,
                kind: "FixtureRecordUsage",
                targetPlanId: BrewPlanFixtureIds.Plan7,
                targetSessionId: BrewPlanFixtureIds.Session5
            ),
        ];

    private static BrewIngredientUsageRow CreateAssumedUsage(
        int number,
        Guid sessionId,
        Guid planId,
        Guid planRevisionId,
        int? currentRevisionNumber
    ) =>
        new()
        {
            Id = Id("2f", number),
            UserId = ReadFixtureIds.OwnerA,
            BrewSessionId = sessionId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            StockMode = "AssumedAvailable",
            PlanIngredientId = null,
            InventoryItemId = null,
            CanonicalIngredientId = null,
            CurrentRevisionId = currentRevisionNumber is { } revisionNumber
                ? Id("30", revisionNumber)
                : null,
            CreatedAt = Time(10),
            UpdatedAt = Time(45),
            ConcurrencyVersion = 1L,
        };

    private static DomainOperationRow CreateOperation(
        int number,
        string kind,
        Guid targetPlanId,
        Guid targetSessionId
    )
    {
        var key = $"fixture-brew-session-detail:usage:{number}";
        var timestamp = Time(20 + number);
        return new()
        {
            Id = Id("31", number),
            UserId = ReadFixtureIds.OwnerA,
            Kind = kind,
            IdempotencyKey = key,
            RequestHash = ComputeSha256Hex(key),
            Status = "Committed",
            TargetPlanId = targetPlanId,
            TargetSessionId = targetSessionId,
            CommittedAt = timestamp,
            CreatedAt = timestamp,
            UpdatedAt = timestamp,
            ConcurrencyVersion = 1L,
        };
    }

    private static Guid Id(string prefix, int number) =>
        Guid.Parse($"000000{prefix}-0000-0000-0000-{number:000000000000}");

    private static DateTimeOffset Time(int minutes) => baseTime.AddMinutes(minutes);

    private static string ComputeSha256Hex(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
}
