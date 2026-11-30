using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class BrewPlanResourcesRepository : IBrewPlanResourcesRepository
{
    private readonly IUnitOfWork unitOfWork;

    public BrewPlanResourcesRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<QueryResult<BrewPlanResources>> GetResourcesAsync(
        Guid ownerId,
        BrewPlanResourcesQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateArguments(ownerId, query);

        var root = await this
            .unitOfWork.GetTable<BrewPlanRow>()
            .AsNoTracking()
            .Where(row => row.UserId == ownerId && row.Id == query.BrewPlanId)
            .Where(row => query.IncludeArchived || row.ArchivedAt == null)
            .Select(row => new RootProjection
            {
                PlanId = row.Id,
                OwnerId = row.UserId,
                SourceRecipeVersionId = row.SourceRecipeVersionId,
                CurrentRevisionId = row.CurrentRevisionId,
                FrozenRevisionId = row.FrozenRevisionId,
                FrozenAt = row.FrozenAt,
                CurrentRevision = this
                    .unitOfWork.GetTable<BrewPlanRevisionRow>()
                    .Where(revision =>
                        revision.UserId == ownerId
                        && revision.BrewPlanId == row.Id
                        && revision.Id == row.CurrentRevisionId
                    )
                    .Select(revision => new RevisionContextProjection
                    {
                        Id = revision.Id,
                        OwnerId = revision.UserId,
                        PlanId = revision.BrewPlanId,
                        RevisionNumber = revision.RevisionNumber,
                        SourceRecipeVersionId = revision.SourceRecipeVersionId,
                    })
                    .FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (root is null)
        {
            return NotFound();
        }

        var rootError = BrewPlanReadGuard.ValidateRoot(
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
        if (rootError is not null)
        {
            return QueryResult<BrewPlanResources>.Failure(rootError);
        }

        RevisionContextProjection selectedRevision;
        if (query.RevisionId is null || query.RevisionId.Value == root.CurrentRevisionId)
        {
            selectedRevision = root.CurrentRevision!;
        }
        else
        {
            var explicitRevisionId = query.RevisionId.Value;
            var fetched = await this
                .unitOfWork.GetTable<BrewPlanRevisionRow>()
                .AsNoTracking()
                .Where(row =>
                    row.UserId == ownerId
                    && row.BrewPlanId == root.PlanId
                    && row.Id == explicitRevisionId
                )
                .Select(row => new RevisionContextProjection
                {
                    Id = row.Id,
                    OwnerId = row.UserId,
                    PlanId = row.BrewPlanId,
                    RevisionNumber = row.RevisionNumber,
                    SourceRecipeVersionId = row.SourceRecipeVersionId,
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (fetched is null)
            {
                return NotFound();
            }

            var revisionError = BrewPlanResourcesReadGuard.ValidateSelectedRevision(
                ownerId,
                root.PlanId,
                explicitRevisionId,
                fetched.Id,
                fetched.OwnerId,
                fetched.PlanId,
                fetched.RevisionNumber
            );
            if (revisionError is not null)
            {
                return QueryResult<BrewPlanResources>.Failure(revisionError);
            }

            selectedRevision = fetched;
        }

        var equipmentRows = await this
            .unitOfWork.GetTable<BrewPlanEquipmentRow>()
            .AsNoTracking()
            .Where(row =>
                row.UserId == ownerId
                && row.BrewPlanId == root.PlanId
                && row.PlanRevisionId == selectedRevision.Id
            )
            .OrderBy(row => row.Role)
            .ThenBy(row => row.Id)
            .Select(row => new EquipmentProjection
            {
                LinkId = row.Id,
                OwnerId = row.UserId,
                PlanId = row.BrewPlanId,
                RevisionId = row.PlanRevisionId,
                EquipmentId = row.EquipmentId,
                PowerId = row.PowerId,
                Role = row.Role,
                NameSnapshot = row.NameSnapshot,
                CapacityMl = row.CapacityMl,
                WorkingMinMl = row.WorkingMinMl,
                WorkingMaxMl = row.WorkingMaxMl,
                FermentationMaxMl = row.FermentationMaxMl,
                Watts = row.Watts,
                HeatingCPerSecond = row.HeatingCPerSecond,
                BoilOffMlPerHour = row.BoilOffMlPerHour,
                CreatedAt = row.CreatedAt,
            })
            .ToListAsync(cancellationToken);

        var equipmentError = BrewPlanResourcesReadGuard.ValidateEquipment(
            ownerId,
            root.PlanId,
            selectedRevision.Id,
            equipmentRows
                .Select(item => new BrewPlanEquipmentContext(
                    item.LinkId,
                    item.EquipmentId,
                    item.OwnerId,
                    item.PlanId,
                    item.RevisionId,
                    item.Role,
                    item.NameSnapshot
                ))
                .ToArray()
        );
        if (equipmentError is not null)
        {
            return QueryResult<BrewPlanResources>.Failure(equipmentError);
        }

        var waterGroupRows = await this
            .unitOfWork.GetTable<BrewPlanWaterRow>()
            .AsNoTracking()
            .Where(row =>
                row.UserId == ownerId
                && row.BrewPlanId == root.PlanId
                && row.PlanRevisionId == selectedRevision.Id
            )
            .OrderBy(row =>
                row.Kind == "Mash" ? 0
                : row.Kind == "Sparge" ? 1
                : 2
            )
            .ThenBy(row => row.Id)
            .Select(row => new WaterGroupProjection
            {
                WaterGroupId = row.Id,
                OwnerId = row.UserId,
                PlanId = row.BrewPlanId,
                RevisionId = row.PlanRevisionId,
                Kind = row.Kind,
                WaterProfileId = row.WaterProfileId,
                SourceName = row.SourceName,
                VolumeMl = row.VolumeMl,
                SourceCaPpm = row.SourceCaPpm,
                SourceMgPpm = row.SourceMgPpm,
                SourceNaPpm = row.SourceNaPpm,
                SourceClPpm = row.SourceClPpm,
                SourceSo4Ppm = row.SourceSo4Ppm,
                SourceHco3Ppm = row.SourceHco3Ppm,
                SourcePh = row.SourcePh,
                TargetCaMinPpm = row.TargetCaMinPpm,
                TargetCaMaxPpm = row.TargetCaMaxPpm,
                TargetMgMinPpm = row.TargetMgMinPpm,
                TargetMgMaxPpm = row.TargetMgMaxPpm,
                TargetNaMinPpm = row.TargetNaMinPpm,
                TargetNaMaxPpm = row.TargetNaMaxPpm,
                TargetClMinPpm = row.TargetClMinPpm,
                TargetClMaxPpm = row.TargetClMaxPpm,
                TargetSo4MinPpm = row.TargetSo4MinPpm,
                TargetSo4MaxPpm = row.TargetSo4MaxPpm,
                TargetHco3MinPpm = row.TargetHco3MinPpm,
                TargetHco3MaxPpm = row.TargetHco3MaxPpm,
                PredictedCaPpm = row.PredictedCaPpm,
                PredictedMgPpm = row.PredictedMgPpm,
                PredictedNaPpm = row.PredictedNaPpm,
                PredictedClPpm = row.PredictedClPpm,
                PredictedSo4Ppm = row.PredictedSo4Ppm,
                PredictedHco3Ppm = row.PredictedHco3Ppm,
                TreatmentState = row.TreatmentState,
                CalculationMethod = row.CalculationMethod,
                Notes = row.Notes,
                CreatedAt = row.CreatedAt,
            })
            .ToListAsync(cancellationToken);

        var waterGroupError = BrewPlanResourcesReadGuard.ValidateWaterGroups(
            ownerId,
            root.PlanId,
            selectedRevision.Id,
            waterGroupRows
                .Select(group => new BrewPlanWaterGroupContext(
                    group.WaterGroupId,
                    group.OwnerId,
                    group.PlanId,
                    group.RevisionId,
                    group.Kind,
                    group.TreatmentState
                ))
                .ToArray()
        );
        if (waterGroupError is not null)
        {
            return QueryResult<BrewPlanResources>.Failure(waterGroupError);
        }

        var projectedGroupIds = waterGroupRows.Select(group => group.WaterGroupId).ToHashSet();

        var additionRows = await this
            .unitOfWork.GetTable<BrewPlanWaterAdditionRow>()
            .AsNoTracking()
            .Where(row =>
                row.UserId == ownerId
                && row.BrewPlanId == root.PlanId
                && row.PlanRevisionId == selectedRevision.Id
            )
            .OrderBy(row => row.Id)
            .Select(row => new WaterAdditionProjection
            {
                AdditionId = row.Id,
                OwnerId = row.UserId,
                PlanId = row.BrewPlanId,
                RevisionId = row.PlanRevisionId,
                WaterGroupId = row.WaterGroupId,
                ExpectedIngredientId = row.IngredientId,
                CreatedAt = row.CreatedAt,
                Ingredient = this
                    .unitOfWork.GetTable<BrewPlanIngredientRow>()
                    .Where(ing =>
                        ing.UserId == ownerId
                        && ing.BrewPlanId == root.PlanId
                        && ing.PlanRevisionId == selectedRevision.Id
                        && ing.Id == row.IngredientId
                    )
                    .Select(ing => new IngredientProjection
                    {
                        Id = ing.Id,
                        OwnerId = ing.UserId,
                        PlanId = ing.BrewPlanId,
                        PlanRevisionId = ing.PlanRevisionId,
                        SourceRecipeVersionId = ing.SourceRecipeVersionId,
                        SourceIngredientId = ing.SourceIngredientId,
                        CanonicalIngredientId = ing.CanonicalIngredientId,
                        CanonicalKind =
                            ing.CanonicalIngredient == null ? null : ing.CanonicalIngredient.Kind,
                        CanonicalName =
                            ing.CanonicalIngredient == null ? null : ing.CanonicalIngredient.Name,
                        UnmappedPackageId = ing.UnmappedPackageId,
                        IngredientReferenceId = ing.IngredientReferenceId,
                        OriginalName = ing.OriginalName,
                        Amount = ing.Amount,
                        Unit = ing.Unit,
                        DeclaredIngredientKind = ing.IngredientKind,
                        Position = ing.Position,
                        Stage = ing.Stage,
                        PropertyBasis = ing.PropertyBasis,
                        StockMode = ing.StockMode,
                        ManufacturerName = ing.ManufacturerName,
                        CountryOfOrigin = ing.CountryOfOrigin,
                        Form = ing.Form,
                        CropYear = ing.CropYear,
                        AlphaAcidPercent = ing.AlphaAcidPercent,
                        ColorEbc = ing.ColorEbc,
                        ExtractPercent = ing.ExtractPercent,
                        ExtractBasis = ing.ExtractBasis,
                        MoisturePercent = ing.MoisturePercent,
                        ConcentrationPercent = ing.ConcentrationPercent,
                        ConcentrationBasis = ing.ConcentrationBasis,
                        DensityGPerMl = ing.DensityGPerMl,
                        GrainState = ing.GrainState,
                    })
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        var additionsError = BrewPlanResourcesReadGuard.ValidateWaterAdditions(
            ownerId,
            root.PlanId,
            selectedRevision.Id,
            selectedRevision.SourceRecipeVersionId,
            projectedGroupIds,
            additionRows
                .Select(addition => new BrewPlanWaterAdditionContext(
                    addition.AdditionId,
                    addition.OwnerId,
                    addition.PlanId,
                    addition.RevisionId,
                    addition.WaterGroupId,
                    addition.ExpectedIngredientId,
                    addition.Ingredient is null
                        ? null
                        : new BrewPlanWaterAdditionIngredientContext(
                            addition.Ingredient.Id,
                            addition.Ingredient.OwnerId,
                            addition.Ingredient.PlanId,
                            addition.Ingredient.PlanRevisionId,
                            addition.Ingredient.SourceRecipeVersionId
                        )
                ))
                .ToArray()
        );
        if (additionsError is not null)
        {
            return QueryResult<BrewPlanResources>.Failure(additionsError);
        }

        var additionsByGroup = additionRows
            .GroupBy(row => row.WaterGroupId)
            .ToDictionary(
                group => group.Key,
                group =>
                    (IReadOnlyList<BrewPlanWaterAddition>)
                        group
                            .OrderBy(item => item.Ingredient!.Position)
                            .ThenBy(item => item.Ingredient!.Id)
                            .ThenBy(item => item.AdditionId)
                            .Select(item => new BrewPlanWaterAddition(
                                item.AdditionId,
                                item.CreatedAt,
                                MapIngredient(item.Ingredient!)
                            ))
                            .ToArray()
            );

        var context = new BrewPlanResourceContext(
            root.PlanId,
            selectedRevision.Id,
            selectedRevision.RevisionNumber,
            root.SourceRecipeVersionId,
            selectedRevision.SourceRecipeVersionId,
            selectedRevision.Id == root.CurrentRevisionId,
            selectedRevision.Id == root.FrozenRevisionId
        );

        var equipment = equipmentRows
            .OrderBy(item => item.Role, StringComparer.Ordinal)
            .ThenBy(item => item.LinkId)
            .Select(item => new BrewPlanEquipmentSnapshot(
                item.LinkId,
                item.EquipmentId,
                item.PowerId,
                item.Role,
                item.NameSnapshot,
                item.CapacityMl,
                item.WorkingMinMl,
                item.WorkingMaxMl,
                item.FermentationMaxMl,
                item.Watts,
                item.HeatingCPerSecond,
                item.BoilOffMlPerHour,
                item.CreatedAt
            ))
            .ToArray();

        var waterGroups = waterGroupRows
            .OrderBy(group => BrewPlanResourcesReadGuard.GetWaterKindOrder(group.Kind))
            .ThenBy(group => group.WaterGroupId)
            .Select(group => new BrewPlanWaterGroup(
                group.WaterGroupId,
                group.Kind,
                group.WaterProfileId,
                group.SourceName,
                group.VolumeMl,
                new BrewPlanWaterSource(
                    new BrewPlanWaterIons(
                        group.SourceCaPpm,
                        group.SourceMgPpm,
                        group.SourceNaPpm,
                        group.SourceClPpm,
                        group.SourceSo4Ppm,
                        group.SourceHco3Ppm
                    ),
                    group.SourcePh
                ),
                new BrewPlanWaterTarget(
                    new BrewPlanWaterIonRange(group.TargetCaMinPpm, group.TargetCaMaxPpm),
                    new BrewPlanWaterIonRange(group.TargetMgMinPpm, group.TargetMgMaxPpm),
                    new BrewPlanWaterIonRange(group.TargetNaMinPpm, group.TargetNaMaxPpm),
                    new BrewPlanWaterIonRange(group.TargetClMinPpm, group.TargetClMaxPpm),
                    new BrewPlanWaterIonRange(group.TargetSo4MinPpm, group.TargetSo4MaxPpm),
                    new BrewPlanWaterIonRange(group.TargetHco3MinPpm, group.TargetHco3MaxPpm)
                ),
                new BrewPlanWaterIons(
                    group.PredictedCaPpm,
                    group.PredictedMgPpm,
                    group.PredictedNaPpm,
                    group.PredictedClPpm,
                    group.PredictedSo4Ppm,
                    group.PredictedHco3Ppm
                ),
                group.TreatmentState,
                group.CalculationMethod,
                group.Notes,
                group.CreatedAt,
                additionsByGroup.TryGetValue(group.WaterGroupId, out var groupAdditions)
                    ? groupAdditions
                    : []
            ))
            .ToArray();

        return QueryResult<BrewPlanResources>.Success(
            new BrewPlanResources(context, equipment, waterGroups)
        );
    }

    private static void ValidateArguments(Guid ownerId, BrewPlanResourcesQuery query)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(query);

        if (query.BrewPlanId == Guid.Empty)
        {
            throw new ArgumentException("BrewPlan ID cannot be empty.", nameof(query));
        }

        if (query.RevisionId == Guid.Empty)
        {
            throw new ArgumentException("Revision ID cannot be empty.", nameof(query));
        }
    }

    private static BrewPlanIngredient MapIngredient(IngredientProjection item) =>
        new(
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
        );

    private static QueryResult<BrewPlanResources> NotFound() =>
        QueryResult<BrewPlanResources>.Failure(new QueryError(QueryFailureKind.NotFound));

    private sealed class RootProjection
    {
        public Guid PlanId { get; init; }
        public Guid OwnerId { get; init; }
        public Guid SourceRecipeVersionId { get; init; }
        public Guid CurrentRevisionId { get; init; }
        public Guid? FrozenRevisionId { get; init; }
        public DateTimeOffset? FrozenAt { get; init; }
        public RevisionContextProjection? CurrentRevision { get; init; }
    }

    private sealed class RevisionContextProjection
    {
        public Guid Id { get; init; }
        public Guid OwnerId { get; init; }
        public Guid PlanId { get; init; }
        public int RevisionNumber { get; init; }
        public Guid SourceRecipeVersionId { get; init; }
    }

    private sealed class EquipmentProjection
    {
        public Guid LinkId { get; init; }
        public Guid OwnerId { get; init; }
        public Guid PlanId { get; init; }
        public Guid RevisionId { get; init; }
        public Guid EquipmentId { get; init; }
        public Guid? PowerId { get; init; }
        public string Role { get; init; } = null!;
        public string NameSnapshot { get; init; } = null!;
        public decimal? CapacityMl { get; init; }
        public decimal? WorkingMinMl { get; init; }
        public decimal? WorkingMaxMl { get; init; }
        public decimal? FermentationMaxMl { get; init; }
        public int? Watts { get; init; }
        public decimal? HeatingCPerSecond { get; init; }
        public decimal? BoilOffMlPerHour { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
    }

    private sealed class WaterGroupProjection
    {
        public Guid WaterGroupId { get; init; }
        public Guid OwnerId { get; init; }
        public Guid PlanId { get; init; }
        public Guid RevisionId { get; init; }
        public string Kind { get; init; } = null!;
        public Guid? WaterProfileId { get; init; }
        public string? SourceName { get; init; }
        public decimal? VolumeMl { get; init; }
        public decimal? SourceCaPpm { get; init; }
        public decimal? SourceMgPpm { get; init; }
        public decimal? SourceNaPpm { get; init; }
        public decimal? SourceClPpm { get; init; }
        public decimal? SourceSo4Ppm { get; init; }
        public decimal? SourceHco3Ppm { get; init; }
        public decimal? SourcePh { get; init; }
        public decimal? TargetCaMinPpm { get; init; }
        public decimal? TargetCaMaxPpm { get; init; }
        public decimal? TargetMgMinPpm { get; init; }
        public decimal? TargetMgMaxPpm { get; init; }
        public decimal? TargetNaMinPpm { get; init; }
        public decimal? TargetNaMaxPpm { get; init; }
        public decimal? TargetClMinPpm { get; init; }
        public decimal? TargetClMaxPpm { get; init; }
        public decimal? TargetSo4MinPpm { get; init; }
        public decimal? TargetSo4MaxPpm { get; init; }
        public decimal? TargetHco3MinPpm { get; init; }
        public decimal? TargetHco3MaxPpm { get; init; }
        public decimal? PredictedCaPpm { get; init; }
        public decimal? PredictedMgPpm { get; init; }
        public decimal? PredictedNaPpm { get; init; }
        public decimal? PredictedClPpm { get; init; }
        public decimal? PredictedSo4Ppm { get; init; }
        public decimal? PredictedHco3Ppm { get; init; }
        public string TreatmentState { get; init; } = null!;
        public string? CalculationMethod { get; init; }
        public string? Notes { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
    }

    private sealed class WaterAdditionProjection
    {
        public Guid AdditionId { get; init; }
        public Guid OwnerId { get; init; }
        public Guid PlanId { get; init; }
        public Guid RevisionId { get; init; }
        public Guid WaterGroupId { get; init; }
        public Guid ExpectedIngredientId { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public IngredientProjection? Ingredient { get; init; }
    }

    private sealed class IngredientProjection
    {
        public Guid Id { get; init; }
        public Guid OwnerId { get; init; }
        public Guid PlanId { get; init; }
        public Guid PlanRevisionId { get; init; }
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
}
