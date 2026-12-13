using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.Tests.Common;

public sealed class QueryAccessServiceTests
{
    [Fact]
    public void Constructor_ThrowsArgumentNullException_WhenActorContextIsNull()
    {
        Assert.Throws<ArgumentNullException>(() => new QueryAccessService(null!));
    }

    [Fact]
    public void CheckAccess_ThrowsOperationCanceledException_WhenTokenAlreadyCanceled_WithoutReadingActor()
    {
        var actor = new CountingActorContext(Guid.NewGuid());
        var service = new QueryAccessService(actor);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() => service.CheckAccess(cts.Token));
        Assert.Equal(0, actor.UserIdReadCount);
    }

    [Fact]
    public void CheckAccess_ReturnsAuthenticationRequired_WhenUserIdIsEmpty()
    {
        var actor = new CountingActorContext(Guid.Empty);
        var service = new QueryAccessService(actor);

        var (userId, error) = service.CheckAccess();

        Assert.Equal(Guid.Empty, userId);
        Assert.NotNull(error);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, error.Kind);
        Assert.Equal(1, actor.UserIdReadCount);
    }

    [Fact]
    public void CheckAccess_ReturnsUserId_WhenActorIsAuthenticated()
    {
        var expectedId = Guid.NewGuid();
        var actor = new CountingActorContext(expectedId);
        var service = new QueryAccessService(actor);

        var (userId, error) = service.CheckAccess();

        Assert.Equal(expectedId, userId);
        Assert.Null(error);
        Assert.Equal(1, actor.UserIdReadCount);
    }

    [Fact]
    public void CheckAccess_ReturnsUserId_WhenActorIsAuthenticatedReadOnlyViewer()
    {
        var expectedId = Guid.NewGuid();
        var actor = new CountingActorContext(expectedId, canMutateDomain: false);
        var service = new QueryAccessService(actor);

        var (userId, error) = service.CheckAccess();

        Assert.Equal(expectedId, userId);
        Assert.Null(error);
        Assert.Equal(1, actor.UserIdReadCount);
    }

    [Fact]
    public void CheckAccess_ReadsActorUserIdExactlyOncePerCall()
    {
        var actor = new CountingActorContext(Guid.NewGuid());
        var service = new QueryAccessService(actor);

        service.CheckAccess();
        service.CheckAccess();

        Assert.Equal(2, actor.UserIdReadCount);
    }

    [Fact]
    public void CheckAccess_DoesNotCacheUserIdBetweenCalls()
    {
        var actor = new CountingActorContext(Guid.NewGuid());
        var service = new QueryAccessService(actor);

        var (firstId, _) = service.CheckAccess();
        var secondExpectedId = Guid.NewGuid();
        actor.SetUserId(secondExpectedId);
        var (secondId, _) = service.CheckAccess();

        Assert.Equal(secondExpectedId, secondId);
        Assert.NotEqual(firstId, secondId);
    }

    private sealed class CountingActorContext : IApplicationActorContext
    {
        private Guid userId;

        public CountingActorContext(Guid initialUserId, bool canMutateDomain = false)
        {
            this.userId = initialUserId;
            this.CanMutateDomain = canMutateDomain;
        }

        public Guid UserId
        {
            get
            {
                this.UserIdReadCount++;
                return this.userId;
            }
        }

        public bool CanMutateDomain { get; }

        public int UserIdReadCount { get; private set; }

        public void SetUserId(Guid newUserId)
        {
            this.userId = newUserId;
        }
    }
}
