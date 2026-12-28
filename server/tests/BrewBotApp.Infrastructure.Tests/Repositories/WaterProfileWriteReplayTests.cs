using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Application.WaterChemistry.Models.Commands;
using BrewBotApp.Application.WaterChemistry.Models.Results;
using BrewBotApp.BrewingCalculations.Water;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class WaterProfileWriteReplayTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid otherOwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    private static readonly Guid profileId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");
    private static readonly Guid docVersionId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc1");
    private static readonly string validRequestHash = new('a', 64);

    [Fact]
    public async Task Boundary_guards_reject_cancelled_empty_owner_and_null_payload()
    {
        var uow = new AuditCapturingUnitOfWork();
        var repo = CreateRepository(uow, DateTimeOffset.UtcNow);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.CreateProfileAsync(
                ownerId,
                new PreparedCreateWaterProfile(
                    "k",
                    validRequestHash,
                    "RO",
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null
                ),
                cts.Token
            )
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.UpdateProfileAsync(
                Guid.Empty,
                new PreparedUpdateWaterProfile(
                    "k",
                    validRequestHash,
                    profileId,
                    1L,
                    WaterProfileFieldPatch<string>.Set("Updated"),
                    default,
                    default,
                    default,
                    default,
                    default,
                    default,
                    default,
                    default,
                    default
                )
            )
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.CreateProfileAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.UpdateProfileAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.ArchiveProfileAsync(ownerId, null!)
        );
    }

    [Fact]
    public async Task CreateProfileAsync_creates_profile_and_replays_idempotently()
    {
        var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, 123, 456, TimeSpan.Zero);
        var uow = new AuditCapturingUnitOfWork();
        uow.RegisterTable([ActiveUser(ownerId, now.AddDays(-1))]);
        uow.RegisterTable([KnowledgeDoc(docVersionId)]);
        var repo = CreateRepository(uow, now);

        var prepared = new PreparedCreateWaterProfile(
            "water-create-1",
            validRequestHash,
            "Munich Tap",
            75m,
            18m,
            2m,
            4m,
            10m,
            290m,
            7.6m,
            docVersionId,
            "City water report 2026"
        );

        var first = await repo.CreateProfileAsync(ownerId, prepared);
        Assert.True(first.IsSuccess, $"Unexpected error: {first.Error}");
        Assert.False(first.Value!.WasReplayed);
        Assert.Equal("Munich Tap", first.Value.Profile.Name);
        Assert.Equal(WaterSourceStatus.Known, first.Value.Profile.ChemistryStatus);
        Assert.Equal(docVersionId, first.Value.Profile.SourceDocumentVersionId);
        Assert.Equal(1L, first.Value.Profile.ConcurrencyVersion);
        Assert.Single(uow.AddedEntities.OfType<WaterProfileRow>());
        var auditJson = Assert.Single(uow.CapturedAuditJson);

        var replayUow = new AuditCapturingUnitOfWork();
        replayUow.RegisterTable([
            new DomainOperationRow
            {
                Id = first.Value.OperationId,
                UserId = ownerId,
                Kind = "CreateWaterProfile",
                IdempotencyKey = prepared.IdempotencyKey,
                RequestHash = prepared.RequestHash,
                Status = "Committed",
                CommittedAt = first.Value.CommittedAt,
            },
        ]);
        replayUow.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = first.Value.OperationId,
                EntityKind = "WaterProfile",
                EntityId = first.Value.Profile.WaterProfileId,
                Action = "WaterProfileCreated",
                Details = JsonDocument.Parse(auditJson),
                CreatedAt = first.Value.CommittedAt,
            },
        ]);
        var replayRepo = CreateRepository(replayUow, now);

        var replay = await replayRepo.CreateProfileAsync(ownerId, prepared);
        Assert.True(replay.IsSuccess, $"Unexpected replay error: {replay.Error}");
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(0, replayUow.CommitCallCount);
        Assert.Equal(1, replayUow.RollbackCleanCallCount);
        Assert.Equal(first.Value.OperationId, replay.Value.OperationId);
        Assert.Equal("Munich Tap", replay.Value.Profile.Name);
        Assert.Equal(75m, replay.Value.Profile.CaPpm);
        Assert.Equal(WaterSourceStatus.Known, replay.Value.Profile.ChemistryStatus);

        var conflictHash = prepared with { RequestHash = new string('b', 64) };
        var conflict = await replayRepo.CreateProfileAsync(ownerId, conflictHash);
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "IdempotencyKey"),
            conflict.Error
        );
    }

    [Fact]
    public async Task CreateProfileAsync_validates_user_and_source_document_version()
    {
        var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        var uow = new AuditCapturingUnitOfWork();
        uow.RegisterTable([
            new AppUserRow
            {
                Id = ownerId,
                CreatedAt = now.AddDays(-2),
                UpdatedAt = now.AddDays(-2),
                ConcurrencyVersion = 1L,
                ArchivedAt = now.AddDays(-1),
            },
        ]);
        var repo = CreateRepository(uow, now);

        var archivedUser = await repo.CreateProfileAsync(
            ownerId,
            new PreparedCreateWaterProfile(
                "k-arch-user",
                validRequestHash,
                "Tap",
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null
            )
        );
        Assert.Equal(new CommandError(CommandFailureKind.Conflict, "UserId"), archivedUser.Error);

        var missingDocUow = new AuditCapturingUnitOfWork();
        missingDocUow.RegisterTable([ActiveUser(ownerId, now.AddDays(-1))]);
        var missingDocRepo = CreateRepository(missingDocUow, now);

        var missingDoc = await missingDocRepo.CreateProfileAsync(
            ownerId,
            new PreparedCreateWaterProfile(
                "k-missing-doc",
                validRequestHash,
                "Tap",
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                docVersionId,
                null
            )
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.NotFound, "SourceDocumentVersionId"),
            missingDoc.Error
        );

        var missingUserUow = new AuditCapturingUnitOfWork();
        var missingUserRepo = CreateRepository(missingUserUow, now);
        var missingUser = await missingUserRepo.CreateProfileAsync(
            ownerId,
            new PreparedCreateWaterProfile(
                "k-missing-user",
                validRequestHash,
                "Tap",
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null
            )
        );
        Assert.Equal(new CommandError(CommandFailureKind.NotFound, "UserId"), missingUser.Error);
    }

    [Fact]
    public async Task UpdateProfileAsync_handles_ownership_concurrency_replay_and_corrupt_audit()
    {
        var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        var row = new WaterProfileRow
        {
            Id = profileId,
            UserId = ownerId,
            Name = "Initial",
            CaPpm = 50m,
            CreatedAt = now.AddDays(-1),
            UpdatedAt = now.AddDays(-1),
            ConcurrencyVersion = 1L,
        };
        var foreignRow = new WaterProfileRow
        {
            Id = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb2"),
            UserId = otherOwnerId,
            Name = "Foreign",
            CreatedAt = now.AddDays(-1),
            UpdatedAt = now.AddDays(-1),
            ConcurrencyVersion = 1L,
        };

        var uow = new AuditCapturingUnitOfWork();
        uow.RegisterTable([ActiveUser(ownerId, now.AddDays(-2))]);
        uow.RegisterTable([row, foreignRow]);
        var repo = CreateRepository(uow, now);

        var foreign = await repo.UpdateProfileAsync(
            ownerId,
            new PreparedUpdateWaterProfile(
                "upd-foreign",
                validRequestHash,
                foreignRow.Id,
                1L,
                WaterProfileFieldPatch<string>.Set("Hacked"),
                default,
                default,
                default,
                default,
                default,
                default,
                default,
                default,
                default
            )
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.NotFound, "WaterProfileId"),
            foreign.Error
        );

        var stale = await repo.UpdateProfileAsync(
            ownerId,
            new PreparedUpdateWaterProfile(
                "upd-stale",
                validRequestHash,
                profileId,
                99L,
                WaterProfileFieldPatch<string>.Set("Updated"),
                default,
                default,
                default,
                default,
                default,
                default,
                default,
                default,
                default
            )
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion"),
            stale.Error
        );

        var updPrepared = new PreparedUpdateWaterProfile(
            "upd-ok",
            validRequestHash,
            profileId,
            1L,
            WaterProfileFieldPatch<string>.Set("Updated Water"),
            WaterProfileFieldPatch<decimal?>.Clear,
            WaterProfileFieldPatch<decimal?>.Set(10m),
            default,
            default,
            default,
            default,
            default,
            default,
            WaterProfileFieldPatch<string>.Set("New note")
        );
        var updated = await repo.UpdateProfileAsync(ownerId, updPrepared);
        Assert.True(updated.IsSuccess, $"Unexpected error: {updated.Error}");
        Assert.Equal("Updated Water", updated.Value!.Profile.Name);
        Assert.Null(updated.Value.Profile.CaPpm);
        Assert.Equal(10m, updated.Value.Profile.MgPpm);
        Assert.Equal("New note", updated.Value.Profile.Notes);
        Assert.Equal(2L, updated.Value.Profile.ConcurrencyVersion);
        var auditJson = Assert.Single(uow.CapturedAuditJson);

        var replayUow = new AuditCapturingUnitOfWork();
        replayUow.RegisterTable([
            new DomainOperationRow
            {
                Id = updated.Value.OperationId,
                UserId = ownerId,
                Kind = "UpdateWaterProfile",
                IdempotencyKey = updPrepared.IdempotencyKey,
                RequestHash = updPrepared.RequestHash,
                Status = "Committed",
                CommittedAt = updated.Value.CommittedAt,
            },
        ]);
        replayUow.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = updated.Value.OperationId,
                EntityKind = "WaterProfile",
                EntityId = profileId,
                Action = "WaterProfileUpdated",
                Details = JsonDocument.Parse(auditJson),
                CreatedAt = updated.Value.CommittedAt,
            },
        ]);
        var replayRepo = CreateRepository(replayUow, now);

        var replay = await replayRepo.UpdateProfileAsync(ownerId, updPrepared);
        Assert.True(replay.IsSuccess);
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(0, replayUow.CommitCallCount);
        Assert.Equal(1, replayUow.RollbackCleanCallCount);
        Assert.Equal(2L, replay.Value.Profile.ConcurrencyVersion);

        var missingDocOnUpdate = await repo.UpdateProfileAsync(
            ownerId,
            new PreparedUpdateWaterProfile(
                "upd-missing-doc",
                validRequestHash,
                profileId,
                2L,
                default,
                default,
                default,
                default,
                default,
                default,
                default,
                default,
                WaterProfileFieldPatch<Guid?>.Set(docVersionId),
                default
            )
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.NotFound, "SourceDocumentVersionId"),
            missingDocOnUpdate.Error
        );

        row.ArchivedAt = now;
        var updateArchived = await repo.UpdateProfileAsync(
            ownerId,
            new PreparedUpdateWaterProfile(
                "upd-archived",
                validRequestHash,
                profileId,
                2L,
                WaterProfileFieldPatch<string>.Set("After Archive"),
                default,
                default,
                default,
                default,
                default,
                default,
                default,
                default,
                default
            )
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "WaterProfileId"),
            updateArchived.Error
        );

        var corruptUow = new AuditCapturingUnitOfWork();
        corruptUow.RegisterTable([
            new DomainOperationRow
            {
                Id = updated.Value.OperationId,
                UserId = ownerId,
                Kind = "UpdateWaterProfile",
                IdempotencyKey = updPrepared.IdempotencyKey,
                RequestHash = updPrepared.RequestHash,
                Status = "Committed",
                CommittedAt = updated.Value.CommittedAt,
            },
        ]);
        corruptUow.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = updated.Value.OperationId,
                EntityKind = "WaterProfile",
                EntityId = profileId,
                Action = "WaterProfileUpdated",
                Details = JsonDocument.Parse("{\"schemaVersion\":999}"),
                CreatedAt = updated.Value.CommittedAt,
            },
        ]);
        var corruptRepo = CreateRepository(corruptUow, now);
        var corruptReplay = await corruptRepo.UpdateProfileAsync(ownerId, updPrepared);
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"),
            corruptReplay.Error
        );
    }

    [Fact]
    public async Task ArchiveProfileAsync_archives_replays_and_rejects_second_archive()
    {
        var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        var row = new WaterProfileRow
        {
            Id = profileId,
            UserId = ownerId,
            Name = "Old Water",
            CreatedAt = now.AddDays(-2),
            UpdatedAt = now.AddDays(-1),
            ConcurrencyVersion = 2L,
        };
        var uow = new AuditCapturingUnitOfWork();
        uow.RegisterTable([ActiveUser(ownerId, now.AddDays(-3))]);
        uow.RegisterTable([row]);
        var repo = CreateRepository(uow, now);

        var prepared = new PreparedArchiveWaterProfile(
            "arch-1",
            validRequestHash,
            profileId,
            2L,
            "No longer used"
        );
        var first = await repo.ArchiveProfileAsync(ownerId, prepared);
        Assert.True(first.IsSuccess, $"Unexpected error: {first.Error}");
        Assert.False(first.Value!.WasReplayed);
        Assert.Equal(3L, first.Value.ConcurrencyVersion);
        Assert.NotNull(row.ArchivedAt);
        var auditJson = Assert.Single(uow.CapturedAuditJson);

        var replayUow = new AuditCapturingUnitOfWork();
        replayUow.RegisterTable([
            new DomainOperationRow
            {
                Id = first.Value.OperationId,
                UserId = ownerId,
                Kind = "ArchiveWaterProfile",
                IdempotencyKey = prepared.IdempotencyKey,
                RequestHash = prepared.RequestHash,
                Status = "Committed",
                CommittedAt = first.Value.CommittedAt,
            },
        ]);
        replayUow.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = first.Value.OperationId,
                EntityKind = "WaterProfile",
                EntityId = profileId,
                Action = "WaterProfileArchived",
                Details = JsonDocument.Parse(auditJson),
                CreatedAt = first.Value.CommittedAt,
            },
        ]);
        var replayRepo = CreateRepository(replayUow, now);

        var replay = await replayRepo.ArchiveProfileAsync(ownerId, prepared);
        Assert.True(replay.IsSuccess);
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(0, replayUow.CommitCallCount);
        Assert.Equal(1, replayUow.RollbackCleanCallCount);
        Assert.Equal(3L, replay.Value.ConcurrencyVersion);

        var secondArchive = await repo.ArchiveProfileAsync(
            ownerId,
            new PreparedArchiveWaterProfile("arch-2", validRequestHash, profileId, 3L, null)
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "WaterProfileId"),
            secondArchive.Error
        );
    }

    [Fact]
    public async Task Tracked_BrewBotDbContext_advances_concurrency_version_on_update()
    {
        var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        var saveInterceptor = new TrackedAuditInterceptor();
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(new SuppressLockCommandInterceptor(), saveInterceptor)
            .Options;
        await using var dbContext = OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(options, new FixedTimeProvider(now))
        );

        var row = new WaterProfileRow
        {
            Id = profileId,
            UserId = ownerId,
            Name = "Initial",
            CreatedAt = now.AddDays(-1),
            UpdatedAt = now.AddDays(-1),
            ConcurrencyVersion = 3L,
        };
        dbContext.Attach(row);
        dbContext.Entry(row).Property(x => x.ConcurrencyVersion).OriginalValue = 3L;

        var uow = new TrackedWaterProfileUnitOfWork(
            dbContext,
            [ActiveUser(ownerId, now.AddDays(-2))],
            [row]
        );
        var repo = new WaterProfileWriteRepository(uow, dbContext, new FixedTimeProvider(now));

        var result = await repo.UpdateProfileAsync(
            ownerId,
            new PreparedUpdateWaterProfile(
                "tracked-upd",
                validRequestHash,
                profileId,
                3L,
                WaterProfileFieldPatch<string>.Set("Tracked Updated"),
                default,
                default,
                default,
                default,
                default,
                default,
                default,
                default,
                default
            )
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.Equal(4L, result.Value!.Profile.ConcurrencyVersion);
        Assert.Equal(4L, row.ConcurrencyVersion);
        Assert.Single(saveInterceptor.CapturedAuditJson);
    }

    private static WaterProfileWriteRepository CreateRepository(
        IUnitOfWork uow,
        DateTimeOffset utcNow
    )
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(new SuppressLockCommandInterceptor())
            .Options;
        var dbContext = OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(options, new FixedTimeProvider(utcNow))
        );
        return new WaterProfileWriteRepository(uow, dbContext, new FixedTimeProvider(utcNow));
    }

    private static AppUserRow ActiveUser(Guid id, DateTimeOffset createdAt) =>
        new()
        {
            Id = id,
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
            ConcurrencyVersion = 1L,
        };

    private static KnowledgeDocumentVersionRow KnowledgeDoc(Guid id) =>
        new()
        {
            Id = id,
            DocumentId = Guid.NewGuid(),
            Edition = "2026-v1",
            ContentHash = new string('c', 64),
            Title = "Water Report",
            CreatedAt = DateTimeOffset.UtcNow,
        };

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class AuditCapturingUnitOfWork : IUnitOfWork
    {
        private readonly RepositoryTestUnitOfWork inner = new();
        private readonly List<string> capturedAuditJson = [];
        private readonly HashSet<Guid> capturedAuditIds = [];

        public IReadOnlyList<object> AddedEntities => this.inner.AddedEntities;
        public IReadOnlyList<string> CapturedAuditJson => this.capturedAuditJson;

        public void RegisterTable<T>(IEnumerable<T> rows)
            where T : class => this.inner.RegisterTable(rows);

        public IRepository<T> GetRepository<T>()
            where T : class => this.inner.GetRepository<T>();

        public IQueryable<T> GetTable<T>()
            where T : class => this.inner.GetTable<T>();

        public void Add<T>(T entity)
            where T : class => this.inner.Add(entity);

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class => this.inner.AddRange(entities);

        public void Remove<T>(T entity)
            where T : class => this.inner.Remove(entity);

        public void RemoveRange<T>(IEnumerable<T> entities)
            where T : class => this.inner.RemoveRange(entities);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            foreach (var audit in this.inner.AddedEntities.OfType<DomainAuditRow>())
            {
                if (this.capturedAuditIds.Add(audit.Id) && audit.Details is not null)
                {
                    this.capturedAuditJson.Add(JsonSerializer.Serialize(audit.Details.RootElement));
                }
            }

            return this.inner.SaveChangesAsync(cancellationToken);
        }

        public int CommitCallCount { get; private set; }
        public int RollbackCleanCallCount { get; private set; }

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        ) => Task.FromResult<IUnitOfWorkTransaction>(new CapturingTransaction(this));

        private sealed class CapturingTransaction(AuditCapturingUnitOfWork owner)
            : IUnitOfWorkTransaction
        {
            public Task CommitAsync(CancellationToken cancellationToken = default)
            {
                owner.CommitCallCount++;
                return owner.SaveChangesAsync(cancellationToken);
            }

            public Task RollbackAsync(CancellationToken cancellationToken = default) =>
                Task.CompletedTask;

            public Task RollbackCleanAsync(CancellationToken cancellationToken = default)
            {
                owner.RollbackCleanCallCount++;
                return Task.CompletedTask;
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => this.inner.ExecuteAsync(action, cancellationToken);

        public ValueTask DisposeAsync() => this.inner.DisposeAsync();
    }

    private sealed class TrackedWaterProfileUnitOfWork(
        BrewBotDbContext dbContext,
        IReadOnlyList<AppUserRow> users,
        IReadOnlyList<WaterProfileRow> profiles
    ) : IUnitOfWork
    {
        public IRepository<T> GetRepository<T>()
            where T : class => throw new NotSupportedException();

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (typeof(T) == typeof(AppUserRow))
            {
                return users.Cast<T>().AsTestAsyncQueryable();
            }

            if (typeof(T) == typeof(WaterProfileRow))
            {
                return profiles.Cast<T>().AsTestAsyncQueryable();
            }

            return Enumerable.Empty<T>().AsTestAsyncQueryable();
        }

        public void Add<T>(T entity)
            where T : class => dbContext.Add(entity);

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class => dbContext.AddRange(entities);

        public void Remove<T>(T entity)
            where T : class => dbContext.Remove(entity);

        public void RemoveRange<T>(IEnumerable<T> entities)
            where T : class => dbContext.RemoveRange(entities);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            dbContext.SaveChangesAsync(cancellationToken);

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        ) => Task.FromResult<IUnitOfWorkTransaction>(new DummyTransaction(this));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private sealed class DummyTransaction(TrackedWaterProfileUnitOfWork owner)
            : IUnitOfWorkTransaction
        {
            public Task CommitAsync(CancellationToken cancellationToken = default) =>
                owner.SaveChangesAsync(cancellationToken);

            public Task RollbackAsync(CancellationToken cancellationToken = default) =>
                Task.CompletedTask;

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class SuppressLockCommandInterceptor : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));
    }

    private sealed class TrackedAuditInterceptor : SaveChangesInterceptor
    {
        public List<string> CapturedAuditJson { get; } = [];

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            foreach (var audit in eventData.Context!.ChangeTracker.Entries<DomainAuditRow>())
            {
                if (audit.Entity.Details is not null)
                {
                    this.CapturedAuditJson.Add(
                        JsonSerializer.Serialize(audit.Entity.Details.RootElement)
                    );
                }
            }

            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(1));
        }
    }

    private sealed class SuppressOpenDbConnection : DbConnection
    {
        private string connectionString = "Host=localhost;Database=unused";

        [AllowNull]
        public override string ConnectionString
        {
            get => this.connectionString;
            set => this.connectionString = value ?? string.Empty;
        }

        public override string Database => "unused";
        public override string DataSource => "localhost";
        public override string ServerVersion => "18.6";
        public override System.Data.ConnectionState State => System.Data.ConnectionState.Open;

        public override void ChangeDatabase(string databaseName) { }

        public override void Close() { }

        public override void Open() { }

        public override Task OpenAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        protected override DbTransaction BeginDbTransaction(
            System.Data.IsolationLevel isolationLevel
        ) => throw new NotSupportedException();

        protected override DbCommand CreateDbCommand() => new SuppressDbCommand(this);
    }

    private sealed class SuppressDbCommand(DbConnection connection) : DbCommand
    {
        private readonly DbParameterCollection parameters = new SuppressParameterCollection();

        [AllowNull]
        public override string CommandText { get; set; } = string.Empty;
        public override int CommandTimeout { get; set; }
        public override System.Data.CommandType CommandType { get; set; }
        public override bool DesignTimeVisible { get; set; }
        public override System.Data.UpdateRowSource UpdatedRowSource { get; set; }

        [AllowNull]
        protected override DbConnection DbConnection { get; set; } = connection;
        protected override DbParameterCollection DbParameterCollection => this.parameters;
        protected override DbTransaction? DbTransaction { get; set; }

        public override void Cancel() { }

        public override int ExecuteNonQuery() => 0;

        public override object? ExecuteScalar() => null;

        public override void Prepare() { }

        protected override DbParameter CreateDbParameter() => new SuppressDbParameter();

        protected override DbDataReader ExecuteDbDataReader(System.Data.CommandBehavior behavior) =>
            throw new NotSupportedException();
    }

    private sealed class SuppressDbParameter : DbParameter
    {
        public override System.Data.DbType DbType { get; set; }
        public override System.Data.ParameterDirection Direction { get; set; }
        public override bool IsNullable { get; set; }

        [AllowNull]
        public override string ParameterName { get; set; } = string.Empty;

        [AllowNull]
        public override string SourceColumn { get; set; } = string.Empty;
        public override object? Value { get; set; }
        public override bool SourceColumnNullMapping { get; set; }
        public override int Size { get; set; }

        public override void ResetDbType() { }
    }

    private sealed class SuppressParameterCollection : DbParameterCollection
    {
        private readonly List<object> items = [];
        public override int Count => this.items.Count;
        public override object SyncRoot => this.items;

        public override int Add(object value)
        {
            this.items.Add(value);
            return this.items.Count - 1;
        }

        public override void AddRange(Array values)
        {
            foreach (var v in values)
            {
                this.items.Add(v!);
            }
        }

        public override void Clear() => this.items.Clear();

        public override bool Contains(object value) => this.items.Contains(value);

        public override bool Contains(string value) => false;

        public override void CopyTo(Array array, int index) =>
            this.items.ToArray().CopyTo(array, index);

        public override System.Collections.IEnumerator GetEnumerator() =>
            this.items.GetEnumerator();

        public override int IndexOf(object value) => this.items.IndexOf(value);

        public override int IndexOf(string parameterName) => -1;

        public override void Insert(int index, object value) => this.items.Insert(index, value);

        public override void Remove(object value) => this.items.Remove(value);

        public override void RemoveAt(int index) => this.items.RemoveAt(index);

        public override void RemoveAt(string parameterName) { }

        protected override DbParameter GetParameter(int index) => (DbParameter)this.items[index];

        protected override DbParameter GetParameter(string parameterName) =>
            throw new NotSupportedException();

        protected override void SetParameter(int index, DbParameter value) =>
            this.items[index] = value;

        protected override void SetParameter(string parameterName, DbParameter value) { }
    }
}
