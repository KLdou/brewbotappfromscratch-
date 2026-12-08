namespace BrewBotApp.Application.WaterChemistry;

public interface IWaterCalculationReadRepository
{
    Task<WaterPlanVolumeContext?> GetPlanWaterVolumeContextAsync(
        Guid ownerId,
        Guid brewPlanId,
        CancellationToken cancellationToken = default
    );

    Task<WaterEquipmentVolumeContext?> GetEquipmentVolumeContextAsync(
        Guid ownerId,
        Guid equipmentId,
        CancellationToken cancellationToken = default
    );

    Task<WaterPlanMashPhContext?> GetPlanMashPhContextAsync(
        Guid ownerId,
        Guid brewPlanId,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<WaterSaltInventoryPackageRecord>> ListWaterSaltInventoryPackagesAsync(
        Guid ownerId,
        IReadOnlyCollection<Guid>? explicitPackageIds,
        IReadOnlyCollection<Guid>? explicitCanonicalIds,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<WaterSaltInventoryReservationRecord>> ListActiveSaltReservationsAsync(
        Guid ownerId,
        IReadOnlyCollection<Guid> canonicalIds,
        IReadOnlyCollection<Guid> packageIds,
        Guid? excludeBrewPlanId,
        CancellationToken cancellationToken = default
    );
}

public sealed record WaterPlanVolumeContext(
    Guid BrewPlanId,
    Guid PlanRevisionId,
    decimal? TargetVolumeMl,
    string? TargetVolumeBasis,
    IReadOnlyList<WaterPlanEquipmentVolumeSnapshot> EquipmentSnapshots,
    TimeSpan? BoilDuration,
    IReadOnlyList<WaterPlanGrainRow> Grains
);

public sealed record WaterPlanEquipmentVolumeSnapshot(
    Guid EquipmentId,
    string Role,
    decimal? CapacityMl,
    decimal? WorkingMinMl,
    decimal? WorkingMaxMl,
    decimal? FermentationMaxMl,
    decimal? BoilOffMlPerHour
);

public sealed record WaterPlanGrainRow(
    Guid IngredientId,
    string OriginalName,
    decimal Amount,
    string Unit,
    string? IngredientKind,
    string Stage
);

public sealed record WaterEquipmentVolumeContext(
    Guid EquipmentId,
    string Kind,
    decimal? CapacityMl,
    decimal? WorkingMinMl,
    decimal? WorkingRecommendedMl,
    decimal? WorkingMaxMl,
    decimal? FermentationMaxMl,
    decimal? BoilOffMlPerHour
);

public sealed record WaterPlanMashPhContext(
    Guid BrewPlanId,
    Guid PlanRevisionId,
    decimal? MashVolumeMl,
    string? MashSourceName,
    decimal? MashSourceCaPpm,
    decimal? MashSourceMgPpm,
    decimal? MashSourceNaPpm,
    decimal? MashSourceClPpm,
    decimal? MashSourceSo4Ppm,
    decimal? MashSourceHco3Ppm,
    decimal? MashSourcePh,
    IReadOnlyList<WaterPlanGrainRow> Malts
);

public sealed record WaterSaltInventoryPackageRecord(
    Guid InventoryItemId,
    Guid? CanonicalIngredientId,
    string? CanonicalName,
    string OriginalName,
    string? IngredientKind,
    decimal CurrentAmount,
    string InitialUnit,
    string? Form,
    decimal? ConcentrationPercent,
    string? ConcentrationBasis,
    DateOnly? BestBefore
);

public sealed record WaterSaltInventoryReservationRecord(
    Guid BrewPlanId,
    Guid? InventoryItemId,
    Guid? CanonicalIngredientId,
    decimal ReservedAmount
);
