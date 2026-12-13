using System.Globalization;
using System.Text;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Waste;
using BrewBotApp.Application.Persistence;

namespace BrewBotApp.Application.Tests.Inventory;

public sealed class InventoryWasteCommandsTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid packageId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid otherPackageId = Guid.Parse(
        "cccccccc-cccc-cccc-cccc-cccccccccccc"
    );
    private static readonly Guid brewPlanId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");

    [Fact]
    public async Task Cancellation_precedes_authentication_and_validation()
    {
        var repository = new Repository();
        var commands = Create(repository, Guid.Empty);
        using var source = new CancellationTokenSource();
        source.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            commands.RecordWasteAsync(null!, source.Token)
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
            (await commands.RecordWasteAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.AuthenticationRequired),
            (
                await commands.RecordWasteAsync(
                    new RecordInventoryWasteCommand("", Guid.Empty, -5m, "invalid", 0L, 0, "bad\0")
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
            (await commands.RecordWasteAsync(null!)).Error
        );
        Assert.Empty(repository.Calls);
    }

    [Theory]
    [InlineData("command")]
    [InlineData("IdempotencyKey-empty")]
    [InlineData("IdempotencyKey-nul")]
    [InlineData("IdempotencyKey-too-long-ascii")]
    [InlineData("IdempotencyKey-too-long-utf8")]
    [InlineData("PackageId-empty")]
    [InlineData("Unit-empty")]
    [InlineData("Unit-unknown")]
    [InlineData("Amount-zero")]
    [InlineData("Amount-negative")]
    [InlineData("Amount-fractional-each")]
    [InlineData("Amount-underflow-g")]
    [InlineData("Amount-underflow-kg")]
    [InlineData("Amount-overflow")]
    [InlineData("Amount-exceeds-scale")]
    [InlineData("ExpectedConcurrencyVersion-zero")]
    [InlineData("ExpectedConcurrencyVersion-negative")]
    [InlineData("Intent-default")]
    [InlineData("Intent-undefined")]
    [InlineData("Reason-null")]
    [InlineData("Reason-empty")]
    [InlineData("Reason-whitespace")]
    [InlineData("Reason-nul")]
    [InlineData("Reason-whitespace-nul")]
    public async Task Validation_enforces_exact_precedence_and_field_names(string scenario)
    {
        var repository = new Repository();
        var commands = Create(repository, ownerId);

        (RecordInventoryWasteCommand? command, string expectedField) = scenario switch
        {
            "command" => (null, "command"),
            "IdempotencyKey-empty" => (
                new RecordInventoryWasteCommand("   ", Guid.Empty, -1m, "bad", 0L, 0, "x\0"),
                "IdempotencyKey"
            ),
            "IdempotencyKey-nul" => (
                new RecordInventoryWasteCommand("key\0id", Guid.Empty, -1m, "bad", 0L, 0, "x\0"),
                "IdempotencyKey"
            ),
            "IdempotencyKey-too-long-ascii" => (
                new RecordInventoryWasteCommand(
                    new string('k', 257),
                    Guid.Empty,
                    -1m,
                    "bad",
                    0L,
                    0,
                    "x\0"
                ),
                "IdempotencyKey"
            ),
            "IdempotencyKey-too-long-utf8" => (
                new RecordInventoryWasteCommand(
                    new string('ж', 129),
                    Guid.Empty,
                    -1m,
                    "bad",
                    0L,
                    0,
                    "x\0"
                ),
                "IdempotencyKey"
            ),
            "PackageId-empty" => (
                new RecordInventoryWasteCommand("k-1", Guid.Empty, -1m, "bad", 0L, 0, "x\0"),
                "PackageId"
            ),
            "Unit-empty" => (
                new RecordInventoryWasteCommand("k-1", packageId, -1m, "  ", 0L, 0, "x\0"),
                "Unit"
            ),
            "Unit-unknown" => (
                new RecordInventoryWasteCommand("k-1", packageId, -1m, "stone", 0L, 0, "x\0"),
                "Unit"
            ),
            "Amount-zero" => (
                new RecordInventoryWasteCommand("k-1", packageId, 0m, "g", 0L, 0, "x\0"),
                "Amount"
            ),
            "Amount-negative" => (
                new RecordInventoryWasteCommand("k-1", packageId, -0.01m, "g", 0L, 0, "x\0"),
                "Amount"
            ),
            "Amount-fractional-each" => (
                new RecordInventoryWasteCommand("k-1", packageId, 1.5m, "each", 0L, 0, "x\0"),
                "Amount"
            ),
            "Amount-underflow-g" => (
                new RecordInventoryWasteCommand("k-1", packageId, 0.0000004m, "g", 0L, 0, "x\0"),
                "Amount"
            ),
            "Amount-underflow-kg" => (
                new RecordInventoryWasteCommand(
                    "k-1",
                    packageId,
                    0.0000000004m,
                    "kg",
                    0L,
                    0,
                    "x\0"
                ),
                "Amount"
            ),
            "Amount-overflow" => (
                new RecordInventoryWasteCommand(
                    "k-1",
                    packageId,
                    decimal.MaxValue,
                    "kg",
                    0L,
                    0,
                    "x\0"
                ),
                "Amount"
            ),
            "Amount-exceeds-scale" => (
                new RecordInventoryWasteCommand(
                    "k-1",
                    packageId,
                    1_000_000_000.000001m,
                    "kg",
                    0L,
                    0,
                    "x\0"
                ),
                "Amount"
            ),
            "ExpectedConcurrencyVersion-zero" => (
                new RecordInventoryWasteCommand("k-1", packageId, 30m, "g", 0L, 0, "x\0"),
                "ExpectedConcurrencyVersion"
            ),
            "ExpectedConcurrencyVersion-negative" => (
                new RecordInventoryWasteCommand("k-1", packageId, 30m, "g", -2L, 0, "x\0"),
                "ExpectedConcurrencyVersion"
            ),
            "Intent-default" => (
                new RecordInventoryWasteCommand("k-1", packageId, 30m, "g", 1L, 0, "x\0"),
                "Intent"
            ),
            "Intent-undefined" => (
                new RecordInventoryWasteCommand(
                    "k-1",
                    packageId,
                    30m,
                    "g",
                    1L,
                    (InventoryWasteIntent)99,
                    "x\0"
                ),
                "Intent"
            ),
            "Reason-null" => (
                new RecordInventoryWasteCommand(
                    "k-1",
                    packageId,
                    30m,
                    "g",
                    1L,
                    InventoryWasteIntent.Requested,
                    null!
                ),
                "Reason"
            ),
            "Reason-empty" => (
                new RecordInventoryWasteCommand(
                    "k-1",
                    packageId,
                    30m,
                    "g",
                    1L,
                    InventoryWasteIntent.Requested,
                    ""
                ),
                "Reason"
            ),
            "Reason-whitespace" => (
                new RecordInventoryWasteCommand(
                    "k-1",
                    packageId,
                    30m,
                    "g",
                    1L,
                    InventoryWasteIntent.Requested,
                    "   "
                ),
                "Reason"
            ),
            "Reason-nul" => (
                new RecordInventoryWasteCommand(
                    "k-1",
                    packageId,
                    30m,
                    "g",
                    1L,
                    InventoryWasteIntent.Requested,
                    "Spoiled\0hops"
                ),
                "Reason"
            ),
            "Reason-whitespace-nul" => (
                new RecordInventoryWasteCommand(
                    "k-1",
                    packageId,
                    30m,
                    "g",
                    1L,
                    InventoryWasteIntent.AlreadyDiscarded,
                    " \0 "
                ),
                "Reason"
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var result = await commands.RecordWasteAsync(command!);

        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, expectedField),
            result.Error
        );
        Assert.Empty(repository.Calls);
    }

    [Theory]
    [InlineData(0.030, "kg", "30", "g")]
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
    public async Task Unit_conversions_and_rounding_match_receipt_parity(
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
        var expectedAmount = decimal.Parse(expectedAmountText, CultureInfo.InvariantCulture);
        var repository = new Repository();
        var commands = Create(repository, ownerId);

        var result = await commands.RecordWasteAsync(
            new RecordInventoryWasteCommand(
                "  key-1  ",
                packageId,
                inputAmount,
                inputUnit,
                2L,
                InventoryWasteIntent.Requested,
                "  Spoiled hop pellets  "
            )
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var call = Assert.Single(repository.Calls);
        Assert.Equal("key-1", call.Waste.IdempotencyKey);
        Assert.Equal(expectedAmount, call.Waste.Amount);
        Assert.Equal(expectedUnit, call.Waste.Unit);
    }

    [Fact]
    public async Task Key_allows_256_utf8_bytes_reason_preserves_internal_text_and_occurred_at_normalizes()
    {
        var repository = new Repository();
        var commands = Create(repository, ownerId);
        var exact256BytesKey = new string('а', 128);
        Assert.Equal(256, Encoding.UTF8.GetByteCount(exact256BytesKey));

        var rawOccurredAt = new DateTimeOffset(
            2026,
            12,
            2,
            18,
            15,
            30,
            123,
            TimeSpan.FromHours(3)
        ).AddTicks(4567);
        var expectedOccurredAt = new DateTimeOffset(
            rawOccurredAt.ToUniversalTime().UtcTicks
                - (rawOccurredAt.ToUniversalTime().UtcTicks % 10L),
            TimeSpan.Zero
        );

        var first = await commands.RecordWasteAsync(
            new RecordInventoryWasteCommand(
                $"  {exact256BytesKey}  ",
                packageId,
                30m,
                "g",
                1L,
                InventoryWasteIntent.AlreadyDiscarded,
                "  Dropped   Jar #2 — oxidized!  ",
                rawOccurredAt
            )
        );
        var second = await commands.RecordWasteAsync(
            new RecordInventoryWasteCommand(
                "key-null-occurred",
                packageId,
                30m,
                "g",
                1L,
                InventoryWasteIntent.Requested,
                "  Mold found  ",
                null
            )
        );

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(2, repository.Calls.Count);

        var firstPrepared = repository.Calls[0].Waste;
        Assert.Equal(exact256BytesKey, firstPrepared.IdempotencyKey);
        Assert.Equal(InventoryWasteIntent.AlreadyDiscarded, firstPrepared.Intent);
        Assert.Equal("Dropped   Jar #2 — oxidized!", firstPrepared.Reason);
        Assert.Equal(expectedOccurredAt, firstPrepared.OccurredAt);
        Assert.Equal(TimeSpan.Zero, firstPrepared.OccurredAt!.Value.Offset);
        Assert.Equal(0L, firstPrepared.OccurredAt.Value.UtcTicks % 10L);

        var secondPrepared = repository.Calls[1].Waste;
        Assert.Equal(InventoryWasteIntent.Requested, secondPrepared.Intent);
        Assert.Equal("Mold found", secondPrepared.Reason);
        Assert.Null(secondPrepared.OccurredAt);
    }

    [Fact]
    public async Task Request_hash_is_deterministic_across_equivalents_and_distinguishes_intent_and_fields()
    {
        var repository = new Repository();
        var commands = Create(repository, ownerId);
        var occurredUtc = new DateTimeOffset(2026, 12, 2, 12, 0, 0, 500, TimeSpan.Zero);
        var occurredPlusThree = occurredUtc.ToOffset(TimeSpan.FromHours(3)).AddTicks(9);

        await commands.RecordWasteAsync(
            new RecordInventoryWasteCommand(
                "key-a",
                packageId,
                30m,
                "g",
                1L,
                InventoryWasteIntent.AlreadyDiscarded,
                "Spoiled hop",
                occurredUtc
            )
        );
        await commands.RecordWasteAsync(
            new RecordInventoryWasteCommand(
                "key-b",
                packageId,
                0.030m,
                "KG",
                1L,
                InventoryWasteIntent.AlreadyDiscarded,
                "  Spoiled hop  ",
                occurredPlusThree
            )
        );
        await commands.RecordWasteAsync(
            new RecordInventoryWasteCommand(
                "key-c",
                packageId,
                30m,
                "g",
                1L,
                InventoryWasteIntent.Requested,
                "Spoiled hop",
                occurredUtc
            )
        );
        await commands.RecordWasteAsync(
            new RecordInventoryWasteCommand(
                "key-d",
                otherPackageId,
                30m,
                "g",
                1L,
                InventoryWasteIntent.AlreadyDiscarded,
                "Spoiled hop",
                occurredUtc
            )
        );
        await commands.RecordWasteAsync(
            new RecordInventoryWasteCommand(
                "key-e",
                packageId,
                31m,
                "g",
                1L,
                InventoryWasteIntent.AlreadyDiscarded,
                "Spoiled hop",
                occurredUtc
            )
        );
        await commands.RecordWasteAsync(
            new RecordInventoryWasteCommand(
                "key-f",
                packageId,
                30m,
                "ml",
                1L,
                InventoryWasteIntent.AlreadyDiscarded,
                "Spoiled hop",
                occurredUtc
            )
        );
        await commands.RecordWasteAsync(
            new RecordInventoryWasteCommand(
                "key-g",
                packageId,
                30m,
                "g",
                2L,
                InventoryWasteIntent.AlreadyDiscarded,
                "Spoiled hop",
                occurredUtc
            )
        );
        await commands.RecordWasteAsync(
            new RecordInventoryWasteCommand(
                "key-h",
                packageId,
                30m,
                "g",
                1L,
                InventoryWasteIntent.AlreadyDiscarded,
                "spoiled hop",
                occurredUtc
            )
        );
        await commands.RecordWasteAsync(
            new RecordInventoryWasteCommand(
                "key-i",
                packageId,
                30m,
                "g",
                1L,
                InventoryWasteIntent.AlreadyDiscarded,
                "Spoiled hop",
                null
            )
        );
        await commands.RecordWasteAsync(
            new RecordInventoryWasteCommand(
                "key-j",
                packageId,
                30m,
                "g",
                1L,
                InventoryWasteIntent.AlreadyDiscarded,
                "Spoiled hop",
                occurredUtc.AddTicks(10)
            )
        );

        Assert.Equal(10, repository.Calls.Count);
        var h0 = repository.Calls[0].Waste.RequestHash;
        var h1 = repository.Calls[1].Waste.RequestHash;

        Assert.Matches("^[0-9a-f]{64}$", h0);
        Assert.Equal(h0, h1);
        for (var i = 2; i < repository.Calls.Count; i++)
        {
            Assert.NotEqual(h0, repository.Calls[i].Waste.RequestHash);
        }
    }

    [Fact]
    public async Task Valid_command_forwards_owner_token_returns_all_statuses_errors_and_exceptions()
    {
        var committedResult = CommandResult<RecordInventoryWasteResult>.Success(
            new RecordInventoryWasteResult(
                RecordInventoryWasteStatus.Committed,
                Guid.NewGuid(),
                packageId,
                Guid.NewGuid(),
                100m,
                50m,
                50m,
                -50m,
                "g",
                2L,
                new DateTimeOffset(2026, 12, 2, 16, 0, 0, TimeSpan.Zero),
                false,
                null,
                [
                    new InventoryBalanceShortfall(
                        InventoryBalanceShortfallScope.Package,
                        10m,
                        [brewPlanId]
                    ),
                ]
            )
        );
        var confirmationResult = CommandResult<RecordInventoryWasteResult>.Success(
            new RecordInventoryWasteResult(
                RecordInventoryWasteStatus.ConfirmationRequired,
                null,
                packageId,
                null,
                100m,
                50m,
                null,
                null,
                "g",
                1L,
                null,
                false,
                null,
                [
                    new InventoryBalanceShortfall(
                        InventoryBalanceShortfallScope.Package,
                        10m,
                        [brewPlanId]
                    ),
                ]
            )
        );
        var insufficientResult = CommandResult<RecordInventoryWasteResult>.Success(
            new RecordInventoryWasteResult(
                RecordInventoryWasteStatus.InsufficientPhysicalStock,
                null,
                packageId,
                null,
                100m,
                110m,
                null,
                null,
                "g",
                1L,
                null,
                false,
                10m,
                []
            )
        );

        var repository = new Repository { Result = committedResult };
        var commands = Create(repository, ownerId);
        using var source = new CancellationTokenSource();

        var success = await commands.RecordWasteAsync(
            new RecordInventoryWasteCommand(
                "k-ok",
                packageId,
                50m,
                "g",
                1L,
                InventoryWasteIntent.AlreadyDiscarded,
                "Discarded spoiled hops"
            ),
            source.Token
        );

        Assert.Same(committedResult, success);
        var call = Assert.Single(repository.Calls);
        Assert.Equal(ownerId, call.OwnerId);
        Assert.Equal(source.Token, call.Token);

        Assert.Same(
            confirmationResult,
            await Create(new Repository { Result = confirmationResult }, ownerId)
                .RecordWasteAsync(
                    new RecordInventoryWasteCommand(
                        "k-confirm",
                        packageId,
                        50m,
                        "g",
                        1L,
                        InventoryWasteIntent.Requested,
                        "Check disposal"
                    )
                )
        );

        Assert.Same(
            insufficientResult,
            await Create(new Repository { Result = insufficientResult }, ownerId)
                .RecordWasteAsync(
                    new RecordInventoryWasteCommand(
                        "k-insuff",
                        packageId,
                        110m,
                        "g",
                        1L,
                        InventoryWasteIntent.Requested,
                        "Check disposal"
                    )
                )
        );

        foreach (
            var error in new[]
            {
                new CommandError(CommandFailureKind.NotFound, "PackageId"),
                new CommandError(CommandFailureKind.Conflict, "PackageId"),
                new CommandError(CommandFailureKind.InvalidRequest, "Unit"),
                new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion"),
                new CommandError(CommandFailureKind.Conflict, "IdempotencyKey"),
                new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"),
            }
        )
        {
            var expected = CommandResult<RecordInventoryWasteResult>.Failure(error);
            var actual = await Create(new Repository { Result = expected }, ownerId)
                .RecordWasteAsync(
                    new RecordInventoryWasteCommand(
                        "k-err",
                        packageId,
                        30m,
                        "g",
                        1L,
                        InventoryWasteIntent.Requested,
                        "Spoiled"
                    )
                );
            Assert.Same(expected, actual);
        }

        var throwingRepo = new Repository
        {
            ExceptionToThrow = new CommitOutcomeUnknownException(new IOException("drop")),
        };
        await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            Create(throwingRepo, ownerId)
                .RecordWasteAsync(
                    new RecordInventoryWasteCommand(
                        "k-unk",
                        packageId,
                        30m,
                        "g",
                        1L,
                        InventoryWasteIntent.AlreadyDiscarded,
                        "Spoiled"
                    )
                )
        );
    }

    private static InventoryWasteCommands Create(
        Repository repository,
        Guid userId,
        bool canMutateDomain = true
    ) => new(repository, new CommandAccessService(new Actor(userId, canMutateDomain)));

    private sealed class Actor(Guid userId, bool canMutateDomain = true) : IApplicationActorContext
    {
        public Guid UserId => userId;

        public bool CanMutateDomain => canMutateDomain;
    }

    private sealed class Repository : IInventoryWasteRepository
    {
        public List<(
            Guid OwnerId,
            PreparedInventoryWaste Waste,
            CancellationToken Token
        )> Calls { get; } = [];

        public CommandResult<RecordInventoryWasteResult> Result { get; init; } =
            CommandResult<RecordInventoryWasteResult>.Success(
                new RecordInventoryWasteResult(
                    RecordInventoryWasteStatus.Committed,
                    Guid.NewGuid(),
                    packageId,
                    Guid.NewGuid(),
                    100m,
                    30m,
                    70m,
                    -30m,
                    "g",
                    2L,
                    new DateTimeOffset(2026, 12, 2, 16, 0, 0, TimeSpan.Zero),
                    false,
                    null,
                    []
                )
            );

        public Exception? ExceptionToThrow { get; init; }

        public Task<CommandResult<RecordInventoryWasteResult>> RecordWasteAsync(
            Guid ownerId,
            PreparedInventoryWaste waste,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls.Add((ownerId, waste, cancellationToken));
            if (this.ExceptionToThrow is not null)
            {
                throw this.ExceptionToThrow;
            }

            return Task.FromResult(this.Result);
        }
    }
}
