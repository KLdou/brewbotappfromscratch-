using System.Text;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Mapping;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Persistence;

namespace BrewBotApp.Application.Tests.Inventory;

public sealed class InventoryMappingCommandsTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid packageId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid otherPackageId = Guid.Parse(
        "cccccccc-cccc-cccc-cccc-cccccccccccc"
    );
    private static readonly Guid canonicalId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
    private static readonly Guid otherCanonicalId = Guid.Parse(
        "eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee"
    );

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new InventoryMappingCommands(null!, new CommandAccessService(new Actor(ownerId)))
        );
        Assert.Throws<ArgumentNullException>(() =>
            new InventoryMappingCommands(new Repository(), null!)
        );
    }

    [Fact]
    public async Task Cancellation_precedes_authentication_and_validation()
    {
        var repository = new Repository();
        var commands = Create(repository, Guid.Empty);
        using var source = new CancellationTokenSource();
        source.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            commands.MapPackageToCanonicalAsync(null!, source.Token)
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
            (await commands.MapPackageToCanonicalAsync(null!)).Error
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
            (await commands.MapPackageToCanonicalAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.AuthenticationRequired),
            (
                await commands.MapPackageToCanonicalAsync(
                    new MapInventoryPackageCanonicalCommand("", Guid.Empty, Guid.Empty, 0L)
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
    [InlineData("CanonicalIngredientId-empty")]
    [InlineData("ExpectedConcurrencyVersion-zero")]
    [InlineData("ExpectedConcurrencyVersion-negative")]
    public async Task Validation_enforces_exact_precedence_and_field_names(string scenario)
    {
        var repository = new Repository();
        var commands = Create(repository, ownerId);

        (MapInventoryPackageCanonicalCommand? command, string expectedField) = scenario switch
        {
            "command" => (null, "command"),
            "IdempotencyKey-empty" => (
                new MapInventoryPackageCanonicalCommand("   ", Guid.Empty, Guid.Empty, 0L),
                "IdempotencyKey"
            ),
            "IdempotencyKey-nul" => (
                new MapInventoryPackageCanonicalCommand("key\0id", Guid.Empty, Guid.Empty, 0L),
                "IdempotencyKey"
            ),
            "IdempotencyKey-too-long-ascii" => (
                new MapInventoryPackageCanonicalCommand(
                    new string('k', 257),
                    Guid.Empty,
                    Guid.Empty,
                    0L
                ),
                "IdempotencyKey"
            ),
            "IdempotencyKey-too-long-utf8" => (
                new MapInventoryPackageCanonicalCommand(
                    new string('ж', 129),
                    Guid.Empty,
                    Guid.Empty,
                    0L
                ),
                "IdempotencyKey"
            ),
            "PackageId-empty" => (
                new MapInventoryPackageCanonicalCommand("k-1", Guid.Empty, Guid.Empty, 0L),
                "PackageId"
            ),
            "CanonicalIngredientId-empty" => (
                new MapInventoryPackageCanonicalCommand("k-1", packageId, Guid.Empty, 0L),
                "CanonicalIngredientId"
            ),
            "ExpectedConcurrencyVersion-zero" => (
                new MapInventoryPackageCanonicalCommand("k-1", packageId, canonicalId, 0L),
                "ExpectedConcurrencyVersion"
            ),
            "ExpectedConcurrencyVersion-negative" => (
                new MapInventoryPackageCanonicalCommand("k-1", packageId, canonicalId, -3L),
                "ExpectedConcurrencyVersion"
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var result = await commands.MapPackageToCanonicalAsync(command!);

        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, expectedField),
            result.Error
        );
        Assert.Empty(repository.Calls);
    }

    [Fact]
    public async Task Key_allows_256_utf8_bytes_and_request_hash_distinguishes_all_fields()
    {
        var repository = new Repository();
        var commands = Create(repository, ownerId);
        var exact256BytesKey = new string('а', 128);
        Assert.Equal(256, Encoding.UTF8.GetByteCount(exact256BytesKey));

        Assert.True(
            (
                await commands.MapPackageToCanonicalAsync(
                    new MapInventoryPackageCanonicalCommand(
                        $"  {exact256BytesKey}  ",
                        packageId,
                        canonicalId,
                        1L
                    )
                )
            ).IsSuccess
        );
        Assert.True(
            (
                await commands.MapPackageToCanonicalAsync(
                    new MapInventoryPackageCanonicalCommand("other-key", packageId, canonicalId, 1L)
                )
            ).IsSuccess
        );
        Assert.True(
            (
                await commands.MapPackageToCanonicalAsync(
                    new MapInventoryPackageCanonicalCommand(
                        "diff-pkg",
                        otherPackageId,
                        canonicalId,
                        1L
                    )
                )
            ).IsSuccess
        );
        Assert.True(
            (
                await commands.MapPackageToCanonicalAsync(
                    new MapInventoryPackageCanonicalCommand(
                        "diff-canon",
                        packageId,
                        otherCanonicalId,
                        1L
                    )
                )
            ).IsSuccess
        );
        Assert.True(
            (
                await commands.MapPackageToCanonicalAsync(
                    new MapInventoryPackageCanonicalCommand("diff-ver", packageId, canonicalId, 2L)
                )
            ).IsSuccess
        );

        Assert.Equal(5, repository.Calls.Count);
        Assert.Equal(exact256BytesKey, repository.Calls[0].Mapping.IdempotencyKey);

        var h0 = repository.Calls[0].Mapping.RequestHash;
        var h1 = repository.Calls[1].Mapping.RequestHash;

        Assert.Matches("^[0-9a-f]{64}$", h0);
        Assert.Equal(h0, h1);
        Assert.NotEqual(h0, repository.Calls[2].Mapping.RequestHash);
        Assert.NotEqual(h0, repository.Calls[3].Mapping.RequestHash);
        Assert.NotEqual(h0, repository.Calls[4].Mapping.RequestHash);
    }

    [Fact]
    public async Task Valid_command_forwards_owner_token_returns_result_errors_and_exceptions()
    {
        var committedAt = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
        var success = CommandResult<MapInventoryPackageCanonicalResult>.Success(
            new MapInventoryPackageCanonicalResult(
                Guid.NewGuid(),
                packageId,
                Guid.NewGuid(),
                null,
                null,
                canonicalId,
                "Cascade",
                "Other",
                "Hop",
                2,
                [
                    new AffectedInventoryReservation(
                        Guid.NewGuid(),
                        Guid.NewGuid(),
                        Guid.NewGuid(),
                        null,
                        50m,
                        0m,
                        50m,
                        "g"
                    ),
                ],
                2L,
                committedAt,
                false
            )
        );
        var repository = new Repository { Result = success };
        var commands = Create(repository, ownerId);
        using var source = new CancellationTokenSource();

        var actual = await commands.MapPackageToCanonicalAsync(
            new MapInventoryPackageCanonicalCommand("map-1", packageId, canonicalId, 1L),
            source.Token
        );

        Assert.Same(success, actual);
        var call = Assert.Single(repository.Calls);
        Assert.Equal(ownerId, call.OwnerId);
        Assert.Equal(source.Token, call.Token);

        foreach (
            var error in new[]
            {
                new CommandError(CommandFailureKind.NotFound, "CanonicalIngredientId"),
                new CommandError(CommandFailureKind.NotFound, "PackageId"),
                new CommandError(CommandFailureKind.Conflict, "PackageId"),
                new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion"),
                new CommandError(CommandFailureKind.Conflict, "CanonicalIngredientId"),
                new CommandError(CommandFailureKind.Conflict, "IdempotencyKey"),
                new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"),
            }
        )
        {
            var expected = CommandResult<MapInventoryPackageCanonicalResult>.Failure(error);
            var errActual = await Create(new Repository { Result = expected }, ownerId)
                .MapPackageToCanonicalAsync(
                    new MapInventoryPackageCanonicalCommand("map-err", packageId, canonicalId, 1L)
                );
            Assert.Same(expected, errActual);
        }

        var throwingRepo = new Repository
        {
            ExceptionToThrow = new CommitOutcomeUnknownException(new IOException("drop")),
        };
        await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            Create(throwingRepo, ownerId)
                .MapPackageToCanonicalAsync(
                    new MapInventoryPackageCanonicalCommand("map-unk", packageId, canonicalId, 1L)
                )
        );
    }

    private static InventoryMappingCommands Create(
        Repository repository,
        Guid userId,
        bool canMutateDomain = true
    ) => new(repository, new CommandAccessService(new Actor(userId, canMutateDomain)));

    private sealed class Actor(Guid userId, bool canMutateDomain = true) : IApplicationActorContext
    {
        public Guid UserId => userId;

        public bool CanMutateDomain => canMutateDomain;
    }

    private sealed class Repository : IInventoryMappingRepository
    {
        public List<(
            Guid OwnerId,
            PreparedInventoryPackageMapping Mapping,
            CancellationToken Token
        )> Calls { get; } = [];

        public CommandResult<MapInventoryPackageCanonicalResult> Result { get; init; } =
            CommandResult<MapInventoryPackageCanonicalResult>.Success(
                new MapInventoryPackageCanonicalResult(
                    Guid.NewGuid(),
                    packageId,
                    Guid.NewGuid(),
                    null,
                    null,
                    canonicalId,
                    "Cascade",
                    null,
                    "Hop",
                    0,
                    [],
                    2L,
                    new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero),
                    false
                )
            );

        public Exception? ExceptionToThrow { get; init; }

        public Task<CommandResult<MapInventoryPackageCanonicalResult>> MapPackageToCanonicalAsync(
            Guid ownerId,
            PreparedInventoryPackageMapping mapping,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls.Add((ownerId, mapping, cancellationToken));
            if (this.ExceptionToThrow is not null)
            {
                throw this.ExceptionToThrow;
            }

            return Task.FromResult(this.Result);
        }
    }
}
