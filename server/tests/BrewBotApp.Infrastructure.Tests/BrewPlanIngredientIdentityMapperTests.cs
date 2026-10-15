using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Infrastructure.Repositories;
using Xunit;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class BrewPlanIngredientIdentityMapperTests
{
    [Theory]
    [InlineData(true, "Malt", "Adjunct", "Malt")]
    [InlineData(false, null, "Hop", "Hop")]
    [InlineData(false, null, null, null)]
    [InlineData(true, null, "Hop", null)]
    public void Effective_kind_uses_canonical_identity_when_mapped_otherwise_saved_line_kind(
        bool mapped,
        string? canonicalKind,
        string? declaredKind,
        string? expectedKind
    )
    {
        Guid? canonicalId = mapped ? Guid.Parse("44444444-4444-4444-4444-444444444444") : null;
        Assert.Equal(
            new IngredientIdentity(expectedKind, canonicalId),
            BrewPlanIngredientIdentityMapper.Create(canonicalId, canonicalKind, declaredKind)
        );
    }
}
