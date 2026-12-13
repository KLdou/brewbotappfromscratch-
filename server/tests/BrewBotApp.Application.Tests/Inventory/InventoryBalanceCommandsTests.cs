using System.Globalization;
using System.Text;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Balances;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Persistence;

namespace BrewBotApp.Application.Tests.Inventory;

public sealed class InventoryBalanceCommandsTests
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
            commands.CorrectPackageBalanceAsync(null!, source.Token)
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
            (await commands.CorrectPackageBalanceAsync(null!)).Error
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
            (await commands.CorrectPackageBalanceAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.AuthenticationRequired),
            (
                await commands.CorrectPackageBalanceAsync(
                    new CorrectInventoryPackageBalanceCommand(
                        "",
                        Guid.Empty,
                        -5m,
                        "invalid",
                        0L,
                        "bad\0"
                    )
                )
            ).Error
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
    [InlineData("RemainingAmount-negative")]
    [InlineData("RemainingAmount-fractional-each")]
    [InlineData("RemainingAmount-underflow-g")]
    [InlineData("RemainingAmount-underflow-kg")]
    [InlineData("RemainingAmount-overflow")]
    [InlineData("RemainingAmount-exceeds-scale")]
    [InlineData("ExpectedConcurrencyVersion-zero")]
    [InlineData("ExpectedConcurrencyVersion-negative")]
    [InlineData("Reason-nul")]
    [InlineData("Reason-whitespace-nul")]
    public async Task Validation_enforces_exact_precedence_and_field_names(string scenario)
    {
        var repository = new Repository();
        var commands = Create(repository, ownerId);

        (CorrectInventoryPackageBalanceCommand? command, string expectedField) = scenario switch
        {
            "command" => (null, "command"),
            "IdempotencyKey-empty" => (
                new CorrectInventoryPackageBalanceCommand("   ", Guid.Empty, -1m, "bad", 0L, "x\0"),
                "IdempotencyKey"
            ),
            "IdempotencyKey-nul" => (
                new CorrectInventoryPackageBalanceCommand(
                    "key\0id",
                    Guid.Empty,
                    -1m,
                    "bad",
                    0L,
                    "x\0"
                ),
                "IdempotencyKey"
            ),
            "IdempotencyKey-too-long-ascii" => (
                new CorrectInventoryPackageBalanceCommand(
                    new string('k', 257),
                    Guid.Empty,
                    -1m,
                    "bad",
                    0L,
                    "x\0"
                ),
                "IdempotencyKey"
            ),
            "IdempotencyKey-too-long-utf8" => (
                new CorrectInventoryPackageBalanceCommand(
                    new string('ж', 129),
                    Guid.Empty,
                    -1m,
                    "bad",
                    0L,
                    "x\0"
                ),
                "IdempotencyKey"
            ),
            "PackageId-empty" => (
                new CorrectInventoryPackageBalanceCommand("k-1", Guid.Empty, -1m, "bad", 0L, "x\0"),
                "PackageId"
            ),
            "Unit-empty" => (
                new CorrectInventoryPackageBalanceCommand("k-1", packageId, -1m, "  ", 0L, "x\0"),
                "Unit"
            ),
            "Unit-unknown" => (
                new CorrectInventoryPackageBalanceCommand(
                    "k-1",
                    packageId,
                    -1m,
                    "stone",
                    0L,
                    "x\0"
                ),
                "Unit"
            ),
            "RemainingAmount-negative" => (
                new CorrectInventoryPackageBalanceCommand("k-1", packageId, -0.01m, "g", 0L, "x\0"),
                "RemainingAmount"
            ),
            "RemainingAmount-fractional-each" => (
                new CorrectInventoryPackageBalanceCommand(
                    "k-1",
                    packageId,
                    1.5m,
                    "each",
                    0L,
                    "x\0"
                ),
                "RemainingAmount"
            ),
            "RemainingAmount-underflow-g" => (
                new CorrectInventoryPackageBalanceCommand(
                    "k-1",
                    packageId,
                    0.0000004m,
                    "g",
                    0L,
                    "x\0"
                ),
                "RemainingAmount"
            ),
            "RemainingAmount-underflow-kg" => (
                new CorrectInventoryPackageBalanceCommand(
                    "k-1",
                    packageId,
                    0.0000000004m,
                    "kg",
                    0L,
                    "x\0"
                ),
                "RemainingAmount"
            ),
            "RemainingAmount-overflow" => (
                new CorrectInventoryPackageBalanceCommand(
                    "k-1",
                    packageId,
                    decimal.MaxValue,
                    "kg",
                    0L,
                    "x\0"
                ),
                "RemainingAmount"
            ),
            "RemainingAmount-exceeds-scale" => (
                new CorrectInventoryPackageBalanceCommand(
                    "k-1",
                    packageId,
                    1_000_000_000.000001m,
                    "kg",
                    0L,
                    "x\0"
                ),
                "RemainingAmount"
            ),
            "ExpectedConcurrencyVersion-zero" => (
                new CorrectInventoryPackageBalanceCommand("k-1", packageId, 73m, "g", 0L, "x\0"),
                "ExpectedConcurrencyVersion"
            ),
            "ExpectedConcurrencyVersion-negative" => (
                new CorrectInventoryPackageBalanceCommand("k-1", packageId, 73m, "g", -2L, "x\0"),
                "ExpectedConcurrencyVersion"
            ),
            "Reason-nul" => (
                new CorrectInventoryPackageBalanceCommand(
                    "k-1",
                    packageId,
                    73m,
                    "g",
                    1L,
                    "Recount\0note"
                ),
                "Reason"
            ),
            "Reason-whitespace-nul" => (
                new CorrectInventoryPackageBalanceCommand("k-1", packageId, 73m, "g", 1L, " \0 "),
                "Reason"
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var result = await commands.CorrectPackageBalanceAsync(command!);

        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, expectedField),
            result.Error
        );
        Assert.Empty(repository.Calls);
    }

    [Theory]
    [InlineData("g", "g")]
    [InlineData("kg", "g")]
    [InlineData("oz", "g")]
    [InlineData("lb", "g")]
    [InlineData("ml", "ml")]
    [InlineData("l", "ml")]
    [InlineData("fl_oz", "ml")]
    [InlineData("qt", "ml")]
    [InlineData("gal", "ml")]
    [InlineData("each", "each")]
    public async Task Literal_zero_is_permitted_in_every_supported_unit(
        string inputUnit,
        string expectedCanonicalUnit
    )
    {
        var repository = new Repository();
        var commands = Create(repository, ownerId);

        var result = await commands.CorrectPackageBalanceAsync(
            new CorrectInventoryPackageBalanceCommand("key-zero", packageId, 0m, inputUnit, 1L)
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var call = Assert.Single(repository.Calls);
        Assert.Equal(0m, call.Correction.RemainingAmount);
        Assert.Equal(expectedCanonicalUnit, call.Correction.Unit);
    }

    [Theory]
    [InlineData(0.073, "kg", "73", "g")]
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

        var result = await commands.CorrectPackageBalanceAsync(
            new CorrectInventoryPackageBalanceCommand(
                "  key-1  ",
                packageId,
                inputAmount,
                inputUnit,
                2L
            )
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var call = Assert.Single(repository.Calls);
        Assert.Equal("key-1", call.Correction.IdempotencyKey);
        Assert.Equal(expectedAmount, call.Correction.RemainingAmount);
        Assert.Equal(expectedUnit, call.Correction.Unit);
    }

    [Fact]
    public async Task Key_allows_256_utf8_bytes_reason_defaults_and_occurred_at_normalizes_to_utc_microseconds()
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

        var first = await commands.CorrectPackageBalanceAsync(
            new CorrectInventoryPackageBalanceCommand(
                $"  {exact256BytesKey}  ",
                packageId,
                73m,
                "g",
                1L,
                "   ",
                rawOccurredAt
            )
        );
        var second = await commands.CorrectPackageBalanceAsync(
            new CorrectInventoryPackageBalanceCommand(
                "custom-reason",
                packageId,
                73m,
                "g",
                1L,
                "  Recounted  shelf #2  ",
                null
            )
        );

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(2, repository.Calls.Count);

        var firstPrepared = repository.Calls[0].Correction;
        Assert.Equal(exact256BytesKey, firstPrepared.IdempotencyKey);
        Assert.Equal("Manual balance correction", firstPrepared.Reason);
        Assert.Equal(expectedOccurredAt, firstPrepared.OccurredAt);
        Assert.Equal(TimeSpan.Zero, firstPrepared.OccurredAt!.Value.Offset);
        Assert.Equal(0L, firstPrepared.OccurredAt.Value.UtcTicks % 10L);

        var secondPrepared = repository.Calls[1].Correction;
        Assert.Equal("Recounted  shelf #2", secondPrepared.Reason);
        Assert.Null(secondPrepared.OccurredAt);
    }

    [Fact]
    public async Task Request_hash_is_deterministic_across_equivalents_and_sensitive_to_intent_only()
    {
        var repository = new Repository();
        var commands = Create(repository, ownerId);
        var occurredUtc = new DateTimeOffset(2026, 12, 2, 12, 0, 0, 500, TimeSpan.Zero);
        var occurredPlusThree = occurredUtc.ToOffset(TimeSpan.FromHours(3)).AddTicks(9);

        await commands.CorrectPackageBalanceAsync(
            new CorrectInventoryPackageBalanceCommand(
                "key-a",
                packageId,
                73m,
                "g",
                1L,
                null,
                occurredUtc
            )
        );
        await commands.CorrectPackageBalanceAsync(
            new CorrectInventoryPackageBalanceCommand(
                "key-b",
                packageId,
                0.073m,
                "KG",
                1L,
                "  Manual balance correction  ",
                occurredPlusThree
            )
        );
        await commands.CorrectPackageBalanceAsync(
            new CorrectInventoryPackageBalanceCommand(
                "key-c",
                otherPackageId,
                73m,
                "g",
                1L,
                null,
                occurredUtc
            )
        );
        await commands.CorrectPackageBalanceAsync(
            new CorrectInventoryPackageBalanceCommand(
                "key-d",
                packageId,
                74m,
                "g",
                1L,
                null,
                occurredUtc
            )
        );
        await commands.CorrectPackageBalanceAsync(
            new CorrectInventoryPackageBalanceCommand(
                "key-e",
                packageId,
                73m,
                "ml",
                1L,
                null,
                occurredUtc
            )
        );
        await commands.CorrectPackageBalanceAsync(
            new CorrectInventoryPackageBalanceCommand(
                "key-f",
                packageId,
                73m,
                "g",
                2L,
                null,
                occurredUtc
            )
        );
        await commands.CorrectPackageBalanceAsync(
            new CorrectInventoryPackageBalanceCommand(
                "key-g",
                packageId,
                73m,
                "g",
                1L,
                "Spilled on floor",
                occurredUtc
            )
        );
        await commands.CorrectPackageBalanceAsync(
            new CorrectInventoryPackageBalanceCommand("key-h", packageId, 73m, "g", 1L, null, null)
        );
        await commands.CorrectPackageBalanceAsync(
            new CorrectInventoryPackageBalanceCommand(
                "key-i",
                packageId,
                73m,
                "g",
                1L,
                null,
                occurredUtc.AddTicks(10)
            )
        );

        Assert.Equal(9, repository.Calls.Count);
        var h0 = repository.Calls[0].Correction.RequestHash;
        var h1 = repository.Calls[1].Correction.RequestHash;

        Assert.Matches("^[0-9a-f]{64}$", h0);
        Assert.Equal(h0, h1);
        for (var i = 2; i < repository.Calls.Count; i++)
        {
            Assert.NotEqual(h0, repository.Calls[i].Correction.RequestHash);
        }
    }

    [Fact]
    public async Task Valid_command_forwards_owner_token_returns_shortfall_and_preserves_errors_and_exceptions()
    {
        var expectedSuccess = CommandResult<CorrectInventoryPackageBalanceResult>.Success(
            new CorrectInventoryPackageBalanceResult(
                Guid.NewGuid(),
                packageId,
                Guid.NewGuid(),
                173m,
                73m,
                -100m,
                "g",
                2L,
                new DateTimeOffset(2026, 12, 2, 16, 0, 0, TimeSpan.Zero),
                false,
                [
                    new InventoryBalanceShortfall(
                        InventoryBalanceShortfallScope.Package,
                        27m,
                        [brewPlanId]
                    ),
                ]
            )
        );
        var repository = new Repository { Result = expectedSuccess };
        var commands = Create(repository, ownerId);
        using var source = new CancellationTokenSource();

        var success = await commands.CorrectPackageBalanceAsync(
            new CorrectInventoryPackageBalanceCommand("k-ok", packageId, 73m, "g", 1L),
            source.Token
        );

        Assert.Same(expectedSuccess, success);
        var call = Assert.Single(repository.Calls);
        Assert.Equal(ownerId, call.OwnerId);
        Assert.Equal(source.Token, call.Token);
        var shortfall = Assert.Single(success.Value!.Shortfalls);
        Assert.Equal(InventoryBalanceShortfallScope.Package, shortfall.Scope);
        Assert.Equal(27m, shortfall.MissingAmount);
        Assert.Equal([brewPlanId], shortfall.BrewPlanIds);

        foreach (
            var error in new[]
            {
                new CommandError(CommandFailureKind.NotFound, "PackageId"),
                new CommandError(CommandFailureKind.Conflict, "PackageId"),
                new CommandError(CommandFailureKind.InvalidRequest, "Unit"),
                new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion"),
                new CommandError(CommandFailureKind.InvalidRequest, "RemainingAmount"),
                new CommandError(CommandFailureKind.Conflict, "IdempotencyKey"),
                new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"),
            }
        )
        {
            var expected = CommandResult<CorrectInventoryPackageBalanceResult>.Failure(error);
            var failingRepo = new Repository { Result = expected };
            var actual = await Create(failingRepo, ownerId)
                .CorrectPackageBalanceAsync(
                    new CorrectInventoryPackageBalanceCommand("k-err", packageId, 73m, "g", 1L)
                );
            Assert.Same(expected, actual);
        }

        var throwingRepo = new Repository
        {
            ExceptionToThrow = new CommitOutcomeUnknownException(new IOException("drop")),
        };
        await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            Create(throwingRepo, ownerId)
                .CorrectPackageBalanceAsync(
                    new CorrectInventoryPackageBalanceCommand("k-unk", packageId, 73m, "g", 1L)
                )
        );
    }

    private static InventoryBalanceCommands Create(
        Repository repository,
        Guid userId,
        bool canMutateDomain = true
    ) => new(repository, new CommandAccessService(new Actor(userId, canMutateDomain)));

    private sealed class Actor(Guid userId, bool canMutateDomain = true) : IApplicationActorContext
    {
        public Guid UserId => userId;

        public bool CanMutateDomain => canMutateDomain;
    }

    private sealed class Repository : IInventoryBalanceRepository
    {
        public List<(
            Guid OwnerId,
            PreparedInventoryBalanceCorrection Correction,
            CancellationToken Token
        )> Calls { get; } = [];

        public CommandResult<CorrectInventoryPackageBalanceResult> Result { get; init; } =
            CommandResult<CorrectInventoryPackageBalanceResult>.Success(
                new CorrectInventoryPackageBalanceResult(
                    Guid.NewGuid(),
                    packageId,
                    Guid.NewGuid(),
                    173m,
                    73m,
                    -100m,
                    "g",
                    2L,
                    new DateTimeOffset(2026, 12, 2, 16, 0, 0, TimeSpan.Zero),
                    false,
                    []
                )
            );

        public Exception? ExceptionToThrow { get; init; }

        public Task<CommandResult<CorrectInventoryPackageBalanceResult>> CorrectPackageBalanceAsync(
            Guid ownerId,
            PreparedInventoryBalanceCorrection correction,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls.Add((ownerId, correction, cancellationToken));
            if (this.ExceptionToThrow is not null)
            {
                throw this.ExceptionToThrow;
            }

            return Task.FromResult(this.Result);
        }
    }
}
