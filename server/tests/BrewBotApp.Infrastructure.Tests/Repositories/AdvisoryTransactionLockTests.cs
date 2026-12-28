using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class AdvisoryTransactionLockTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly DateTimeOffset fixedNow = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
    private const string idempotencyKey = "idem-lock-test-001";

    private static long ComputeKey(string scopeKey)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(scopeKey));
        return BinaryPrimitives.ReadInt64BigEndian(hash);
    }

    public static TheoryData<string> AllAcquisitionMethods() =>
        [
            "Account",
            "BrewPlan",
            "BrewSession",
            "Equipment",
            "InventoryIdempotency",
            "InventoryStock",
            "Recipe",
            "WaterProfile",
        ];

    private static Task InvokeLockAsync(
        string methodKey,
        BrewBotDbContext db,
        Guid owner,
        CancellationToken ct
    ) =>
        methodKey switch
        {
            "Account" => AccountWriteLocks.AcquireOwnerAccountLockAsync(db, owner, ct),
            "BrewPlan" => BrewPlanWriteLocks.AcquireOwnerPlanLockAsync(db, owner, ct),
            "BrewSession" => BrewSessionWriteLocks.AcquireOwnerSessionLockAsync(db, owner, ct),
            "Equipment" => EquipmentWriteLocks.AcquireOwnerEquipmentLockAsync(db, owner, ct),
            "InventoryIdempotency" => InventoryWriteLocks.AcquireIdempotencyLockAsync(
                db,
                owner,
                idempotencyKey,
                ct
            ),
            "InventoryStock" => InventoryWriteLocks.AcquireOwnerStockLockAsync(db, owner, ct),
            "Recipe" => RecipeWriteLocks.AcquireOwnerRecipeLockAsync(db, owner, ct),
            "WaterProfile" => WaterWriteLocks.AcquireOwnerWaterProfileLockAsync(db, owner, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(methodKey), methodKey, null),
        };

    private static long ExpectedLockKey(string methodKey, Guid owner) =>
        methodKey switch
        {
            "Account" => ComputeKey($"brewbot:account:v1:{owner:N}"),
            "BrewPlan" => ComputeKey($"brewbot:brew-plan:v1:{owner:N}"),
            "BrewSession" => BrewSessionWriteLocks.ComputeOwnerSessionLockKey(owner),
            "Equipment" => ComputeKey($"brewbot:equipment:v1:{owner:N}"),
            "InventoryIdempotency" => InventoryWriteLocks.ComputeIdempotencyLockKey(
                owner,
                idempotencyKey
            ),
            "InventoryStock" => InventoryWriteLocks.ComputeOwnerStockLockKey(owner),
            "Recipe" => ComputeKey($"brewbot:recipe:v1:{owner:N}"),
            "WaterProfile" => ComputeKey($"brewbot:water-profile:v1:{owner:N}"),
            _ => throw new ArgumentOutOfRangeException(nameof(methodKey), methodKey, null),
        };

    [Theory]
    [MemberData(nameof(AllAcquisitionMethods))]
    public async Task Acquire_without_active_EF_transaction_fails_before_command_execution_or_connection_open(
        string methodKey
    )
    {
        var (db, connection, interceptor) = OfflineAdvisoryLockTestFixture.CreateContext(fixedNow);
        await using (db)
        {
            Assert.Null(db.Database.CurrentTransaction);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                InvokeLockAsync(methodKey, db, ownerId, CancellationToken.None)
            );

            Assert.Contains("transaction", ex.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, connection.OpenCount);
            Assert.Equal(0, connection.BeginTransactionCount);
            Assert.Empty(interceptor.Commands);
            Assert.Null(db.Database.CurrentTransaction);
        }
    }

    [Theory]
    [MemberData(nameof(AllAcquisitionMethods))]
    public async Task Acquire_with_active_transaction_only_on_another_context_still_fails_before_execution(
        string methodKey
    )
    {
        var (db, connection, interceptor) = OfflineAdvisoryLockTestFixture.CreateContext(fixedNow);
        var (otherDb, otherConnection, otherInterceptor) =
            OfflineAdvisoryLockTestFixture.CreateContext(fixedNow);

        await using (db)
        await using (otherDb)
        {
            using var otherTx = OfflineAdvisoryLockTestFixture.AttachExternalTransaction(
                otherDb,
                otherConnection
            );
            var otherCurrentTx = otherDb.Database.CurrentTransaction;
            Assert.NotNull(otherCurrentTx);
            Assert.Null(db.Database.CurrentTransaction);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                InvokeLockAsync(methodKey, db, ownerId, CancellationToken.None)
            );

            Assert.Contains("transaction", ex.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, connection.OpenCount);
            Assert.Empty(interceptor.Commands);
            Assert.Empty(otherInterceptor.Commands);
            Assert.Same(otherCurrentTx, otherDb.Database.CurrentTransaction);
            Assert.Equal(0, otherTx.CommitCount);
            Assert.Equal(0, otherTx.RollbackCount);
        }
    }

    [Theory]
    [MemberData(nameof(AllAcquisitionMethods))]
    public async Task Acquire_with_active_EF_transaction_on_same_context_executes_parameterized_sql_and_leaves_ownership_with_caller(
        string methodKey
    )
    {
        var (db, connection, interceptor) = OfflineAdvisoryLockTestFixture.CreateContext(fixedNow);
        using var cts = new CancellationTokenSource();

        await using (db)
        {
            using var tx = OfflineAdvisoryLockTestFixture.AttachExternalTransaction(db, connection);
            var currentTx = db.Database.CurrentTransaction;
            Assert.NotNull(currentTx);

            await InvokeLockAsync(methodKey, db, ownerId, cts.Token);

            var command = Assert.Single(interceptor.Commands);
            Assert.Contains("pg_catalog.pg_advisory_xact_lock", command.CommandText);
            Assert.Contains("@p0", command.CommandText);
            Assert.Equal(ExpectedLockKey(methodKey, ownerId), command.LockKey);
            Assert.Equal(cts.Token, command.CancellationToken);

            // Transaction ownership remains with caller.
            Assert.Same(currentTx, db.Database.CurrentTransaction);
            Assert.Equal(0, tx.CommitCount);
            Assert.Equal(0, tx.RollbackCount);
            Assert.Equal(0, tx.DisposeCount);
        }
    }

    [Theory]
    [MemberData(nameof(AllAcquisitionMethods))]
    public async Task Acquire_with_active_EF_transaction_propagates_cancellation_token(
        string methodKey
    )
    {
        var (db, connection, interceptor) = OfflineAdvisoryLockTestFixture.CreateContext(fixedNow);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await using (db)
        {
            using var tx = OfflineAdvisoryLockTestFixture.AttachExternalTransaction(db, connection);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                InvokeLockAsync(methodKey, db, ownerId, cts.Token)
            );

            Assert.Empty(interceptor.Commands);
            Assert.Equal(0, tx.CommitCount);
            Assert.Equal(0, tx.RollbackCount);
        }
    }

    [Theory]
    [MemberData(nameof(AllAcquisitionMethods))]
    public async Task Acquire_with_null_context_throws_ArgumentNullException(string methodKey)
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            InvokeLockAsync(methodKey, null!, ownerId, CancellationToken.None)
        );
    }

    [Theory]
    [InlineData("Account")]
    [InlineData("BrewPlan")]
    [InlineData("BrewSession")]
    [InlineData("Equipment")]
    [InlineData("Recipe")]
    [InlineData("WaterProfile")]
    public async Task Owner_validated_locks_keep_empty_owner_validation_even_without_transaction(
        string methodKey
    )
    {
        var (db, connection, interceptor) = OfflineAdvisoryLockTestFixture.CreateContext(fixedNow);
        await using (db)
        {
            await Assert.ThrowsAsync<ArgumentException>(() =>
                InvokeLockAsync(methodKey, db, Guid.Empty, CancellationToken.None)
            );

            Assert.Equal(0, connection.OpenCount);
            Assert.Empty(interceptor.Commands);
        }
    }
}
