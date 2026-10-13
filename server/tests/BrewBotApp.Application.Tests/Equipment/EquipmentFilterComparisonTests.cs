using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Queries;
using Xunit;

namespace BrewBotApp.Application.Tests.Equipment;

public sealed class EquipmentFilterComparisonTests
{
    [Fact]
    public async Task Unicode_kelvin_sign_is_not_an_ordinal_case_variant_of_kettle()
    {
        // The contract selects ordinal case-insensitive matching, not Unicode lower-case equivalence.
        Assert.False(string.Equals("\u212Aettle", "Kettle", StringComparison.OrdinalIgnoreCase));
        var repository = new EquipmentRepositoryFake();
        var queries = new EquipmentQueries(
            repository,
            new QueryAccessService(
                new EquipmentActorFake(Guid.Parse("11111111-1111-1111-1111-111111111111"))
            ),
            new QueryRequestValidator()
        );

        var result = await queries.ListEquipmentAsync(new EquipmentListQuery(Kind: "\u212Aettle"));

        Assert.Equal(new QueryError(QueryFailureKind.InvalidRequest, "Kind"), result.Error);
        Assert.Equal(0, repository.CallCount);
    }
}
