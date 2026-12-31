namespace BrewBotApp.Infrastructure.Repositories;

internal enum AiQuotaReservationStatus
{
    Granted = 1,
    DeniedExhausted = 2,
    AttemptConflict = 3,
    OwnerNotFound = 4,
}
