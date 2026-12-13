using BrewBotApp.Application.BrewPlans.Models.Results;

namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record StartBrewSessionResult(
    bool Started,
    bool RequiresShortfallConfirmation,
    Guid? OperationId,
    BrewSessionDetails? SessionDetails,
    long? SessionConcurrencyVersion,
    long PlanConcurrencyVersion,
    BrewPlanCoverage Coverage,
    IReadOnlyList<BrewPlanEquipmentWarning> EquipmentWarnings,
    DateTimeOffset? CommittedAt,
    bool WasReplayed
);
