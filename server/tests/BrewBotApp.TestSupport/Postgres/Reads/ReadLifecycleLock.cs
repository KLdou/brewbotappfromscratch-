using System.Diagnostics;
using System.Text;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed class ReadLifecycleLock : IAsyncDisposable, IDisposable
{
    private readonly FileStream stream;
    private bool disposed;

    private ReadLifecycleLock(FileStream stream)
    {
        this.stream = stream;
    }

    public static async Task<ReadLifecycleLock> AcquireAsync(
        string registryDirectory,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        Directory.CreateDirectory(registryDirectory);
        var lockFilePath = Path.Combine(registryDirectory, "lifecycle.lock");
        var effectiveTimeout = timeout ?? TimeSpan.FromSeconds(30);
        var stopwatch = Stopwatch.StartNew();

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            FileStream? openedStream = null;

            try
            {
                openedStream = new FileStream(
                    lockFilePath,
                    FileMode.OpenOrCreate,
                    FileAccess.ReadWrite,
                    FileShare.None,
                    4096,
                    FileOptions.None
                );

                await InitializeStreamAsync(openedStream, cancellationToken);

                return new ReadLifecycleLock(openedStream);
            }
            catch (IOException)
            {
                if (openedStream is not null)
                {
                    await openedStream.DisposeAsync();
                }
                if (stopwatch.Elapsed >= effectiveTimeout)
                {
                    throw new TimeoutException(
                        $"Timed out after {effectiveTimeout.TotalSeconds:F1}s waiting for read lifecycle lock '{lockFilePath}'."
                    );
                }

                await Task.Delay(100, cancellationToken);
            }
            catch
            {
                // A stream opened before metadata initialization must not leak on cancellation/errors.
                if (openedStream is not null)
                {
                    await openedStream.DisposeAsync();
                }
                throw;
            }
        }
    }

    public static async Task InitializeStreamAsync(
        Stream stream,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            stream.SetLength(0);
            var info =
                $"PID={Environment.ProcessId};Machine={Environment.MachineName};AcquiredAtUtc={DateTimeOffset.UtcNow:o}\n";
            var bytes = Encoding.UTF8.GetBytes(info);
            await stream.WriteAsync(bytes, cancellationToken);
            await stream.FlushAsync(cancellationToken);
        }
        catch
        {
            await stream.DisposeAsync();
            throw;
        }
    }

    public void Dispose()
    {
        if (this.disposed)
        {
            return;
        }

        this.disposed = true;
        this.stream.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        if (this.disposed)
        {
            return;
        }

        this.disposed = true;
        await this.stream.DisposeAsync();
    }
}
