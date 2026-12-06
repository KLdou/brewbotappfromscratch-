using BrewBotApp.Application.Account.Models.Results;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.Account.Queries;

/// <summary>
/// Application query service for reading the authenticated actor's account profile and settings.
/// </summary>
public sealed class AccountQueries : IAccountQueries
{
    private readonly IAccountReadRepository readRepository;
    private readonly IQueryAccessService accessService;

    public AccountQueries(IAccountReadRepository readRepository, IQueryAccessService accessService)
    {
        this.readRepository =
            readRepository ?? throw new ArgumentNullException(nameof(readRepository));
        this.accessService =
            accessService ?? throw new ArgumentNullException(nameof(accessService));
    }

    public async Task<QueryResult<AccountProfileDetails>> GetProfileAsync(
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var (ownerId, accessError) = this.accessService.CheckAccess(cancellationToken);
        if (accessError is not null)
        {
            return QueryResult<AccountProfileDetails>.Failure(accessError);
        }

        var profile = await this.readRepository.GetProfileAsync(ownerId, cancellationToken);
        return profile is null
            ? QueryResult<AccountProfileDetails>.Failure(new QueryError(QueryFailureKind.NotFound))
            : QueryResult<AccountProfileDetails>.Success(profile);
    }
}
