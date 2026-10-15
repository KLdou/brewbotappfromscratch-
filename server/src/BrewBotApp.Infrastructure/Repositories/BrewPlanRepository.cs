using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class BrewPlanRepository : IBrewPlanRepository
{
    private readonly IUnitOfWork unitOfWork;

    public BrewPlanRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<QueryResult<BrewPlanPage>> ListPlansAsync(
        Guid ownerId,
        BrewPlanListQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(query);

        var plans = this
            .unitOfWork.GetTable<BrewPlanRow>()
            .AsNoTracking()
            .Where(row => row.UserId == ownerId);

        if (!query.IncludeArchived)
        {
            plans = plans.Where(row => row.ArchivedAt == null);
        }

        if (query.Statuses is { Count: > 0 })
        {
            plans = plans.Where(row => query.Statuses.Contains(row.Status));
        }

        if (!string.IsNullOrEmpty(query.Text))
        {
            var pattern =
                "%" + query.Text.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";
            plans = plans.Where(row => EF.Functions.ILike(row.Name, pattern, "!"));
        }

        var totalRows = await plans.CountAsync(cancellationToken);
        List<PlanListRow> rows;

        if (totalRows == 0 || query.Offset >= totalRows)
        {
            rows = [];
        }
        else
        {
            rows = await plans
                .OrderByDescending(row => row.UpdatedAt)
                .ThenBy(row => row.Id)
                .Skip(query.Offset)
                .Take(query.Limit)
                .Select(row => new PlanListRow
                {
                    PlanId = row.Id,
                    OwnerId = row.UserId,
                    Name = row.Name,
                    Status = row.Status,
                    SourceRecipeVersionId = row.SourceRecipeVersionId,
                    SourceRecipeName = row.SourceRecipeName,
                    SchedulePrecision = row.SchedulePrecision,
                    ScheduledOn = row.ScheduledOn,
                    ScheduledAt = row.ScheduledAt,
                    ScheduleTimeZone = row.ScheduleTimeZone,
                    CurrentRevisionId = row.CurrentRevisionId,
                    FrozenRevisionId = row.FrozenRevisionId,
                    FrozenAt = row.FrozenAt,
                    CreatedAt = row.CreatedAt,
                    UpdatedAt = row.UpdatedAt,
                    ArchivedAt = row.ArchivedAt,
                    CurrentRevision = this
                        .unitOfWork.GetTable<BrewPlanRevisionRow>()
                        .Where(revision =>
                            revision.UserId == ownerId
                            && revision.BrewPlanId == row.Id
                            && revision.Id == row.CurrentRevisionId
                        )
                        .Select(revision => new RevisionRow
                        {
                            Id = revision.Id,
                            OwnerId = revision.UserId,
                            PlanId = revision.BrewPlanId,
                            RevisionNumber = revision.RevisionNumber,
                            NameSnapshot = revision.NameSnapshot,
                            SourceRecipeVersionId = revision.SourceRecipeVersionId,
                            CreatedAt = revision.CreatedAt,
                            CalculationPolicyId = revision.CalculationPolicyId,
                            TargetVolumeMl = revision.TargetVolumeMl,
                            TargetVolumeBasis = revision.TargetVolumeBasis,
                            TargetOgBrix = revision.TargetOgBrix,
                            TargetFgBrix = revision.TargetFgBrix,
                            TargetAbvPercent = revision.TargetAbvPercent,
                            TargetIbu = revision.TargetIbu,
                            TargetColorEbc = revision.TargetColorEbc,
                            EfficiencyPercent = revision.EfficiencyPercent,
                            EfficiencyBasis = revision.EfficiencyBasis,
                            BeerStyle =
                                revision.BeerStyle == null
                                    ? null
                                    : new BeerStyleProjection
                                    {
                                        Id = revision.BeerStyle.Id,
                                        Standard = revision.BeerStyle.Standard,
                                        StandardVersion = revision.BeerStyle.StandardVersion,
                                        DatasetRevision = revision.BeerStyle.DatasetRevision,
                                        Code = revision.BeerStyle.Code,
                                        Name = revision.BeerStyle.Name,
                                    },
                        })
                        .FirstOrDefault(),
                })
                .ToListAsync(cancellationToken);
        }

        var items = new List<BrewPlanSummary>(rows.Count);
        foreach (var row in rows)
        {
            var guardError = ValidateRoot(ownerId, row);
            if (guardError is not null)
            {
                return QueryResult<BrewPlanPage>.Failure(guardError);
            }

            if (row.CurrentRevision is null)
            {
                return QueryResult<BrewPlanPage>.Failure(
                    new QueryError(QueryFailureKind.InvalidData, "CurrentRevisionId")
                );
            }

            items.Add(
                new BrewPlanSummary(
                    row.PlanId,
                    row.Name,
                    row.Status,
                    row.SourceRecipeVersionId,
                    row.SourceRecipeName,
                    new BrewPlanSchedule(
                        row.SchedulePrecision,
                        row.ScheduledOn,
                        row.ScheduledAt,
                        row.ScheduleTimeZone
                    ),
                    row.CurrentRevisionId,
                    row.FrozenRevisionId,
                    row.FrozenAt,
                    MapRevision(row.CurrentRevision),
                    row.CreatedAt,
                    row.UpdatedAt,
                    row.ArchivedAt
                )
            );
        }

        var hasMore = (long)query.Offset + items.Count < totalRows;
        return QueryResult<BrewPlanPage>.Success(
            new BrewPlanPage(query, items, totalRows, hasMore)
        );
    }

    public async Task<QueryResult<BrewPlanDetails>> GetPlanAsync(
        Guid ownerId,
        BrewPlanDetailsQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(query);

        var root = await this
            .unitOfWork.GetTable<BrewPlanRow>()
            .AsNoTracking()
            .Where(row => row.UserId == ownerId && row.Id == query.BrewPlanId)
            .Where(row => query.IncludeArchived || row.ArchivedAt == null)
            .Select(row => new PlanDetailRoot
            {
                PlanId = row.Id,
                OwnerId = row.UserId,
                Name = row.Name,
                Status = row.Status,
                SourceRecipeVersionId = row.SourceRecipeVersionId,
                SourceRecipeName = row.SourceRecipeName,
                SchedulePrecision = row.SchedulePrecision,
                ScheduledOn = row.ScheduledOn,
                ScheduledAt = row.ScheduledAt,
                ScheduleTimeZone = row.ScheduleTimeZone,
                CurrentRevisionId = row.CurrentRevisionId,
                FrozenRevisionId = row.FrozenRevisionId,
                FrozenAt = row.FrozenAt,
                Notes = row.Notes,
                ConcurrencyVersion = row.ConcurrencyVersion,
                CurrentCalculationId = row.CurrentCalculationId,
                CreatedAt = row.CreatedAt,
                UpdatedAt = row.UpdatedAt,
                ArchivedAt = row.ArchivedAt,
                CurrentRevision = this
                    .unitOfWork.GetTable<BrewPlanRevisionRow>()
                    .Where(revision =>
                        revision.UserId == ownerId
                        && revision.BrewPlanId == row.Id
                        && revision.Id == row.CurrentRevisionId
                    )
                    .Select(revision => new CurrentRevisionContext
                    {
                        Id = revision.Id,
                        OwnerId = revision.UserId,
                        PlanId = revision.BrewPlanId,
                        RevisionNumber = revision.RevisionNumber,
                    })
                    .FirstOrDefault(),
                Session = this
                    .unitOfWork.GetTable<BrewSessionRow>()
                    .Where(session => session.UserId == ownerId && session.BrewPlanId == row.Id)
                    .Select(session => new SessionProjection
                    {
                        Id = session.Id,
                        OwnerId = session.UserId,
                        PlanId = session.BrewPlanId,
                        Status = session.Status,
                        PlanRevisionId = session.PlanRevisionId,
                        ArchivedAt = session.ArchivedAt,
                    })
                    .FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (root is null)
        {
            return NotFound();
        }

        var rootGuardError = ValidateRoot(ownerId, root);
        if (rootGuardError is not null)
        {
            return QueryResult<BrewPlanDetails>.Failure(rootGuardError);
        }

        var revisionId = query.RevisionId ?? root.CurrentRevisionId;
        var revision = await this
            .unitOfWork.GetTable<BrewPlanRevisionRow>()
            .AsNoTracking()
            .Where(row =>
                row.UserId == ownerId && row.BrewPlanId == root.PlanId && row.Id == revisionId
            )
            .Select(row => new RevisionRow
            {
                Id = row.Id,
                OwnerId = row.UserId,
                PlanId = row.BrewPlanId,
                RevisionNumber = row.RevisionNumber,
                NameSnapshot = row.NameSnapshot,
                SourceRecipeVersionId = row.SourceRecipeVersionId,
                CreatedAt = row.CreatedAt,
                CalculationPolicyId = row.CalculationPolicyId,
                TargetVolumeMl = row.TargetVolumeMl,
                TargetVolumeBasis = row.TargetVolumeBasis,
                TargetOgBrix = row.TargetOgBrix,
                TargetFgBrix = row.TargetFgBrix,
                TargetAbvPercent = row.TargetAbvPercent,
                TargetIbu = row.TargetIbu,
                TargetColorEbc = row.TargetColorEbc,
                EfficiencyPercent = row.EfficiencyPercent,
                EfficiencyBasis = row.EfficiencyBasis,
                BeerStyle =
                    row.BeerStyle == null
                        ? null
                        : new BeerStyleProjection
                        {
                            Id = row.BeerStyle.Id,
                            Standard = row.BeerStyle.Standard,
                            StandardVersion = row.BeerStyle.StandardVersion,
                            DatasetRevision = row.BeerStyle.DatasetRevision,
                            Code = row.BeerStyle.Code,
                            Name = row.BeerStyle.Name,
                        },
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (revision is null)
        {
            return NotFound();
        }

        if (
            revision.Id != revisionId
            || revision.OwnerId != ownerId
            || revision.PlanId != root.PlanId
            || revision.RevisionNumber < 1
        )
        {
            return QueryResult<BrewPlanDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "RevisionId")
            );
        }

        var sessionReference = MapSessionReference(root);
        if (sessionReference.Error is not null)
        {
            return QueryResult<BrewPlanDetails>.Failure(sessionReference.Error);
        }

        var ingredients = await this
            .unitOfWork.GetTable<BrewPlanIngredientRow>()
            .AsNoTracking()
            .Where(row =>
                row.UserId == ownerId
                && row.BrewPlanId == root.PlanId
                && row.PlanRevisionId == revision.Id
            )
            .OrderBy(row => row.Position)
            .ThenBy(row => row.Id)
            .Select(row => new IngredientProjection
            {
                Id = row.Id,
                SourceRecipeVersionId = row.SourceRecipeVersionId,
                SourceIngredientId = row.SourceIngredientId,
                CanonicalIngredientId = row.CanonicalIngredientId,
                CanonicalKind =
                    row.CanonicalIngredient == null ? null : row.CanonicalIngredient.Kind,
                CanonicalName =
                    row.CanonicalIngredient == null ? null : row.CanonicalIngredient.Name,
                UnmappedPackageId = row.UnmappedPackageId,
                IngredientReferenceId = row.IngredientReferenceId,
                OriginalName = row.OriginalName,
                Amount = row.Amount,
                Unit = row.Unit,
                DeclaredIngredientKind = row.IngredientKind,
                Position = row.Position,
                Stage = row.Stage,
                PropertyBasis = row.PropertyBasis,
                StockMode = row.StockMode,
                ManufacturerName = row.ManufacturerName,
                CountryOfOrigin = row.CountryOfOrigin,
                Form = row.Form,
                CropYear = row.CropYear,
                AlphaAcidPercent = row.AlphaAcidPercent,
                ColorEbc = row.ColorEbc,
                ExtractPercent = row.ExtractPercent,
                ExtractBasis = row.ExtractBasis,
                MoisturePercent = row.MoisturePercent,
                ConcentrationPercent = row.ConcentrationPercent,
                ConcentrationBasis = row.ConcentrationBasis,
                DensityGPerMl = row.DensityGPerMl,
                GrainState = row.GrainState,
            })
            .ToListAsync(cancellationToken);

        var steps = await this
            .unitOfWork.GetTable<BrewPlanStepRow>()
            .AsNoTracking()
            .Where(row =>
                row.UserId == ownerId
                && row.BrewPlanId == root.PlanId
                && row.PlanRevisionId == revision.Id
            )
            .OrderBy(row => row.Position)
            .ThenBy(row => row.Id)
            .Select(row => new StepProjection
            {
                Id = row.Id,
                ParentStepId = row.ParentStepId,
                IngredientId = row.IngredientId,
                SourceRecipeVersionId = row.SourceRecipeVersionId,
                SourceStepId = row.SourceStepId,
                Kind = row.Kind,
                Position = row.Position,
                Name = row.Name,
                Description = row.Description,
                DurationSeconds = row.DurationSeconds,
                RelativeOffsetSeconds = row.RelativeOffsetSeconds,
                TemperatureMinC = row.TemperatureMinC,
                TemperatureMaxC = row.TemperatureMaxC,
                PhMin = row.PhMin,
                PhMax = row.PhMax,
                ExpectedMeasurement = row.ExpectedMeasurement,
            })
            .ToListAsync(cancellationToken);

        if (ingredients.Any(item => item.SourceRecipeVersionId != revision.SourceRecipeVersionId))
        {
            return QueryResult<BrewPlanDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "Ingredients")
            );
        }

        if (steps.Any(item => item.SourceRecipeVersionId != revision.SourceRecipeVersionId))
        {
            return QueryResult<BrewPlanDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "Steps")
            );
        }

        var ingredientIds = ingredients.Select(item => item.Id).ToHashSet();
        var stepIds = steps.Select(item => item.Id).ToHashSet();
        if (
            steps.Any(step =>
                (step.ParentStepId is not null && !stepIds.Contains(step.ParentStepId.Value))
                || (
                    step.IngredientId is not null
                    && !ingredientIds.Contains(step.IngredientId.Value)
                )
            )
        )
        {
            return QueryResult<BrewPlanDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "Steps")
            );
        }

        var metadata = new BrewPlanMetadata(
            root.PlanId,
            root.Name,
            root.Status,
            root.SourceRecipeVersionId,
            root.SourceRecipeName,
            new BrewPlanSchedule(
                root.SchedulePrecision,
                root.ScheduledOn,
                root.ScheduledAt,
                root.ScheduleTimeZone
            ),
            root.CurrentRevisionId,
            root.FrozenRevisionId,
            root.FrozenAt,
            root.Notes,
            root.ConcurrencyVersion,
            root.CurrentCalculationId,
            root.CreatedAt,
            root.UpdatedAt,
            root.ArchivedAt
        );

        var ingredientResults = ingredients
            .Select(item => new BrewPlanIngredient(
                item.Id,
                BrewPlanIngredientIdentityMapper.Create(
                    item.CanonicalIngredientId,
                    item.CanonicalKind,
                    item.DeclaredIngredientKind
                ),
                item.DeclaredIngredientKind,
                item.CanonicalName,
                item.SourceRecipeVersionId,
                item.SourceIngredientId,
                item.UnmappedPackageId,
                item.IngredientReferenceId,
                item.OriginalName,
                item.Amount,
                item.Unit,
                item.Position,
                item.Stage,
                item.PropertyBasis,
                item.StockMode,
                item.ManufacturerName,
                item.CountryOfOrigin,
                item.Form,
                item.CropYear,
                item.AlphaAcidPercent,
                item.ColorEbc,
                item.ExtractPercent,
                item.ExtractBasis,
                item.MoisturePercent,
                item.ConcentrationPercent,
                item.ConcentrationBasis,
                item.DensityGPerMl,
                item.GrainState
            ))
            .ToList();
        var stepResults = steps
            .Select(item => new BrewPlanStep(
                item.Id,
                item.ParentStepId,
                item.IngredientId,
                item.SourceRecipeVersionId,
                item.SourceStepId,
                item.Kind,
                item.Position,
                item.Name,
                item.Description,
                item.DurationSeconds,
                item.RelativeOffsetSeconds,
                item.TemperatureMinC,
                item.TemperatureMaxC,
                item.PhMin,
                item.PhMax,
                item.ExpectedMeasurement
            ))
            .ToList();

        return QueryResult<BrewPlanDetails>.Success(
            new BrewPlanDetails(
                metadata,
                MapRevision(revision),
                revision.Id == root.CurrentRevisionId,
                revision.Id == root.FrozenRevisionId,
                ingredientResults,
                stepResults,
                sessionReference.Value
            )
        );
    }

    private static void ValidateOwner(Guid ownerId)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }
    }

    private static QueryError? ValidateRoot(Guid ownerId, PlanListRow row) =>
        BrewPlanReadGuard.ValidateRoot(
            ownerId,
            row.PlanId,
            row.CurrentRevisionId,
            row.FrozenRevisionId,
            row.FrozenAt,
            row.CurrentRevision?.Id,
            row.CurrentRevision?.OwnerId,
            row.CurrentRevision?.PlanId,
            row.CurrentRevision?.RevisionNumber
        );

    private static QueryError? ValidateRoot(Guid ownerId, PlanDetailRoot root) =>
        BrewPlanReadGuard.ValidateRoot(
            ownerId,
            root.PlanId,
            root.CurrentRevisionId,
            root.FrozenRevisionId,
            root.FrozenAt,
            root.CurrentRevision?.Id,
            root.CurrentRevision?.OwnerId,
            root.CurrentRevision?.PlanId,
            root.CurrentRevision?.RevisionNumber
        );

    private static (BrewPlanSessionReference? Value, QueryError? Error) MapSessionReference(
        PlanDetailRoot root
    )
    {
        if (root.Session is null)
        {
            return (null, null);
        }

        if (
            root.Session.Id == Guid.Empty
            || root.Session.OwnerId != root.OwnerId
            || root.Session.PlanId != root.PlanId
            || root.FrozenRevisionId is null
            || root.Session.PlanRevisionId != root.FrozenRevisionId
        )
        {
            return (null, new QueryError(QueryFailureKind.InvalidData, "SessionReference"));
        }

        return (
            new BrewPlanSessionReference(
                root.Session.Id,
                root.Session.Status,
                root.Session.PlanRevisionId,
                root.Session.ArchivedAt
            ),
            null
        );
    }

    private static BrewPlanRevisionSummary MapRevision(RevisionRow row) =>
        new(
            row.Id,
            row.RevisionNumber,
            row.NameSnapshot,
            row.SourceRecipeVersionId,
            row.CreatedAt,
            row.CalculationPolicyId,
            new BrewPlanTargets(
                row.TargetVolumeMl,
                row.TargetVolumeBasis,
                row.TargetOgBrix,
                row.TargetFgBrix,
                row.TargetAbvPercent,
                row.TargetIbu,
                row.TargetColorEbc,
                row.EfficiencyPercent,
                row.EfficiencyBasis
            ),
            row.BeerStyle is null
                ? null
                : new BrewPlanBeerStyle(
                    row.BeerStyle.Id,
                    row.BeerStyle.Standard,
                    row.BeerStyle.StandardVersion,
                    row.BeerStyle.DatasetRevision,
                    row.BeerStyle.Code,
                    row.BeerStyle.Name
                )
        );

    private static QueryResult<BrewPlanDetails> NotFound() =>
        QueryResult<BrewPlanDetails>.Failure(new QueryError(QueryFailureKind.NotFound));

    private sealed class PlanListRow
    {
        public Guid PlanId { get; init; }
        public Guid OwnerId { get; init; }
        public string Name { get; init; } = null!;
        public string Status { get; init; } = null!;
        public Guid SourceRecipeVersionId { get; init; }
        public string SourceRecipeName { get; init; } = null!;
        public string SchedulePrecision { get; init; } = null!;
        public DateOnly? ScheduledOn { get; init; }
        public DateTimeOffset? ScheduledAt { get; init; }
        public string? ScheduleTimeZone { get; init; }
        public Guid CurrentRevisionId { get; init; }
        public Guid? FrozenRevisionId { get; init; }
        public DateTimeOffset? FrozenAt { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public DateTimeOffset UpdatedAt { get; init; }
        public DateTimeOffset? ArchivedAt { get; init; }
        public RevisionRow? CurrentRevision { get; init; }
    }

    private sealed class PlanDetailRoot
    {
        public Guid PlanId { get; init; }
        public Guid OwnerId { get; init; }
        public string Name { get; init; } = null!;
        public string Status { get; init; } = null!;
        public Guid SourceRecipeVersionId { get; init; }
        public string SourceRecipeName { get; init; } = null!;
        public string SchedulePrecision { get; init; } = null!;
        public DateOnly? ScheduledOn { get; init; }
        public DateTimeOffset? ScheduledAt { get; init; }
        public string? ScheduleTimeZone { get; init; }
        public Guid CurrentRevisionId { get; init; }
        public Guid? FrozenRevisionId { get; init; }
        public DateTimeOffset? FrozenAt { get; init; }
        public string? Notes { get; init; }
        public long ConcurrencyVersion { get; init; }
        public Guid? CurrentCalculationId { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public DateTimeOffset UpdatedAt { get; init; }
        public DateTimeOffset? ArchivedAt { get; init; }
        public CurrentRevisionContext? CurrentRevision { get; init; }
        public SessionProjection? Session { get; init; }
    }

    private sealed class CurrentRevisionContext
    {
        public Guid Id { get; init; }
        public Guid OwnerId { get; init; }
        public Guid PlanId { get; init; }
        public int? RevisionNumber { get; init; }
    }

    private sealed class SessionProjection
    {
        public Guid Id { get; init; }
        public Guid OwnerId { get; init; }
        public Guid PlanId { get; init; }
        public string Status { get; init; } = null!;
        public Guid PlanRevisionId { get; init; }
        public DateTimeOffset? ArchivedAt { get; init; }
    }

    private sealed class RevisionRow
    {
        public Guid Id { get; init; }
        public Guid OwnerId { get; init; }
        public Guid PlanId { get; init; }
        public int RevisionNumber { get; init; }
        public string NameSnapshot { get; init; } = null!;
        public Guid SourceRecipeVersionId { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public Guid? CalculationPolicyId { get; init; }
        public decimal? TargetVolumeMl { get; init; }
        public string? TargetVolumeBasis { get; init; }
        public decimal? TargetOgBrix { get; init; }
        public decimal? TargetFgBrix { get; init; }
        public decimal? TargetAbvPercent { get; init; }
        public decimal? TargetIbu { get; init; }
        public decimal? TargetColorEbc { get; init; }
        public decimal? EfficiencyPercent { get; init; }
        public string? EfficiencyBasis { get; init; }
        public BeerStyleProjection? BeerStyle { get; init; }
    }

    private sealed class BeerStyleProjection
    {
        public Guid Id { get; init; }
        public string Standard { get; init; } = null!;
        public string StandardVersion { get; init; } = null!;
        public string DatasetRevision { get; init; } = null!;
        public string Code { get; init; } = null!;
        public string Name { get; init; } = null!;
    }

    private sealed class IngredientProjection
    {
        public Guid Id { get; init; }
        public Guid SourceRecipeVersionId { get; init; }
        public Guid? SourceIngredientId { get; init; }
        public Guid? CanonicalIngredientId { get; init; }
        public string? CanonicalKind { get; init; }
        public string? CanonicalName { get; init; }
        public Guid? UnmappedPackageId { get; init; }
        public Guid? IngredientReferenceId { get; init; }
        public string OriginalName { get; init; } = null!;
        public decimal Amount { get; init; }
        public string Unit { get; init; } = null!;
        public string? DeclaredIngredientKind { get; init; }
        public int Position { get; init; }
        public string Stage { get; init; } = null!;
        public string PropertyBasis { get; init; } = null!;
        public string StockMode { get; init; } = null!;
        public string? ManufacturerName { get; init; }
        public string? CountryOfOrigin { get; init; }
        public string? Form { get; init; }
        public int? CropYear { get; init; }
        public decimal? AlphaAcidPercent { get; init; }
        public decimal? ColorEbc { get; init; }
        public decimal? ExtractPercent { get; init; }
        public string? ExtractBasis { get; init; }
        public decimal? MoisturePercent { get; init; }
        public decimal? ConcentrationPercent { get; init; }
        public string? ConcentrationBasis { get; init; }
        public decimal? DensityGPerMl { get; init; }
        public string? GrainState { get; init; }
    }

    private sealed class StepProjection
    {
        public Guid Id { get; init; }
        public Guid? ParentStepId { get; init; }
        public Guid? IngredientId { get; init; }
        public Guid SourceRecipeVersionId { get; init; }
        public Guid? SourceStepId { get; init; }
        public string Kind { get; init; } = null!;
        public int Position { get; init; }
        public string Name { get; init; } = null!;
        public string? Description { get; init; }
        public int? DurationSeconds { get; init; }
        public int? RelativeOffsetSeconds { get; init; }
        public decimal? TemperatureMinC { get; init; }
        public decimal? TemperatureMaxC { get; init; }
        public decimal? PhMin { get; init; }
        public decimal? PhMax { get; init; }
        public string? ExpectedMeasurement { get; init; }
    }
}
