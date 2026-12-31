namespace BrewBotApp.Infrastructure.Repositories;

/// <summary>
/// Internal atomic daily quota reservation store for model tokens and audio transcription seconds.
/// Future callers must follow this contract:
/// <list type="bullet">
///   <item>Pass trusted internal identifiers and positive limits on a clean scoped
///     <c>BrewBotDbContext</c> / <c>IUnitOfWork</c> (no active transaction or pending changes).</item>
///   <item>Invoke paid provider work only when <see cref="ReserveAsync"/> returns
///     <see cref="AiQuotaReservationStatus.Granted"/> after its transaction commits.</item>
///   <item>Never retry provider work on <see cref="AiQuotaReservationStatus.AttemptConflict"/>,
///     <see cref="AiQuotaReservationStatus.DeniedExhausted"/>,
///     <see cref="AiQuotaReservationStatus.OwnerNotFound"/>, cancellation, or persistence errors.</item>
///   <item>Call <see cref="SettleAsync"/> once with actual nonnegative usage (which may exceed the
///     reserved amount for overrun). Unsettled or crashed attempts intentionally stay charged at
///     their reserved units for their original UTC day.</item>
///   <item>Perform no remote provider calls inside store transactions and keep no in-memory
///     allowance cache.</item>
/// </list>
/// </summary>
internal interface IAiQuotaReservationStore
{
    Task<AiQuotaReservationResult> ReserveAsync(
        Guid ownerId,
        Guid attemptId,
        Guid correlationId,
        AiQuotaResource resource,
        int requestedUnits,
        int dailyLimit,
        CancellationToken cancellationToken = default
    );

    Task<AiQuotaSettlementResult> SettleAsync(
        Guid ownerId,
        Guid attemptId,
        long chargedUnits,
        CancellationToken cancellationToken = default
    );
}
