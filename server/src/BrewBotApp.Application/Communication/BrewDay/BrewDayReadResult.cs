using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.Communication.BrewDay;

public enum BrewDayReadOutcome
{
    Unhandled = 1,
    Status = 2,
    Timers = 3,
    AuthenticationRequired = 4,
    PermissionDenied = 5,
    UnsupportedUpdateKind = 6,
    InvalidRequest = 7,
    SessionSelectionRequired = 8,
    QueryFailed = 9,
    InvalidQueryResponse = 10,
}

public sealed record BrewDayReadResult(
    BrewDayReadOutcome Outcome,
    Guid CorrelationId,
    BrewDayStatusView? Status = null,
    BrewDayTimersView? Timers = null,
    QueryFailureKind? QueryFailureKind = null
);
