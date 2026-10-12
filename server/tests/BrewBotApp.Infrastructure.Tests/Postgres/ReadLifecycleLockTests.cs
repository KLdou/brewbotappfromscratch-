using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ReadLifecycleLockTests
{
    [Fact]
    public async Task Lock_serializes_lifecycles_and_keeps_stable_lock_file()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"read-lock-{Guid.NewGuid():N}");
        try
        {
            await using (var first = await ReadLifecycleLock.AcquireAsync(directory))
            {
                await Assert.ThrowsAsync<TimeoutException>(() =>
                    ReadLifecycleLock.AcquireAsync(directory, TimeSpan.FromMilliseconds(150))
                );
            }

            Assert.True(File.Exists(Path.Combine(directory, "lifecycle.lock")));
            await using var next = await ReadLifecycleLock.AcquireAsync(directory);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Failed_lock_metadata_initialization_disposes_open_stream()
    {
        var stream = new FailingWriteStream();

        await Assert.ThrowsAsync<IOException>(() =>
            ReadLifecycleLock.InitializeStreamAsync(stream)
        );

        Assert.True(stream.WasDisposed);
    }

    private sealed class FailingWriteStream : MemoryStream
    {
        public bool WasDisposed { get; private set; }

        public override Task WriteAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken
        ) => throw new IOException("simulated lock metadata write failure");

        public override ValueTask WriteAsync(
            ReadOnlyMemory<byte> buffer,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromException(new IOException("simulated lock metadata write failure"));

        protected override void Dispose(bool disposing)
        {
            this.WasDisposed = true;
            base.Dispose(disposing);
        }
    }
}
