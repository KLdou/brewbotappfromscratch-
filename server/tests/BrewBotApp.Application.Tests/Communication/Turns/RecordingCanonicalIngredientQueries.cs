using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Canonical.Queries;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.Tests.Communication.Turns;

internal sealed class RecordingCanonicalIngredientQueries : ICanonicalIngredientQueries
{
    private readonly List<(
        CanonicalIngredientSearchQuery Query,
        CancellationToken Token
    )> searchCalls = [];

    public Func<
        CanonicalIngredientSearchQuery,
        CancellationToken,
        Task<QueryResult<CanonicalIngredientSearchPage>>
    >? SearchHandler { get; set; }

    public IReadOnlyList<(
        CanonicalIngredientSearchQuery Query,
        CancellationToken Token
    )> SearchCalls => this.searchCalls;

    public Task<QueryResult<CanonicalIngredientSearchPage>> SearchAsync(
        CanonicalIngredientSearchQuery query,
        CancellationToken cancellationToken = default
    )
    {
        this.searchCalls.Add((query, cancellationToken));
        if (this.SearchHandler is null)
        {
            throw new InvalidOperationException("SearchHandler was not configured.");
        }

        return this.SearchHandler(query, cancellationToken);
    }
}
