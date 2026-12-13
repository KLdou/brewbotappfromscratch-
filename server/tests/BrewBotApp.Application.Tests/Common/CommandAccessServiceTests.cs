using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.Tests.Common;

public sealed class CommandAccessServiceTests
{
    [Fact]
    public void Constructor_ThrowsArgumentNullException_WhenActorContextIsNull()
    {
        Assert.Throws<ArgumentNullException>(() => new CommandAccessService(null!));
    }

    [Fact]
    public void CheckMutationAccess_ThrowsOperationCanceledException_WhenTokenAlreadyCanceled_WithoutReadingActor()
    {
        var actor = new CountingActorContext(Guid.NewGuid(), canMutateDomain: true);
        var service = new CommandAccessService(actor);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() => service.CheckMutationAccess(cts.Token));
        Assert.Equal(0, actor.UserIdReadCount);
        Assert.Equal(0, actor.CanMutateDomainReadCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CheckMutationAccess_ReturnsAuthenticationRequired_WhenUserIdIsEmpty(
        bool canMutateDomain
    )
    {
        var actor = new CountingActorContext(Guid.Empty, canMutateDomain);
        var service = new CommandAccessService(actor);

        var (userId, error) = service.CheckMutationAccess();

        Assert.Equal(Guid.Empty, userId);
        Assert.NotNull(error);
        Assert.Equal(CommandFailureKind.AuthenticationRequired, error.Kind);
        Assert.Null(error.Field);
        Assert.Equal(1, actor.UserIdReadCount);
        Assert.Equal(0, actor.CanMutateDomainReadCount);
    }

    [Fact]
    public void CheckMutationAccess_ReturnsPermissionDenied_WhenActorIsReadOnlyViewer()
    {
        var actor = new CountingActorContext(Guid.NewGuid(), canMutateDomain: false);
        var service = new CommandAccessService(actor);

        var (userId, error) = service.CheckMutationAccess();

        Assert.Equal(Guid.Empty, userId);
        Assert.NotNull(error);
        Assert.Equal(CommandFailureKind.PermissionDenied, error.Kind);
        Assert.Null(error.Field);
        Assert.Equal(1, actor.UserIdReadCount);
        Assert.Equal(1, actor.CanMutateDomainReadCount);
    }

    [Fact]
    public void CheckMutationAccess_ReturnsUserId_WhenActorIsAuthenticatedAndCanMutateDomain()
    {
        var expectedId = Guid.NewGuid();
        var actor = new CountingActorContext(expectedId, canMutateDomain: true);
        var service = new CommandAccessService(actor);

        var (userId, error) = service.CheckMutationAccess();

        Assert.Equal(expectedId, userId);
        Assert.Null(error);
        Assert.Equal(1, actor.UserIdReadCount);
        Assert.Equal(1, actor.CanMutateDomainReadCount);
    }

    [Fact]
    public void CheckMutationAccess_DoesNotCacheActorBetweenCalls()
    {
        var actor = new CountingActorContext(Guid.NewGuid(), canMutateDomain: true);
        var service = new CommandAccessService(actor);

        var (firstId, firstError) = service.CheckMutationAccess();
        Assert.Null(firstError);

        actor.SetCanMutateDomain(false);
        var (secondId, secondError) = service.CheckMutationAccess();

        Assert.Equal(Guid.Empty, secondId);
        Assert.NotNull(secondError);
        Assert.Equal(CommandFailureKind.PermissionDenied, secondError.Kind);
        Assert.NotEqual(firstId, secondId);
    }

    private sealed class CountingActorContext : IApplicationActorContext
    {
        private Guid userId;
        private bool canMutateDomain;

        public CountingActorContext(Guid initialUserId, bool canMutateDomain)
        {
            this.userId = initialUserId;
            this.canMutateDomain = canMutateDomain;
        }

        public Guid UserId
        {
            get
            {
                this.UserIdReadCount++;
                return this.userId;
            }
        }

        public bool CanMutateDomain
        {
            get
            {
                this.CanMutateDomainReadCount++;
                return this.canMutateDomain;
            }
        }

        public int UserIdReadCount { get; private set; }

        public int CanMutateDomainReadCount { get; private set; }

        public void SetCanMutateDomain(bool value)
        {
            this.canMutateDomain = value;
        }
    }
}
