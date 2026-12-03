using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

public static class InventoryHistoryFixtureData
{
    private const string operationKind = "FixtureInventoryHistory";
    private const string committedStatus = "Committed";
    private const string operationIdPrefix = "0000003c-0000-0000-0000-";
    private const string transactionIdPrefix = "0000003b-0000-0000-0000-";

    private static readonly DateTimeOffset baseTime = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    private static readonly MovementSpec[] movementSpecs =
    [
        new(
            1,
            ReadFixtureIds.OwnerA,
            ReadFixtureIds.OwnerAEmptyPackage,
            "Receipt",
            500m,
            baseTime,
            null,
            null,
            "Fixture receipt"
        ),
        new(
            2,
            ReadFixtureIds.OwnerA,
            ReadFixtureIds.OwnerAEmptyPackage,
            "ManualAdjustment",
            -400.125m,
            baseTime.AddMinutes(2),
            baseTime.AddMinutes(1),
            null,
            "Fixture recount"
        ),
        new(
            3,
            ReadFixtureIds.OwnerA,
            ReadFixtureIds.OwnerAEmptyPackage,
            "Correction",
            0.125m,
            baseTime.AddMinutes(2),
            null,
            2,
            "Fixture correction of recount"
        ),
        new(
            4,
            ReadFixtureIds.OwnerA,
            ReadFixtureIds.OwnerAEmptyPackage,
            "Waste",
            -100m,
            baseTime.AddMinutes(3),
            new DateTimeOffset(2026, 10, 16, 10, 30, 0, TimeSpan.Zero),
            null,
            "Fixture discard"
        ),
        new(
            5,
            ReadFixtureIds.OwnerA,
            ReadFixtureIds.OwnerAArchivedPackage,
            "Receipt",
            500m,
            baseTime,
            null,
            null,
            "Fixture archived package receipt"
        ),
        new(
            6,
            ReadFixtureIds.OwnerB,
            ReadFixtureIds.OwnerBPackage,
            "Receipt",
            3000m,
            baseTime,
            null,
            null,
            "Fixture other owner receipt"
        ),
    ];

    public static IReadOnlyList<DomainOperationRow> CreateOperations() =>
        movementSpecs
            .Select(spec =>
            {
                var key = string.Create(
                    CultureInfo.InvariantCulture,
                    $"fixture-inventory-history:{spec.Number}"
                );
                return new DomainOperationRow
                {
                    Id = OperationId(spec.Number),
                    UserId = spec.UserId,
                    Kind = operationKind,
                    IdempotencyKey = key,
                    RequestHash = ComputeSha256Hex(key),
                    Status = committedStatus,
                    CommittedAt = spec.CreatedAt,
                    CreatedAt = spec.CreatedAt,
                    UpdatedAt = spec.CreatedAt,
                    ConcurrencyVersion = 1L,
                };
            })
            .ToArray();

    public static IReadOnlyList<InventoryTransactionRow> CreateTransactions() =>
        movementSpecs
            .Select(spec => new InventoryTransactionRow
            {
                Id = TransactionId(spec.Number),
                UserId = spec.UserId,
                InventoryItemId = spec.PackageId,
                OperationId = OperationId(spec.Number),
                LineNumber = 0,
                Kind = spec.Kind,
                AmountDelta = spec.AmountDelta,
                CorrectionOfId = spec.CorrectionTargetNumber is { } target
                    ? TransactionId(target)
                    : null,
                OccurredAt = spec.OccurredAt,
                Reason = spec.Reason,
                CreatedAt = spec.CreatedAt,
            })
            .ToArray();

    private static Guid TransactionId(int number) =>
        Guid.Parse(
            string.Create(
                CultureInfo.InvariantCulture,
                $"{transactionIdPrefix}{number:000000000000}"
            )
        );

    private static Guid OperationId(int number) =>
        Guid.Parse(
            string.Create(CultureInfo.InvariantCulture, $"{operationIdPrefix}{number:000000000000}")
        );

    private static string ComputeSha256Hex(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private sealed record MovementSpec(
        int Number,
        Guid UserId,
        Guid PackageId,
        string Kind,
        decimal AmountDelta,
        DateTimeOffset CreatedAt,
        DateTimeOffset? OccurredAt,
        int? CorrectionTargetNumber,
        string Reason
    );
}
