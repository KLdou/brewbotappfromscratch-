using System.Linq.Expressions;
using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Validation;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class CanonicalIngredientSearchRepository : ICanonicalIngredientSearchRepository
{
    private readonly IUnitOfWork unitOfWork;

    public CanonicalIngredientSearchRepository(IUnitOfWork unitOfWork)
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        this.unitOfWork = unitOfWork;
    }

    public async Task<int> CountMatchesAsync(
        CanonicalIngredientSearchQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateQuery(query);

        var queryable = this.BuildQuery(query);
        return await queryable.CountAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CanonicalIngredientCandidate>> ListMatchesAsync(
        CanonicalIngredientSearchQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateQuery(query);

        var queryable = this.BuildQuery(query);
        return await queryable
            .OrderBy(row => row.Name)
            .ThenBy(row => row.Id)
            .Skip(query.Offset)
            .Take(query.Limit)
            .Select(row => new CanonicalIngredientCandidate(
                new IngredientIdentity(row.Kind, row.Id),
                row.Name,
                row.ParentId.HasValue && row.CanonicalIngredient != null
                    ? new IngredientIdentity(
                        row.CanonicalIngredient.Kind,
                        row.CanonicalIngredient.Id
                    )
                    : null,
                row.CanonicalIngredient != null ? row.CanonicalIngredient.Name : null,
                row.IsActive
            ))
            .ToListAsync(cancellationToken);
    }

    private static void ValidateQuery(CanonicalIngredientSearchQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (
            query.Text is null
            || string.IsNullOrWhiteSpace(query.Text)
            || query.Text.Contains('\0', StringComparison.Ordinal)
            || query.Text != query.Text.Trim()
            || query.Text.Length > 200
        )
        {
            throw new ArgumentException(
                "Text must be non-empty, trimmed, and <= 200 characters.",
                nameof(query)
            );
        }

        if (query.Offset < 0)
        {
            throw new ArgumentException("Offset must be non-negative.", nameof(query));
        }

        if (query.Limit < 1 || query.Limit > 200)
        {
            throw new ArgumentException("Limit must be between 1 and 200.", nameof(query));
        }

        if (query.Ingredients is not null)
        {
            var selectionError = IngredientSelectionValidation.Validate(query.Ingredients);
            if (selectionError is not null)
            {
                throw new ArgumentException(
                    $"Invalid ingredients filter: {selectionError.Field}",
                    nameof(query)
                );
            }
        }
    }

    private IQueryable<CanonicalIngredientRow> BuildQuery(CanonicalIngredientSearchQuery query)
    {
        var pattern = query.Text.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_");

        var matches = this
            .unitOfWork.GetTable<CanonicalIngredientRow>()
            .Where(row =>
                (query.IncludeInactive || row.IsActive)
                && (
                    EF.Functions.ILike(row.Name, pattern, "!")
                    || row.Aliases.Any(alias => EF.Functions.ILike(alias, pattern, "!"))
                )
            );

        var selectionPredicate = SelectionPredicate(query.Ingredients);
        return matches.Where(selectionPredicate);
    }

    private static Expression<Func<CanonicalIngredientRow, bool>> SelectionPredicate(
        IReadOnlyList<IngredientIdentity>? ingredients
    )
    {
        if (ingredients is null || ingredients.Count == 0)
        {
            return row => true;
        }

        Expression<Func<CanonicalIngredientRow, bool>> predicate = row => false;
        foreach (var ingredient in ingredients)
        {
            var kind = ingredient.IngredientKind;
            var id = ingredient.CanonicalIngredientId;
            Expression<Func<CanonicalIngredientRow, bool>> branch = row =>
                (kind == null || row.Kind == kind) && (!id.HasValue || row.Id == id.Value);
            var parameter = predicate.Parameters[0];
            var body = new ParameterRebinder(branch.Parameters[0], parameter).Visit(branch.Body)!;
            predicate = Expression.Lambda<Func<CanonicalIngredientRow, bool>>(
                Expression.OrElse(predicate.Body, body),
                parameter
            );
        }

        return predicate;
    }

    private sealed class ParameterRebinder(ParameterExpression source, ParameterExpression target)
        : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node)
        {
            return node == source ? target : base.VisitParameter(node);
        }
    }
}
