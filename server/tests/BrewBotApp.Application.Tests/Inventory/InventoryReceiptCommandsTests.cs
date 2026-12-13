using System.Text;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Receipts;
using BrewBotApp.Application.Persistence;

namespace BrewBotApp.Application.Tests.Inventory;

public sealed class InventoryReceiptCommandsTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid canonicalId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly DateOnly purchaseDate = new(2026, 12, 1);

    [Fact]
    public async Task Cancellation_precedes_authentication_and_validation()
    {
        var repository = new Repository();
        var commands = Create(repository, Guid.Empty);
        using var source = new CancellationTokenSource();
        source.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            commands.RecordReceiptAsync(null!, source.Token)
        );
        Assert.Empty(repository.Calls);
    }

    [Fact]
    public async Task Unauthenticated_actor_precedes_validation_and_repository()
    {
        var repository = new Repository();
        var commands = Create(repository, Guid.Empty);

        Assert.Equal(
            new CommandError(CommandFailureKind.AuthenticationRequired),
            (await commands.RecordReceiptAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.AuthenticationRequired),
            (
                await commands.RecordReceiptAsync(
                    new RecordInventoryReceiptCommand("", "", -5m, "invalid", Guid.Empty, "bad")
                )
            ).Error
        );
        Assert.Empty(repository.Calls);
    }

    [Fact]
    public async Task ReadOnly_viewer_returns_permission_denied_before_validation_and_repository()
    {
        var repository = new Repository();
        var commands = Create(repository, ownerId, canMutateDomain: false);

        Assert.Equal(
            new CommandError(CommandFailureKind.PermissionDenied),
            (await commands.RecordReceiptAsync(null!)).Error
        );
        Assert.Empty(repository.Calls);
    }

    [Theory]
    [InlineData("command")]
    [InlineData("IdempotencyKey-empty")]
    [InlineData("IdempotencyKey-nul")]
    [InlineData("IdempotencyKey-too-long-ascii")]
    [InlineData("IdempotencyKey-too-long-utf8")]
    [InlineData("OriginalName-empty")]
    [InlineData("OriginalName-nul")]
    [InlineData("Unit-empty")]
    [InlineData("Unit-unknown")]
    [InlineData("Amount-zero")]
    [InlineData("Amount-negative")]
    [InlineData("Amount-fractional-each")]
    [InlineData("Amount-underflow")]
    [InlineData("Amount-overflow")]
    [InlineData("Amount-exceeds-scale")]
    [InlineData("CanonicalIngredientId-empty")]
    [InlineData("IngredientKind-unknown")]
    [InlineData("IngredientKind-nul")]
    public async Task Validation_enforces_exact_precedence_and_field_names(string scenario)
    {
        var repository = new Repository();
        var commands = Create(repository, ownerId);

        (RecordInventoryReceiptCommand? command, string expectedField) = scenario switch
        {
            "command" => (null, "command"),
            "IdempotencyKey-empty" => (
                new RecordInventoryReceiptCommand("   ", " ", 0m, "bad", Guid.Empty, "bad"),
                "IdempotencyKey"
            ),
            "IdempotencyKey-nul" => (
                new RecordInventoryReceiptCommand("key\0id", " ", 0m, "bad", Guid.Empty, "bad"),
                "IdempotencyKey"
            ),
            "IdempotencyKey-too-long-ascii" => (
                new RecordInventoryReceiptCommand(
                    new string('k', 257),
                    " ",
                    0m,
                    "bad",
                    Guid.Empty,
                    "bad"
                ),
                "IdempotencyKey"
            ),
            "IdempotencyKey-too-long-utf8" => (
                new RecordInventoryReceiptCommand(
                    new string('ж', 129),
                    " ",
                    0m,
                    "bad",
                    Guid.Empty,
                    "bad"
                ),
                "IdempotencyKey"
            ),
            "OriginalName-empty" => (
                new RecordInventoryReceiptCommand("k-1", " \t ", 0m, "bad", Guid.Empty, "bad"),
                "OriginalName"
            ),
            "OriginalName-nul" => (
                new RecordInventoryReceiptCommand("k-1", "Pils\0ner", 0m, "bad", Guid.Empty, "bad"),
                "OriginalName"
            ),
            "Unit-empty" => (
                new RecordInventoryReceiptCommand("k-1", "Pilsner", 0m, "  ", Guid.Empty, "bad"),
                "Unit"
            ),
            "Unit-unknown" => (
                new RecordInventoryReceiptCommand(
                    "k-1",
                    "Pilsner",
                    -1m,
                    "stone",
                    Guid.Empty,
                    "bad"
                ),
                "Unit"
            ),
            "Amount-zero" => (
                new RecordInventoryReceiptCommand("k-1", "Pilsner", 0m, "kg", Guid.Empty, "bad"),
                "Amount"
            ),
            "Amount-negative" => (
                new RecordInventoryReceiptCommand("k-1", "Pilsner", -0.5m, "g", Guid.Empty, "bad"),
                "Amount"
            ),
            "Amount-fractional-each" => (
                new RecordInventoryReceiptCommand(
                    "k-1",
                    "Yeast Pack",
                    1.5m,
                    "each",
                    Guid.Empty,
                    "bad"
                ),
                "Amount"
            ),
            "Amount-underflow" => (
                new RecordInventoryReceiptCommand(
                    "k-1",
                    "Trace Salt",
                    0.0000004m,
                    "g",
                    Guid.Empty,
                    "bad"
                ),
                "Amount"
            ),
            "Amount-overflow" => (
                new RecordInventoryReceiptCommand(
                    "k-1",
                    "Massive Malt",
                    decimal.MaxValue,
                    "kg",
                    Guid.Empty,
                    "bad"
                ),
                "Amount"
            ),
            "Amount-exceeds-scale" => (
                new RecordInventoryReceiptCommand(
                    "k-1",
                    "Huge Malt",
                    1_000_000_000.000001m,
                    "kg",
                    Guid.Empty,
                    "bad"
                ),
                "Amount"
            ),
            "CanonicalIngredientId-empty" => (
                new RecordInventoryReceiptCommand("k-1", "Pilsner", 1m, "kg", Guid.Empty, "bad"),
                "CanonicalIngredientId"
            ),
            "IngredientKind-unknown" => (
                new RecordInventoryReceiptCommand("k-1", "Pilsner", 1m, "kg", canonicalId, "Grain"),
                "IngredientKind"
            ),
            "IngredientKind-nul" => (
                new RecordInventoryReceiptCommand(
                    "k-1",
                    "Pilsner",
                    1m,
                    "kg",
                    canonicalId,
                    "Malt\0"
                ),
                "IngredientKind"
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var result = await commands.RecordReceiptAsync(command!);

        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, expectedField),
            result.Error
        );
        Assert.Empty(repository.Calls);
    }

    [Theory]
    [InlineData(1, "kg", "1000", "g")]
    [InlineData(2.5, "G", "2.5", "g")]
    [InlineData(1, " oz ", "28.349523", "g")]
    [InlineData(1, "LB", "453.59237", "g")]
    [InlineData(0.0000005, "g", "0.000001", "g")]
    [InlineData(250, "ml", "250", "ml")]
    [InlineData(1.5, " L ", "1500", "ml")]
    [InlineData(1, "fl_oz", "29.57353", "ml")]
    [InlineData(1, "QT", "946.352946", "ml")]
    [InlineData(1, "gal", "3785.411784", "ml")]
    [InlineData(3, " EACH ", "3", "each")]
    [InlineData(999999999999.999999, "g", "999999999999.999999", "g")]
    public async Task Unit_conversions_and_rounding_match_canonical_precision(
        double inputAmountDouble,
        string inputUnit,
        string expectedAmountText,
        string expectedUnit
    )
    {
        var inputAmount =
            inputUnit.Trim() == "g"
            && expectedAmountText.StartsWith("999999", StringComparison.Ordinal)
                ? 999_999_999_999.999999m
                : (decimal)inputAmountDouble;
        var expectedAmount = decimal.Parse(
            expectedAmountText,
            System.Globalization.CultureInfo.InvariantCulture
        );
        var repository = new Repository();
        var commands = Create(repository, ownerId);

        var result = await commands.RecordReceiptAsync(
            new RecordInventoryReceiptCommand("  key-1  ", "  Pilsner  ", inputAmount, inputUnit)
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var call = Assert.Single(repository.Calls);
        Assert.Equal("key-1", call.Receipt.IdempotencyKey);
        Assert.Equal("Pilsner", call.Receipt.OriginalName);
        Assert.Equal(expectedAmount, call.Receipt.ReceivedAmount);
        Assert.Equal(expectedUnit, call.Receipt.Unit);
    }

    [Fact]
    public async Task Key_allows_256_utf8_bytes_after_trim_and_preserves_label_formatting()
    {
        var repository = new Repository();
        var commands = Create(repository, ownerId);
        var exact256BytesKey = new string('а', 128);
        Assert.Equal(256, Encoding.UTF8.GetByteCount(exact256BytesKey));

        var result = await commands.RecordReceiptAsync(
            new RecordInventoryReceiptCommand(
                $"  {exact256BytesKey}  ",
                "  Weyermann®  Pilsner — Lot #7  ",
                1m,
                "kg"
            )
        );

        Assert.True(result.IsSuccess);
        var call = Assert.Single(repository.Calls);
        Assert.Equal(exact256BytesKey, call.Receipt.IdempotencyKey);
        Assert.Equal("Weyermann®  Pilsner — Lot #7", call.Receipt.OriginalName);
        Assert.Null(call.Receipt.CanonicalIngredientId);
        Assert.Null(call.Receipt.IngredientKind);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData(" malt ", "Malt")]
    [InlineData("HOP", "Hop")]
    [InlineData("yeast", "Yeast")]
    [InlineData("wateraddition", "WaterAddition")]
    [InlineData("Adjunct", "Adjunct")]
    [InlineData("finingorprocessingaid", "FiningOrProcessingAid")]
    [InlineData("other", "Other")]
    public async Task Ingredient_kind_is_trimmed_and_canonicalized_with_blank_as_null(
        string? rawKind,
        string? expectedKind
    )
    {
        var repository = new Repository();
        var result = await Create(repository, ownerId)
            .RecordReceiptAsync(
                new RecordInventoryReceiptCommand(
                    "k-kind",
                    "Pilsner",
                    1m,
                    "kg",
                    canonicalId,
                    rawKind,
                    purchaseDate
                )
            );

        Assert.True(result.IsSuccess);
        var call = Assert.Single(repository.Calls);
        Assert.Equal(canonicalId, call.Receipt.CanonicalIngredientId);
        Assert.Equal(expectedKind, call.Receipt.IngredientKind);
        Assert.Equal(purchaseDate, call.Receipt.PurchasedOn);
    }

    [Fact]
    public async Task Request_hash_is_deterministic_across_equivalent_units_and_sensitive_to_inputs()
    {
        var repository = new Repository();
        var commands = Create(repository, ownerId);

        await commands.RecordReceiptAsync(
            new RecordInventoryReceiptCommand(
                "key-a",
                "  Pilsner  ",
                1m,
                "kg",
                canonicalId,
                null,
                purchaseDate
            )
        );
        await commands.RecordReceiptAsync(
            new RecordInventoryReceiptCommand(
                "key-b",
                "Pilsner",
                1000.00m,
                "g",
                canonicalId,
                "   ",
                purchaseDate
            )
        );
        await commands.RecordReceiptAsync(
            new RecordInventoryReceiptCommand(
                "key-c",
                "pilsner",
                1000m,
                "g",
                canonicalId,
                null,
                purchaseDate
            )
        );
        await commands.RecordReceiptAsync(
            new RecordInventoryReceiptCommand(
                "key-d",
                "Pilsner",
                1000m,
                "g",
                canonicalId,
                "Malt",
                purchaseDate
            )
        );
        await commands.RecordReceiptAsync(
            new RecordInventoryReceiptCommand(
                "key-e",
                "Pilsner",
                1000m,
                "g",
                null,
                null,
                purchaseDate
            )
        );
        await commands.RecordReceiptAsync(
            new RecordInventoryReceiptCommand(
                "key-f",
                "Pilsner",
                1000m,
                "g",
                canonicalId,
                null,
                null
            )
        );

        Assert.Equal(6, repository.Calls.Count);
        var h0 = repository.Calls[0].Receipt.RequestHash;
        var h1 = repository.Calls[1].Receipt.RequestHash;
        var h2 = repository.Calls[2].Receipt.RequestHash;
        var h3 = repository.Calls[3].Receipt.RequestHash;
        var h4 = repository.Calls[4].Receipt.RequestHash;
        var h5 = repository.Calls[5].Receipt.RequestHash;

        Assert.Matches("^[0-9a-f]{64}$", h0);
        Assert.Equal(h0, h1);
        Assert.NotEqual(h0, h2);
        Assert.NotEqual(h0, h3);
        Assert.NotEqual(h0, h4);
        Assert.NotEqual(h0, h5);
    }

    [Fact]
    public async Task Valid_command_forwards_owner_token_and_preserves_repository_result_and_errors()
    {
        var repository = new Repository();
        var commands = Create(repository, ownerId);
        using var source = new CancellationTokenSource();

        var success = await commands.RecordReceiptAsync(
            new RecordInventoryReceiptCommand("k-ok", "Pilsner", 1m, "kg"),
            source.Token
        );
        Assert.Same(repository.Result, success);
        var call = Assert.Single(repository.Calls);
        Assert.Equal(ownerId, call.OwnerId);
        Assert.Equal(source.Token, call.Token);

        foreach (
            var error in new[]
            {
                new CommandError(CommandFailureKind.NotFound, "CanonicalIngredientId"),
                new CommandError(CommandFailureKind.Conflict, "IdempotencyKey"),
                new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"),
            }
        )
        {
            var expected = CommandResult<RecordInventoryReceiptResult>.Failure(error);
            var failingRepo = new Repository { Result = expected };
            var actual = await Create(failingRepo, ownerId)
                .RecordReceiptAsync(
                    new RecordInventoryReceiptCommand("k-err", "Pilsner", 1m, "kg")
                );
            Assert.Same(expected, actual);
        }

        var throwingRepo = new Repository
        {
            ExceptionToThrow = new CommitOutcomeUnknownException(new IOException("drop")),
        };
        await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            Create(throwingRepo, ownerId)
                .RecordReceiptAsync(new RecordInventoryReceiptCommand("k-unk", "Pilsner", 1m, "kg"))
        );
    }

    private static InventoryReceiptCommands Create(
        Repository repository,
        Guid userId,
        bool canMutateDomain = true
    ) => new(repository, new CommandAccessService(new Actor(userId, canMutateDomain)));

    private sealed class Actor(Guid userId, bool canMutateDomain = true) : IApplicationActorContext
    {
        public Guid UserId => userId;

        public bool CanMutateDomain => canMutateDomain;
    }

    private sealed class Repository : IInventoryReceiptRepository
    {
        public List<(
            Guid OwnerId,
            PreparedInventoryReceipt Receipt,
            CancellationToken Token
        )> Calls { get; } = [];

        public CommandResult<RecordInventoryReceiptResult> Result { get; init; } =
            CommandResult<RecordInventoryReceiptResult>.Success(
                new RecordInventoryReceiptResult(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    1000m,
                    "g",
                    new DateTimeOffset(2026, 12, 2, 15, 0, 0, TimeSpan.Zero),
                    false
                )
            );

        public Exception? ExceptionToThrow { get; init; }

        public Task<CommandResult<RecordInventoryReceiptResult>> RecordReceiptAsync(
            Guid ownerId,
            PreparedInventoryReceipt receipt,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls.Add((ownerId, receipt, cancellationToken));
            if (this.ExceptionToThrow is not null)
            {
                throw this.ExceptionToThrow;
            }

            return Task.FromResult(this.Result);
        }
    }
}
