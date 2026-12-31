using System.Globalization;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Communication.Recovery;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Inventory.Models.Results;
using Xunit;

namespace BrewBotApp.Application.Tests.Communication.Recovery;

public sealed class InventoryReceiptConfirmationTests
{
    private const string originalText = "Купил 1 кг солода Pilsner";

    private static readonly Guid inboxId = Guid.Parse("1b70fa91-5d27-430b-b325-b37ad216a088");
    private static readonly Guid entryId = Guid.Parse("26ca6ced-0453-4d85-a2a6-353d9cb9b299");
    private static readonly Guid pilsnerId = Guid.Parse("05df9845-6c03-4be8-ba7c-000000000002");

    private static readonly InventoryReceiptArguments arguments = new(
        "Pilsner",
        1m,
        "kg",
        InventoryReceiptConfirmationTests.pilsnerId,
        "Malt"
    );

    private static readonly RecordInventoryReceiptResult receipt = new(
        OperationId: Guid.Parse("3c10ed35-93f8-4e4a-a7cd-3b7335b02d12"),
        InventoryItemId: Guid.Parse("41849313-0ab4-46b2-99f8-7eec5b035728"),
        InventoryTransactionId: Guid.Parse("57989079-7f40-40ce-8c09-f7b51b740aab"),
        ReceivedAmount: 1000m,
        Unit: "g",
        CommittedAt: new DateTimeOffset(2026, 12, 31, 12, 30, 45, TimeSpan.Zero),
        WasReplayed: false
    );

    private static readonly InventoryReceiptRecoveryResult ready = new(
        InventoryReceiptRecoveryOutcome.ReadyForOutbox,
        EntryId: InventoryReceiptConfirmationTests.entryId,
        CorrelationId: InventoryReceiptConfirmationTests.inboxId,
        Receipt: InventoryReceiptConfirmationTests.receipt,
        ExecutedInThisCall: true
    )
    {
        PreparedArguments = InventoryReceiptConfirmationTests.arguments,
    };

    [Fact]
    public void TryFormat_UsesPersistedDisplayParametersAndReturnsTheSameMessageOnReplay()
    {
        var ready = InventoryReceiptConfirmationTests.ready;
        const string text = "  Купила 1,000 КГ солода PILSNER.  ";
        var replay = ready with
        {
            Receipt = InventoryReceiptConfirmationTests.receipt with { WasReplayed = true },
            ExecutedInThisCall = false,
        };

        var original = InventoryReceiptConfirmation.TryFormat(
            InventoryReceiptConfirmationTests.inboxId,
            text,
            ready
        );
        var replayed = InventoryReceiptConfirmation.TryFormat(
            InventoryReceiptConfirmationTests.inboxId,
            text,
            replay
        );

        Assert.Equal("Записано на склад: Pilsner — 1 кг.", original);
        Assert.Equal(original, replayed);
        Assert.DoesNotContain("1000", original);
        Assert.DoesNotContain("2026", original);
        Assert.DoesNotContain("PILSNER", original);
        Guid[] internalIds =
        [
            InventoryReceiptConfirmationTests.inboxId,
            InventoryReceiptConfirmationTests.entryId,
            InventoryReceiptConfirmationTests.pilsnerId,
            InventoryReceiptConfirmationTests.receipt.OperationId,
            InventoryReceiptConfirmationTests.receipt.InventoryItemId,
            InventoryReceiptConfirmationTests.receipt.InventoryTransactionId,
        ];
        foreach (var id in internalIds)
        {
            Assert.DoesNotContain(id.ToString(), original);
        }
    }

    [Theory]
    [InlineData("en-US", "Купили 2.500 g хмеля Hallertau", "2.5000", "g", "2.5", "g", "2,5 г")]
    [InlineData(
        "ru-RU",
        "Купила 0,625000кг хмеля Hallertau",
        "0.62500",
        "kg",
        "625",
        "g",
        "0,625 кг"
    )]
    [InlineData(
        "tr-TR",
        "Купил 0,000001 мл Hallertau",
        "0.000001",
        "ml",
        "0.000001",
        "ml",
        "0,000001 мл"
    )]
    [InlineData("fr-FR", "Купила 2.125 l Hallertau", "2.12500", "l", "2125", "ml", "2,125 л")]
    public void TryFormat_UsesRussianUnitsAndFixedDecimalNotationRegardlessOfCulture(
        string culture,
        string text,
        string amount,
        string unit,
        string receivedAmount,
        string canonicalUnit,
        string displayAmount
    )
    {
        var ready = InventoryReceiptConfirmationTests.ready with
        {
            PreparedArguments = new InventoryReceiptArguments(
                "Hallertau",
                decimal.Parse(amount, CultureInfo.InvariantCulture),
                unit,
                Guid.Parse("684a8b23-fac2-4f1a-8090-ed1f2b73476c"),
                "Hop"
            ),
            Receipt = InventoryReceiptConfirmationTests.receipt with
            {
                ReceivedAmount = decimal.Parse(receivedAmount, CultureInfo.InvariantCulture),
                Unit = canonicalUnit,
            },
        };
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            Assert.Equal(
                $"Записано на склад: Hallertau — {displayAmount}.",
                InventoryReceiptConfirmation.TryFormat(
                    InventoryReceiptConfirmationTests.inboxId,
                    text,
                    ready
                )
            );
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Купил Pilsner")]
    [InlineData("Купил 2 кг Pilsner")]
    [InlineData("Купил 1000 г Pilsner")]
    [InlineData("Купил 1 кг хмеля Pilsner")]
    [InlineData("Купил 1 кг солода Magnum")]
    [InlineData("Купил 1 кг Pilsner?")]
    [InlineData("Купил 1 кг Pilsner и покажи остатки")]
    [InlineData("Купил 1 кг Pilsner. secret-idempotency-key")]
    [InlineData("Купил 1 кг Pil\u200bsner")]
    public void TryFormat_RejectsMissingChangedOrUnsupportedOriginalText(string? text)
    {
        Assert.Null(
            InventoryReceiptConfirmation.TryFormat(
                InventoryReceiptConfirmationTests.inboxId,
                text,
                InventoryReceiptConfirmationTests.ready
            )
        );
    }

    [Fact]
    public void TryFormat_RejectsMissingOrMismatchedIdentityAndDeliveryState()
    {
        var inboxId = InventoryReceiptConfirmationTests.inboxId;
        var ready = InventoryReceiptConfirmationTests.ready;
        InventoryReceiptRecoveryResult?[] invalidResults =
        [
            null,
            ready with
            {
                EntryId = null,
            },
            ready with
            {
                EntryId = Guid.Empty,
            },
            ready with
            {
                CorrelationId = null,
            },
            ready with
            {
                CorrelationId = Guid.Empty,
            },
            ready with
            {
                CorrelationId = Guid.NewGuid(),
            },
            ready with
            {
                DeliveredInThisCall = true,
            },
            ready with
            {
                DeliveryAlreadyCompleted = true,
            },
            ready with
            {
                CommandError = new CommandError(
                    CommandFailureKind.Conflict,
                    "secret-idempotency-key"
                ),
            },
            ready with
            {
                PreparedArguments = null,
            },
            ready with
            {
                Receipt = null,
            },
        ];

        Assert.Null(InventoryReceiptConfirmation.TryFormat(Guid.Empty, originalText, ready));
        foreach (var result in invalidResults)
        {
            Assert.Null(InventoryReceiptConfirmation.TryFormat(inboxId, originalText, result));
        }
    }

    [Fact]
    public void TryFormat_RejectsAllOtherOutcomesEvenWithAReceipt()
    {
        var inboxId = InventoryReceiptConfirmationTests.inboxId;
        var ready = InventoryReceiptConfirmationTests.ready;
        foreach (var outcome in Enum.GetValues<InventoryReceiptRecoveryOutcome>())
        {
            if (outcome != InventoryReceiptRecoveryOutcome.ReadyForOutbox)
            {
                Assert.Null(
                    InventoryReceiptConfirmation.TryFormat(
                        inboxId,
                        originalText,
                        ready with
                        {
                            Outcome = outcome,
                        }
                    )
                );
            }
        }

        Assert.Null(
            InventoryReceiptConfirmation.TryFormat(
                inboxId,
                originalText,
                ready with
                {
                    Outcome = (InventoryReceiptRecoveryOutcome)int.MaxValue,
                }
            )
        );
    }

    [Fact]
    public void TryFormat_RejectsMalformedPersistedArguments()
    {
        var arguments = InventoryReceiptConfirmationTests.arguments;
        InventoryReceiptArguments[] invalidArguments =
        [
            arguments with
            {
                CanonicalIngredientId = null,
            },
            arguments with
            {
                CanonicalIngredientId = Guid.Empty,
            },
            arguments with
            {
                IngredientKind = null,
            },
            arguments with
            {
                IngredientKind = "",
            },
            arguments with
            {
                IngredientKind = "malt",
            },
            arguments with
            {
                IngredientKind = "OtherSecret",
            },
            arguments with
            {
                IngredientKind = "Hop",
            },
            arguments with
            {
                OriginalName = null!,
            },
            arguments with
            {
                OriginalName = " Pilsner ",
            },
            arguments with
            {
                OriginalName = "Magnum",
            },
            arguments with
            {
                OriginalName = "Pilsner [secret](link)",
            },
            arguments with
            {
                Amount = 0m,
            },
            arguments with
            {
                Amount = 1.0000001m,
            },
            arguments with
            {
                Amount = 1000m,
                Unit = "g",
            },
            arguments with
            {
                Unit = null!,
            },
            arguments with
            {
                Unit = "KG",
            },
            arguments with
            {
                Unit = "кг",
            },
            arguments with
            {
                PurchasedOn = new DateOnly(2026, 12, 31),
            },
        ];

        foreach (var invalid in invalidArguments)
        {
            Assert.Null(
                InventoryReceiptConfirmation.TryFormat(
                    InventoryReceiptConfirmationTests.inboxId,
                    originalText,
                    InventoryReceiptConfirmationTests.ready with
                    {
                        PreparedArguments = invalid,
                    }
                )
            );
        }
    }

    [Fact]
    public void TryFormat_RejectsMalformedCommitDetailsAndNormalizedQuantityMismatch()
    {
        var receipt = InventoryReceiptConfirmationTests.receipt;
        RecordInventoryReceiptResult[] invalidReceipts =
        [
            receipt with
            {
                OperationId = Guid.Empty,
            },
            receipt with
            {
                InventoryItemId = Guid.Empty,
            },
            receipt with
            {
                InventoryTransactionId = Guid.Empty,
            },
            receipt with
            {
                CommittedAt = default,
            },
            receipt with
            {
                CommittedAt = receipt.CommittedAt.ToOffset(TimeSpan.FromHours(3)),
            },
            receipt with
            {
                ReceivedAmount = 1m,
            },
            receipt with
            {
                ReceivedAmount = 1000.000001m,
            },
            receipt with
            {
                ReceivedAmount = 2000m,
            },
            receipt with
            {
                Unit = null!,
            },
            receipt with
            {
                Unit = "kg",
            },
            receipt with
            {
                Unit = "G",
            },
            receipt with
            {
                Unit = "ml",
            },
        ];

        foreach (var invalid in invalidReceipts)
        {
            Assert.Null(
                InventoryReceiptConfirmation.TryFormat(
                    InventoryReceiptConfirmationTests.inboxId,
                    originalText,
                    InventoryReceiptConfirmationTests.ready with
                    {
                        Receipt = invalid,
                    }
                )
            );
        }
    }
}
