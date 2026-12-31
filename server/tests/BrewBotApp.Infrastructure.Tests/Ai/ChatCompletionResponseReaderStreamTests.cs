using System.Text;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Infrastructure.Ai;

namespace BrewBotApp.Infrastructure.Tests.Ai;

public sealed class ChatCompletionResponseReaderStreamTests
{
    private const int maxResponseBytes = 128 * 1024;
    private const string secretCanary = "secret-io-canary-value-887766";
    private const string innerSecretCanary = "inner-secret-canary-value-554433";
    private const string validEnvelope = """
        {"choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"ok"}}],"usage":{"prompt_tokens":3,"completion_tokens":2,"total_tokens":5}}
        """;

    [Fact]
    public async Task Both_readers_throw_for_null_stream()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            ChatCompletionResponseReader.ReadStepAsync(null!, CancellationToken.None)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            ChatCompletionResponseReader.ReadDiscoveryAsync(null!, CancellationToken.None)
        );
    }

    [Fact]
    public async Task ReadStepAsync_rejects_unreadable_stream_without_reading()
    {
        var stream = new UnreadableStream();

        var ex = await Assert.ThrowsAsync<ChatCompletionResponseException>(() =>
            ChatCompletionResponseReader.ReadStepAsync(stream)
        );

        Assert.Null(ex.InnerException);
        Assert.Equal(0, stream.ReadAsyncCalls);
        Assert.False(stream.WasDisposed);
    }

    [Fact]
    public async Task ReadStepAsync_reads_chunked_nonseekable_stream_without_disposing_or_seeking()
    {
        var payload = Encoding.UTF8.GetBytes(ChatCompletionResponseReaderStreamTests.validEnvelope);
        var stream = new RecordingNonSeekableAsyncStream(payload, maxChunkSize: 7);
        using var cts = new CancellationTokenSource();

        var result = await ChatCompletionResponseReader.ReadStepAsync(stream, cts.Token);

        Assert.Equal("ok", result.FinalText);
        Assert.Equal(new InventoryTokenUsage(3, 2, InventoryTokenUsageKind.Actual), result.Usage);
        Assert.True(stream.ReadAsyncCalls > 1);
        Assert.Equal(payload.Length, stream.TotalBytesRead);
        Assert.All(stream.ObservedTokens, token => Assert.Equal(cts.Token, token));
        Assert.False(stream.WasDisposed);
    }

    [Fact]
    public async Task ReadStepAsync_accepts_exact_128_kib_payload_padded_with_whitespace()
    {
        var payload = Encoding.UTF8.GetBytes(
            ChatCompletionResponseReaderStreamTests.validEnvelope.PadRight(
                ChatCompletionResponseReaderStreamTests.maxResponseBytes
            )
        );
        Assert.Equal(ChatCompletionResponseReaderStreamTests.maxResponseBytes, payload.Length);

        var stream = new RecordingNonSeekableAsyncStream(payload, maxChunkSize: 16 * 1024);

        var result = await ChatCompletionResponseReader.ReadStepAsync(stream);

        Assert.Equal("ok", result.FinalText);
        Assert.Equal(
            ChatCompletionResponseReaderStreamTests.maxResponseBytes,
            stream.TotalBytesRead
        );
        Assert.Contains(1, stream.RequestedSizes);
        Assert.False(stream.WasDisposed);
    }

    [Theory]
    [InlineData((byte)' ')]
    [InlineData((byte)'x')]
    public async Task ReadStepAsync_rejects_one_byte_over_128_kib_limit(byte extraByte)
    {
        var payload = new byte[ChatCompletionResponseReaderStreamTests.maxResponseBytes + 1];
        Encoding
            .UTF8.GetBytes(
                ChatCompletionResponseReaderStreamTests.validEnvelope.PadRight(
                    ChatCompletionResponseReaderStreamTests.maxResponseBytes
                )
            )
            .CopyTo(payload, 0);
        payload[^1] = extraByte;

        var stream = new RecordingNonSeekableAsyncStream(payload, maxChunkSize: 12 * 1024);

        var ex = await Assert.ThrowsAsync<ChatCompletionResponseException>(() =>
            ChatCompletionResponseReader.ReadStepAsync(stream)
        );

        Assert.Null(ex.InnerException);
        Assert.Equal(
            ChatCompletionResponseReaderStreamTests.maxResponseBytes + 1,
            stream.TotalBytesRead
        );
        Assert.False(stream.WasDisposed);
    }

    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(4096)]
    [InlineData(17)]
    public async Task ReadStepAsync_bounds_reads_with_sentinel_on_endless_stream(int chunkSize)
    {
        var stream = new EndlessAsyncStream(chunkSize);
        using var cts = new CancellationTokenSource();

        var ex = await Assert.ThrowsAsync<ChatCompletionResponseException>(() =>
            ChatCompletionResponseReader.ReadStepAsync(stream, cts.Token)
        );

        Assert.Null(ex.InnerException);
        Assert.Equal(
            ChatCompletionResponseReaderStreamTests.maxResponseBytes + 1,
            stream.TotalBytesRead
        );
        var consumedBefore = 0;
        for (var i = 0; i < stream.RequestedSizes.Count; i++)
        {
            var expectedMaxRequest =
                ChatCompletionResponseReaderStreamTests.maxResponseBytes + 1 - consumedBefore;
            Assert.InRange(stream.RequestedSizes[i], 1, expectedMaxRequest);
            consumedBefore += stream.ReturnedSizes[i];
        }

        Assert.Equal(ChatCompletionResponseReaderStreamTests.maxResponseBytes + 1, consumedBefore);
        Assert.All(stream.ObservedTokens, token => Assert.Equal(cts.Token, token));
        Assert.False(stream.WasDisposed);
    }

    [Fact]
    public async Task Both_readers_honor_precancelled_token_without_reading()
    {
        var payload = Encoding.UTF8.GetBytes(ChatCompletionResponseReaderStreamTests.validEnvelope);
        var stream = new RecordingNonSeekableAsyncStream(payload, maxChunkSize: 16);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            ChatCompletionResponseReader.ReadStepAsync(stream, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            ChatCompletionResponseReader.ReadDiscoveryAsync(stream, cts.Token)
        );
        Assert.Equal(0, stream.ReadAsyncCalls);
    }

    [Fact]
    public async Task ReadStepAsync_propagates_caller_cancellation_during_read()
    {
        using var cts = new CancellationTokenSource();
        var payload = Encoding.UTF8.GetBytes(ChatCompletionResponseReaderStreamTests.validEnvelope);
        var stream = new CallbackAsyncStream(
            payload,
            maxChunkSize: 8,
            onAfterRead: calls =>
            {
                if (calls == 2)
                {
                    cts.Cancel();
                }
            }
        );

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            ChatCompletionResponseReader.ReadStepAsync(stream, cts.Token)
        );
        Assert.False(stream.WasDisposed);
    }

    [Fact]
    public async Task ReadStepAsync_propagates_caller_cancellation_before_return()
    {
        using var cts = new CancellationTokenSource();
        var payload = Encoding.UTF8.GetBytes(ChatCompletionResponseReaderStreamTests.validEnvelope);
        var stream = new CallbackAsyncStream(
            payload,
            maxChunkSize: payload.Length,
            onEof: () => cts.Cancel()
        );

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            ChatCompletionResponseReader.ReadStepAsync(stream, cts.Token)
        );
        Assert.False(stream.WasDisposed);
    }

    [Fact]
    public async Task ReadStepAsync_sanitizes_io_failure_and_unrelated_cancellation_without_retry()
    {
        var exceptions = new Exception[]
        {
            new IOException(ChatCompletionResponseReaderStreamTests.secretCanary),
            new NotSupportedException(ChatCompletionResponseReaderStreamTests.secretCanary),
            new OperationCanceledException(ChatCompletionResponseReaderStreamTests.secretCanary),
        };

        foreach (var thrown in exceptions)
        {
            var stream = new ThrowingAsyncStream(thrown);

            var ex = await Assert.ThrowsAsync<ChatCompletionResponseException>(() =>
                ChatCompletionResponseReader.ReadStepAsync(stream, CancellationToken.None)
            );

            Assert.Null(ex.InnerException);
            Assert.DoesNotContain(
                ChatCompletionResponseReaderStreamTests.secretCanary,
                ex.Message,
                StringComparison.OrdinalIgnoreCase
            );
            Assert.Equal(1, stream.ReadAsyncCalls);
            Assert.False(stream.WasDisposed);
        }
    }

    [Fact]
    public async Task Both_readers_sanitize_throwing_can_read_without_reading()
    {
        var thrownExceptions = new Exception[]
        {
            new InvalidOperationException(
                ChatCompletionResponseReaderStreamTests.secretCanary,
                new Exception(ChatCompletionResponseReaderStreamTests.innerSecretCanary)
            ),
            new FormatException(
                ChatCompletionResponseReaderStreamTests.secretCanary,
                new IOException(ChatCompletionResponseReaderStreamTests.innerSecretCanary)
            ),
        };

        foreach (var thrown in thrownExceptions)
        {
            await AssertBothSanitizedAsync(
                () => new ThrowingCanReadStream(thrown),
                expectedReads: 0
            );
        }
    }

    [Fact]
    public async Task Both_readers_sanitize_unexpected_read_exceptions_and_inner_exceptions()
    {
        var thrownExceptions = new Exception[]
        {
            new FormatException(
                ChatCompletionResponseReaderStreamTests.secretCanary,
                new Exception(ChatCompletionResponseReaderStreamTests.innerSecretCanary)
            ),
            new ArgumentException(
                ChatCompletionResponseReaderStreamTests.secretCanary,
                new InvalidOperationException(
                    ChatCompletionResponseReaderStreamTests.innerSecretCanary
                )
            ),
            new IOException(
                ChatCompletionResponseReaderStreamTests.secretCanary,
                new Exception(ChatCompletionResponseReaderStreamTests.innerSecretCanary)
            ),
            new OperationCanceledException(
                ChatCompletionResponseReaderStreamTests.secretCanary,
                new Exception(ChatCompletionResponseReaderStreamTests.innerSecretCanary)
            ),
        };

        foreach (var thrown in thrownExceptions)
        {
            await AssertBothSanitizedAsync(() => new ThrowingAsyncStream(thrown), expectedReads: 1);
        }
    }

    [Fact]
    public async Task Both_readers_throw_from_caller_token_not_provider_cancellation_exception()
    {
        await AssertCallerCancellationAsync(isDiscovery: false);
        await AssertCallerCancellationAsync(isDiscovery: true);
    }

    [Fact]
    public async Task Both_readers_throw_from_caller_token_when_can_read_throws_after_cancel()
    {
        foreach (var isDiscovery in new[] { false, true })
        {
            using var cts = new CancellationTokenSource();
            var stream = new ThrowingCanReadStream(() =>
            {
                cts.Cancel();
                return new CustomProviderOperationCanceledException(
                    ChatCompletionResponseReaderStreamTests.secretCanary,
                    new Exception(ChatCompletionResponseReaderStreamTests.innerSecretCanary)
                );
            });

            var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
                isDiscovery
                    ? ChatCompletionResponseReader.ReadDiscoveryAsync(stream, cts.Token)
                    : ChatCompletionResponseReader.ReadStepAsync(stream, cts.Token)
            );

            Assert.Equal(typeof(OperationCanceledException), ex.GetType());
            Assert.Equal(cts.Token, ex.CancellationToken);
            Assert.Null(ex.InnerException);
            Assert.DoesNotContain(
                ChatCompletionResponseReaderStreamTests.secretCanary,
                ex.Message,
                StringComparison.OrdinalIgnoreCase
            );
            Assert.DoesNotContain(
                ChatCompletionResponseReaderStreamTests.innerSecretCanary,
                ex.Message,
                StringComparison.OrdinalIgnoreCase
            );
            Assert.Equal(0, stream.ReadAsyncCalls);
            Assert.False(stream.WasDisposed);
        }
    }

    private static async Task AssertBothSanitizedAsync<TStream>(
        Func<TStream> streamFactory,
        int expectedReads
    )
        where TStream : Stream, ITestStreamState
    {
        foreach (var isDiscovery in new[] { false, true })
        {
            var stream = streamFactory();
            var ex = await Assert.ThrowsAsync<ChatCompletionResponseException>(() =>
                isDiscovery
                    ? ChatCompletionResponseReader.ReadDiscoveryAsync(
                        stream,
                        CancellationToken.None
                    )
                    : ChatCompletionResponseReader.ReadStepAsync(stream, CancellationToken.None)
            );

            Assert.Null(ex.InnerException);
            Assert.DoesNotContain(
                ChatCompletionResponseReaderStreamTests.secretCanary,
                ex.Message,
                StringComparison.OrdinalIgnoreCase
            );
            Assert.DoesNotContain(
                ChatCompletionResponseReaderStreamTests.innerSecretCanary,
                ex.Message,
                StringComparison.OrdinalIgnoreCase
            );
            Assert.Equal(expectedReads, stream.ReadAsyncCalls);
            Assert.False(stream.WasDisposed);
        }
    }

    private static async Task AssertCallerCancellationAsync(bool isDiscovery)
    {
        using var cts = new CancellationTokenSource();
        using var otherCts = new CancellationTokenSource();
        otherCts.Cancel();
        var stream = new ThrowingAsyncStream(() =>
        {
            cts.Cancel();
            return new CustomProviderOperationCanceledException(
                ChatCompletionResponseReaderStreamTests.secretCanary,
                new Exception(ChatCompletionResponseReaderStreamTests.innerSecretCanary),
                otherCts.Token
            );
        });

        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            isDiscovery
                ? ChatCompletionResponseReader.ReadDiscoveryAsync(stream, cts.Token)
                : ChatCompletionResponseReader.ReadStepAsync(stream, cts.Token)
        );

        Assert.Equal(typeof(OperationCanceledException), ex.GetType());
        Assert.Equal(cts.Token, ex.CancellationToken);
        Assert.Null(ex.InnerException);
        Assert.DoesNotContain(
            ChatCompletionResponseReaderStreamTests.secretCanary,
            ex.Message,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain(
            ChatCompletionResponseReaderStreamTests.innerSecretCanary,
            ex.Message,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Equal(1, stream.ReadAsyncCalls);
        Assert.False(stream.WasDisposed);
    }

    private interface ITestStreamState
    {
        int ReadAsyncCalls { get; }
        bool WasDisposed { get; }
    }

    private sealed class CustomProviderOperationCanceledException : OperationCanceledException
    {
        public CustomProviderOperationCanceledException(
            string message,
            Exception innerException,
            CancellationToken token = default
        )
            : base(message, innerException, token) { }
    }

    private sealed class ThrowingCanReadStream : Stream, ITestStreamState
    {
        private readonly Func<Exception> exceptionFactory;

        public ThrowingCanReadStream(Exception toThrow)
            : this(() => toThrow) { }

        public ThrowingCanReadStream(Func<Exception> exceptionFactory)
        {
            this.exceptionFactory = exceptionFactory;
        }

        public int ReadAsyncCalls { get; private set; }
        public bool WasDisposed { get; private set; }
        public override bool CanRead => throw this.exceptionFactory();
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default
        )
        {
            this.ReadAsyncCalls++;
            throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override void Flush() => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            this.WasDisposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class UnreadableStream : Stream
    {
        public int ReadAsyncCalls { get; private set; }
        public bool WasDisposed { get; private set; }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default
        )
        {
            this.ReadAsyncCalls++;
            throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override void Flush() => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            this.WasDisposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class RecordingNonSeekableAsyncStream : Stream
    {
        private readonly byte[] data;
        private readonly int maxChunkSize;
        private int offset;

        public RecordingNonSeekableAsyncStream(byte[] data, int maxChunkSize)
        {
            this.data = data;
            this.maxChunkSize = maxChunkSize;
        }

        public int ReadAsyncCalls { get; private set; }
        public int TotalBytesRead { get; private set; }
        public bool WasDisposed { get; private set; }
        public List<int> RequestedSizes { get; } = [];
        public List<CancellationToken> ObservedTokens { get; } = [];

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default
        )
        {
            await Task.Yield();
            this.ReadAsyncCalls++;
            this.RequestedSizes.Add(buffer.Length);
            this.ObservedTokens.Add(cancellationToken);

            var remaining = this.data.Length - this.offset;
            if (remaining <= 0)
            {
                return 0;
            }

            var toCopy = Math.Min(Math.Min(remaining, buffer.Length), this.maxChunkSize);
            this.data.AsMemory(this.offset, toCopy).CopyTo(buffer);
            this.offset += toCopy;
            this.TotalBytesRead += toCopy;
            return toCopy;
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException("Sync Read must not be called.");

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override void Flush() => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            this.WasDisposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class EndlessAsyncStream : Stream
    {
        private readonly int chunkSize;

        public EndlessAsyncStream(int chunkSize)
        {
            this.chunkSize = chunkSize;
        }

        public int TotalBytesRead { get; private set; }
        public bool WasDisposed { get; private set; }
        public List<int> RequestedSizes { get; } = [];
        public List<int> ReturnedSizes { get; } = [];
        public List<CancellationToken> ObservedTokens { get; } = [];

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default
        )
        {
            this.RequestedSizes.Add(buffer.Length);
            this.ObservedTokens.Add(cancellationToken);
            var toFill = Math.Min(buffer.Length, this.chunkSize);
            buffer.Span[..toFill].Fill((byte)' ');
            this.ReturnedSizes.Add(toFill);
            this.TotalBytesRead += toFill;
            return ValueTask.FromResult(toFill);
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override void Flush() => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            this.WasDisposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class CallbackAsyncStream : Stream
    {
        private readonly byte[] data;
        private readonly int maxChunkSize;
        private readonly Action<int>? onAfterRead;
        private readonly Action? onEof;
        private int offset;
        private int calls;

        public CallbackAsyncStream(
            byte[] data,
            int maxChunkSize,
            Action<int>? onAfterRead = null,
            Action? onEof = null
        )
        {
            this.data = data;
            this.maxChunkSize = maxChunkSize;
            this.onAfterRead = onAfterRead;
            this.onEof = onEof;
        }

        public bool WasDisposed { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default
        )
        {
            this.calls++;
            var remaining = this.data.Length - this.offset;
            if (remaining <= 0)
            {
                this.onEof?.Invoke();
                return ValueTask.FromResult(0);
            }

            var toCopy = Math.Min(Math.Min(remaining, buffer.Length), this.maxChunkSize);
            this.data.AsMemory(this.offset, toCopy).CopyTo(buffer);
            this.offset += toCopy;
            this.onAfterRead?.Invoke(this.calls);
            return ValueTask.FromResult(toCopy);
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override void Flush() => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            this.WasDisposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class ThrowingAsyncStream : Stream, ITestStreamState
    {
        private readonly Func<Exception> exceptionFactory;

        public ThrowingAsyncStream(Exception toThrow)
            : this(() => toThrow) { }

        public ThrowingAsyncStream(Func<Exception> exceptionFactory)
        {
            this.exceptionFactory = exceptionFactory;
        }

        public int ReadAsyncCalls { get; private set; }
        public bool WasDisposed { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default
        )
        {
            this.ReadAsyncCalls++;
            return ValueTask.FromException<int>(this.exceptionFactory());
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override void Flush() => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            this.WasDisposed = true;
            base.Dispose(disposing);
        }
    }
}
