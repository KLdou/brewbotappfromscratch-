namespace BrewBotApp.Infrastructure.Repositories;

internal enum AiQuotaSettlementStatus
{
    Settled = 1,
    AlreadySettled = 2,
    Conflict = 3,
    NotFound = 4,
}
