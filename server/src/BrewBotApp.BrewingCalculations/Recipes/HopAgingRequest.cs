namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record HopAgingRequest(
    decimal? InitialAlphaAcidPercent,
    decimal? HopStorageIndexPercent,
    decimal? StorageTempC,
    decimal? AgeDays,
    HopPackagingType? PackagingType = null,
    decimal? CustomStorageFactor = null
);
