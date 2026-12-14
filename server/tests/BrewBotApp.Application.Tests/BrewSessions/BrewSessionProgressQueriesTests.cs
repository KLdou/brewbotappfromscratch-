using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.Tests.BrewSessions;

public sealed class BrewSessionProgressQueriesTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid sessionId = Guid.Parse("22222222-2222-2222-2222-222222222201");
    private static readonly Guid planId = Guid.Parse("22222222-2222-2222-2222-222222222202");
    private static readonly Guid revisionId = Guid.Parse("22222222-2222-2222-2222-222222222203");
    private static readonly DateTimeOffset fixedNow = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var repo = new FakeProgressReadRepo();
        var access = new FakeQueryAccessService(ownerId);

        Assert.Throws<ArgumentNullException>(() => new BrewSessionProgressQueries(null!, access));
        Assert.Throws<ArgumentNullException>(() => new BrewSessionProgressQueries(repo, null!));
    }

    [Fact]
    public async Task GetSessionProgressAsync_validates_cancellation_auth_and_query_before_repository()
    {
        var repo = new FakeProgressReadRepo();
        var authed = new BrewSessionProgressQueries(repo, new FakeQueryAccessService(ownerId));
        var unauthed = new BrewSessionProgressQueries(repo, new FakeQueryAccessService(Guid.Empty));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.GetSessionProgressAsync(new BrewSessionProgressQuery(sessionId), cts.Token)
        );

        var authErr = await unauthed.GetSessionProgressAsync(
            new BrewSessionProgressQuery(sessionId)
        );
        Assert.False(authErr.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, authErr.Error!.Kind);

        var nullQuery = await authed.GetSessionProgressAsync(null!);
        Assert.Equal("query", nullQuery.Error!.Field);

        var emptySession = await authed.GetSessionProgressAsync(
            new BrewSessionProgressQuery(Guid.Empty)
        );
        Assert.Equal("BrewSessionId", emptySession.Error!.Field);

        Assert.Equal(0, repo.CallCount);

        var asOfLocal = new DateTimeOffset(2026, 12, 11, 15, 0, 0, TimeSpan.FromHours(3));
        var res = await authed.GetSessionProgressAsync(
            new BrewSessionProgressQuery(sessionId, asOfLocal, IncludeArchived: true)
        );
        Assert.True(res.IsSuccess);
        Assert.Equal(ownerId, repo.LastOwnerId);
        Assert.Equal(asOfLocal.ToUniversalTime(), repo.LastQuery!.AsOf);
        Assert.Equal(TimeSpan.Zero, repo.LastQuery.AsOf!.Value.Offset);
        Assert.True(repo.LastQuery.IncludeArchived);
    }

    [Theory]
    [MemberData(nameof(InvalidTimestamps))]
    public async Task GetSessionProgressAsync_rejects_default_and_out_of_range_as_of(
        DateTimeOffset invalid
    )
    {
        var repo = new FakeProgressReadRepo();
        var authed = new BrewSessionProgressQueries(repo, new FakeQueryAccessService(ownerId));

        var res = await authed.GetSessionProgressAsync(
            new BrewSessionProgressQuery(sessionId, invalid)
        );

        Assert.False(res.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, res.Error!.Kind);
        Assert.Equal("AsOf", res.Error.Field);
        Assert.Equal(0, repo.CallCount);
    }

    public static TheoryData<DateTimeOffset> InvalidTimestamps =>
        [
            default,
            new DateTimeOffset(1969, 12, 31, 23, 59, 59, TimeSpan.Zero),
            new DateTimeOffset(3000, 1, 1, 0, 0, 0, TimeSpan.Zero),
            DateTimeOffset.MaxValue,
        ];

    private sealed class FakeQueryAccessService(Guid userId) : IQueryAccessService
    {
        public (Guid UserId, QueryError? Error) CheckAccess(
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            return userId == Guid.Empty
                ? (Guid.Empty, new QueryError(QueryFailureKind.AuthenticationRequired))
                : (userId, null);
        }
    }

    private sealed class FakeProgressReadRepo : IBrewSessionProgressReadRepository
    {
        public int CallCount { get; private set; }
        public Guid LastOwnerId { get; private set; }
        public BrewSessionProgressQuery? LastQuery { get; private set; }

        public Task<QueryResult<BrewSessionProgress>> GetSessionProgressAsync(
            Guid ownerId,
            BrewSessionProgressQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastOwnerId = ownerId;
            this.LastQuery = query;
            return Task.FromResult(
                QueryResult<BrewSessionProgress>.Success(
                    new BrewSessionProgress(
                        query.BrewSessionId,
                        planId,
                        revisionId,
                        "Brew 1",
                        "Pilsner v1",
                        "Brewing",
                        1L,
                        fixedNow,
                        query.AsOf ?? fixedNow,
                        0,
                        0,
                        0,
                        0,
                        0,
                        0,
                        [],
                        [],
                        []
                    )
                )
            );
        }
    }
}
