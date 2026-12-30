using System.Globalization;
using System.Linq.Expressions;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class TelegramIdentityReadRepositoryTests
{
    private static readonly DateTimeOffset timestamp = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Constructor_rejects_null_unit_of_work()
    {
        Assert.Throws<ArgumentNullException>(() => new TelegramIdentityReadRepository(null!));
    }

    [Fact]
    public async Task Linked_active_allowed_sender_resolves_to_user_and_identity_in_one_no_tracking_query_without_writes()
    {
        var userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var identityId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        const long senderId = 123456789L;

        var uow = new TrackingTestUnitOfWork();
        SeedValidUser(uow, userId, identityId, senderId, telegramChatId: senderId);

        var repository = new TelegramIdentityReadRepository(uow);

        var resolved = await repository.ResolveAsync(senderId);

        Assert.Equal(new TelegramIdentityLink(userId, identityId), resolved);
        Assert.Equal(1, uow.QueryExecutionCount);
        Assert.Equal(0, uow.WriteOperationCount);
        Assert.All(
            uow.CapturedTableTypes,
            tableType =>
                Assert.Contains(
                    tableType,
                    new[] { typeof(UserIdentityRow), typeof(AppUserRow), typeof(TelegramAccessRow) }
                )
        );
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    [InlineData(-9876543210L)]
    [InlineData(long.MinValue)]
    public async Task Invalid_sender_numbers_short_circuit_without_querying_persistence(
        long invalidSenderId
    )
    {
        var uow = new TrackingTestUnitOfWork();
        SeedValidUser(
            uow,
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            Guid.Parse("22222222-2222-2222-2222-222222222222"),
            12345L
        );
        var repository = new TelegramIdentityReadRepository(uow);

        var resolved = await repository.ResolveAsync(invalidSenderId);

        Assert.Null(resolved);
        Assert.Equal(0, uow.GetTableCallCount);
        Assert.Equal(0, uow.QueryExecutionCount);
        Assert.Equal(0, uow.WriteOperationCount);
    }

    [Theory]
    [InlineData(5_000_000_000L)]
    [InlineData(long.MaxValue)]
    public async Task Large_64_bit_sender_ids_resolve_with_invariant_decimal_key(long largeSenderId)
    {
        var userId = Guid.Parse("11111111-1111-1111-1111-111111111112");
        var identityId = Guid.Parse("22222222-2222-2222-2222-222222222223");

        var uow = new TrackingTestUnitOfWork();
        SeedValidUser(uow, userId, identityId, largeSenderId, telegramChatId: null);
        var repository = new TelegramIdentityReadRepository(uow);

        var resolved = await repository.ResolveAsync(largeSenderId);

        Assert.Equal(new TelegramIdentityLink(userId, identityId), resolved);
        Assert.Equal(1, uow.QueryExecutionCount);
    }

    [Fact]
    public async Task Unrelated_owners_do_not_cross_resolve_or_leak()
    {
        var ownerA = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var identityA = Guid.Parse("22222222-2222-2222-2222-222222222221");
        var ownerB = Guid.Parse("11111111-1111-1111-1111-111111111112");
        var identityB = Guid.Parse("22222222-2222-2222-2222-222222222222");

        var uow = new TrackingTestUnitOfWork();
        uow.RegisterTable([CreateUser(ownerA, isAdmin: true), CreateUser(ownerB, isAdmin: false)]);
        uow.RegisterTable([
            CreateIdentity(identityA, ownerA, "Telegram", "1001", telegramChatId: 1001L),
            CreateIdentity(identityB, ownerB, "Telegram", "2002", telegramChatId: 2002L),
        ]);
        uow.RegisterTable([
            CreateAccess(1001L, allowed: false),
            CreateAccess(2002L, allowed: true, changedByUserId: ownerA),
        ]);

        var repository = new TelegramIdentityReadRepository(uow);

        Assert.Null(await repository.ResolveAsync(1001L));
        Assert.Equal(
            new TelegramIdentityLink(ownerB, identityB),
            await repository.ResolveAsync(2002L)
        );
        Assert.Null(await repository.ResolveAsync(3003L));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(999999L)]
    [InlineData(-100999999L)]
    public async Task Null_or_different_stored_chat_id_still_resolves_for_matching_sender(
        long? storedChatId
    )
    {
        var userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var identityId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        const long senderId = 555111L;

        var uow = new TrackingTestUnitOfWork();
        SeedValidUser(uow, userId, identityId, senderId, telegramChatId: storedChatId);
        var repository = new TelegramIdentityReadRepository(uow);

        var resolved = await repository.ResolveAsync(senderId);

        Assert.Equal(new TelegramIdentityLink(userId, identityId), resolved);
    }

    [Fact]
    public async Task Matching_stored_chat_id_alone_never_authorizes_different_sender()
    {
        var userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var identityId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        const long chatId = 777888L;

        var uow = new TrackingTestUnitOfWork();
        uow.RegisterTable([CreateUser(userId, isAdmin: true)]);
        uow.RegisterTable([
            CreateIdentity(identityId, userId, "Telegram", "111222", telegramChatId: chatId),
        ]);
        uow.RegisterTable([CreateAccess(chatId, allowed: true)]);

        var repository = new TelegramIdentityReadRepository(uow);

        Assert.Null(await repository.ResolveAsync(chatId));
    }

    [Theory]
    [InlineData("telegram")]
    [InlineData("TELEGRAM")]
    [InlineData("Telegram ")]
    [InlineData(" Telegram")]
    [InlineData("Email")]
    [InlineData("")]
    public async Task Wrong_or_non_exact_provider_is_rejected(string provider)
    {
        var userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var identityId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        const long senderId = 424242L;

        var uow = new TrackingTestUnitOfWork();
        uow.RegisterTable([CreateUser(userId)]);
        uow.RegisterTable([
            CreateIdentity(identityId, userId, provider, "424242", telegramChatId: senderId),
        ]);
        uow.RegisterTable([CreateAccess(senderId, allowed: true)]);

        var repository = new TelegramIdentityReadRepository(uow);

        Assert.Null(await repository.ResolveAsync(senderId));
    }

    [Theory]
    [InlineData("0424242")]
    [InlineData("+424242")]
    [InlineData(" 424242")]
    [InlineData("424242 ")]
    [InlineData("424_242")]
    [InlineData("424242.0")]
    [InlineData("424242\n")]
    [InlineData("")]
    public async Task Noncanonical_external_user_id_is_rejected(string externalUserId)
    {
        var userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var identityId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        const long senderId = 424242L;

        var uow = new TrackingTestUnitOfWork();
        uow.RegisterTable([CreateUser(userId)]);
        uow.RegisterTable([
            CreateIdentity(
                identityId,
                userId,
                "Telegram",
                externalUserId,
                telegramChatId: senderId
            ),
        ]);
        uow.RegisterTable([CreateAccess(senderId, allowed: true)]);

        var repository = new TelegramIdentityReadRepository(uow);

        Assert.Null(await repository.ResolveAsync(senderId));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Archived_identity_or_archived_user_is_rejected(
        bool archiveIdentity,
        bool archiveUser
    )
    {
        var userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var identityId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        const long senderId = 654321L;

        var uow = new TrackingTestUnitOfWork();
        uow.RegisterTable([
            CreateUser(
                userId,
                archivedAt: archiveUser ? TelegramIdentityReadRepositoryTests.timestamp : null
            ),
        ]);
        uow.RegisterTable([
            CreateIdentity(
                identityId,
                userId,
                "Telegram",
                "654321",
                archivedAt: archiveIdentity ? TelegramIdentityReadRepositoryTests.timestamp : null
            ),
        ]);
        uow.RegisterTable([CreateAccess(senderId, allowed: true)]);

        var repository = new TelegramIdentityReadRepository(uow);

        Assert.Null(await repository.ResolveAsync(senderId));
    }

    [Fact]
    public async Task Absent_revoked_unrelated_or_changed_by_allowance_is_rejected_even_for_admin()
    {
        var adminUserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var adminIdentityId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        const long adminSenderId = 888001L;
        const long otherSenderId = 888002L;

        // Absent allowlist row (even though user is admin and ChangedByUserId references admin)
        var absentUow = new TrackingTestUnitOfWork();
        absentUow.RegisterTable([CreateUser(adminUserId, isAdmin: true)]);
        absentUow.RegisterTable([
            CreateIdentity(adminIdentityId, adminUserId, "Telegram", "888001"),
        ]);
        absentUow.RegisterTable([
            CreateAccess(otherSenderId, allowed: true, changedByUserId: adminUserId),
        ]);
        Assert.Null(
            await new TelegramIdentityReadRepository(absentUow).ResolveAsync(adminSenderId)
        );

        // Revoked allowlist row
        var revokedUow = new TrackingTestUnitOfWork();
        revokedUow.RegisterTable([CreateUser(adminUserId, isAdmin: true)]);
        revokedUow.RegisterTable([
            CreateIdentity(adminIdentityId, adminUserId, "Telegram", "888001"),
        ]);
        revokedUow.RegisterTable([
            CreateAccess(adminSenderId, allowed: false, changedByUserId: adminUserId),
        ]);
        Assert.Null(
            await new TelegramIdentityReadRepository(revokedUow).ResolveAsync(adminSenderId)
        );
    }

    [Fact]
    public async Task Unlinked_records_and_empty_ids_are_rejected()
    {
        const long senderId = 314159L;

        // Allowed sender with no UserIdentityRow
        var noIdentityUow = new TrackingTestUnitOfWork();
        noIdentityUow.RegisterTable([
            CreateUser(Guid.Parse("11111111-1111-1111-1111-111111111111")),
        ]);
        noIdentityUow.RegisterTable(Array.Empty<UserIdentityRow>());
        noIdentityUow.RegisterTable([CreateAccess(senderId, allowed: true)]);
        Assert.Null(await new TelegramIdentityReadRepository(noIdentityUow).ResolveAsync(senderId));

        // Identity with no matching AppUserRow
        var noUserUow = new TrackingTestUnitOfWork();
        noUserUow.RegisterTable(Array.Empty<AppUserRow>());
        noUserUow.RegisterTable([
            CreateIdentity(
                Guid.Parse("22222222-2222-2222-2222-222222222222"),
                Guid.Parse("11111111-1111-1111-1111-111111111111"),
                "Telegram",
                "314159"
            ),
        ]);
        noUserUow.RegisterTable([CreateAccess(senderId, allowed: true)]);
        Assert.Null(await new TelegramIdentityReadRepository(noUserUow).ResolveAsync(senderId));

        // Empty UserId
        var emptyUserIdUow = new TrackingTestUnitOfWork();
        emptyUserIdUow.RegisterTable([CreateUser(Guid.Empty)]);
        emptyUserIdUow.RegisterTable([
            CreateIdentity(
                Guid.Parse("22222222-2222-2222-2222-222222222222"),
                Guid.Empty,
                "Telegram",
                "314159"
            ),
        ]);
        emptyUserIdUow.RegisterTable([CreateAccess(senderId, allowed: true)]);
        Assert.Null(
            await new TelegramIdentityReadRepository(emptyUserIdUow).ResolveAsync(senderId)
        );

        // Empty IdentityId
        var emptyIdentityIdUow = new TrackingTestUnitOfWork();
        var userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        emptyIdentityIdUow.RegisterTable([CreateUser(userId)]);
        emptyIdentityIdUow.RegisterTable([
            CreateIdentity(Guid.Empty, userId, "Telegram", "314159"),
        ]);
        emptyIdentityIdUow.RegisterTable([CreateAccess(senderId, allowed: true)]);
        Assert.Null(
            await new TelegramIdentityReadRepository(emptyIdentityIdUow).ResolveAsync(senderId)
        );
    }

    [Fact]
    public async Task Ambiguous_identities_users_or_allowlist_rows_are_rejected()
    {
        var userA = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var userB = Guid.Parse("11111111-1111-1111-1111-111111111112");
        var identityA = Guid.Parse("22222222-2222-2222-2222-222222222221");
        var identityB = Guid.Parse("22222222-2222-2222-2222-222222222222");
        const long senderId = 909090L;

        // Duplicate active identities for the same sender
        var dupIdentityUow = new TrackingTestUnitOfWork();
        dupIdentityUow.RegisterTable([CreateUser(userA), CreateUser(userB)]);
        dupIdentityUow.RegisterTable([
            CreateIdentity(identityA, userA, "Telegram", "909090"),
            CreateIdentity(identityB, userB, "Telegram", "909090"),
        ]);
        dupIdentityUow.RegisterTable([CreateAccess(senderId, allowed: true)]);
        Assert.Null(
            await new TelegramIdentityReadRepository(dupIdentityUow).ResolveAsync(senderId)
        );

        // Duplicate active AppUser rows with the same ID
        var dupUserUow = new TrackingTestUnitOfWork();
        dupUserUow.RegisterTable([CreateUser(userA), CreateUser(userA)]);
        dupUserUow.RegisterTable([CreateIdentity(identityA, userA, "Telegram", "909090")]);
        dupUserUow.RegisterTable([CreateAccess(senderId, allowed: true)]);
        Assert.Null(await new TelegramIdentityReadRepository(dupUserUow).ResolveAsync(senderId));

        // Duplicate TelegramAccess rows (both Allowed = true)
        var dupAllowUow = new TrackingTestUnitOfWork();
        dupAllowUow.RegisterTable([CreateUser(userA)]);
        dupAllowUow.RegisterTable([CreateIdentity(identityA, userA, "Telegram", "909090")]);
        dupAllowUow.RegisterTable([
            CreateAccess(senderId, allowed: true),
            CreateAccess(senderId, allowed: true),
        ]);
        Assert.Null(await new TelegramIdentityReadRepository(dupAllowUow).ResolveAsync(senderId));

        // Conflicting TelegramAccess rows (Allowed = true and Allowed = false)
        var conflictingAllowUow = new TrackingTestUnitOfWork();
        conflictingAllowUow.RegisterTable([CreateUser(userA)]);
        conflictingAllowUow.RegisterTable([CreateIdentity(identityA, userA, "Telegram", "909090")]);
        conflictingAllowUow.RegisterTable([
            CreateAccess(senderId, allowed: true),
            CreateAccess(senderId, allowed: false),
        ]);
        Assert.Null(
            await new TelegramIdentityReadRepository(conflictingAllowUow).ResolveAsync(senderId)
        );
    }

    [Fact]
    public async Task No_caching_reflects_live_allowlist_and_archive_changes_on_next_call()
    {
        var userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var identityId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        const long senderId = 777123L;

        var uow = new TrackingTestUnitOfWork();
        var user = CreateUser(userId);
        var identity = CreateIdentity(identityId, userId, "Telegram", "777123");
        var access = CreateAccess(senderId, allowed: true);
        uow.RegisterTable([user]);
        uow.RegisterTable([identity]);
        uow.RegisterTable([access]);

        var repository = new TelegramIdentityReadRepository(uow);

        Assert.Equal(
            new TelegramIdentityLink(userId, identityId),
            await repository.ResolveAsync(senderId)
        );

        access.Allowed = false;
        Assert.Null(await repository.ResolveAsync(senderId));

        access.Allowed = true;
        identity.ArchivedAt = TelegramIdentityReadRepositoryTests.timestamp;
        Assert.Null(await repository.ResolveAsync(senderId));

        Assert.Equal(3, uow.QueryExecutionCount);
    }

    [Fact]
    public async Task Cancellation_is_honored_before_and_during_query_execution()
    {
        var uow = new TrackingTestUnitOfWork();
        SeedValidUser(
            uow,
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            Guid.Parse("22222222-2222-2222-2222-222222222222"),
            12345L
        );
        var repository = new TelegramIdentityReadRepository(uow);

        using var preCancelled = new CancellationTokenSource();
        preCancelled.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repository.ResolveAsync(12345L, preCancelled.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repository.ResolveAsync(0L, preCancelled.Token)
        );
        Assert.Equal(0, uow.QueryExecutionCount);

        // Cancel during async query execution
        using var duringQuery = new CancellationTokenSource();
        uow.OnQueryExecute = () => duringQuery.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repository.ResolveAsync(12345L, duringQuery.Token)
        );
        Assert.Equal(1, uow.QueryExecutionCount);
    }

    [Fact]
    public async Task Persistence_errors_propagate_without_swallowing_as_null()
    {
        var uow = new TrackingTestUnitOfWork
        {
            OnQueryExecute = () => throw new InvalidOperationException("Simulated DB failure."),
        };
        SeedValidUser(
            uow,
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            Guid.Parse("22222222-2222-2222-2222-222222222222"),
            12345L
        );
        var repository = new TelegramIdentityReadRepository(uow);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.ResolveAsync(12345L)
        );
        Assert.Equal("Simulated DB failure.", ex.Message);
    }

    [Fact]
    public void BuildResolveQueryable_applies_as_no_tracking_to_all_three_tables()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=u")
            .Options;
        using var db = new BrewBotDbContext(options);

        var query = TelegramIdentityReadRepository.BuildResolveQueryable(
            db.Set<UserIdentityRow>(),
            db.Set<AppUserRow>(),
            db.Set<TelegramAccessRow>(),
            12345L
        );

        var visitor = new AsNoTrackingExpressionVisitor();
        visitor.Visit(query.Expression);

        Assert.Equal(3, visitor.AsNoTrackingCallCount);
    }

    private static void SeedValidUser(
        TrackingTestUnitOfWork uow,
        Guid userId,
        Guid identityId,
        long senderId,
        long? telegramChatId = null
    )
    {
        uow.RegisterTable([CreateUser(userId)]);
        uow.RegisterTable([
            CreateIdentity(
                identityId,
                userId,
                "Telegram",
                senderId.ToString(CultureInfo.InvariantCulture),
                telegramChatId: telegramChatId
            ),
        ]);
        uow.RegisterTable([CreateAccess(senderId, allowed: true)]);
    }

    private static AppUserRow CreateUser(
        Guid id,
        bool isAdmin = false,
        DateTimeOffset? archivedAt = null
    ) =>
        new()
        {
            Id = id,
            DisplayName = "Brewer",
            IsAdmin = isAdmin,
            CreatedAt = TelegramIdentityReadRepositoryTests.timestamp,
            UpdatedAt = TelegramIdentityReadRepositoryTests.timestamp,
            ConcurrencyVersion = 1L,
            ArchivedAt = archivedAt,
        };

    private static UserIdentityRow CreateIdentity(
        Guid id,
        Guid userId,
        string provider,
        string externalUserId,
        long? telegramChatId = null,
        DateTimeOffset? archivedAt = null
    ) =>
        new()
        {
            Id = id,
            UserId = userId,
            Provider = provider,
            ExternalUserId = externalUserId,
            TelegramChatId = telegramChatId,
            CreatedAt = TelegramIdentityReadRepositoryTests.timestamp,
            UpdatedAt = TelegramIdentityReadRepositoryTests.timestamp,
            ConcurrencyVersion = 1L,
            ArchivedAt = archivedAt,
        };

    private static TelegramAccessRow CreateAccess(
        long telegramUserId,
        bool allowed,
        Guid? changedByUserId = null
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            TelegramUserId = telegramUserId,
            Allowed = allowed,
            ChangedByUserId = changedByUserId,
            CreatedAt = TelegramIdentityReadRepositoryTests.timestamp,
            UpdatedAt = TelegramIdentityReadRepositoryTests.timestamp,
            ConcurrencyVersion = 1L,
        };

    private sealed class AsNoTrackingExpressionVisitor : ExpressionVisitor
    {
        private readonly HashSet<IQueryable> visited = new(ReferenceEqualityComparer.Instance);

        public int AsNoTrackingCallCount { get; private set; }

        protected override Expression VisitConstant(ConstantExpression node)
        {
            if (node.Value is IQueryable queryable && this.visited.Add(queryable))
            {
                this.Visit(queryable.Expression);
            }

            return base.VisitConstant(node);
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (
                node.Method.DeclaringType == typeof(EntityFrameworkQueryableExtensions)
                && string.Equals(
                    node.Method.Name,
                    nameof(EntityFrameworkQueryableExtensions.AsNoTracking),
                    StringComparison.Ordinal
                )
            )
            {
                this.AsNoTrackingCallCount++;
            }

            return base.VisitMethodCall(node);
        }
    }

    private sealed class TrackingTestUnitOfWork : IUnitOfWork
    {
        private readonly Dictionary<Type, object> tables = new();
        private readonly List<Type> capturedTableTypes = new();

        public int GetTableCallCount { get; private set; }
        public int QueryExecutionCount { get; private set; }
        public int WriteOperationCount { get; private set; }
        public Action? OnQueryExecute { get; set; }
        public IReadOnlyList<Type> CapturedTableTypes => this.capturedTableTypes;

        public void RegisterTable<T>(IEnumerable<T> data)
            where T : class
        {
            ArgumentNullException.ThrowIfNull(data);
            this.tables[typeof(T)] = data.ToList();
        }

        public IRepository<T> GetRepository<T>()
            where T : class
        {
            throw new NotSupportedException();
        }

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            this.GetTableCallCount++;
            this.capturedTableTypes.Add(typeof(T));

            var source =
                this.tables.TryGetValue(typeof(T), out var list) && list is IEnumerable<T> typed
                    ? typed
                    : Enumerable.Empty<T>();

            return source.AsTestAsyncQueryable(() =>
            {
                this.QueryExecutionCount++;
                this.OnQueryExecute?.Invoke();
            });
        }

        public void Add<T>(T entity)
            where T : class
        {
            this.WriteOperationCount++;
        }

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class
        {
            this.WriteOperationCount++;
        }

        public void Remove<T>(T entity)
            where T : class
        {
            this.WriteOperationCount++;
        }

        public void RemoveRange<T>(IEnumerable<T> entities)
            where T : class
        {
            this.WriteOperationCount++;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            this.WriteOperationCount++;
            return Task.CompletedTask;
        }

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        )
        {
            this.WriteOperationCount++;
            throw new NotSupportedException();
        }

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        )
        {
            this.WriteOperationCount++;
            throw new NotSupportedException();
        }

        public ValueTask DisposeAsync()
        {
            return ValueTask.CompletedTask;
        }
    }
}
