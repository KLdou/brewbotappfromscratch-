using System.Runtime.ExceptionServices;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public static class BrewPlanFixtureReaderGate
{
    public static async Task RunAsync(
        ReadTestDatabaseSettings settings,
        ReadDatabaseRegistryEntry baseline,
        IBrewPlanFixtureReaderGateSession primary,
        IBrewPlanFixtureReaderGateSessionFactory factory,
        Func<CancellationToken, Task> body,
        CancellationToken cancellationToken = default,
        TimeProvider? timeProvider = null
    )
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(primary);
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(body);
        cancellationToken.ThrowIfCancellationRequested();
        var effectiveTimeProvider = timeProvider ?? TimeProvider.System;

        var ownership = await primary.ReadOwnershipAsync(cancellationToken);
        EquipmentFixtureUpdateGuard.ValidateLoginRestoration(settings, baseline, ownership);

        var disableAttempted = false;
        Exception? operationFailure = null;
        try
        {
            // A failed await may still have changed the server role, so cleanup starts once
            // the mutation is attempted rather than after it reports success.
            disableAttempted = true;
            await primary.SetCanLoginAsync(false, cancellationToken);
            await body(cancellationToken);
        }
        catch (Exception exception)
        {
            operationFailure = exception;
        }

        Exception? cleanupFailure = null;
        if (disableAttempted)
        {
            using var cleanup = new CancellationTokenSource(
                TimeSpan.FromSeconds(20),
                effectiveTimeProvider
            );
            try
            {
                var current = await primary.ReadOwnershipAsync(cleanup.Token);
                EquipmentFixtureUpdateGuard.ValidateLoginRestoration(settings, baseline, current);
                await primary.SetCanLoginAsync(true, cleanup.Token);
            }
            catch (Exception primaryFailure)
            {
                using var fallbackCleanup = new CancellationTokenSource(
                    TimeSpan.FromSeconds(20),
                    effectiveTimeProvider
                );
                try
                {
                    await using var fallback = await factory.OpenFreshAsync(fallbackCleanup.Token);
                    var freshOwnership = await fallback.ReadOwnershipAsync(fallbackCleanup.Token);
                    EquipmentFixtureUpdateGuard.ValidateLoginRestoration(
                        settings,
                        baseline,
                        freshOwnership
                    );
                    await fallback.SetCanLoginAsync(true, fallbackCleanup.Token);
                }
                catch (Exception fallbackFailure)
                {
                    cleanupFailure = new AggregateException(
                        "Reader LOGIN restoration could not be independently proven.",
                        primaryFailure,
                        fallbackFailure
                    );
                }
            }
        }

        if (cleanupFailure is not null)
        {
            if (operationFailure is not null)
            {
                throw new InvalidOperationException(
                    "BrewPlan maintenance failed and reader LOGIN restoration remains unresolved.",
                    new AggregateException(operationFailure, cleanupFailure)
                );
            }
            throw new InvalidOperationException(
                "Reader LOGIN restoration could not be independently proven.",
                cleanupFailure
            );
        }

        if (operationFailure is not null)
        {
            ExceptionDispatchInfo.Capture(operationFailure).Throw();
        }
    }
}
