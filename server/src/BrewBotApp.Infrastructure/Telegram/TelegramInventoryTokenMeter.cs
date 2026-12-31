using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Telegram;

internal sealed class TelegramInventoryTokenMeter : IInventoryTokenMeter
{
    private readonly IServiceScopeFactory scopeFactory;
    private readonly int dailyTokenLimit;

    public TelegramInventoryTokenMeter(IServiceScopeFactory scopeFactory, int dailyTokenLimit)
    {
        this.scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        if (dailyTokenLimit <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(dailyTokenLimit),
                "Daily token limit must be positive."
            );
        }

        this.dailyTokenLimit = dailyTokenLimit;
    }

    public async Task<InventoryTokenAdmission> ReserveAsync(
        Guid ownerUserId,
        Guid correlationId,
        int requestedTokens,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (ownerUserId == Guid.Empty)
        {
            throw new ArgumentException("Owner user ID must be nonempty.", nameof(ownerUserId));
        }

        if (correlationId == Guid.Empty)
        {
            throw new ArgumentException("Correlation ID must be nonempty.", nameof(correlationId));
        }

        if (requestedTokens <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(requestedTokens),
                "Requested tokens must be positive."
            );
        }

        var attemptId = Guid.NewGuid();
        AiQuotaReservationResult? result;
        try
        {
            await using var scope = this.scopeFactory.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<IAiQuotaReservationStore>();
            result = await store.ReserveAsync(
                ownerUserId,
                attemptId,
                correlationId,
                AiQuotaResource.Tokens,
                requestedTokens,
                this.dailyTokenLimit,
                cancellationToken
            );
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return InventoryTokenAdmission.Failed();
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (result is null)
        {
            return InventoryTokenAdmission.Failed();
        }

        if (result.Status == AiQuotaReservationStatus.DeniedExhausted)
        {
            return
                !result.IsGranted
                && result.GrantedUnits == 0
                && result.UsageDay.HasValue
                && result.UsageDay.Value != default
                ? InventoryTokenAdmission.DeniedExhausted()
                : InventoryTokenAdmission.Failed();
        }

        if (
            result.Status != AiQuotaReservationStatus.Granted
            || !result.IsGranted
            || !result.UsageDay.HasValue
            || result.UsageDay.Value == default
            || result.GrantedUnits <= 0
            || result.GrantedUnits > requestedTokens
            || result.GrantedUnits > this.dailyTokenLimit
        )
        {
            return InventoryTokenAdmission.Failed();
        }

        return InventoryTokenAdmission.Granted(
            attemptId,
            result.GrantedUnits,
            result.UsageDay.Value
        );
    }

    public async Task<InventoryTokenSettlementStatus> SettleAsync(
        Guid ownerUserId,
        InventoryTokenAdmission admission,
        long chargedTokens,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (ownerUserId == Guid.Empty)
        {
            throw new ArgumentException("Owner user ID must be nonempty.", nameof(ownerUserId));
        }

        ArgumentNullException.ThrowIfNull(admission);

        if (chargedTokens < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(chargedTokens),
                "Charged tokens must be nonnegative."
            );
        }

        if (
            !admission.IsGranted
            || !admission.UsageDay.HasValue
            || admission.UsageDay.Value == default
        )
        {
            return InventoryTokenSettlementStatus.Failed;
        }

        AiQuotaSettlementResult? result;
        try
        {
            await using var scope = this.scopeFactory.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<IAiQuotaReservationStore>();
            result = await store.SettleAsync(
                ownerUserId,
                admission.AttemptId,
                chargedTokens,
                cancellationToken
            );
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return InventoryTokenSettlementStatus.Failed;
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (
            result is null
            || result.Status
                is not (AiQuotaSettlementStatus.Settled or AiQuotaSettlementStatus.AlreadySettled)
            || result.ChargedUnits != chargedTokens
            || !result.UsageDay.HasValue
            || result.UsageDay.Value != admission.UsageDay.Value
        )
        {
            return InventoryTokenSettlementStatus.Failed;
        }

        return InventoryTokenSettlementStatus.Settled;
    }
}
