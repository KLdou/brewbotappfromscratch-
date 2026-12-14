using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.Tests.BrewSessions;

public sealed class BrewSessionPostBrewQueriesTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid sessionId = Guid.Parse("22222222-2222-2222-2222-222222222201");

    [Fact]
    public async Task Queries_enforce_cancellation_auth_and_validation()
    {
        var repo = new FakePostBrewReadRepo();
        var authed = CreateSut(ownerId, repo);
        var unauthed = CreateSut(Guid.Empty, repo);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.ListEquipmentUsesAsync(new BrewSessionEquipmentUsesQuery(sessionId), cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.ListPackagingEntriesAsync(new BrewSessionPackagingQuery(sessionId), cts.Token)
        );

        Assert.Equal(
            QueryFailureKind.AuthenticationRequired,
            (await unauthed.ListEquipmentUsesAsync(new BrewSessionEquipmentUsesQuery(sessionId)))
                .Error!
                .Kind
        );
        Assert.Equal(
            QueryFailureKind.AuthenticationRequired,
            (await unauthed.ListPackagingEntriesAsync(new BrewSessionPackagingQuery(sessionId)))
                .Error!
                .Kind
        );

        Assert.Equal("query", (await authed.ListEquipmentUsesAsync(null!)).Error!.Field);
        Assert.Equal(
            "BrewSessionId",
            (await authed.ListEquipmentUsesAsync(new BrewSessionEquipmentUsesQuery(Guid.Empty)))
                .Error!
                .Field
        );
        Assert.Equal("query", (await authed.ListPackagingEntriesAsync(null!)).Error!.Field);
        Assert.Equal(
            "BrewSessionId",
            (await authed.ListPackagingEntriesAsync(new BrewSessionPackagingQuery(Guid.Empty)))
                .Error!
                .Field
        );

        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task Queries_delegate_to_repository_for_valid_requests()
    {
        var repo = new FakePostBrewReadRepo();
        var sut = CreateSut(ownerId, repo);

        var usesRes = await sut.ListEquipmentUsesAsync(
            new BrewSessionEquipmentUsesQuery(
                sessionId,
                ActiveOnly: true,
                IncludeArchivedSession: true
            )
        );
        Assert.True(usesRes.IsSuccess);
        Assert.True(repo.LastEquipmentQuery!.ActiveOnly);
        Assert.True(repo.LastEquipmentQuery.IncludeArchivedSession);

        var pkgRes = await sut.ListPackagingEntriesAsync(
            new BrewSessionPackagingQuery(sessionId, IncludeArchivedSession: true)
        );
        Assert.True(pkgRes.IsSuccess);
        Assert.True(repo.LastPackagingQuery!.IncludeArchivedSession);
    }

    private static BrewSessionPostBrewQueries CreateSut(
        Guid actorUserId,
        FakePostBrewReadRepo repo
    ) => new(new QueryAccessService(new StubActor(actorUserId)), repo);

    private sealed class StubActor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain => true;
    }

    private sealed class FakePostBrewReadRepo : IBrewSessionPostBrewReadRepository
    {
        public int CallCount { get; private set; }
        public BrewSessionEquipmentUsesQuery? LastEquipmentQuery { get; private set; }
        public BrewSessionPackagingQuery? LastPackagingQuery { get; private set; }

        public Task<QueryResult<BrewSessionEquipmentUsesResult>> ListEquipmentUsesAsync(
            Guid ownerId,
            BrewSessionEquipmentUsesQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastEquipmentQuery = query;
            return Task.FromResult(
                QueryResult<BrewSessionEquipmentUsesResult>.Success(
                    new BrewSessionEquipmentUsesResult(
                        query.BrewSessionId,
                        "Fermenting",
                        1L,
                        [],
                        0,
                        0
                    )
                )
            );
        }

        public Task<QueryResult<BrewSessionPackagingSummary>> ListPackagingEntriesAsync(
            Guid ownerId,
            BrewSessionPackagingQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastPackagingQuery = query;
            return Task.FromResult(
                QueryResult<BrewSessionPackagingSummary>.Success(
                    new BrewSessionPackagingSummary(query.BrewSessionId, "Packaging", 1L, [], 0m, 0)
                )
            );
        }
    }
}
