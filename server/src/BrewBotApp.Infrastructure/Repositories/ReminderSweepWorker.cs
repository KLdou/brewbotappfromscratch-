using BrewBotApp.Application.Notifications;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class ReminderSweepWorker : IReminderSweepWorker
{
    private readonly IServiceScopeFactory scopeFactory;
    private readonly TimeProvider timeProvider;

    public ReminderSweepWorker(IServiceScopeFactory scopeFactory, TimeProvider? timeProvider = null)
    {
        this.scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        this.timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<ReminderSweepTickResult> RunTickAsync(
        Guid workerId,
        TimeSpan leaseDuration,
        IReminderSendTransport transport,
        int pageSize,
        ReminderSweepCursor? continuation = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (workerId == Guid.Empty)
        {
            throw new ArgumentException("Worker ID must not be empty.", nameof(workerId));
        }

        if (leaseDuration.Ticks < TimeSpan.TicksPerMicrosecond)
        {
            throw new ArgumentOutOfRangeException(
                nameof(leaseDuration),
                leaseDuration,
                "Lease duration must be at least one microsecond."
            );
        }

        ArgumentNullException.ThrowIfNull(transport);
        ReminderSweepDiscoveryRepository.ValidateArguments(pageSize, continuation);

        var normalizedNow = InventoryAuditJson.TruncateToUtcMicroseconds(
            this.timeProvider.GetUtcNow()
        );

        if (leaseDuration > DateTimeOffset.MaxValue - normalizedNow)
        {
            throw new ArgumentOutOfRangeException(
                nameof(leaseDuration),
                leaseDuration,
                "Lease duration overflows the maximum representable UTC timestamp."
            );
        }

        ReminderSweepDiscoveryPage page;
        await using (var discoveryScope = this.scopeFactory.CreateAsyncScope())
        {
            var discoveryRepository =
                discoveryScope.ServiceProvider.GetRequiredService<IReminderSweepDiscoveryRepository>();
            page = await discoveryRepository.DiscoverAsync(
                pageSize,
                continuation,
                cancellationToken
            );
        }

        var claimedCount = 0;
        var sentCount = 0;
        var staleOrSkippedCount = 0;
        var errorCount = 0;

        foreach (var scope in page.Scopes)
        {
            cancellationToken.ThrowIfCancellationRequested();

            await using var itemScope = this.scopeFactory.CreateAsyncScope();
            var dispatchRepository =
                itemScope.ServiceProvider.GetRequiredService<IReminderDispatchRepository>();
            var sendService = itemScope.ServiceProvider.GetRequiredService<IReminderSendService>();

            var claimResult = await dispatchRepository.TryClaimAsync(
                scope,
                workerId,
                leaseDuration,
                cancellationToken
            );

            switch (claimResult.Status)
            {
                case ReminderDispatchClaimStatus.Claimed:
                    claimedCount++;
                    var sendResult = await sendService.SendAsync(
                        claimResult.Claim!,
                        transport,
                        cancellationToken
                    );
                    switch (sendResult.Status)
                    {
                        case ReminderSendStatus.Sent:
                            sentCount++;
                            break;
                        case ReminderSendStatus.Suppressed:
                        case ReminderSendStatus.StaleClaim:
                        case ReminderSendStatus.NotFound:
                            staleOrSkippedCount++;
                            break;
                        case ReminderSendStatus.RetryScheduled:
                        case ReminderSendStatus.Failed:
                        case ReminderSendStatus.Ambiguous:
                        case ReminderSendStatus.Conflict:
                        case ReminderSendStatus.InvalidData:
                            errorCount++;
                            break;
                        default:
                            throw new InvalidOperationException(
                                $"Unsupported reminder send status '{sendResult.Status}'."
                            );
                    }
                    break;
                case ReminderDispatchClaimStatus.None:
                case ReminderDispatchClaimStatus.UnavailableRecipient:
                case ReminderDispatchClaimStatus.NotFound:
                    staleOrSkippedCount++;
                    break;
                case ReminderDispatchClaimStatus.Conflict:
                case ReminderDispatchClaimStatus.InvalidData:
                    errorCount++;
                    break;
                default:
                    throw new InvalidOperationException(
                        $"Unsupported reminder dispatch claim status '{claimResult.Status}'."
                    );
            }
        }

        return new ReminderSweepTickResult(
            page.NextCursor,
            claimedCount,
            sentCount,
            staleOrSkippedCount,
            errorCount
        );
    }
}
