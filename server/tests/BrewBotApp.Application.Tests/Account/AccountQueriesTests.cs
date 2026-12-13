using BrewBotApp.Application.Account;
using BrewBotApp.Application.Account.Models.Results;
using BrewBotApp.Application.Account.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.Tests.Account;

public sealed class AccountQueriesTests
{
    private static readonly Guid ownerA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var repo = new ReadRepositoryFake();
        var access = new QueryAccessService(new Actor(ownerA));

        Assert.Throws<ArgumentNullException>(() => new AccountQueries(null!, access));
        Assert.Throws<ArgumentNullException>(() => new AccountQueries(repo, null!));
    }

    [Fact]
    public async Task Cancellation_precedes_authentication_and_repository()
    {
        var repo = new ReadRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() => sut.GetProfileAsync(cts.Token));

        Assert.Empty(repo.Calls);
    }

    [Fact]
    public async Task Unauthenticated_actor_returns_authentication_required_without_calling_repository()
    {
        var repo = new ReadRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);

        var result = await sut.GetProfileAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, result.Error!.Kind);
        Assert.Empty(repo.Calls);
    }

    [Fact]
    public async Task Missing_or_archived_user_returns_not_found()
    {
        var repo = new ReadRepositoryFake { Result = null };
        var sut = CreateSut(repo, ownerA);

        var result = await sut.GetProfileAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, result.Error!.Kind);
        Assert.Equal(ownerA, Assert.Single(repo.Calls));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Found_user_forwards_profile_with_or_without_settings(bool withSettings)
    {
        var now = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        var settings = withSettings
            ? new AccountSettingsDetails(
                Guid.NewGuid(),
                "Europe/Moscow",
                "ru",
                "Metric",
                "Brix",
                "Refractometer",
                Guid.NewGuid(),
                new AccountDensityDeviceSummary(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    "Tilt Red",
                    "Refractometer",
                    false
                ),
                true,
                300,
                now,
                now,
                2L
            )
            : null;
        var profile = new AccountProfileDetails(ownerA, "Brewer", now, now, 3L, settings);
        var repo = new ReadRepositoryFake { Result = profile };
        var sut = CreateSut(repo, ownerA);

        var result = await sut.GetProfileAsync();

        Assert.True(result.IsSuccess);
        Assert.Same(profile, result.Value);
        Assert.Equal(ownerA, Assert.Single(repo.Calls));
    }

    private static AccountQueries CreateSut(ReadRepositoryFake repo, Guid userId) =>
        new(repo, new QueryAccessService(new Actor(userId)));

    private sealed class Actor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain => false;
    }

    private sealed class ReadRepositoryFake : IAccountReadRepository
    {
        public AccountProfileDetails? Result { get; set; }
        public List<Guid> Calls { get; } = [];

        public Task<AccountProfileDetails?> GetProfileAsync(
            Guid ownerId,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls.Add(ownerId);
            return Task.FromResult(this.Result);
        }
    }
}
