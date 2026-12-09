namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanSubstitutionDifference(
    string PropertyName,
    string? OriginalValue,
    string? ReplacementValue
);

public sealed record BrewPlanSubstitutionPackageAvailability(
    Guid PackageId,
    string OriginalName,
    decimal CurrentAmount,
    decimal ReservedByOtherPlansAmount,
    decimal FreeAmount,
    string Unit,
    bool IsOpened,
    DateOnly? BestBeforeDate,
    bool IsExpired
);
