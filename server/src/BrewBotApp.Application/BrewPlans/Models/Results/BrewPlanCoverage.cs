namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanCoverage(
    Guid BrewPlanId,
    string PlanStatus,
    Guid SelectedRevisionId,
    int SelectedRevisionNumber,
    bool IsCurrentRevision,
    bool IsFrozen,
    IReadOnlyList<BrewPlanIngredientCoverageLine> Lines,
    int SufficientLineCount,
    int ShortfallLineCount,
    int AssumedAvailableLineCount,
    int UnmappedLineCount
);
