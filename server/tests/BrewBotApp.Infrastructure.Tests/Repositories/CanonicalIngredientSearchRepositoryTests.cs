using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class CanonicalIngredientSearchRepositoryTests
{
    [Theory]
    [InlineData("\0")]
    [InlineData("pale\0malt")]
    public async Task Search_methods_reject_null_character_in_text_before_querying_uow(string text)
    {
        var uow = new RepositoryTestUnitOfWork();
        var repo = new CanonicalIngredientSearchRepository(uow);
        var query = new CanonicalIngredientSearchQuery(text);

        await Assert.ThrowsAsync<ArgumentException>(() => repo.CountMatchesAsync(query));
        await Assert.ThrowsAsync<ArgumentException>(() => repo.ListMatchesAsync(query));
    }
}
