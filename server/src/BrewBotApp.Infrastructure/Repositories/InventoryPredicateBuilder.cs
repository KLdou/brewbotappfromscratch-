using System.Linq.Expressions;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class InventoryPredicateBuilder
{
    private sealed class ValueHolder<T>(T value)
    {
        public T Value { get; } = value;
    }

    public static Expression<Func<InventoryItemRow, bool>> BuildBalancePredicate(
        Guid ownerId,
        InventoryBalanceFilter filter
    )
    {
        var param = Expression.Parameter(typeof(InventoryItemRow), "x");

        var userIdProp = Expression.Property(param, nameof(InventoryItemRow.UserId));
        var ownerHolder = new ValueHolder<Guid>(ownerId);
        var ownerConst = Expression.Property(
            Expression.Constant(ownerHolder),
            nameof(ValueHolder<Guid>.Value)
        );
        var userEq = Expression.Equal(userIdProp, ownerConst);

        Expression rootExpr = userEq;

        if (!filter.IncludeArchived)
        {
            var archivedAtProp = Expression.Property(param, nameof(InventoryItemRow.ArchivedAt));
            var archivedNull = Expression.Equal(
                archivedAtProp,
                Expression.Constant(null, typeof(DateTimeOffset?))
            );
            rootExpr = Expression.AndAlso(rootExpr, archivedNull);
        }

        if (!filter.IncludeEmpty)
        {
            var currentAmountProp = Expression.Property(
                param,
                nameof(InventoryItemRow.CurrentAmount)
            );
            var zeroDecimal = Expression.Constant(0m, typeof(decimal));
            var notEmpty = Expression.GreaterThan(currentAmountProp, zeroDecimal);
            rootExpr = Expression.AndAlso(rootExpr, notEmpty);
        }

        if (filter.Ingredients is { Count: > 0 })
        {
            var orExpr = BuildBalanceIngredientsOr(param, filter.Ingredients);
            rootExpr = Expression.AndAlso(rootExpr, orExpr);
        }

        return Expression.Lambda<Func<InventoryItemRow, bool>>(rootExpr, param);
    }

    public static Expression<Func<InventoryItemRow, bool>> BuildPackagePredicate(
        Guid ownerId,
        InventoryPackageFilter filter
    )
    {
        var param = Expression.Parameter(typeof(InventoryItemRow), "x");

        var userIdProp = Expression.Property(param, nameof(InventoryItemRow.UserId));
        var ownerHolder = new ValueHolder<Guid>(ownerId);
        var ownerConst = Expression.Property(
            Expression.Constant(ownerHolder),
            nameof(ValueHolder<Guid>.Value)
        );
        var userEq = Expression.Equal(userIdProp, ownerConst);

        Expression rootExpr = userEq;

        if (!filter.IncludeArchived)
        {
            var archivedAtProp = Expression.Property(param, nameof(InventoryItemRow.ArchivedAt));
            var archivedNull = Expression.Equal(
                archivedAtProp,
                Expression.Constant(null, typeof(DateTimeOffset?))
            );
            rootExpr = Expression.AndAlso(rootExpr, archivedNull);
        }

        if (filter.Ingredients is { Count: > 0 })
        {
            var orExpr = BuildPackageIngredientsOr(param, filter.Ingredients);
            rootExpr = Expression.AndAlso(rootExpr, orExpr);
        }

        return Expression.Lambda<Func<InventoryItemRow, bool>>(rootExpr, param);
    }

    public static Expression<Func<InventoryItemRow, bool>> BuildFreshnessBasePredicate(
        Guid ownerId,
        InventoryFreshnessFilter filter
    )
    {
        var param = Expression.Parameter(typeof(InventoryItemRow), "x");

        var userIdProp = Expression.Property(param, nameof(InventoryItemRow.UserId));
        var ownerHolder = new ValueHolder<Guid>(ownerId);
        var ownerConst = Expression.Property(
            Expression.Constant(ownerHolder),
            nameof(ValueHolder<Guid>.Value)
        );
        Expression rootExpr = Expression.Equal(userIdProp, ownerConst);

        if (!filter.IncludeArchived)
        {
            var archivedAtProp = Expression.Property(param, nameof(InventoryItemRow.ArchivedAt));
            var archivedNull = Expression.Equal(
                archivedAtProp,
                Expression.Constant(null, typeof(DateTimeOffset?))
            );
            rootExpr = Expression.AndAlso(rootExpr, archivedNull);
        }

        if (!filter.IncludeEmpty)
        {
            var currentAmountProp = Expression.Property(
                param,
                nameof(InventoryItemRow.CurrentAmount)
            );
            var notEmpty = Expression.GreaterThan(
                currentAmountProp,
                Expression.Constant(0m, typeof(decimal))
            );
            rootExpr = Expression.AndAlso(rootExpr, notEmpty);
        }

        if (filter.Ingredients is { Count: > 0 })
        {
            var orExpr = BuildPackageIngredientsOr(param, filter.Ingredients);
            rootExpr = Expression.AndAlso(rootExpr, orExpr);
        }

        return Expression.Lambda<Func<InventoryItemRow, bool>>(rootExpr, param);
    }

    public static Expression<Func<InventoryReservationRow, bool>> BuildReservationPredicate(
        Guid ownerId,
        InventoryReservationFilter filter
    )
    {
        var param = Expression.Parameter(typeof(InventoryReservationRow), "x");

        var userIdProp = Expression.Property(param, nameof(InventoryReservationRow.UserId));
        var ownerHolder = new ValueHolder<Guid>(ownerId);
        var ownerConst = Expression.Property(
            Expression.Constant(ownerHolder),
            nameof(ValueHolder<Guid>.Value)
        );
        var userEq = Expression.Equal(userIdProp, ownerConst);

        var statusProp = Expression.Property(param, nameof(InventoryReservationRow.Status));
        var activeHolder = new ValueHolder<string>("Active");
        var activeConst = Expression.Property(
            Expression.Constant(activeHolder),
            nameof(ValueHolder<string>.Value)
        );
        var statusEq = Expression.Equal(statusProp, activeConst);

        Expression rootExpr = Expression.AndAlso(userEq, statusEq);

        if (filter.InventoryItemId.HasValue)
        {
            var itemProp = Expression.Property(
                param,
                nameof(InventoryReservationRow.InventoryItemId)
            );
            var itemHolder = new ValueHolder<Guid?>(filter.InventoryItemId.Value);
            var itemConst = Expression.Property(
                Expression.Constant(itemHolder),
                nameof(ValueHolder<Guid?>.Value)
            );
            var itemEq = Expression.Equal(itemProp, itemConst);
            rootExpr = Expression.AndAlso(rootExpr, itemEq);
        }

        if (filter.Ingredients is { Count: > 0 })
        {
            var orExpr = BuildReservationIngredientsOr(param, filter.Ingredients);
            rootExpr = Expression.AndAlso(rootExpr, orExpr);
        }

        return Expression.Lambda<Func<InventoryReservationRow, bool>>(rootExpr, param);
    }

    private static Expression BuildBalanceIngredientsOr(
        ParameterExpression x,
        IReadOnlyList<IngredientIdentity> ingredients
    )
    {
        Expression? combined = null;
        for (var i = 0; i < ingredients.Count; i++)
        {
            var branch = BuildBalanceIngredientBranch(x, ingredients[i]);
            combined = combined is null ? branch : Expression.OrElse(combined, branch);
        }

        return combined!;
    }

    private static Expression BuildBalanceIngredientBranch(
        ParameterExpression x,
        IngredientIdentity selection
    )
    {
        Expression? branch = null;

        if (selection.CanonicalIngredientId.HasValue)
        {
            var canonicalIdProp = Expression.Property(
                x,
                nameof(InventoryItemRow.CanonicalIngredientId)
            );
            var idHolder = new ValueHolder<Guid?>(selection.CanonicalIngredientId.Value);
            var idConst = Expression.Property(
                Expression.Constant(idHolder),
                nameof(ValueHolder<Guid?>.Value)
            );
            var idEq = Expression.Equal(canonicalIdProp, idConst);
            branch = idEq;
        }

        if (selection.IngredientKind is not null)
        {
            var canonicalIdProp = Expression.Property(
                x,
                nameof(InventoryItemRow.CanonicalIngredientId)
            );
            var hasCanonical = Expression.NotEqual(
                canonicalIdProp,
                Expression.Constant(null, typeof(Guid?))
            );
            var canonicalNav = Expression.Property(x, nameof(InventoryItemRow.CanonicalIngredient));
            var canonicalKind = Expression.Property(
                canonicalNav,
                nameof(CanonicalIngredientRow.Kind)
            );
            var storedKind = Expression.Property(x, nameof(InventoryItemRow.IngredientKind));
            var effectiveKind = Expression.Condition(hasCanonical, canonicalKind, storedKind);

            var kindHolder = new ValueHolder<string>(selection.IngredientKind);
            var kindConst = Expression.Property(
                Expression.Constant(kindHolder),
                nameof(ValueHolder<string>.Value)
            );
            var kindEq = Expression.Equal(effectiveKind, kindConst);

            branch = branch is null ? kindEq : Expression.AndAlso(branch, kindEq);
        }

        return branch!;
    }

    private static Expression BuildPackageIngredientsOr(
        ParameterExpression x,
        IReadOnlyList<IngredientIdentity> ingredients
    )
    {
        Expression? combined = null;
        for (var i = 0; i < ingredients.Count; i++)
        {
            var branch = BuildPackageIngredientBranch(x, ingredients[i]);
            combined = combined is null ? branch : Expression.OrElse(combined, branch);
        }

        return combined!;
    }

    private static Expression BuildPackageIngredientBranch(
        ParameterExpression x,
        IngredientIdentity selection
    )
    {
        Expression? branch = null;

        if (selection.CanonicalIngredientId.HasValue)
        {
            var canonicalIdProp = Expression.Property(
                x,
                nameof(InventoryItemRow.CanonicalIngredientId)
            );
            var idHolder = new ValueHolder<Guid?>(selection.CanonicalIngredientId.Value);
            var idConst = Expression.Property(
                Expression.Constant(idHolder),
                nameof(ValueHolder<Guid?>.Value)
            );
            var idEq = Expression.Equal(canonicalIdProp, idConst);
            branch = idEq;
        }

        if (selection.IngredientKind is not null)
        {
            var storedKind = Expression.Property(x, nameof(InventoryItemRow.IngredientKind));
            var kindHolder = new ValueHolder<string>(selection.IngredientKind);
            var kindConst = Expression.Property(
                Expression.Constant(kindHolder),
                nameof(ValueHolder<string>.Value)
            );
            var kindEq = Expression.Equal(storedKind, kindConst);

            branch = branch is null ? kindEq : Expression.AndAlso(branch, kindEq);
        }

        return branch!;
    }

    private static Expression BuildReservationIngredientsOr(
        ParameterExpression x,
        IReadOnlyList<IngredientIdentity> ingredients
    )
    {
        Expression? combined = null;
        for (var i = 0; i < ingredients.Count; i++)
        {
            var branch = BuildReservationIngredientBranch(x, ingredients[i]);
            combined = combined is null ? branch : Expression.OrElse(combined, branch);
        }

        return combined!;
    }

    private static Expression BuildReservationIngredientBranch(
        ParameterExpression x,
        IngredientIdentity selection
    )
    {
        Expression? branch = null;

        if (selection.CanonicalIngredientId.HasValue)
        {
            var canonicalIdProp = Expression.Property(
                x,
                nameof(InventoryReservationRow.CanonicalIngredientId)
            );
            var idHolder = new ValueHolder<Guid?>(selection.CanonicalIngredientId.Value);
            var idConst = Expression.Property(
                Expression.Constant(idHolder),
                nameof(ValueHolder<Guid?>.Value)
            );
            var idEq = Expression.Equal(canonicalIdProp, idConst);
            branch = idEq;
        }

        if (selection.IngredientKind is not null)
        {
            var canonicalIdProp = Expression.Property(
                x,
                nameof(InventoryReservationRow.CanonicalIngredientId)
            );
            var hasCanonical = Expression.NotEqual(
                canonicalIdProp,
                Expression.Constant(null, typeof(Guid?))
            );
            var canonicalNav = Expression.Property(
                x,
                nameof(InventoryReservationRow.CanonicalIngredient)
            );
            var canonicalKind = Expression.Property(
                canonicalNav,
                nameof(CanonicalIngredientRow.Kind)
            );
            var planNav = Expression.Property(
                x,
                nameof(InventoryReservationRow.BrewPlanIngredient)
            );
            var planKind = Expression.Property(
                planNav,
                nameof(BrewPlanIngredientRow.IngredientKind)
            );
            var effectiveKind = Expression.Condition(hasCanonical, canonicalKind, planKind);

            var kindHolder = new ValueHolder<string>(selection.IngredientKind);
            var kindConst = Expression.Property(
                Expression.Constant(kindHolder),
                nameof(ValueHolder<string>.Value)
            );
            var kindEq = Expression.Equal(effectiveKind, kindConst);

            branch = branch is null ? kindEq : Expression.AndAlso(branch, kindEq);
        }

        return branch!;
    }
}
