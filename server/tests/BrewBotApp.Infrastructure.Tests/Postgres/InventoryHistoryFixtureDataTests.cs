using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.TestSupport.Fixtures.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class InventoryHistoryFixtureDataTests
{
    private static readonly DateTimeOffset baseTime = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Transactions_match_expected_ids_owners_packages_deltas_reasons_and_order()
    {
        var transactions = InventoryHistoryFixtureData.CreateTransactions();

        Assert.Equal(6, transactions.Count);
        Assert.Equal(Enumerable.Range(1, 6).Select(n => TxId(n)), transactions.Select(t => t.Id));

        Assert.Equal(
            new[]
            {
                (
                    TxId(1),
                    ReadFixtureIds.OwnerA,
                    ReadFixtureIds.OwnerAEmptyPackage,
                    OpId(1),
                    0,
                    "Receipt",
                    500m,
                    (Guid?)null,
                    (DateTimeOffset?)null,
                    "Fixture receipt",
                    baseTime
                ),
                (
                    TxId(2),
                    ReadFixtureIds.OwnerA,
                    ReadFixtureIds.OwnerAEmptyPackage,
                    OpId(2),
                    0,
                    "ManualAdjustment",
                    -400.125m,
                    (Guid?)null,
                    (DateTimeOffset?)baseTime.AddMinutes(1),
                    "Fixture recount",
                    baseTime.AddMinutes(2)
                ),
                (
                    TxId(3),
                    ReadFixtureIds.OwnerA,
                    ReadFixtureIds.OwnerAEmptyPackage,
                    OpId(3),
                    0,
                    "Correction",
                    0.125m,
                    (Guid?)TxId(2),
                    (DateTimeOffset?)null,
                    "Fixture correction of recount",
                    baseTime.AddMinutes(2)
                ),
                (
                    TxId(4),
                    ReadFixtureIds.OwnerA,
                    ReadFixtureIds.OwnerAEmptyPackage,
                    OpId(4),
                    0,
                    "Waste",
                    -100m,
                    (Guid?)null,
                    (DateTimeOffset?)new DateTimeOffset(2026, 10, 16, 10, 30, 0, TimeSpan.Zero),
                    "Fixture discard",
                    baseTime.AddMinutes(3)
                ),
                (
                    TxId(5),
                    ReadFixtureIds.OwnerA,
                    ReadFixtureIds.OwnerAArchivedPackage,
                    OpId(5),
                    0,
                    "Receipt",
                    500m,
                    (Guid?)null,
                    (DateTimeOffset?)null,
                    "Fixture archived package receipt",
                    baseTime
                ),
                (
                    TxId(6),
                    ReadFixtureIds.OwnerB,
                    ReadFixtureIds.OwnerBPackage,
                    OpId(6),
                    0,
                    "Receipt",
                    3000m,
                    (Guid?)null,
                    (DateTimeOffset?)null,
                    "Fixture other owner receipt",
                    baseTime
                ),
            },
            transactions.Select(t =>
                (
                    t.Id,
                    t.UserId,
                    t.InventoryItemId,
                    t.OperationId,
                    t.LineNumber,
                    t.Kind,
                    t.AmountDelta,
                    t.CorrectionOfId,
                    t.OccurredAt,
                    t.Reason,
                    t.CreatedAt
                )
            )
        );

        var emptyPackageRows = transactions
            .Where(t => t.InventoryItemId == ReadFixtureIds.OwnerAEmptyPackage)
            .ToArray();
        Assert.Equal(4, emptyPackageRows.Length);
        Assert.Equal(0m, emptyPackageRows.Sum(t => t.AmountDelta));
        Assert.Equal(
            [TxId(4), TxId(2), TxId(3), TxId(1)],
            emptyPackageRows.OrderByDescending(t => t.CreatedAt).ThenBy(t => t.Id).Select(t => t.Id)
        );

        Assert.DoesNotContain(
            transactions,
            t => t.InventoryItemId == ReadFixtureIds.OwnerAPilsnerPackage1
        );

        var byId = transactions.ToDictionary(t => t.Id);
        var correction = byId[TxId(3)];
        var correctedTarget = byId[correction.CorrectionOfId!.Value];
        Assert.Equal(correction.UserId, correctedTarget.UserId);
        Assert.Equal(correction.InventoryItemId, correctedTarget.InventoryItemId);
    }

    [Fact]
    public void Operations_match_each_movement_with_exact_keys_hashes_and_null_optionals()
    {
        var operations = InventoryHistoryFixtureData.CreateOperations();
        var transactions = InventoryHistoryFixtureData.CreateTransactions();

        Assert.Equal(6, operations.Count);
        Assert.Equal(6, transactions.Count);
        Assert.Equal(Enumerable.Range(1, 6).Select(n => OpId(n)), operations.Select(o => o.Id));

        for (var i = 0; i < 6; i++)
        {
            var number = i + 1;
            var op = operations[i];
            var tx = transactions[i];
            var expectedKey = $"fixture-inventory-history:{number}";
            var expectedHash = Convert
                .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(expectedKey)))
                .ToLowerInvariant();

            Assert.Equal(OpId(number), op.Id);
            Assert.Equal(tx.OperationId, op.Id);
            Assert.Equal(tx.UserId, op.UserId);
            Assert.Equal("FixtureInventoryHistory", op.Kind);
            Assert.Equal(expectedKey, op.IdempotencyKey);
            Assert.Equal(expectedHash, op.RequestHash);
            Assert.Equal("Committed", op.Status);
            Assert.Equal(tx.CreatedAt, op.CommittedAt);
            Assert.Equal(tx.CreatedAt, op.CreatedAt);
            Assert.Equal(tx.CreatedAt, op.UpdatedAt);
            Assert.Equal(1L, op.ConcurrencyVersion);

            Assert.Null(op.SourceMessageId);
            Assert.Null(op.TargetPlanId);
            Assert.Null(op.TargetSessionId);
            Assert.Null(op.CandidateRecipeVersionId);
            Assert.Null(op.CandidateMeasurementRevisionId);
            Assert.Null(op.CandidateUsageRevisionId);
            Assert.Null(op.ExpiresAt);
            Assert.Null(op.ConfirmedPreviewHash);
            Assert.Null(op.ConfirmedAt);
            Assert.Null(op.ConfirmationSourceMessageId);
            Assert.Null(op.ConfirmationCallbackDigest);
            Assert.Null(op.ErrorCode);
        }
    }

    [Fact]
    public void Factories_return_fresh_independent_instances_and_are_culture_invariant()
    {
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");

            var ops1 = InventoryHistoryFixtureData.CreateOperations();
            var ops2 = InventoryHistoryFixtureData.CreateOperations();
            var txs1 = InventoryHistoryFixtureData.CreateTransactions();
            var txs2 = InventoryHistoryFixtureData.CreateTransactions();

            Assert.Equal(6, ops1.Count);
            Assert.Equal(6, txs1.Count);
            Assert.NotSame(ops1, ops2);
            Assert.NotSame(txs1, txs2);

            for (var i = 0; i < 6; i++)
            {
                Assert.NotSame(ops1[i], ops2[i]);
                Assert.NotSame(txs1[i], txs2[i]);
                Assert.Equal(ops1[i].IdempotencyKey, ops2[i].IdempotencyKey);
                Assert.Equal(ops1[i].RequestHash, ops2[i].RequestHash);
                Assert.Equal(txs1[i].AmountDelta, txs2[i].AmountDelta);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    private static Guid TxId(int number) =>
        Guid.Parse($"0000003b-0000-0000-0000-{number:000000000000}");

    private static Guid OpId(int number) =>
        Guid.Parse($"0000003c-0000-0000-0000-{number:000000000000}");
}
