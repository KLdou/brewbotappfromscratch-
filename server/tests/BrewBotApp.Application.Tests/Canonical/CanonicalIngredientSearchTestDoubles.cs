using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.Tests.Canonical;

public sealed class CanonicalSearchActorFake : IApplicationActorContext
{
    private readonly Guid actorId;

    public CanonicalSearchActorFake(Guid actorId)
    {
        this.actorId = actorId;
    }

    public int UserIdReadCount { get; private set; }

    public Guid UserId
    {
        get
        {
            this.UserIdReadCount++;
            return this.actorId;
        }
    }

    public bool CanMutateDomain => false;
}

public sealed class CanonicalSearchRepositoryFake : ICanonicalIngredientSearchRepository
{
    public int TotalRows { get; set; }

    public IReadOnlyList<CanonicalIngredientCandidate> Items { get; set; } = [];

    public Exception? CountException { get; set; }

    public Exception? ListException { get; set; }

    public List<string> CallOrder { get; } = [];

    public CanonicalIngredientSearchQuery? LastCountQuery { get; private set; }

    public CanonicalIngredientSearchQuery? LastListQuery { get; private set; }

    public CancellationToken LastCountToken { get; private set; }

    public CancellationToken LastListToken { get; private set; }

    public Func<
        CanonicalIngredientSearchQuery,
        CancellationToken,
        Task
    >? OnCountMatches { get; set; }

    public async Task<int> CountMatchesAsync(
        CanonicalIngredientSearchQuery query,
        CancellationToken cancellationToken = default
    )
    {
        this.CallOrder.Add("Count");
        this.LastCountQuery = query;
        this.LastCountToken = cancellationToken;

        if (this.OnCountMatches is not null)
        {
            await this.OnCountMatches(query, cancellationToken);
        }

        if (this.CountException is not null)
        {
            throw this.CountException;
        }

        return this.TotalRows;
    }

    public Task<IReadOnlyList<CanonicalIngredientCandidate>> ListMatchesAsync(
        CanonicalIngredientSearchQuery query,
        CancellationToken cancellationToken = default
    )
    {
        this.CallOrder.Add("List");
        this.LastListQuery = query;
        this.LastListToken = cancellationToken;

        if (this.ListException is not null)
        {
            throw this.ListException;
        }

        return Task.FromResult(this.Items);
    }
}
