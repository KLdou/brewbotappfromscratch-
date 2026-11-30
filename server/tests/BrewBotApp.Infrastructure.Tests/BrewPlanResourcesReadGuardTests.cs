using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class BrewPlanResourcesReadGuardTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid otherOwnerId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid planId = Guid.Parse("0000000f-0000-0000-0000-000000000002");
    private static readonly Guid otherPlanId = Guid.Parse("0000000f-0000-0000-0000-000000000003");
    private static readonly Guid revisionId = Guid.Parse("00000010-0000-0000-0000-000000000002");
    private static readonly Guid otherRevisionId = Guid.Parse(
        "00000010-0000-0000-0000-000000000003"
    );
    private static readonly Guid recipeVersionId = Guid.Parse(
        "0000000a-0000-0000-0000-000000000001"
    );
    private static readonly Guid otherRecipeVersionId = Guid.Parse(
        "0000000a-0000-0000-0000-000000000002"
    );
    private static readonly Guid equipmentId = Guid.Parse("0000000c-0000-0000-0000-000000000001");
    private static readonly Guid linkId1 = Guid.Parse("00000013-0000-0000-0000-000000000001");
    private static readonly Guid linkId2 = Guid.Parse("00000013-0000-0000-0000-000000000002");
    private static readonly Guid groupId1 = Guid.Parse("00000014-0000-0000-0000-000000000001");
    private static readonly Guid groupId2 = Guid.Parse("00000014-0000-0000-0000-000000000002");
    private static readonly Guid additionId1 = Guid.Parse("00000015-0000-0000-0000-000000000001");
    private static readonly Guid additionId2 = Guid.Parse("00000015-0000-0000-0000-000000000002");
    private static readonly Guid ingredientId = Guid.Parse("00000011-0000-0000-0000-000000000001");

    [Fact]
    public void Valid_revision_equipment_groups_and_additions_pass_guard_checks()
    {
        Assert.Null(
            BrewPlanResourcesReadGuard.ValidateSelectedRevision(
                ownerId,
                planId,
                revisionId,
                revisionId,
                ownerId,
                planId,
                1
            )
        );
        Assert.Null(
            BrewPlanResourcesReadGuard.ValidateEquipment(
                ownerId,
                planId,
                revisionId,
                [
                    new(linkId1, equipmentId, ownerId, planId, revisionId, "Boil", "Kettle"),
                    new(linkId2, equipmentId, ownerId, planId, revisionId, "Mash", "Kettle"),
                ]
            )
        );
        Assert.Null(
            BrewPlanResourcesReadGuard.ValidateWaterGroups(
                ownerId,
                planId,
                revisionId,
                [
                    new(groupId1, ownerId, planId, revisionId, "Mash", "Calculated"),
                    new(groupId2, ownerId, planId, revisionId, "Sparge", "UnknownSource"),
                ]
            )
        );
        Assert.Null(
            BrewPlanResourcesReadGuard.ValidateWaterAdditions(
                ownerId,
                planId,
                revisionId,
                recipeVersionId,
                new HashSet<Guid> { groupId1, groupId2 },
                [
                    new(
                        additionId1,
                        ownerId,
                        planId,
                        revisionId,
                        groupId1,
                        ingredientId,
                        new(ingredientId, ownerId, planId, revisionId, recipeVersionId)
                    ),
                ]
            )
        );
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("plan")]
    [InlineData("revision")]
    [InlineData("number")]
    public void Selected_revision_rejects_mismatched_context_or_non_positive_number(string defect)
    {
        var error = BrewPlanResourcesReadGuard.ValidateSelectedRevision(
            ownerId,
            planId,
            revisionId,
            defect == "revision" ? otherRevisionId : revisionId,
            defect == "owner" ? otherOwnerId : ownerId,
            defect == "plan" ? otherPlanId : planId,
            defect == "number" ? 0 : 2
        );

        Assert.Equal(new QueryError(QueryFailureKind.InvalidData, "RevisionId"), error);
    }

    [Theory]
    [InlineData("\t", "Kettle")]
    [InlineData("Boil", " \t ")]
    public void Equipment_guard_accepts_saved_text_with_non_space_whitespace(
        string role,
        string name
    )
    {
        var item = new BrewPlanEquipmentContext(
            linkId1,
            equipmentId,
            ownerId,
            planId,
            revisionId,
            role,
            name
        );

        Assert.Null(
            BrewPlanResourcesReadGuard.ValidateEquipment(ownerId, planId, revisionId, [item])
        );
    }

    [Theory]
    [InlineData("empty-link")]
    [InlineData("empty-equipment")]
    [InlineData("owner")]
    [InlineData("plan")]
    [InlineData("revision")]
    [InlineData("blank-role")]
    [InlineData("blank-name")]
    public void Equipment_guard_rejects_corrupt_snapshot_context(string defect)
    {
        var item = new BrewPlanEquipmentContext(
            defect == "empty-link" ? Guid.Empty : linkId1,
            defect == "empty-equipment" ? Guid.Empty : equipmentId,
            defect == "owner" ? otherOwnerId : ownerId,
            defect == "plan" ? otherPlanId : planId,
            defect == "revision" ? otherRevisionId : revisionId,
            defect == "blank-role" ? " " : "Boil",
            defect == "blank-name" ? "" : "Kettle"
        );

        var error = BrewPlanResourcesReadGuard.ValidateEquipment(
            ownerId,
            planId,
            revisionId,
            [item]
        );

        Assert.Equal(new QueryError(QueryFailureKind.InvalidData, "Equipment"), error);
    }

    [Theory]
    [InlineData("empty-id")]
    [InlineData("owner")]
    [InlineData("plan")]
    [InlineData("revision")]
    [InlineData("unknown-kind")]
    [InlineData("blank-state")]
    public void Water_group_guard_rejects_corrupt_group_context(string defect)
    {
        var group = new BrewPlanWaterGroupContext(
            defect == "empty-id" ? Guid.Empty : groupId1,
            defect == "owner" ? otherOwnerId : ownerId,
            defect == "plan" ? otherPlanId : planId,
            defect == "revision" ? otherRevisionId : revisionId,
            defect == "unknown-kind" ? "Strike" : "Mash",
            defect == "blank-state" ? " " : "Calculated"
        );

        var error = BrewPlanResourcesReadGuard.ValidateWaterGroups(
            ownerId,
            planId,
            revisionId,
            [group]
        );

        Assert.Equal(new QueryError(QueryFailureKind.InvalidData, "WaterGroups"), error);
    }

    [Theory]
    [InlineData("missing-group")]
    [InlineData("missing-ingredient")]
    [InlineData("ingredient-owner")]
    [InlineData("ingredient-plan")]
    [InlineData("ingredient-revision")]
    [InlineData("ingredient-source-recipe")]
    [InlineData("addition-owner")]
    [InlineData("addition-revision")]
    public void Water_addition_guard_fails_closed_on_missing_or_mismatched_links(string defect)
    {
        var ingredient =
            defect == "missing-ingredient"
                ? null
                : new BrewPlanWaterAdditionIngredientContext(
                    ingredientId,
                    defect == "ingredient-owner" ? otherOwnerId : ownerId,
                    defect == "ingredient-plan" ? otherPlanId : planId,
                    defect == "ingredient-revision" ? otherRevisionId : revisionId,
                    defect == "ingredient-source-recipe" ? otherRecipeVersionId : recipeVersionId
                );
        var addition = new BrewPlanWaterAdditionContext(
            additionId1,
            defect == "addition-owner" ? otherOwnerId : ownerId,
            planId,
            defect == "addition-revision" ? otherRevisionId : revisionId,
            defect == "missing-group" ? groupId2 : groupId1,
            ingredientId,
            ingredient
        );

        var error = BrewPlanResourcesReadGuard.ValidateWaterAdditions(
            ownerId,
            planId,
            revisionId,
            recipeVersionId,
            new HashSet<Guid> { groupId1 },
            [addition]
        );

        Assert.Equal(new QueryError(QueryFailureKind.InvalidData, "WaterAdditions"), error);
    }

    [Fact]
    public void Water_addition_guard_rejects_duplicate_ingredient_line_across_groups()
    {
        var ingredient = new BrewPlanWaterAdditionIngredientContext(
            ingredientId,
            ownerId,
            planId,
            revisionId,
            recipeVersionId
        );

        var error = BrewPlanResourcesReadGuard.ValidateWaterAdditions(
            ownerId,
            planId,
            revisionId,
            recipeVersionId,
            new HashSet<Guid> { groupId1, groupId2 },
            [
                new(additionId1, ownerId, planId, revisionId, groupId1, ingredientId, ingredient),
                new(additionId2, ownerId, planId, revisionId, groupId2, ingredientId, ingredient),
            ]
        );

        Assert.Equal(new QueryError(QueryFailureKind.InvalidData, "WaterAdditions"), error);
    }
}
