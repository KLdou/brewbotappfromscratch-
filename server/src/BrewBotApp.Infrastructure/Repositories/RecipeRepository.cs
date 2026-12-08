using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Application.Recipes;
using BrewBotApp.Application.Recipes.Models.Queries;
using BrewBotApp.Application.Recipes.Models.Results;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class RecipeRepository : IRecipeRepository
{
    private readonly IUnitOfWork unitOfWork;

    public RecipeRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<QueryResult<RecipePage>> ListRecipesAsync(
        Guid ownerId,
        RecipeListQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(query);

        var queryable = this
            .unitOfWork.GetTable<RecipeRow>()
            .AsNoTracking()
            .Where(row => row.UserId == ownerId && row.State == "Saved");

        if (!query.IncludeArchived)
        {
            queryable = queryable.Where(row => row.ArchivedAt == null);
        }

        if (!string.IsNullOrEmpty(query.Text))
        {
            var pattern =
                "%" + query.Text.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";
            queryable = queryable.Where(row => EF.Functions.ILike(row.Name, pattern, "!"));
        }

        var totalRows = await queryable.CountAsync(cancellationToken);

        var rows = await queryable
            .OrderByDescending(row => row.UpdatedAt)
            .ThenBy(row => row.Id)
            .Skip(query.Offset)
            .Take(query.Limit)
            .Select(row => new
            {
                row.Id,
                row.UserId,
                row.Name,
                row.Visibility,
                row.CreatedAt,
                row.UpdatedAt,
                row.ArchivedAt,
                row.CurrentVersionId,
                VersionId = row.RecipeVersion != null ? row.RecipeVersion.Id : (Guid?)null,
                VersionRecipeId = row.RecipeVersion != null
                    ? row.RecipeVersion.RecipeId
                    : (Guid?)null,
                VersionUserId = row.RecipeVersion != null ? row.RecipeVersion.UserId : (Guid?)null,
                RevisionNumber = row.RecipeVersion != null
                    ? row.RecipeVersion.RevisionNumber
                    : (int?)null,
                NameSnapshot = row.RecipeVersion != null ? row.RecipeVersion.NameSnapshot : null,
                ParentVersionId = row.RecipeVersion != null
                    ? row.RecipeVersion.ParentVersionId
                    : (Guid?)null,
                VersionCreatedAt = row.RecipeVersion != null
                    ? row.RecipeVersion.CreatedAt
                    : (DateTimeOffset?)null,
                AcceptedAt = row.RecipeVersion != null
                    ? row.RecipeVersion.AcceptedAt
                    : (DateTimeOffset?)null,
                CalculationPolicyId = row.RecipeVersion != null
                    ? row.RecipeVersion.CalculationPolicyId
                    : (Guid?)null,
                BeerStyleId = row.RecipeVersion != null && row.RecipeVersion.BeerStyle != null
                    ? row.RecipeVersion.BeerStyle.Id
                    : (Guid?)null,
                StyleStandard = row.RecipeVersion != null && row.RecipeVersion.BeerStyle != null
                    ? row.RecipeVersion.BeerStyle.Standard
                    : null,
                StyleStandardVersion = row.RecipeVersion != null
                && row.RecipeVersion.BeerStyle != null
                    ? row.RecipeVersion.BeerStyle.StandardVersion
                    : null,
                StyleDatasetRevision = row.RecipeVersion != null
                && row.RecipeVersion.BeerStyle != null
                    ? row.RecipeVersion.BeerStyle.DatasetRevision
                    : null,
                StyleCode = row.RecipeVersion != null && row.RecipeVersion.BeerStyle != null
                    ? row.RecipeVersion.BeerStyle.Code
                    : null,
                StyleName = row.RecipeVersion != null && row.RecipeVersion.BeerStyle != null
                    ? row.RecipeVersion.BeerStyle.Name
                    : null,
                TargetVolumeMl = row.RecipeVersion != null
                    ? row.RecipeVersion.TargetVolumeMl
                    : null,
                TargetVolumeBasis = row.RecipeVersion != null
                    ? row.RecipeVersion.TargetVolumeBasis
                    : null,
                TargetOgBrix = row.RecipeVersion != null ? row.RecipeVersion.TargetOgBrix : null,
                TargetFgBrix = row.RecipeVersion != null ? row.RecipeVersion.TargetFgBrix : null,
                TargetAbvPercent = row.RecipeVersion != null
                    ? row.RecipeVersion.TargetAbvPercent
                    : null,
                TargetIbu = row.RecipeVersion != null ? row.RecipeVersion.TargetIbu : null,
                TargetColorEbc = row.RecipeVersion != null
                    ? row.RecipeVersion.TargetColorEbc
                    : null,
                EfficiencyPercent = row.RecipeVersion != null
                    ? row.RecipeVersion.EfficiencyPercent
                    : null,
                EfficiencyBasis = row.RecipeVersion != null
                    ? row.RecipeVersion.EfficiencyBasis
                    : null,
            })
            .ToListAsync(cancellationToken);

        var items = new List<RecipeSummary>(rows.Count);
        foreach (var r in rows)
        {
            if (
                !r.CurrentVersionId.HasValue
                || r.VersionId != r.CurrentVersionId.Value
                || r.VersionRecipeId != r.Id
                || r.VersionUserId != ownerId
                || !r.AcceptedAt.HasValue
            )
            {
                return QueryResult<RecipePage>.Failure(
                    new QueryError(QueryFailureKind.InvalidData, "CurrentVersion")
                );
            }

            var style = r.BeerStyleId.HasValue
                ? new RecipeBeerStyle(
                    r.BeerStyleId.Value,
                    r.StyleStandard!,
                    r.StyleStandardVersion!,
                    r.StyleDatasetRevision!,
                    r.StyleCode!,
                    r.StyleName!
                )
                : null;

            var targets = new RecipeTargets(
                r.TargetVolumeMl,
                r.TargetVolumeBasis,
                r.TargetOgBrix,
                r.TargetFgBrix,
                r.TargetAbvPercent,
                r.TargetIbu,
                r.TargetColorEbc,
                r.EfficiencyPercent,
                r.EfficiencyBasis
            );

            var currentVersion = new RecipeVersionSummary(
                r.VersionId.Value,
                r.Id,
                r.RevisionNumber!.Value,
                r.NameSnapshot!,
                r.ParentVersionId,
                r.VersionCreatedAt!.Value,
                r.AcceptedAt.Value,
                style,
                targets,
                r.CalculationPolicyId
            );

            items.Add(
                new RecipeSummary(
                    r.Id,
                    r.Name,
                    r.Visibility,
                    r.CreatedAt,
                    r.UpdatedAt,
                    r.ArchivedAt,
                    currentVersion
                )
            );
        }

        var hasMore = (long)query.Offset + items.Count < totalRows;
        return QueryResult<RecipePage>.Success(new RecipePage(items, query, totalRows, hasMore));
    }

    public async Task<QueryResult<RecipeDetails>> GetVersionAsync(
        Guid ownerId,
        RecipeVersionQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(query);

        var rootQuery = this
            .unitOfWork.GetTable<RecipeRow>()
            .AsNoTracking()
            .Where(row =>
                row.Id == query.RecipeId && row.UserId == ownerId && row.State == "Saved"
            );

        if (!query.IncludeArchived)
        {
            rootQuery = rootQuery.Where(row => row.ArchivedAt == null);
        }

        var root = await rootQuery
            .Select(row => new
            {
                row.Id,
                row.UserId,
                row.Name,
                row.Visibility,
                row.CreatedAt,
                row.UpdatedAt,
                row.ArchivedAt,
                row.InternalNotes,
                row.PublicNotes,
                row.CopiedFromRecipeId,
                row.ConcurrencyVersion,
                row.CurrentVersionId,
                CurrentId = row.RecipeVersion != null ? row.RecipeVersion.Id : (Guid?)null,
                CurrentRecipeId = row.RecipeVersion != null
                    ? row.RecipeVersion.RecipeId
                    : (Guid?)null,
                CurrentUserId = row.RecipeVersion != null ? row.RecipeVersion.UserId : (Guid?)null,
                CurrentAcceptedAt = row.RecipeVersion != null
                    ? row.RecipeVersion.AcceptedAt
                    : (DateTimeOffset?)null,
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (root is null)
        {
            return QueryResult<RecipeDetails>.Failure(new QueryError(QueryFailureKind.NotFound));
        }

        if (
            !root.CurrentVersionId.HasValue
            || root.CurrentId != root.CurrentVersionId.Value
            || root.CurrentRecipeId != root.Id
            || root.CurrentUserId != ownerId
            || !root.CurrentAcceptedAt.HasValue
        )
        {
            return QueryResult<RecipeDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "CurrentVersion")
            );
        }

        var metadata = new RecipeMetadata(
            root.Id,
            root.Name,
            root.Visibility,
            root.CreatedAt,
            root.UpdatedAt,
            root.ArchivedAt,
            root.InternalNotes,
            root.PublicNotes,
            root.CopiedFromRecipeId,
            root.ConcurrencyVersion
        );

        Guid resolvedVersionId;
        bool isCurrent;

        if (query.VersionId is null || query.VersionId.Value == root.CurrentVersionId.Value)
        {
            resolvedVersionId = root.CurrentVersionId.Value;
            isCurrent = true;
        }
        else
        {
            resolvedVersionId = query.VersionId.Value;
            isCurrent = false;
        }

        var selected = await this
            .unitOfWork.GetTable<RecipeVersionRow>()
            .AsNoTracking()
            .Where(v =>
                v.Id == resolvedVersionId
                && v.RecipeId == query.RecipeId
                && v.UserId == ownerId
                && v.AcceptedAt != null
            )
            .Select(v => new
            {
                v.Id,
                v.RecipeId,
                v.RevisionNumber,
                v.NameSnapshot,
                v.ParentVersionId,
                v.CreatedAt,
                v.AcceptedAt,
                v.CalculationPolicyId,
                BeerStyleId = v.BeerStyle != null ? v.BeerStyle.Id : (Guid?)null,
                StyleStandard = v.BeerStyle != null ? v.BeerStyle.Standard : null,
                StyleStandardVersion = v.BeerStyle != null ? v.BeerStyle.StandardVersion : null,
                StyleDatasetRevision = v.BeerStyle != null ? v.BeerStyle.DatasetRevision : null,
                StyleCode = v.BeerStyle != null ? v.BeerStyle.Code : null,
                StyleName = v.BeerStyle != null ? v.BeerStyle.Name : null,
                v.TargetVolumeMl,
                v.TargetVolumeBasis,
                v.TargetOgBrix,
                v.TargetFgBrix,
                v.TargetAbvPercent,
                v.TargetIbu,
                v.TargetColorEbc,
                v.EfficiencyPercent,
                v.EfficiencyBasis,
                v.SourceKind,
                v.SourceUrl,
                v.SourceName,
                v.SourceAuthor,
                v.SourceFormat,
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (selected is null)
        {
            return QueryResult<RecipeDetails>.Failure(new QueryError(QueryFailureKind.NotFound));
        }

        var style = selected.BeerStyleId.HasValue
            ? new RecipeBeerStyle(
                selected.BeerStyleId.Value,
                selected.StyleStandard!,
                selected.StyleStandardVersion!,
                selected.StyleDatasetRevision!,
                selected.StyleCode!,
                selected.StyleName!
            )
            : null;

        var targets = new RecipeTargets(
            selected.TargetVolumeMl,
            selected.TargetVolumeBasis,
            selected.TargetOgBrix,
            selected.TargetFgBrix,
            selected.TargetAbvPercent,
            selected.TargetIbu,
            selected.TargetColorEbc,
            selected.EfficiencyPercent,
            selected.EfficiencyBasis
        );

        var selectedVersionSummary = new RecipeVersionSummary(
            selected.Id,
            selected.RecipeId,
            selected.RevisionNumber,
            selected.NameSnapshot,
            selected.ParentVersionId,
            selected.CreatedAt,
            selected.AcceptedAt!.Value,
            style,
            targets,
            selected.CalculationPolicyId
        );

        var selectedSource = new RecipeSource(
            selected.SourceKind,
            selected.SourceUrl,
            selected.SourceName,
            selected.SourceAuthor,
            selected.SourceFormat
        );

        var ingredientsData = await this
            .unitOfWork.GetTable<RecipeIngredientRow>()
            .AsNoTracking()
            .Where(x => x.RecipeVersionId == resolvedVersionId && x.UserId == ownerId)
            .OrderBy(x => x.Position)
            .ThenBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                DeclaredKind = x.IngredientKind,
                CanonicalId = x.CanonicalIngredientId,
                CanonicalKind = x.CanonicalIngredient != null ? x.CanonicalIngredient.Kind : null,
                CanonicalName = x.CanonicalIngredient != null ? x.CanonicalIngredient.Name : null,
                x.OriginalName,
                x.Amount,
                x.Unit,
                x.Position,
                x.Stage,
                x.Notes,
                x.ManufacturerName,
                x.CountryOfOrigin,
                x.Form,
                x.CropYear,
                x.AlphaAcidPercent,
                x.ColorEbc,
                x.ExtractPercent,
                x.MoisturePercent,
                x.ConcentrationPercent,
                x.DensityGPerMl,
                x.ExtractBasis,
                x.ConcentrationBasis,
                x.GrainState,
            })
            .ToListAsync(cancellationToken);

        var ingredients = ingredientsData
            .Select(x =>
            {
                string? identityKind = x.CanonicalId.HasValue ? x.CanonicalKind : x.DeclaredKind;
                var identity = new IngredientIdentity(identityKind, x.CanonicalId);
                return new RecipeIngredient(
                    x.Id,
                    identity,
                    x.DeclaredKind,
                    x.CanonicalName,
                    x.OriginalName,
                    x.Amount,
                    x.Unit,
                    x.Position,
                    x.Stage,
                    x.Notes,
                    x.ManufacturerName,
                    x.CountryOfOrigin,
                    x.Form,
                    x.CropYear,
                    x.AlphaAcidPercent,
                    x.ColorEbc,
                    x.ExtractPercent,
                    x.MoisturePercent,
                    x.ConcentrationPercent,
                    x.DensityGPerMl,
                    x.ExtractBasis,
                    x.ConcentrationBasis,
                    x.GrainState
                );
            })
            .ToList();

        var stepsData = await this
            .unitOfWork.GetTable<RecipeStepRow>()
            .AsNoTracking()
            .Where(x => x.RecipeVersionId == resolvedVersionId && x.UserId == ownerId)
            .OrderBy(x => x.ParentStepId.HasValue)
            .ThenBy(x => x.ParentStepId)
            .ThenBy(x => x.Position)
            .ThenBy(x => x.Id)
            .Select(x => new RecipeStep(
                x.Id,
                x.ParentStepId,
                x.IngredientId,
                x.Kind,
                x.Position,
                x.Name,
                x.Description,
                x.DurationSeconds,
                x.RelativeOffsetSeconds,
                x.TemperatureMinC,
                x.TemperatureMaxC,
                x.PhMin,
                x.PhMax,
                x.ExpectedMeasurement
            ))
            .ToListAsync(cancellationToken);

        return QueryResult<RecipeDetails>.Success(
            new RecipeDetails(
                metadata,
                root.CurrentVersionId.Value,
                isCurrent,
                selectedVersionSummary,
                selectedSource,
                ingredients,
                stepsData
            )
        );
    }
}
