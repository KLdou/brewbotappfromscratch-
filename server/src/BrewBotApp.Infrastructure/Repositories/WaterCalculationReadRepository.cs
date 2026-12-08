using BrewBotApp.Application.Persistence;
using BrewBotApp.Application.WaterChemistry;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class WaterCalculationReadRepository : IWaterCalculationReadRepository
{
    private const string reservationStatusActive = "Active";
    private const string gramUnit = "g";

    private readonly IUnitOfWork unitOfWork;

    public WaterCalculationReadRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<WaterPlanVolumeContext?> GetPlanWaterVolumeContextAsync(
        Guid ownerId,
        Guid brewPlanId,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateGuid(ownerId, nameof(ownerId));
        ValidateGuid(brewPlanId, nameof(brewPlanId));

        var planHeader = await BuildPlanHeaderQueryable(
                this.unitOfWork.GetTable<BrewPlanRow>(),
                this.unitOfWork.GetTable<BrewPlanRevisionRow>(),
                ownerId,
                brewPlanId
            )
            .SingleOrDefaultAsync(cancellationToken);

        if (planHeader is null)
        {
            return null;
        }

        var equipmentSnapshots = await BuildPlanEquipmentQueryable(
                this.unitOfWork.GetTable<BrewPlanEquipmentRow>(),
                ownerId,
                planHeader.PlanRevisionId
            )
            .ToListAsync(cancellationToken);

        var boilSteps = await BuildPlanBoilStepsQueryable(
                this.unitOfWork.GetTable<BrewPlanStepRow>(),
                ownerId,
                planHeader.PlanRevisionId
            )
            .ToListAsync(cancellationToken);

        var resolvedBoilDuration = ResolveBoilDuration(boilSteps);

        var grains = await BuildPlanGrainsQueryable(
                this.unitOfWork.GetTable<BrewPlanIngredientRow>(),
                ownerId,
                planHeader.PlanRevisionId,
                maltsOnly: false
            )
            .ToListAsync(cancellationToken);

        return new WaterPlanVolumeContext(
            planHeader.BrewPlanId,
            planHeader.PlanRevisionId,
            planHeader.TargetVolumeMl,
            planHeader.TargetVolumeBasis,
            equipmentSnapshots,
            resolvedBoilDuration,
            grains
        );
    }

    public async Task<WaterEquipmentVolumeContext?> GetEquipmentVolumeContextAsync(
        Guid ownerId,
        Guid equipmentId,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateGuid(ownerId, nameof(ownerId));
        ValidateGuid(equipmentId, nameof(equipmentId));

        return await BuildEquipmentVolumeQueryable(
                this.unitOfWork.GetTable<EquipmentRow>(),
                ownerId,
                equipmentId
            )
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<WaterPlanMashPhContext?> GetPlanMashPhContextAsync(
        Guid ownerId,
        Guid brewPlanId,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateGuid(ownerId, nameof(ownerId));
        ValidateGuid(brewPlanId, nameof(brewPlanId));

        var planHeader = await BuildPlanHeaderQueryable(
                this.unitOfWork.GetTable<BrewPlanRow>(),
                this.unitOfWork.GetTable<BrewPlanRevisionRow>(),
                ownerId,
                brewPlanId
            )
            .SingleOrDefaultAsync(cancellationToken);

        if (planHeader is null)
        {
            return null;
        }

        var mashWater = await BuildPlanMashWaterQueryable(
                this.unitOfWork.GetTable<BrewPlanWaterRow>(),
                ownerId,
                planHeader.PlanRevisionId
            )
            .FirstOrDefaultAsync(cancellationToken);

        var malts = await BuildPlanGrainsQueryable(
                this.unitOfWork.GetTable<BrewPlanIngredientRow>(),
                ownerId,
                planHeader.PlanRevisionId,
                maltsOnly: true
            )
            .ToListAsync(cancellationToken);

        return new WaterPlanMashPhContext(
            planHeader.BrewPlanId,
            planHeader.PlanRevisionId,
            mashWater?.VolumeMl,
            mashWater?.SourceName,
            mashWater?.SourceCaPpm,
            mashWater?.SourceMgPpm,
            mashWater?.SourceNaPpm,
            mashWater?.SourceClPpm,
            mashWater?.SourceSo4Ppm,
            mashWater?.SourceHco3Ppm,
            mashWater?.SourcePh,
            malts
        );
    }

    public async Task<
        IReadOnlyList<WaterSaltInventoryPackageRecord>
    > ListWaterSaltInventoryPackagesAsync(
        Guid ownerId,
        IReadOnlyCollection<Guid>? explicitPackageIds,
        IReadOnlyCollection<Guid>? explicitCanonicalIds,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateGuid(ownerId, nameof(ownerId));

        return await BuildSaltPackagesQueryable(
                this.unitOfWork.GetTable<InventoryItemRow>(),
                ownerId,
                explicitPackageIds,
                explicitCanonicalIds
            )
            .ToListAsync(cancellationToken);
    }

    public async Task<
        IReadOnlyList<WaterSaltInventoryReservationRecord>
    > ListActiveSaltReservationsAsync(
        Guid ownerId,
        IReadOnlyCollection<Guid> canonicalIds,
        IReadOnlyCollection<Guid> packageIds,
        Guid? excludeBrewPlanId,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateGuid(ownerId, nameof(ownerId));
        ArgumentNullException.ThrowIfNull(canonicalIds);
        ArgumentNullException.ThrowIfNull(packageIds);

        var canonicalIdArray = canonicalIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        var packageIdArray = packageIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        if (canonicalIdArray.Length == 0 && packageIdArray.Length == 0)
        {
            return [];
        }

        return await BuildActiveSaltReservationsQueryable(
                this.unitOfWork.GetTable<InventoryReservationRow>(),
                ownerId,
                canonicalIdArray,
                packageIdArray,
                excludeBrewPlanId
            )
            .ToListAsync(cancellationToken);
    }

    internal static IQueryable<PlanHeaderRow> BuildPlanHeaderQueryable(
        BrewBotDbContext dbContext,
        Guid ownerId,
        Guid brewPlanId
    ) =>
        BuildPlanHeaderQueryable(
            dbContext.Set<BrewPlanRow>(),
            dbContext.Set<BrewPlanRevisionRow>(),
            ownerId,
            brewPlanId
        );

    internal static IQueryable<PlanStepDurationRow> BuildPlanBoilStepsQueryable(
        BrewBotDbContext dbContext,
        Guid ownerId,
        Guid planRevisionId
    ) => BuildPlanBoilStepsQueryable(dbContext.Set<BrewPlanStepRow>(), ownerId, planRevisionId);

    internal static IQueryable<WaterPlanEquipmentVolumeSnapshot> BuildPlanEquipmentQueryable(
        BrewBotDbContext dbContext,
        Guid ownerId,
        Guid planRevisionId
    ) =>
        BuildPlanEquipmentQueryable(dbContext.Set<BrewPlanEquipmentRow>(), ownerId, planRevisionId);

    internal static IQueryable<WaterPlanGrainRow> BuildPlanGrainsQueryable(
        BrewBotDbContext dbContext,
        Guid ownerId,
        Guid planRevisionId,
        bool maltsOnly
    ) =>
        BuildPlanGrainsQueryable(
            dbContext.Set<BrewPlanIngredientRow>(),
            ownerId,
            planRevisionId,
            maltsOnly
        );

    internal static IQueryable<PlanMashWaterRow> BuildPlanMashWaterQueryable(
        BrewBotDbContext dbContext,
        Guid ownerId,
        Guid planRevisionId
    ) => BuildPlanMashWaterQueryable(dbContext.Set<BrewPlanWaterRow>(), ownerId, planRevisionId);

    internal static IQueryable<WaterEquipmentVolumeContext> BuildEquipmentVolumeQueryable(
        BrewBotDbContext dbContext,
        Guid ownerId,
        Guid equipmentId
    ) => BuildEquipmentVolumeQueryable(dbContext.Set<EquipmentRow>(), ownerId, equipmentId);

    internal static IQueryable<WaterSaltInventoryPackageRecord> BuildSaltPackagesQueryable(
        BrewBotDbContext dbContext,
        Guid ownerId,
        IReadOnlyCollection<Guid>? explicitPackageIds,
        IReadOnlyCollection<Guid>? explicitCanonicalIds
    ) =>
        BuildSaltPackagesQueryable(
            dbContext.Set<InventoryItemRow>(),
            ownerId,
            explicitPackageIds,
            explicitCanonicalIds
        );

    internal static IQueryable<WaterSaltInventoryReservationRecord> BuildActiveSaltReservationsQueryable(
        BrewBotDbContext dbContext,
        Guid ownerId,
        Guid[] canonicalIdArray,
        Guid[] packageIdArray,
        Guid? excludeBrewPlanId
    ) =>
        BuildActiveSaltReservationsQueryable(
            dbContext.Set<InventoryReservationRow>(),
            ownerId,
            canonicalIdArray,
            packageIdArray,
            excludeBrewPlanId
        );

    private static IQueryable<PlanHeaderRow> BuildPlanHeaderQueryable(
        IQueryable<BrewPlanRow> plans,
        IQueryable<BrewPlanRevisionRow> revisions,
        Guid ownerId,
        Guid brewPlanId
    ) =>
        from p in plans.AsNoTracking()
        join r in revisions.AsNoTracking()
            on new { p.UserId, RevisionId = p.FrozenRevisionId ?? p.CurrentRevisionId } equals new
            {
                r.UserId,
                RevisionId = r.Id,
            }
        where p.UserId == ownerId && p.Id == brewPlanId && p.ArchivedAt == null
        select new PlanHeaderRow(p.Id, r.Id, r.TargetVolumeMl, r.TargetVolumeBasis);

    private static IQueryable<WaterPlanEquipmentVolumeSnapshot> BuildPlanEquipmentQueryable(
        IQueryable<BrewPlanEquipmentRow> equipmentRows,
        Guid ownerId,
        Guid planRevisionId
    ) =>
        equipmentRows
            .AsNoTracking()
            .Where(e => e.UserId == ownerId && e.PlanRevisionId == planRevisionId)
            .OrderBy(e => e.CreatedAt)
            .ThenBy(e => e.Id)
            .Select(e => new WaterPlanEquipmentVolumeSnapshot(
                e.EquipmentId,
                e.Role,
                e.CapacityMl,
                e.WorkingMinMl,
                e.WorkingMaxMl,
                e.FermentationMaxMl,
                e.BoilOffMlPerHour
            ));

    private static IQueryable<PlanStepDurationRow> BuildPlanBoilStepsQueryable(
        IQueryable<BrewPlanStepRow> steps,
        Guid ownerId,
        Guid planRevisionId
    ) =>
        steps
            .AsNoTracking()
            .Where(s =>
                s.UserId == ownerId
                && s.PlanRevisionId == planRevisionId
                && s.Kind != "Fermentation"
                && s.DurationSeconds != null
                && s.DurationSeconds > 0
            )
            .OrderBy(s => s.Position)
            .ThenBy(s => s.Id)
            .Select(s => new PlanStepDurationRow(
                s.ParentStepId,
                s.Kind,
                s.Name,
                s.Description,
                s.DurationSeconds!.Value,
                s.BrewPlanIngredient != null ? s.BrewPlanIngredient.Stage : null
            ));

    private static TimeSpan? ResolveBoilDuration(IReadOnlyList<PlanStepDurationRow> steps)
    {
        long namedBoilSeconds = 0;
        var hasNamedBoil = false;
        long stageBoilSeconds = 0;
        var hasStageBoil = false;

        foreach (var step in steps)
        {
            if (step.ParentStepId.HasValue || step.DurationSeconds <= 0)
            {
                continue;
            }

            if (IsBoilStepText(step.Name) || IsBoilStepText(step.Description))
            {
                namedBoilSeconds += step.DurationSeconds;
                hasNamedBoil = true;
            }
            else if (
                string.Equals(step.Kind, "Timed", StringComparison.Ordinal)
                && string.Equals(step.IngredientStage, "Boil", StringComparison.Ordinal)
            )
            {
                stageBoilSeconds += step.DurationSeconds;
                hasStageBoil = true;
            }
        }

        if (!hasNamedBoil && !hasStageBoil)
        {
            return null;
        }

        var selectedSeconds = hasNamedBoil ? namedBoilSeconds : stageBoilSeconds;
        var maxSeconds = (long)TimeSpan.MaxValue.TotalSeconds;
        return selectedSeconds > maxSeconds
            ? TimeSpan.MaxValue
            : TimeSpan.FromSeconds(selectedSeconds);
    }

    private static bool IsBoilStepText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        return text.Contains("boil", StringComparison.OrdinalIgnoreCase)
            || text.Contains("кип", StringComparison.OrdinalIgnoreCase);
    }

    private static IQueryable<WaterPlanGrainRow> BuildPlanGrainsQueryable(
        IQueryable<BrewPlanIngredientRow> ingredients,
        Guid ownerId,
        Guid planRevisionId,
        bool maltsOnly
    )
    {
        var query = ingredients
            .AsNoTracking()
            .Where(i => i.UserId == ownerId && i.PlanRevisionId == planRevisionId);

        query = maltsOnly
            ? query.Where(i => i.IngredientKind == "Malt")
            : query.Where(i =>
                i.IngredientKind == "Malt" || (i.IngredientKind == "Adjunct" && i.Stage == "Mash")
            );

        return query
            .OrderBy(i => i.Position)
            .ThenBy(i => i.Id)
            .Select(i => new WaterPlanGrainRow(
                i.Id,
                i.OriginalName,
                i.Amount,
                i.Unit,
                i.IngredientKind,
                i.Stage
            ));
    }

    private static IQueryable<WaterEquipmentVolumeContext> BuildEquipmentVolumeQueryable(
        IQueryable<EquipmentRow> equipment,
        Guid ownerId,
        Guid equipmentId
    ) =>
        equipment
            .AsNoTracking()
            .Where(e => e.UserId == ownerId && e.Id == equipmentId && e.ArchivedAt == null)
            .Select(e => new WaterEquipmentVolumeContext(
                e.Id,
                e.Kind,
                e.CapacityMl,
                e.WorkingMinMl,
                e.WorkingRecommendedMl,
                e.WorkingMaxMl,
                e.FermentationMaxMl,
                e.BoilOffMlPerHour
            ));

    private static IQueryable<PlanMashWaterRow> BuildPlanMashWaterQueryable(
        IQueryable<BrewPlanWaterRow> waterGroups,
        Guid ownerId,
        Guid planRevisionId
    ) =>
        waterGroups
            .AsNoTracking()
            .Where(w =>
                w.UserId == ownerId && w.PlanRevisionId == planRevisionId && w.Kind == "Mash"
            )
            .OrderBy(w => w.Id)
            .Select(w => new PlanMashWaterRow(
                w.VolumeMl,
                w.SourceName,
                w.SourceCaPpm,
                w.SourceMgPpm,
                w.SourceNaPpm,
                w.SourceClPpm,
                w.SourceSo4Ppm,
                w.SourceHco3Ppm,
                w.SourcePh
            ));

    private static IQueryable<WaterSaltInventoryPackageRecord> BuildSaltPackagesQueryable(
        IQueryable<InventoryItemRow> items,
        Guid ownerId,
        IReadOnlyCollection<Guid>? explicitPackageIds,
        IReadOnlyCollection<Guid>? explicitCanonicalIds
    )
    {
        var packageIdArray =
            explicitPackageIds?.Where(id => id != Guid.Empty).Distinct().ToArray() ?? [];
        var canonicalIdArray =
            explicitCanonicalIds?.Where(id => id != Guid.Empty).Distinct().ToArray() ?? [];

        var baseQuery = items
            .AsNoTracking()
            .Where(x => x.UserId == ownerId && x.ArchivedAt == null && x.CurrentAmount > 0m);

        baseQuery = (packageIdArray.Length > 0, canonicalIdArray.Length > 0) switch
        {
            (true, true) => baseQuery.Where(x =>
                x.IngredientKind == "WaterAddition"
                || (x.CanonicalIngredient != null && x.CanonicalIngredient.Kind == "WaterAddition")
                || packageIdArray.Contains(x.Id)
                || (
                    x.CanonicalIngredientId != null
                    && canonicalIdArray.Contains(x.CanonicalIngredientId.Value)
                )
            ),
            (true, false) => baseQuery.Where(x =>
                x.IngredientKind == "WaterAddition"
                || (x.CanonicalIngredient != null && x.CanonicalIngredient.Kind == "WaterAddition")
                || packageIdArray.Contains(x.Id)
            ),
            (false, true) => baseQuery.Where(x =>
                x.IngredientKind == "WaterAddition"
                || (x.CanonicalIngredient != null && x.CanonicalIngredient.Kind == "WaterAddition")
                || (
                    x.CanonicalIngredientId != null
                    && canonicalIdArray.Contains(x.CanonicalIngredientId.Value)
                )
            ),
            (false, false) => baseQuery.Where(x =>
                x.IngredientKind == "WaterAddition"
                || (x.CanonicalIngredient != null && x.CanonicalIngredient.Kind == "WaterAddition")
            ),
        };

        return baseQuery
            .OrderBy(x => x.Id)
            .Select(x => new WaterSaltInventoryPackageRecord(
                x.Id,
                x.CanonicalIngredientId,
                x.CanonicalIngredient != null ? x.CanonicalIngredient.Name : null,
                x.OriginalName,
                x.CanonicalIngredient != null ? x.CanonicalIngredient.Kind : x.IngredientKind,
                x.CurrentAmount,
                x.InitialUnit,
                x.Form,
                x.ConcentrationPercent,
                x.ConcentrationBasis,
                x.BestBefore
            ));
    }

    private static IQueryable<WaterSaltInventoryReservationRecord> BuildActiveSaltReservationsQueryable(
        IQueryable<InventoryReservationRow> reservations,
        Guid ownerId,
        Guid[] canonicalIdArray,
        Guid[] packageIdArray,
        Guid? excludeBrewPlanId
    )
    {
        var baseQuery = reservations
            .AsNoTracking()
            .Where(r =>
                r.UserId == ownerId
                && r.Status == reservationStatusActive
                && r.RequiredUnit == gramUnit
                && r.ReservedAmount > 0m
            );

        if (excludeBrewPlanId.HasValue)
        {
            var excluded = excludeBrewPlanId.Value;
            baseQuery = baseQuery.Where(r => r.BrewPlanId != excluded);
        }

        IQueryable<InventoryReservationRow> filtered = (
            canonicalIdArray.Length > 0,
            packageIdArray.Length > 0
        ) switch
        {
            (true, true) => baseQuery.Where(r =>
                (r.InventoryItemId != null && packageIdArray.Contains(r.InventoryItemId.Value))
                || (
                    r.InventoryItemId == null
                    && r.CanonicalIngredientId != null
                    && canonicalIdArray.Contains(r.CanonicalIngredientId.Value)
                )
            ),
            (false, true) => baseQuery.Where(r =>
                r.InventoryItemId != null && packageIdArray.Contains(r.InventoryItemId.Value)
            ),
            (true, false) => baseQuery.Where(r =>
                r.InventoryItemId == null
                && r.CanonicalIngredientId != null
                && canonicalIdArray.Contains(r.CanonicalIngredientId.Value)
            ),
            _ => throw new InvalidOperationException(),
        };

        return filtered.Select(r => new WaterSaltInventoryReservationRecord(
            r.BrewPlanId,
            r.InventoryItemId,
            r.CanonicalIngredientId,
            r.ReservedAmount
        ));
    }

    private static void ValidateGuid(Guid id, string paramName)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Identifier cannot be empty.", paramName);
        }
    }

    internal sealed record PlanHeaderRow(
        Guid BrewPlanId,
        Guid PlanRevisionId,
        decimal? TargetVolumeMl,
        string? TargetVolumeBasis
    );

    internal sealed record PlanStepDurationRow(
        Guid? ParentStepId,
        string Kind,
        string Name,
        string? Description,
        int DurationSeconds,
        string? IngredientStage
    );

    internal sealed record PlanMashWaterRow(
        decimal? VolumeMl,
        string? SourceName,
        decimal? SourceCaPpm,
        decimal? SourceMgPpm,
        decimal? SourceNaPpm,
        decimal? SourceClPpm,
        decimal? SourceSo4Ppm,
        decimal? SourceHco3Ppm,
        decimal? SourcePh
    );
}
