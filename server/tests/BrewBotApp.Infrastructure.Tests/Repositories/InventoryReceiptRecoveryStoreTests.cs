using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Communication.Recovery;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class InventoryReceiptRecoveryStoreTests
{
    [Fact]
    public void Arguments_serializer_roundtrips_decimal_scale_and_optional_fields()
    {
        var args = new InventoryReceiptArguments(
            OriginalName: "Pilsner Malt",
            Amount: 2.500m,
            Unit: "kg",
            CanonicalIngredientId: Guid.Parse("11111111-2222-3333-4444-555555555555"),
            IngredientKind: "Malt",
            PurchasedOn: new DateOnly(2026, 12, 31)
        );

        var json = InventoryReceiptJournalSerializer.SerializeArguments(args);
        var parsed = InventoryReceiptJournalSerializer.DeserializeArguments(json);

        Assert.Equal(args, parsed);
        Assert.Equal(
            "2.500",
            parsed.Amount.ToString("G", System.Globalization.CultureInfo.InvariantCulture)
        );
        Assert.Contains("\"amount\":\"2.500\"", json, StringComparison.Ordinal);

        var minimal = new InventoryReceiptArguments("Citra Hops", 100m, "g");
        var minimalParsed = InventoryReceiptJournalSerializer.DeserializeArguments(
            InventoryReceiptJournalSerializer.SerializeArguments(minimal)
        );
        Assert.Equal(minimal, minimalParsed);
    }

    [Theory]
    [InlineData("0.0000000000000000000000000001")]
    [InlineData("1.2500")]
    [InlineData("0.00")]
    [InlineData("2.500")]
    [InlineData("79228162514264337593543950335")]
    [InlineData("-79228162514264337593543950335")]
    public void Serializers_preserve_valid_decimal_precision_and_scale(string canonical)
    {
        var expected = decimal.Parse(
            canonical,
            System.Globalization.NumberStyles.AllowLeadingSign
                | System.Globalization.NumberStyles.AllowDecimalPoint,
            System.Globalization.CultureInfo.InvariantCulture
        );

        var argsJson =
            $"{{\"originalName\":\"Pilsner Malt\",\"amount\":\"{canonical}\",\"unit\":\"kg\",\"canonicalIngredientId\":null,\"ingredientKind\":null,\"purchasedOn\":null}}";
        var parsedArgs = InventoryReceiptJournalSerializer.DeserializeArguments(argsJson);
        Assert.Equal(expected, parsedArgs.Amount);
        Assert.Equal(
            canonical,
            parsedArgs.Amount.ToString("G", System.Globalization.CultureInfo.InvariantCulture)
        );
        Assert.Contains(
            $"\"amount\":\"{canonical}\"",
            InventoryReceiptJournalSerializer.SerializeArguments(parsedArgs),
            StringComparison.Ordinal
        );

        var receiptJson =
            $"{{\"operationId\":\"aaaaaaaa-1111-2222-3333-444444444444\",\"inventoryItemId\":\"bbbbbbbb-1111-2222-3333-444444444444\",\"inventoryTransactionId\":\"cccccccc-1111-2222-3333-444444444444\",\"receivedAmount\":\"{canonical}\",\"unit\":\"kg\",\"committedAt\":\"2026-12-31T10:00:00.0000000+00:00\",\"wasReplayed\":false}}";
        var parsedReceipt = InventoryReceiptJournalSerializer.DeserializeReceiptResult(receiptJson);
        Assert.Equal(expected, parsedReceipt.ReceivedAmount);
        Assert.Equal(
            canonical,
            parsedReceipt.ReceivedAmount.ToString(
                "G",
                System.Globalization.CultureInfo.InvariantCulture
            )
        );
        Assert.Contains(
            $"\"receivedAmount\":\"{canonical}\"",
            InventoryReceiptJournalSerializer.SerializeReceiptResult(parsedReceipt),
            StringComparison.Ordinal
        );
    }

    [Theory]
    [InlineData("0.00000000000000000000000000001")]
    [InlineData("1.00000000000000000000000000001")]
    [InlineData("1.00000000000000000000000000006")]
    [InlineData("1.00000000000000000000000000000")]
    [InlineData("-0.00")]
    [InlineData("+1.5")]
    [InlineData("01.5")]
    [InlineData("1.")]
    [InlineData(".5")]
    public void Serializers_reject_noncanonical_or_rounding_decimals_without_payload_echo(
        string nonCanonical
    )
    {
        var argsJson =
            $"{{\"originalName\":\"Malt\",\"amount\":\"{nonCanonical}\",\"unit\":\"kg\",\"canonicalIngredientId\":null,\"ingredientKind\":null,\"purchasedOn\":null}}";
        var argsEx = Assert.Throws<InvalidOperationException>(() =>
            InventoryReceiptJournalSerializer.DeserializeArguments(argsJson)
        );
        Assert.DoesNotContain(nonCanonical, argsEx.Message, StringComparison.Ordinal);

        var receiptJson =
            $"{{\"operationId\":\"aaaaaaaa-1111-2222-3333-444444444444\",\"inventoryItemId\":\"bbbbbbbb-1111-2222-3333-444444444444\",\"inventoryTransactionId\":\"cccccccc-1111-2222-3333-444444444444\",\"receivedAmount\":\"{nonCanonical}\",\"unit\":\"kg\",\"committedAt\":\"2026-12-31T10:00:00.0000000+00:00\",\"wasReplayed\":false}}";
        var receiptEx = Assert.Throws<InvalidOperationException>(() =>
            InventoryReceiptJournalSerializer.DeserializeReceiptResult(receiptJson)
        );
        Assert.DoesNotContain(nonCanonical, receiptEx.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Солод Пилснер 🍺", "кг", "Солод")]
    [InlineData("Café Müsli 日本語", "g", "Hops")]
    public void Serializers_roundtrip_valid_unicode_including_surrogate_pairs(
        string originalName,
        string unit,
        string ingredientKind
    )
    {
        var args = new InventoryReceiptArguments(originalName, 1.50m, unit, null, ingredientKind);
        var argsJson = InventoryReceiptJournalSerializer.SerializeArguments(args);
        Assert.Equal(args, InventoryReceiptJournalSerializer.DeserializeArguments(argsJson));

        var receipt = new RecordInventoryReceiptResult(
            Guid.Parse("aaaaaaaa-1111-2222-3333-444444444444"),
            Guid.Parse("bbbbbbbb-1111-2222-3333-444444444444"),
            Guid.Parse("cccccccc-1111-2222-3333-444444444444"),
            1.50m,
            unit,
            new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero),
            WasReplayed: false
        );
        var receiptJson = InventoryReceiptJournalSerializer.SerializeReceiptResult(receipt);
        Assert.Equal(
            receipt,
            InventoryReceiptJournalSerializer.DeserializeReceiptResult(receiptJson)
        );

        var err = new CommandError(CommandFailureKind.InvalidData, originalName);
        var errJson = InventoryReceiptJournalSerializer.SerializeCommandError(err);
        Assert.Equal(err, InventoryReceiptJournalSerializer.DeserializeCommandError(errJson));
    }

    [Theory]
    [InlineData("lone-high", new[] { '\uD800' })]
    [InlineData("trailing-high", new[] { 'M', 'a', 'l', 't', '\uD800' })]
    [InlineData("double-high", new[] { '\uD800', '\uD800' })]
    [InlineData("lone-low", new[] { '\uDC00' })]
    [InlineData("trailing-low", new[] { 'M', 'a', 'l', 't', '\uDC00' })]
    [InlineData("reversed-pair", new[] { '\uDC00', '\uD800' })]
    public void Serializers_reject_malformed_utf16_without_payload_echo(
        string caseName,
        char[] chars
    )
    {
        Assert.NotEmpty(caseName);
        var malformed = new string(chars);
        var argsNameEx = Assert.Throws<ArgumentException>(() =>
            InventoryReceiptJournalSerializer.SerializeArguments(
                new InventoryReceiptArguments(malformed, 1m, "kg")
            )
        );
        Assert.DoesNotContain(malformed, argsNameEx.Message, StringComparison.Ordinal);

        var argsUnitEx = Assert.Throws<ArgumentException>(() =>
            InventoryReceiptJournalSerializer.SerializeArguments(
                new InventoryReceiptArguments("Malt", 1m, malformed)
            )
        );
        Assert.DoesNotContain(malformed, argsUnitEx.Message, StringComparison.Ordinal);

        var argsKindEx = Assert.Throws<ArgumentException>(() =>
            InventoryReceiptJournalSerializer.SerializeArguments(
                new InventoryReceiptArguments("Malt", 1m, "kg", null, malformed)
            )
        );
        Assert.DoesNotContain(malformed, argsKindEx.Message, StringComparison.Ordinal);

        var receiptUnitEx = Assert.Throws<ArgumentException>(() =>
            InventoryReceiptJournalSerializer.SerializeReceiptResult(
                new RecordInventoryReceiptResult(
                    Guid.Parse("aaaaaaaa-1111-2222-3333-444444444444"),
                    Guid.Parse("bbbbbbbb-1111-2222-3333-444444444444"),
                    Guid.Parse("cccccccc-1111-2222-3333-444444444444"),
                    1m,
                    malformed,
                    new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero),
                    WasReplayed: false
                )
            )
        );
        Assert.DoesNotContain(malformed, receiptUnitEx.Message, StringComparison.Ordinal);

        var errorFieldEx = Assert.Throws<ArgumentException>(() =>
            InventoryReceiptJournalSerializer.SerializeCommandError(
                new CommandError(CommandFailureKind.InvalidData, malformed)
            )
        );
        Assert.DoesNotContain(malformed, errorFieldEx.Message, StringComparison.Ordinal);

        var rawArgsJson =
            $"{{\"originalName\":\"{malformed}\",\"amount\":\"1\",\"unit\":\"kg\",\"canonicalIngredientId\":null,\"ingredientKind\":null,\"purchasedOn\":null}}";
        var deserEx = Assert.Throws<InvalidOperationException>(() =>
            InventoryReceiptJournalSerializer.DeserializeArguments(rawArgsJson)
        );
        Assert.DoesNotContain(malformed, deserEx.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Deserializer_rejects_escaped_malformed_utf16_without_payload_echo()
    {
        var json =
            "{\"originalName\":\"\\uD800\",\"amount\":\"1\",\"unit\":\"kg\",\"canonicalIngredientId\":null,\"ingredientKind\":null,\"purchasedOn\":null}";
        var ex = Assert.Throws<InvalidOperationException>(() =>
            InventoryReceiptJournalSerializer.DeserializeArguments(json)
        );
        Assert.DoesNotContain("\\uD800", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("\uD800", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Deserializer_rejects_unexpected_property_without_echoing_payload_key()
    {
        const string secretKey = "secret_payload_key_xyz";
        var json =
            $"{{\"originalName\":\"Malt\",\"amount\":\"1\",\"unit\":\"kg\",\"canonicalIngredientId\":null,\"ingredientKind\":null,\"purchasedOn\":null,\"{secretKey}\":\"bad\"}}";
        var ex = Assert.Throws<InvalidOperationException>(() =>
            InventoryReceiptJournalSerializer.DeserializeArguments(json)
        );
        Assert.DoesNotContain(secretKey, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Receipt_result_serializer_roundtrips_exact_timestamp_offset_ticks_and_replay_flag()
    {
        var committedAt = new DateTimeOffset(
            2026,
            12,
            31,
            14,
            25,
            36,
            123,
            TimeSpan.FromHours(3)
        ).AddTicks(4567);
        var receipt = new RecordInventoryReceiptResult(
            OperationId: Guid.Parse("aaaaaaaa-1111-2222-3333-444444444444"),
            InventoryItemId: Guid.Parse("bbbbbbbb-1111-2222-3333-444444444444"),
            InventoryTransactionId: Guid.Parse("cccccccc-1111-2222-3333-444444444444"),
            ReceivedAmount: 1.2500m,
            Unit: "kg",
            CommittedAt: committedAt,
            WasReplayed: true
        );

        var json = InventoryReceiptJournalSerializer.SerializeReceiptResult(receipt);
        var parsed = InventoryReceiptJournalSerializer.DeserializeReceiptResult(json);

        Assert.Equal(receipt, parsed);
        Assert.Equal(committedAt.Offset, parsed.CommittedAt.Offset);
        Assert.Equal(committedAt.Ticks, parsed.CommittedAt.Ticks);
        Assert.True(parsed.WasReplayed);
    }

    [Theory]
    [InlineData(CommandFailureKind.AuthenticationRequired, null)]
    [InlineData(CommandFailureKind.PermissionDenied, "actor")]
    [InlineData(CommandFailureKind.InvalidRequest, "amount")]
    [InlineData(CommandFailureKind.InvalidData, "unit")]
    [InlineData(CommandFailureKind.NotFound, "item")]
    [InlineData(CommandFailureKind.Conflict, "idempotencyKey")]
    public void Command_error_serializer_roundtrips_all_failure_kinds(
        CommandFailureKind kind,
        string? field
    )
    {
        var error = new CommandError(kind, field);
        var json = InventoryReceiptJournalSerializer.SerializeCommandError(error);
        var parsed = InventoryReceiptJournalSerializer.DeserializeCommandError(json);
        Assert.Equal(error, parsed);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData(
        "{\"originalName\":\"Malt\",\"amount\":\"1\",\"unit\":\"g\",\"canonicalIngredientId\":null,\"ingredientKind\":null,\"purchasedOn\":null,\"extra\":\"bad\"}"
    )]
    [InlineData(
        "{\"originalName\":\"Malt\",\"amount\":1,\"unit\":\"g\",\"canonicalIngredientId\":null,\"ingredientKind\":null,\"purchasedOn\":null}"
    )]
    [InlineData(
        "{\"originalName\":\" \",\"amount\":\"1\",\"unit\":\"g\",\"canonicalIngredientId\":null,\"ingredientKind\":null,\"purchasedOn\":null}"
    )]
    [InlineData(
        "{\"originalName\":\"Malt\",\"amount\":\"1e2\",\"unit\":\"g\",\"canonicalIngredientId\":null,\"ingredientKind\":null,\"purchasedOn\":null}"
    )]
    [InlineData(
        "{\"originalName\":\"Malt\",\"amount\":\"1\",\"unit\":\"g\",\"canonicalIngredientId\":\"00000000-0000-0000-0000-000000000000\",\"ingredientKind\":null,\"purchasedOn\":null}"
    )]
    [InlineData(
        "{\"originalName\":\"Malt\",\"amount\":\"1\",\"unit\":\"g\",\"canonicalIngredientId\":null,\"ingredientKind\":\"\",\"purchasedOn\":null}"
    )]
    [InlineData(
        "{\"originalName\":\"Malt\",\"amount\":\"1\",\"unit\":\"g\",\"canonicalIngredientId\":null,\"ingredientKind\":null,\"purchasedOn\":\"2026-13-45\"}"
    )]
    public void Arguments_deserializer_rejects_invalid_payloads_fail_closed(string json)
    {
        Assert.Throws<InvalidOperationException>(() =>
            InventoryReceiptJournalSerializer.DeserializeArguments(json)
        );
    }

    [Theory]
    [InlineData("{\"kind\":\"0\",\"field\":null}")]
    [InlineData("{\"kind\":\"UnknownKind\",\"field\":null}")]
    [InlineData("{\"kind\":\"Conflict\",\"field\":null,\"exception\":\"secret\"}")]
    [InlineData("{\"kind\":\"Conflict\",\"field\":\"   \"}")]
    public void Command_error_deserializer_rejects_invalid_payloads_fail_closed(string json)
    {
        Assert.Throws<InvalidOperationException>(() =>
            InventoryReceiptJournalSerializer.DeserializeCommandError(json)
        );
    }

    [Fact]
    public void Prepare_lock_keys_are_deterministic_and_sorted()
    {
        var keys1 = InventoryReceiptRecoveryStore.ComputePrepareLockKeys(
            "bot-a",
            "chat-1",
            10,
            20,
            "server-key-1"
        );
        var keys2 = InventoryReceiptRecoveryStore.ComputePrepareLockKeys(
            "bot-a",
            "chat-1",
            10,
            20,
            "server-key-1"
        );

        Assert.Equal(keys1, keys2);
        Assert.Equal(keys1.Order().ToArray(), keys1);
        Assert.Equal(3, keys1.Length);

        var otherBot = InventoryReceiptRecoveryStore.ComputePrepareLockKeys(
            "bot-b",
            "chat-1",
            10,
            20,
            "server-key-1"
        );
        Assert.NotEqual(keys1[0], otherBot[0]);
    }

    [Fact]
    public async Task Store_fails_closed_for_empty_or_revoked_actor_and_invalid_inputs_without_creating_scope()
    {
        var scopeFactory = new ThrowingScopeFactory();
        var userId = Guid.NewGuid();
        var actor = new MutableActorContext(Guid.Empty, canMutateDomain: false);
        var store = new InventoryReceiptRecoveryStore(actor, scopeFactory, TimeProvider.System);
        var identity = new InventoryReceiptIdentity(
            new InventoryReceiptRoute("bot-1", "chat-1"),
            UpdateId: 1,
            TelegramMessageId: 2,
            CorrelationId: Guid.NewGuid()
        );
        var args = new InventoryReceiptArguments("Pilsner Malt", 1m, "kg");

        Assert.Equal(
            ReceiptJournalPrepareStatus.AccessMismatch,
            (await store.PrepareOrGetAsync(userId, identity, args, "k1")).Status
        );
        Assert.Equal(
            ReceiptJournalLookupStatus.AccessMismatch,
            (
                await store.TryGetByIdentityAsync(
                    userId,
                    new InventoryReceiptRecoveryLookup(identity.Route, 1, 2)
                )
            ).Status
        );
        Assert.Equal(
            ReceiptClaimStatus.NotFound,
            (await store.TryClaimExecutionAsync(Guid.NewGuid())).Status
        );
        Assert.Equal(
            ReceiptClaimStatus.NotFound,
            (await store.TryClaimDeliveryAsync(Guid.NewGuid())).Status
        );

        actor.UserId = userId;
        actor.CanMutateDomain = true;

        await Assert.ThrowsAsync<ArgumentException>(() =>
            store.SaveDeliveryFailedAsync(Guid.NewGuid(), 2, "raw exception body")
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            store.PrepareOrGetAsync(
                userId,
                identity with
                {
                    Route = new InventoryReceiptRoute(" bot-1", "chat-1"),
                },
                args,
                "k2"
            )
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            store.PrepareOrGetAsync(userId, identity, args, new string('x', 257))
        );
        Assert.Equal(0, scopeFactory.CreateCount);
    }

    private sealed class MutableActorContext(Guid userId, bool canMutateDomain)
        : IApplicationActorContext
    {
        public Guid UserId { get; set; } = userId;
        public bool CanMutateDomain { get; set; } = canMutateDomain;
    }

    private sealed class ThrowingScopeFactory : IServiceScopeFactory
    {
        public int CreateCount { get; private set; }

        public IServiceScope CreateScope()
        {
            this.CreateCount++;
            throw new InvalidOperationException("Scope must not be created.");
        }
    }
}
