using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace BrewBotApp.TestSupport.Postgres;

public sealed class OwnedDatabaseMaintenanceGateTimeoutException : TimeoutException
{
    public OwnedDatabaseMaintenanceGateTimeoutException()
        : base("Owned PostgreSQL maintenance gate queue timed out.") { }
}

public sealed class OwnedDatabaseMaintenanceGate : IAsyncDisposable, IDisposable
{
    private static readonly TimeSpan defaultQueueBudget = TimeSpan.FromSeconds(300);
    private static readonly TimeSpan retryInterval = TimeSpan.FromMilliseconds(100);
    private FileStream? stream;

    private OwnedDatabaseMaintenanceGate(FileStream stream) => this.stream = stream;

    public static Task<OwnedDatabaseMaintenanceGate> AcquireAsync(
        string verifiedServerIdentity,
        CancellationToken cancellationToken = default
    ) =>
        AcquireCoreAsync(
            verifiedServerIdentity,
            defaultQueueBudget,
            retryInterval,
            cancellationToken
        );

    internal static string GetGatePath(string verifiedServerIdentity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(verifiedServerIdentity);
        var digest = Convert
            .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(verifiedServerIdentity)))
            .ToLowerInvariant();
        var gateDirectory = Path.Combine(OwnedDatabaseRegistry.RegistryDirectory, "resource-gates");
        return Path.Combine(gateDirectory, $"{digest}.lock");
    }

    internal static Task<OwnedDatabaseMaintenanceGate> AcquireForTestAsync(
        string verifiedServerIdentity,
        TimeSpan queueBudget,
        TimeSpan retryInterval,
        CancellationToken cancellationToken
    ) => AcquireCoreAsync(verifiedServerIdentity, queueBudget, retryInterval, cancellationToken);

    private static async Task<OwnedDatabaseMaintenanceGate> AcquireCoreAsync(
        string verifiedServerIdentity,
        TimeSpan queueBudget,
        TimeSpan retryInterval,
        CancellationToken cancellationToken
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(verifiedServerIdentity);
        if (queueBudget <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(queueBudget));
        }

        if (retryInterval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(retryInterval));
        }

        var path = GetGatePath(verifiedServerIdentity);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var elapsed = Stopwatch.StartNew();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var stream = new FileStream(
                    path,
                    FileMode.OpenOrCreate,
                    FileAccess.ReadWrite,
                    FileShare.None
                );
                OwnedDatabaseDiagnostics.Record(
                    "database_maintenance_gate",
                    "queue",
                    "acquired",
                    elapsed.Elapsed
                );
                return new OwnedDatabaseMaintenanceGate(stream);
            }
            catch (IOException exception) when (IsLockSharingContention(exception))
            {
                var remaining = queueBudget - elapsed.Elapsed;
                if (remaining <= TimeSpan.Zero)
                {
                    OwnedDatabaseDiagnostics.Record(
                        "database_maintenance_gate",
                        "queue",
                        "timed_out",
                        elapsed.Elapsed,
                        exception
                    );
                    throw new OwnedDatabaseMaintenanceGateTimeoutException();
                }

                try
                {
                    await Task.Delay(
                        remaining < retryInterval ? remaining : retryInterval,
                        cancellationToken
                    );
                }
                catch (OperationCanceledException cancellationException)
                {
                    OwnedDatabaseDiagnostics.Record(
                        "database_maintenance_gate",
                        "queue",
                        "cancelled",
                        elapsed.Elapsed,
                        cancellationException
                    );
                    throw;
                }
            }
            catch (OperationCanceledException exception)
            {
                OwnedDatabaseDiagnostics.Record(
                    "database_maintenance_gate",
                    "queue",
                    "cancelled",
                    elapsed.Elapsed,
                    exception
                );
                throw;
            }
        }
    }

    private static bool IsLockSharingContention(IOException exception)
    {
        var errorCode = exception.HResult & 0xffff;
        return OperatingSystem.IsWindows() ? errorCode is 32 or 33 : errorCode is 11 or 35;
    }

    public void Dispose() => Interlocked.Exchange(ref this.stream, null)?.Dispose();

    public async ValueTask DisposeAsync()
    {
        var stream = Interlocked.Exchange(ref this.stream, null);
        if (stream is not null)
        {
            await stream.DisposeAsync();
        }
    }
}
